using UnityEngine;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// チュートリアルの表示側 (雛形)。
    /// 判定は Core の TutorialDirector が持つので、ここは
    /// 「現在のステップ文面を吹き出しに出す」「完了したら次へ進める」だけを行う。
    /// 転生の説明は開拓率100%で一度だけ割り込む。
    /// </summary>
    public sealed class TutorialOverlay : MonoBehaviour
    {
        [SerializeField] private GameBootstrap bootstrap;
        // [SerializeField] private TextMeshProUGUI bodyText; // 吹き出しの本文
        // [SerializeField] private GameObject bubbleRoot;   // 吹き出し全体

        private void Update()
        {
            var state = bootstrap != null ? bootstrap.State : null;
            if (state == null) return;

            // 転生チュートリアルの割り込み (最優先で一度だけ)
            if (TutorialDirector.TryTriggerEscapeTutorial(state))
            {
                Show(TutorialStep.EscapeReady);
                return;
            }

            TutorialDirector.AdvanceIfComplete(state);
            Show(state.TutorialStep);
        }

        private void Show(TutorialStep step)
        {
            if (step == TutorialStep.Done) { /* bubbleRoot.SetActive(false); */ return; }
            // bubbleRoot.SetActive(true);
            // bodyText.text = TutorialDirector.Lines[step];
        }

        /// <summary>Welcome の「わかった」ボタンから呼ぶ。</summary>
        public void OnAcknowledgeWelcome()
        {
            var state = bootstrap != null ? bootstrap.State : null;
            if (state != null) state.TutorialAcknowledged = true;
        }
    }
}
