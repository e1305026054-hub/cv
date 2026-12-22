using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Mediapipe.Tasks.Vision.PoseLandmarker;
using Mediapipe.Tasks.Components.Containers;

public class PushUpDetector : MonoBehaviour
{
    [Header("画面表示用UI")]
    public Text countText;
    public Text statusText;

    [Header("腕立て伏せ用 ずんだもん音声")]
    public AudioSource audioSource;
    public AudioClip p01_Nice;          // 1. ナイスプッシュアップなのだ！
    public AudioClip p02_HipDownWarn;   // 2. 腰が落ちているのだ！お腹に力を入れるのだ！
    public AudioClip p03_BodyLineWarn;  // 3. 頭からかかとまで一直線にするのだ！
    public AudioClip p04_DeepOk;        // 4. 深さオッケーなのだ！そのまま押し上げるのだ！
    public AudioClip p05_ShallowWarn;   // 5. 浅いのだ！もっと胸を床に近づけるのだ！
    public AudioClip p06_FrameOut;      // 6. 全身がフレームに収まる位置まで下がるのだ！
    public AudioClip p07_ArmpitWarn;    // 7. 脇の角度は45度なのだ！開きすぎないのだ！
    public AudioClip p08_WristGuide;    // 8. 手首は肩の真下よりやや外・やや下！床を外側にねじるのだ！
    public AudioClip p09_KeepTempo;     // 9. 呼吸を止めずに、今のテンポをキープするのだ！
    public AudioClip p10_TenClear;      // 10. 10回クリアなのだ！その調子なのだ！

    private int repCount = 0;
    private bool isDownPosition = false;
    private bool isHalfwayDown = false;

    private int downFrameCount = 0;
    private int upFrameCount = 0;
    private const int REQUIRED_FRAMES = 5;

    private bool hadFormWarning = false;
    private bool hasPlayedWarningVoice = false;
    private bool hasPlayedGuideVoice = false;
    private bool hasPlayedFrameOutVoice = false;
    private string currentWarning = "";

    private string latestCountMessage = "腕立て伏せ: 0 回";
    private string latestStatusMessage = "手首の位置は肩の真下よりやや外・やや下！床を外側にねじるように力を入れるのだ！";
    private bool hasNewUIUpdate = true;

    // 音声を途中で切らずに順番待ちで再生するためのキュー
    private readonly Queue<AudioClip> voiceQueue = new Queue<AudioClip>();
    private readonly object queueLock = new object();

    void Start()
    {
        // 開始時に初期ガイドを表示＆音声キューへ
        EnqueueVoice(p08_WristGuide);
    }

    void Update()
    {
        if (hasNewUIUpdate)
        {
            if (countText != null && latestCountMessage != "") countText.text = latestCountMessage;
            if (statusText != null && latestStatusMessage != "") statusText.text = latestStatusMessage;
            hasNewUIUpdate = false;
        }

        // 今再生中の音声が完全に終わっているときだけ、次の音声を再生する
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

    public void ResetCount()
    {
        repCount = 0;
        isDownPosition = false;
        isHalfwayDown = false;
        downFrameCount = 0;
        upFrameCount = 0;
        hadFormWarning = false;
        hasPlayedWarningVoice = false;
        hasPlayedGuideVoice = false;
        hasPlayedFrameOutVoice = false;
        currentWarning = "";
        latestCountMessage = "腕立て伏せ: 0 回";
        latestStatusMessage = "手首の位置は肩の真下よりやや外・やや下！床を外側にねじるように力を入れるのだ！";
        hasNewUIUpdate = true;

        lock (queueLock)
        {
            voiceQueue.Clear();
        }
    }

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

    public void OnPoseDetected(PoseLandmarkerResult result)
    {
        if (result.poseLandmarks == null || result.poseLandmarks.Count == 0) return;

        var lm = result.poseLandmarks[0].landmarks;
        DetectPushUp(lm);
    }

    private void DetectPushUp(IList<NormalizedLandmark> lm)
    {
        bool isLeftArmVisible = IsVisible(lm[11]) && IsVisible(lm[13]) && IsVisible(lm[15]);
        bool isRightArmVisible = IsVisible(lm[12]) && IsVisible(lm[14]) && IsVisible(lm[16]);
        bool isLeftBodyVisible = IsVisible(lm[11]) && IsVisible(lm[23]) && IsVisible(lm[27]);
        bool isRightBodyVisible = IsVisible(lm[12]) && IsVisible(lm[24]) && IsVisible(lm[28]);

        // 全身がフレームに収まっていない場合
        if ((!isLeftArmVisible && !isRightArmVisible) || (!isLeftBodyVisible && !isRightBodyVisible))
        {
            latestStatusMessage = "足首から頭頂部まで、全身がフレームに収まる位置まで下がるのだ！";
            if (!hasPlayedFrameOutVoice)
            {
                EnqueueVoice(p06_FrameOut);
                hasPlayedFrameOutVoice = true;
            }
            hasNewUIUpdate = true;
            return;
        }
        hasPlayedFrameOutVoice = false;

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

        // 1. 肘の角度（肩 - 肘 - 手首）
        float avgElbowAngle;
        if (isLeftArmVisible && isRightArmVisible)
            avgElbowAngle = (CalculateAngle(leftShoulder, leftElbow, leftWrist) + CalculateAngle(rightShoulder, rightElbow, rightWrist)) / 2f;
        else if (isLeftArmVisible)
            avgElbowAngle = CalculateAngle(leftShoulder, leftElbow, leftWrist);
        else
            avgElbowAngle = CalculateAngle(rightShoulder, rightElbow, rightWrist);

        // 2. 頭（肩）からかかと（足首）までの一直線ライン
        float avgBodyAngle;
        Vector3 shoulderRef, hipRef, ankleRef;
        if (isLeftBodyVisible && isRightBodyVisible)
        {
            avgBodyAngle = (CalculateAngle(leftShoulder, leftHip, leftAnkle) + CalculateAngle(rightShoulder, rightHip, rightAnkle)) / 2f;
            shoulderRef = (leftShoulder + rightShoulder) / 2f;
            hipRef = (leftHip + rightHip) / 2f;
            ankleRef = (leftAnkle + rightAnkle) / 2f;
        }
        else if (isLeftBodyVisible)
        {
            avgBodyAngle = CalculateAngle(leftShoulder, leftHip, leftAnkle);
            shoulderRef = leftShoulder;
            hipRef = leftHip;
            ankleRef = leftAnkle;
        }
        else
        {
            avgBodyAngle = CalculateAngle(rightShoulder, rightHip, rightAnkle);
            shoulderRef = rightShoulder;
            hipRef = rightHip;
            ankleRef = rightAnkle;
        }

        // 3. 脇の角度（腰 - 肩 - 肘）※45度前後が理想、開きすぎると65度以上になる
        float armpitAngle;
        if (isLeftArmVisible && isLeftBodyVisible && isRightArmVisible && isRightBodyVisible)
            armpitAngle = (CalculateAngle(leftHip, leftShoulder, leftElbow) + CalculateAngle(rightHip, rightShoulder, rightElbow)) / 2f;
        else if (isLeftArmVisible && isLeftBodyVisible)
            armpitAngle = CalculateAngle(leftHip, leftShoulder, leftElbow);
        else
            armpitAngle = CalculateAngle(rightHip, rightShoulder, rightElbow);

        // 下げ途中のガイド（指定テキストを表示）
        if (avgElbowAngle < 145f && avgElbowAngle > 105f)
        {
            isHalfwayDown = true;
            if (!isDownPosition && !hadFormWarning && !hasPlayedGuideVoice)
            {
                latestStatusMessage = "床を外側にねじるように力を入れるのだ！脇の角度は45度、頭からかかとまで一直線なのだ！";
                EnqueueVoice(p08_WristGuide);
                hasPlayedGuideVoice = true;
                hasNewUIUpdate = true;
            }
        }

        // 可動域が浅いまま腕を伸ばし直した場合
        if (isHalfwayDown && !isDownPosition && avgElbowAngle >= 155f)
        {
            isHalfwayDown = false;
            hasPlayedGuideVoice = false;
            latestStatusMessage = "可動域が浅いのだ！もっとしっかり胸を床に近づけるのだ！";
            EnqueueVoice(p05_ShallowWarn);
            hasNewUIUpdate = true;
        }

        // フォーム崩れチェック（頭からかかとまで一直線・脇の角度45度）
        if (avgElbowAngle < 145f)
        {
            if (avgBodyAngle < 155f)
            {
                float midY = (shoulderRef.y + ankleRef.y) / 2f;
                if (hipRef.y > midY)
                {
                    TriggerWarning("腰が落ちているのだ！頭からかかとまで一直線をキープするのだ！", p02_HipDownWarn);
                }
                else
                {
                    TriggerWarning("頭からかかとまで一直線にするのだ！お尻の位置を直すのだ！", p03_BodyLineWarn);
                }
            }
            else if (armpitAngle > 65f)
            {
                TriggerWarning("脇が開きすぎなのだ！脇の角度は45度、床を外側にねじるように力を入れるのだ！", p07_ArmpitWarn);
            }
        }

        bool isDownNow = (avgElbowAngle <= 95f);
        bool isUpNow = (avgElbowAngle >= 155f);

        UpdateRepState(isDownNow, isUpNow);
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

    private void UpdateRepState(bool isDownNow, bool isUpNow)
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
                latestStatusMessage = "深さオッケーなのだ！そのまま押し上げるのだ！";
                EnqueueVoice(p04_DeepOk);
            }
            hasNewUIUpdate = true;
        }
        // 元の位置に戻った（1回カウント）時
        else if (upFrameCount >= REQUIRED_FRAMES && isDownPosition)
        {
            isDownPosition = false;
            isHalfwayDown = false;
            repCount++;
            latestCountMessage = $"腕立て伏せ: {repCount} 回";

            if (hadFormWarning)
            {
                latestStatusMessage = $"カウントなのだ！次は意識：{currentWarning}";
                EnqueueVoice(p01_Nice);
            }
            else if (repCount % 10 == 0)
            {
                latestStatusMessage = "10回クリアなのだ！疲れてきてもフォームを崩さないのがプロの証なのだ！";
                EnqueueVoice((p10_TenClear != null) ? p10_TenClear : p01_Nice);
            }
            else if (repCount % 2 == 0)
            {
                latestStatusMessage = "呼吸を止めずに、今のテンポをキープするのだ！";
                EnqueueVoice((p09_KeepTempo != null) ? p09_KeepTempo : p01_Nice);
            }
            else
            {
                latestStatusMessage = "ナイスなのだ！その調子なのだ！";
                EnqueueVoice(p01_Nice);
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