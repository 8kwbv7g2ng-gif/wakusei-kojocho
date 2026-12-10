using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 縦画面の「横画面専用」表示 (GameUI の続き。partial)。
    /// - 画面が縦長 (高さ ＞ 幅) の間は、全画面のオーバーレイを出して操作をすべて止める。横に戻すと消えて、そのまま続きを遊べる
    /// - 判定は毎フレーム、画面の縦横で行う (端末の回転・ブラウザのウィンドウの大きさの変更にすぐ追従する)。
    ///   WebGL ではブラウザのウィンドウの大きさを読む (Assets/Plugins/WebGL/WindowSize.jslib)。PC の Default テンプレートは
    ///   キャンバスを 960x600 に固定するので、Screen.width / height だけではウィンドウを縦長にしても分からないため。
    ///   スマホはキャンバスがウィンドウいっぱいなので、どちらで見ても同じ。WebGL 以外 (エディター・PC 版) は Screen.width / height
    /// - オーバーレイは本編の Canvas とは別の Canvas (sortingOrder を最大近くにする) に置く。本編の Canvas の中で
    ///   SetAsLastSibling で手前に出すパネル (アップグレード・設定・吹き出しなど) より常に手前になり、
    ///   全面の Image がタップ・ドラッグ・ホイールを受けるので、下の UI にもフィールドにも届かない
    /// - EventSystem を通らない入力 (ピンチ・キー・ピッケルの Space) は IsModalOpen に入れて止める
    /// - 時間は止めない (放置系なので、工場の稼働・保存はふだんどおり続ける。止めるのは入力だけ)
    /// - 配信側の index.html には手を入れない (ホスティング先が変わっても効くように、ゲームの中で完結させる)
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>本編の Canvas (既定 0) やほかの UI より必ず手前に出す。Canvas の sortingOrder の上限は 32767</summary>
        private const int PortraitLockSortingOrder = 32000;
        private static readonly Color PortraitScrimColor = new Color(0.02f, 0.04f, 0.06f, 0.94f);
        private const float PhoneWidth = 120f, PhoneHeight = 210f;

        private GameObject _portraitLock;
        private RectTransform _portraitPhone;
        private bool _portraitLocked;

        /// <summary>縦長の画面か (正方形は横扱い)。</summary>
        internal static bool IsPortraitScreen(int width, int height) => height > width;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int WakuseiWindowWidth();
        [DllImport("__Internal")] private static extern int WakuseiWindowHeight();
#endif

        /// <summary>いまの画面が縦長か。WebGL はブラウザのウィンドウ、それ以外は Screen の大きさで見る。</summary>
        private static bool IsPortraitNow()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            int w = WakuseiWindowWidth(), h = WakuseiWindowHeight();
            if (w > 0 && h > 0) return IsPortraitScreen(w, h);
#endif
            return IsPortraitScreen(Screen.width, Screen.height);
        }

        /// <summary>オーバーレイを作る (最初は隠しておき、UpdatePortraitLock が出し入れする)。</summary>
        private void BuildPortraitLock()
        {
            EnsureEventSystem();
            // 本編の Canvas の子にはしない (子にすると sortingOrder が効かず、親の中の並び順で負けることがある)
            var root = new GameObject("PortraitLockCanvas", typeof(RectTransform));
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = PortraitLockSortingOrder;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            // パネル (900x760) が幅にも高さにも収まるように、狭い方に合わせて縮める。スマホの縦画面ではほぼ幅いっぱい、
            // PC の Default テンプレート (キャンバスが 960x600 の横長のまま) では高さに合わせる
            scaler.referenceResolution = new Vector2(1000, 880);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Shrink;
            root.AddComponent<GraphicRaycaster>();
            _portraitLock = root;

            // 全面の暗幕: raycastTarget は既定の true のまま (どこを触っても下に届かない)
            var scrim = MakePanel(root.transform, PortraitScrimColor);
            scrim.name = "PortraitScrim";
            SetAnchors((RectTransform)scrim.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var panel = MakePanel(scrim.transform, PanelColor);
            panel.name = "PortraitPanel";
            var prt = (RectTransform)panel.transform;
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(900, 760);
            UiSkin.StylePanel(panel, PanelColor, 0.92f);
            panel.GetComponent<Image>().raycastTarget = false; // タップは暗幕が受ける

            // 端末を回すアイコン (コードで描く): 端末の外枠 + 画面 + ボタン。UpdatePortraitLock で縦→横に回し続ける
            var phoneArea = new GameObject("RotateIcon", typeof(RectTransform));
            phoneArea.transform.SetParent(panel.transform, false);
            var art = (RectTransform)phoneArea.transform;
            art.anchorMin = art.anchorMax = new Vector2(0.5f, 1f);
            art.sizeDelta = new Vector2(PhoneHeight + 40, PhoneHeight + 40);
            art.anchoredPosition = new Vector2(0, -60 - (PhoneHeight + 40) / 2f);
            _portraitPhone = BuildPhoneIcon(art);

            var title = MakeText(panel.transform, "このゲームは横画面専用です", 54, TextAlignmentOptions.Center);
            title.fontStyle = FontStyles.Bold;
            title.color = UiSkin.Orange;
            title.raycastTarget = false;
            PlacePortraitText(title, -400, 70);

            var body = MakeText(panel.transform, "端末を横向きにしてください", 40, TextAlignmentOptions.Center);
            body.raycastTarget = false;
            PlacePortraitText(body, -490, 56);

            var note = MakeText(panel.transform, "PC のブラウザでは、ウィンドウを横長にしてください\n(この間も工場は動き続けます)",
                28, TextAlignmentOptions.Center);
            note.color = UiSkin.SubText;
            note.raycastTarget = false;
            PlacePortraitText(note, -580, 100);

            root.SetActive(false);
        }

        private static void PlacePortraitText(TextMeshProUGUI t, float top, float height)
        {
            var rt = (RectTransform)t.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(40, top - height);
            rt.offsetMax = new Vector2(-40, top);
        }

        /// <summary>端末の形のアイコン (ティールの外枠・暗い画面・オレンジのボタン)。回す軸は中心。</summary>
        private static RectTransform BuildPhoneIcon(RectTransform parent)
        {
            var phone = new GameObject("Phone", typeof(RectTransform));
            phone.transform.SetParent(parent, false);
            var rt = (RectTransform)phone.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(PhoneWidth, PhoneHeight);

            var body = MakeImage(phone.transform, "Body", null, UiSkin.Teal, Vector2.zero, Vector2.one, preserveAspect: false);
            var screen = MakeImage(phone.transform, "Screen", null, new Color(0.03f, 0.09f, 0.14f, 1f),
                Vector2.zero, Vector2.one, preserveAspect: false);
            var srt = (RectTransform)screen.transform;
            srt.offsetMin = new Vector2(10, 30);
            srt.offsetMax = new Vector2(-10, -24);
            // 画面の中の横長の絵 (横向きで遊ぶ、の目印)
            var view = MakeImage(screen.transform, "View", null, new Color(UiSkin.Teal.r, UiSkin.Teal.g, UiSkin.Teal.b, 0.35f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), preserveAspect: false);
            ((RectTransform)view.transform).sizeDelta = new Vector2(PhoneWidth - 40, 46);
            var button = MakeImage(phone.transform, "Button", null, UiSkin.Orange,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), preserveAspect: false);
            var brt = (RectTransform)button.transform;
            brt.sizeDelta = new Vector2(18, 18);
            brt.anchoredPosition = new Vector2(0, 15);
            var speaker = MakeImage(phone.transform, "Speaker", null, new Color(0.03f, 0.09f, 0.14f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), preserveAspect: false);
            var sprt = (RectTransform)speaker.transform;
            sprt.sizeDelta = new Vector2(36, 6);
            sprt.anchoredPosition = new Vector2(0, -12);
            return rt;
        }

        /// <summary>
        /// 毎フレーム (タイトル画面でも本編でも): 縦長ならオーバーレイを出し、横長に戻ったら消す。
        /// 出している間はアイコンを回し、選択中の UI を外し続ける (キーの決定・矢印で下のボタンが動かないように)。
        /// </summary>
        private void UpdatePortraitLock()
        {
            if (_portraitLock == null) return;
            bool portrait = IsPortraitNow();
            if (portrait != _portraitLocked)
            {
                _portraitLocked = portrait;
                _portraitLock.SetActive(portrait);
                if (portrait) OnPortraitLocked();
            }
            if (!_portraitLocked) return;

            var es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null) es.SetSelectedGameObject(null);
            AnimatePhoneIcon();
        }

        /// <summary>縦画面になった瞬間: 続いている操作を切る (ピンチ・ピッケルは IsModalOpen で止まる)。</summary>
        private void OnPortraitLocked()
        {
            _dragging = false; // フィールドのパンを止める (指を離したときの保存は OnFieldDragEnd がふだんどおりする)
            if (_nameInput != null && IsNamePanelOpen()) _nameInput.DeactivateInputField(); // 入力中の文字は残る
        }

        /// <summary>縦 (0°) で少し止まり、横 (-90°) へ回って少し止まり、縦へ戻る。演出 OFF でも向きは伝わるよう、回転はやめない。</summary>
        private void AnimatePhoneIcon()
        {
            if (_portraitPhone == null) return;
            const float cycle = 3f;
            float t = Time.unscaledTime % cycle;
            float k;
            if (t < 0.8f) k = 0f;                                  // 縦のまま
            else if (t < 1.4f) k = Mathf.SmoothStep(0f, 1f, (t - 0.8f) / 0.6f); // 横へ
            else if (t < 2.4f) k = 1f;                             // 横のまま
            else k = Mathf.SmoothStep(1f, 0f, (t - 2.4f) / 0.6f);  // 縦へ戻る
            _portraitPhone.localRotation = Quaternion.Euler(0, 0, -90f * k);
        }
    }
}
