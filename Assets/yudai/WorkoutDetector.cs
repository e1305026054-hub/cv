using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Mediapipe.Tasks.Vision.PoseLandmarker;
using Mediapipe.Tasks.Components.Containers;

public class WorkoutDetector : MonoBehaviour
{
    public enum WorkoutType
    {
        Squat,
        PushUp
    }

    [Header("現在のトレーニング種目")]
    public WorkoutType currentWorkout = WorkoutType.Squat;

    [Header("画面表示用UI")]
    public Text countText;
    public Text statusText;

    [Header("ずんだもん音声（画像12個のセリフと1対1対応）")]
    public AudioSource audioSource;
    public AudioClip v01_Nice;          // 1. ナイスなのだ！その調子なのだ！
    public AudioClip v02_HipWarn;       // 2. 腰が折れすぎなのだ！上半身を起こすのだ！
    public AudioClip v03_CatBackWarn;   // 3. 猫背注意なのだ！胸をしっかり張るのだ！
    public AudioClip v04_BodyLineWarn;  // 4. 体を一直線にするのだ！お尻の位置を直すのだ！
    public AudioClip v05_DeepOk;        // 5. 深さオッケーなのだ！そのまま立ち上がるのだ！
    public AudioClip v06_ShallowWarn;   // 6. 可動域が浅いのだ！太ももが床と平行になるまで、しっかり股関節を折り曲げるのだ！
    public AudioClip v07_ChestClosed;   // 7. 胸が閉じているのだ！目線を斜め上に保つのだ！
    public AudioClip v08_FrameOut;      // 8. 足首から頭頂部まで、全身がフレームに収まる位置まで下がるのだ！
    public AudioClip v09_KneeInWarn;    // 9. 膝が内側に入らないよう、つま先と同じ方向に開いて下ろすのだ！
    public AudioClip v10_HeelCenter;    // 10. かかと重心で、ゆっくりコントロールしながらしゃがむのだ！
    public AudioClip v11_KeepTempo;     // 11. 呼吸を止めずに、今のテンポをキープするのだ！
    public AudioClip v12_TenClear;      // 12. 10回クリアなのだ！疲れてきてもフォームを崩さないのがプロの証なのだ！

    private int repCount = 0;
    private bool isDownPosition = false;
    private bool isHalfwayDown = false;

    private int downFrameCount = 0;
    private int upFrameCount = 0;
    private const int REQUIRED_FRAMES = 5;
    private float standingHipY = 0f;

    private bool hadFormWarning = false;
    private bool hasPlayedWarningVoice = false;
    private bool hasPlayedGuideVoice = false;
    private bool hasPlayedFrameOutVoice = false;
    private string currentWarning = "";

    private string latestCountMessage = "";
    private string latestStatusMessage = "";
    private bool hasNewUIUpdate = false;

    // 音声を途中で切らずに順番待ちで再生するためのキュー
    private readonly Queue<AudioClip> voiceQueue = new Queue<AudioClip>();
    private readonly object queueLock = new object();

    void Update()
    {
        if (hasNewUIUpdate)
        {
            if (countText != null && latestCountMessage != "") countText.text = latestCountMessage;
            if (statusText != null && latestStatusMessage != "") statusText.text = latestStatusMessage;
            hasNewUIUpdate = false;
        }

        // 今再生中の音声が完全に終わっているときだけ、次の音声を再生する（絶対に途中で切らない）
        if (audioSource != null && !audioSource.isPlaying)
        {
            AudioClip nextClip = null;
            lock (queueLock)
            {
                if (voiceQueue.Count > 0)
                {
                    nextClip = voiceQueue.Dequeue();
                }
            }

            if (nextClip != null)
            {
                audioSource.clip = nextClip;
                audioSource.Play();
            }
        }
    }

    // 音声を再生待ちキューに追加する（溜まりすぎ防止のため最大2件まで保持）
    private void EnqueueVoice(AudioClip clip)
    {
        if (clip == null) return;
        lock (queueLock)
        {
            if (voiceQueue.Count < 2)
            {
                voiceQueue.Enqueue(clip);
            }
        }
    }

    public void SelectSquat() => SwitchWorkout(WorkoutType.Squat, "スクワット");
    public void SelectPushUp() => SwitchWorkout(WorkoutType.PushUp, "腕立て伏せ");

    private void SwitchWorkout(WorkoutType newType, string workoutName)
    {
        currentWorkout = newType;
        repCount = 0;
        isDownPosition = false;
        isHalfwayDown = false;
        downFrameCount = 0;
        upFrameCount = 0;
        standingHipY = 0f;
        hadFormWarning = false;
        hasPlayedWarningVoice = false;
        hasPlayedGuideVoice = false;
        hasPlayedFrameOutVoice = false;
        currentWarning = "";
        latestCountMessage = $"{workoutName}: 0 回";
        latestStatusMessage = $"{workoutName}を開始するのだ！";
        hasNewUIUpdate = true;

        lock (queueLock)
        {
            voiceQueue.Clear();
        }
    }

    public void OnPoseDetected(PoseLandmarkerResult result)
    {
        if (result.poseLandmarks == null || result.poseLandmarks.Count == 0) return;

        var lm = result.poseLandmarks[0].landmarks;

        if (currentWorkout == WorkoutType.Squat)
        {
            DetectSquat(lm);
        }
        else if (currentWorkout == WorkoutType.PushUp)
        {
            DetectPushUp(lm);
        }
    }

    // ================= スクワット判定（音声途切れ防止・順番再生版） =================
    private void DetectSquat(System.Collections.Generic.IList<NormalizedLandmark> lm)
    {
        // ⑧ 全身（頭頂部〜足首）がフレームに収まっているか確認
        bool isHeadVisible = IsVisible(lm[0]);
        bool isLeftLegVisible = IsVisible(lm[23]) && IsVisible(lm[25]) && IsVisible(lm[27]);
        bool isRightLegVisible = IsVisible(lm[24]) && IsVisible(lm[26]) && IsVisible(lm[28]);

        if (!isHeadVisible || (!isLeftLegVisible && !isRightLegVisible))
        {
            latestStatusMessage = "足首から頭頂部まで、全身がフレームに収まる位置まで下がるのだ！";
            if (!hasPlayedFrameOutVoice)
            {
                EnqueueVoice(v08_FrameOut);
                hasPlayedFrameOutVoice = true;
            }
            hasNewUIUpdate = true;
            return;
        }
        hasPlayedFrameOutVoice = false;

        Vector3 nose = ToVec(lm[0]);
        Vector3 leftShoulder = ToVec(lm[11]);
        Vector3 rightShoulder = ToVec(lm[12]);
        Vector3 leftHip = ToVec(lm[23]);
        Vector3 rightHip = ToVec(lm[24]);
        Vector3 leftKnee = ToVec(lm[25]);
        Vector3 rightKnee = ToVec(lm[26]);
        Vector3 leftAnkle = ToVec(lm[27]);
        Vector3 rightAnkle = ToVec(lm[28]);

        float avgKneeAngle;
        if (isLeftLegVisible && isRightLegVisible)
            avgKneeAngle = (CalculateAngle(leftHip, leftKnee, leftAnkle) + CalculateAngle(rightHip, rightKnee, rightAnkle)) / 2f;
        else if (isLeftLegVisible)
            avgKneeAngle = CalculateAngle(leftHip, leftKnee, leftAnkle);
        else
            avgKneeAngle = CalculateAngle(rightHip, rightKnee, rightAnkle);

        float avgHipAngle = (CalculateAngle(leftShoulder, leftHip, leftKnee) + CalculateAngle(rightShoulder, rightHip, rightKnee)) / 2f;

        float currentHipY = (leftHip.y + rightHip.y) / 2f;
        if (avgKneeAngle >= 165f)
        {
            standingHipY = currentHipY;
        }
        bool isHipDropped = (standingHipY > 0f) && ((currentHipY - standingHipY) > 0.08f);

        // 胸の閉じ・猫背チェック
        Vector3 midShoulder = (leftShoulder + rightShoulder) / 2f;
        float shoulderWidth = Vector3.Distance(leftShoulder, rightShoulder);
        float headForwardRatio = (midShoulder.z - nose.z) / Mathf.Max(shoulderWidth, 0.01f);

        // ⑨ ニーイン（膝が内側に入っていないか）チェック
        float ankleWidth = Vector3.Distance(leftAnkle, rightAnkle);
        float kneeWidth = Vector3.Distance(leftKnee, rightKnee);
        bool isKneeIn = isLeftLegVisible && isRightLegVisible && (kneeWidth < ankleWidth * 0.75f);

        // しゃがみ途中のガイド（⑩ かかと重心ガイド）
        if (avgKneeAngle < 145f && avgKneeAngle > 105f && isHipDropped)
        {
            isHalfwayDown = true;
            if (!isDownPosition && !hadFormWarning && !hasPlayedGuideVoice)
            {
                latestStatusMessage = "かかと重心で、ゆっくりコントロールしながらしゃがむのだ！";
                EnqueueVoice(v10_HeelCenter);
                hasPlayedGuideVoice = true;
                hasNewUIUpdate = true;
            }
        }

        // ⑥ 可動域が浅いまま立ち上がった場合
        if (isHalfwayDown && !isDownPosition && avgKneeAngle >= 160f)
        {
            isHalfwayDown = false;
            hasPlayedGuideVoice = false;
            latestStatusMessage = "可動域が浅いのだ！太ももが床と平行になるまで、しっかり股関節を折り曲げるのだ！";
            EnqueueVoice(v06_ShallowWarn);
            hasNewUIUpdate = true;
        }

        // フォーム崩れチェック（②腰・⑨膝・⑦胸・③猫背）
        if (avgKneeAngle < 140f && isHipDropped)
        {
            if (avgHipAngle < 55f)
            {
                TriggerWarning("腰が折れすぎなのだ！上半身を起こすのだ！", v02_HipWarn);
            }
            else if (isKneeIn)
            {
                TriggerWarning("膝が内側に入らないよう、つま先と同じ方向に開いて下ろすのだ！", v09_KneeInWarn);
            }
            else if (headForwardRatio > 0.95f)
            {
                TriggerWarning("猫背注意なのだ！胸をしっかり張るのだ！", v03_CatBackWarn);
            }
            else if (headForwardRatio > 0.80f)
            {
                TriggerWarning("胸が閉じているのだ！目線を斜め上に保つのだ！", v07_ChestClosed);
            }
        }

        bool isDownNow = (avgKneeAngle <= 95f) && isHipDropped;
        bool isUpNow = (avgKneeAngle >= 160f);

        UpdateRepState(isDownNow, isUpNow, "スクワット");
    }

    // ================= プッシュアップ判定 =================
    private void DetectPushUp(System.Collections.Generic.IList<NormalizedLandmark> lm)
    {
        bool isUpperVisible = (IsVisible(lm[11]) && IsVisible(lm[13]) && IsVisible(lm[15])) ||
                              (IsVisible(lm[12]) && IsVisible(lm[14]) && IsVisible(lm[16]));
        if (!isUpperVisible)
        {
            latestStatusMessage = "足首から頭頂部まで、全身がフレームに収まる位置まで下がるのだ！";
            hasNewUIUpdate = true;
            return;
        }

        Vector3 leftShoulder = ToVec(lm[11]);
        Vector3 rightShoulder = ToVec(lm[12]);
        Vector3 leftElbow = ToVec(lm[13]);
        Vector3 rightElbow = ToVec(lm[14]);
        Vector3 leftWrist = ToVec(lm[15]);
        Vector3 rightWrist = ToVec(lm[16]);
        Vector3 leftHip = ToVec(lm[23]);
        Vector3 rightHip = ToVec(lm[24]);
        Vector3 leftAnkle = ToVec(lm[27]);
        Vector3 rightAnkle = ToVec(lm[28]);

        float avgElbowAngle = (CalculateAngle(leftShoulder, leftElbow, leftWrist) + CalculateAngle(rightShoulder, rightElbow, rightWrist)) / 2f;
        float avgBodyAngle = (CalculateAngle(leftShoulder, leftHip, leftAnkle) + CalculateAngle(rightShoulder, rightHip, rightAnkle)) / 2f;

        if (avgElbowAngle < 140f && avgBodyAngle < 150f)
        {
            TriggerWarning("体を一直線にするのだ！お尻の位置を直すのだ！", v04_BodyLineWarn);
        }

        UpdateRepState(avgElbowAngle <= 95f, avgElbowAngle >= 155f, "腕立て伏せ");
    }

    private void TriggerWarning(string message, AudioClip warnClip)
    {
        hadFormWarning = true;
        currentWarning = message;
        if (!hasPlayedWarningVoice && warnClip != null)
        {
            EnqueueVoice(warnClip);
            hasPlayedWarningVoice = true;
        }
    }

    // ================= 共通のカウント処理 =================
    private void UpdateRepState(bool isDownNow, bool isUpNow, string workoutName)
    {
        if (isDownNow)
        {
            downFrameCount++;
            upFrameCount = 0;
        }
        else if (isUpNow)
        {
            upFrameCount++;
            downFrameCount = 0;
        }
        else
        {
            downFrameCount = 0;
            upFrameCount = 0;
        }

        // 最深部（ボトム）到達時
        if (downFrameCount >= REQUIRED_FRAMES && !isDownPosition)
        {
            isDownPosition = true;
            if (hadFormWarning)
            {
                latestStatusMessage = currentWarning;
            }
            else
            {
                latestStatusMessage = "深さオッケーなのだ！そのまま立ち上がるのだ！";
                EnqueueVoice(v05_DeepOk);
            }
            hasNewUIUpdate = true;
        }
        // 立ち上がり完了（1回カウント）時
        else if (upFrameCount >= REQUIRED_FRAMES && isDownPosition)
        {
            isDownPosition = false;
            isHalfwayDown = false;
            repCount++;
            latestCountMessage = $"{workoutName}: {repCount} 回";

            if (hadFormWarning)
            {
                latestStatusMessage = $"カウントなのだ！次は意識：{currentWarning}";
                EnqueueVoice(v01_Nice);
            }
            else if (repCount % 10 == 0)
            {
                latestStatusMessage = "10回クリアなのだ！疲れてきてもフォームを崩さないのがプロの証なのだ！";
                EnqueueVoice((v12_TenClear != null) ? v12_TenClear : v01_Nice);
            }
            else if (repCount % 2 == 0)
            {
                latestStatusMessage = "呼吸を止めずに、今のテンポをキープするのだ！";
                EnqueueVoice((v11_KeepTempo != null) ? v11_KeepTempo : v01_Nice);
            }
            else
            {
                latestStatusMessage = "ナイスなのだ！その調子なのだ！";
                EnqueueVoice(v01_Nice);
            }

            hadFormWarning = false;
            hasPlayedWarningVoice = false;
            hasPlayedGuideVoice = false;
            currentWarning = "";
            hasNewUIUpdate = true;
        }
        else if (isDownPosition && hadFormWarning)
        {
            latestStatusMessage = currentWarning;
            hasNewUIUpdate = true;
        }
    }

    private bool IsVisible(NormalizedLandmark lm)
    {
        return lm.visibility.HasValue && lm.visibility.Value >= 0.7f;
    }

    private Vector3 ToVec(NormalizedLandmark lm)
    {
        return new Vector3(lm.x, lm.y, lm.z);
    }

    private float CalculateAngle(Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ba = a - b;
        Vector3 bc = c - b;
        return Vector3.Angle(ba, bc);
    }
}