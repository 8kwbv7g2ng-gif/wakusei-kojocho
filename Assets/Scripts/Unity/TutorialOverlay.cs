using UnityEngine;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 使われていない旧雛形。チュートリアルの表示は GameUI (RefreshTutorial) が行う。
    /// 以前はここでも TutorialDirector.TryTriggerEscapeTutorial を呼んでいたため、
    /// シーンに付けると脱出の説明の「一度だけ」フラグを先に消費してしまっていた。
    /// 既存シーンの参照が外れないようにクラスだけ残し、何もしない。
    /// </summary>
    [System.Obsolete("GameUI がチュートリアルを表示する。このコンポーネントは何もしない。")]
    public sealed class TutorialOverlay : MonoBehaviour
    {
    }
}
