using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneChanger : MonoBehaviour
{
    // スクワット画面へ移動
    public void GoToSquat()
    {
        SceneManager.LoadScene("SquatScene");
    }

    // 腕立て伏せ画面へ移動
    public void GoToPushUp()
    {
        SceneManager.LoadScene("PushUpScene");
    }

    // メニュー（タイトル）画面へ戻る
    public void GoToTitle()
    {
        SceneManager.LoadScene("TitleScene");
    }
}