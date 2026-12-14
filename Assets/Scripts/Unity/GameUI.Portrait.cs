using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// - オーバーレイの大きさは、見えている範囲の短い側に合わせる (iPhone の実機フィードバック)。以前は CanvasScaler の Shrink で
    ///   長い側に合わせていたため、縦画面では 2.9 倍になり、パネルも見出しも左右にはみ出して見切れていた。
    ///   PC の Default テンプレートはキャンバス (960x600) をウィンドウの真ん中に置くので、ウィンドウが狭いと見えるのはその一部になる。
    ///   見えている範囲 = キャンバスとウィンドウの重なり (どちらも真ん中そろえ) に、パネル (900x760) が余白つきで入る倍率にする。
    ///   文字は念のため自動で縮める (幅に入らないときだけ。最小で元の半分)
    ///
    /// 後半は画面の大きさの見張り (iPhone の実機フィードバック「起動直後だけタップがずれる」):
    /// - スマホでは、起動直後とウィンドウの大きさが変わるたびに、ページのずれ (スクロール・visualViewport のずれ) を (0, 0) に戻す
    ///   (WindowSize.jslib の WakuseiViewportInit)。ページはキャンバス 1 枚で本来ずれないが、iOS の Safari では起動直後のバーの出入りや
    ///   回転・キーボードのあとにずれたままになり、見えている絵と指の位置が食い違うことがあるため
    /// - URL に sizelog=1 を付けると、画面の左上に大きさの記録 (窓・visualViewport・キャンバス・Unity の画面) と、
    ///   最後に触った位置 (ブラウザが受けた位置と Unity が受けた位置) を出し、Unity が受けた位置に十字の印を出す。
    ///   実機で「指の位置と印がずれているか」「そのとき何がずれているか」を確かめるため。普段は何もしない
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>本編の Canvas (既定 0) やほかの UI より必ず手前に出す。Canvas の sortingOrder の上限は 32767</summary>
        private const int PortraitLockSortingOrder = 32000;
        private static readonly Color PortraitScrimColor = new Color(0.02f, 0.04f, 0.06f, 0.94f);
        private const float PhoneWidth = 120f, PhoneHeight = 210f;
        /// <summary>オーバーレイの基準の大きさ。パネル (900x760) に余白を足したもの。これが見えている範囲に収まる倍率にする</summary>
        private const float PortraitRefWidth = 1000f, PortraitRefHeight = 880f;

        private GameObject _portraitLock;
        private RectTransform _portraitPhone;
        private RectTransform _portraitPanel;
        private RectTransform _portraitIconArea;
        private CanvasScaler _portraitScaler;
        private bool _portraitLocked;

        /// <summary>縦長の画面か (正方形は横扱い)。</summary>
        internal static bool IsPortraitScreen(int width, int height) => height > width;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int WakuseiWindowWidth();
        [DllImport("__Internal")] private static extern int WakuseiWindowHeight();
        [DllImport("__Internal")] private static extern int WakuseiCanvasCssWidth();
        [DllImport("__Internal")] private static extern int WakuseiCanvasCssHeight();
        [DllImport("__Internal")] private static extern void WakuseiViewportInit(int settle, int log);
        [DllImport("__Internal")] private static extern string WakuseiViewportInfo();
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
            // 倍率は UpdatePortraitScale が毎フレーム決める (見えている範囲の短い側に合わせる)。
            // スマホの縦画面ではほぼ幅いっぱい、PC の Default テンプレート (キャンバスが 960x600 の横長のまま) では高さか、
            // ウィンドウが狭ければその幅に合わせる
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            _portraitScaler = scaler;
            root.AddComponent<GraphicRaycaster>();
            _portraitLock = root;
            UpdatePortraitScale();

            // 全面の暗幕: raycastTarget は既定の true のまま (どこを触っても下に届かない)
            var scrim = MakePanel(root.transform, PortraitScrimColor);
            scrim.name = "PortraitScrim";
            SetAnchors((RectTransform)scrim.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var panel = MakePanel(scrim.transform, PanelColor);
            panel.name = "PortraitPanel";
            var prt = (RectTransform)panel.transform;
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(900, 760);
            _portraitPanel = prt;
            UiSkin.StylePanel(panel, PanelColor, 0.92f);
            panel.GetComponent<Image>().raycastTarget = false; // タップは暗幕が受ける

            // 端末を回すアイコン (コードで描く): 端末の外枠 + 画面 + ボタン。UpdatePortraitLock で縦→横に回し続ける
            var phoneArea = new GameObject("RotateIcon", typeof(RectTransform));
            phoneArea.transform.SetParent(panel.transform, false);
            var art = (RectTransform)phoneArea.transform;
            art.anchorMin = art.anchorMax = new Vector2(0.5f, 1f);
            art.sizeDelta = new Vector2(PhoneHeight + 40, PhoneHeight + 40);
            art.anchoredPosition = new Vector2(0, -60 - (PhoneHeight + 40) / 2f);
            _portraitIconArea = art;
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
            // 念のため、幅 (と高さ) に入らないときだけ自動で縮める。折り返さず 1 行 (改行は書いたとおり) のまま縮める
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.enableAutoSizing = true;
            t.fontSizeMax = ConsoleSkin.PixelSize(t.fontSize);
            t.fontSizeMin = Mathf.Round(t.fontSize * 0.5f);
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

            UpdatePortraitScale();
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

        /// <summary>
        /// オーバーレイの倍率: 見えている範囲 (Unity の画面 px) に、基準の大きさ (1000x880) が収まる倍率。
        /// 見えている範囲 = キャンバスのうちウィンドウに入っている部分。スマホはキャンバス = ウィンドウなので画面全体。
        /// </summary>
        private void UpdatePortraitScale()
        {
            if (_portraitScaler == null) return;
            float fx = 1f, fy = 1f;
#if UNITY_WEBGL && !UNITY_EDITOR
            int cw = WakuseiCanvasCssWidth(), ch = WakuseiCanvasCssHeight();
            int ww = WakuseiWindowWidth(), wh = WakuseiWindowHeight();
            if (cw > 0 && ww > 0) fx = Mathf.Clamp01((float)ww / cw);
            if (ch > 0 && wh > 0) fy = Mathf.Clamp01((float)wh / ch);
#endif
            float s = PortraitScaleFor(Screen.width * fx, Screen.height * fy);
            if (s > 0.01f && Mathf.Abs(_portraitScaler.scaleFactor - s) > 0.0005f) _portraitScaler.scaleFactor = s;
        }

        /// <summary>見えている範囲 (px) に、基準の大きさ (1000x880) がちょうど収まる倍率 (短い側に合わせる)。</summary>
        internal static float PortraitScaleFor(float visibleWidth, float visibleHeight)
            => Mathf.Min(visibleWidth / PortraitRefWidth, visibleHeight / PortraitRefHeight);

        // ---- 画面の大きさの見張り (起動直後のタップのずれ) ----

        private bool _sizeLogOn;
        private GameObject _sizeLogRoot;
        private CanvasScaler _sizeLogScaler;
        private RectTransform _sizeLogPanel;
        private TextMeshProUGUI _sizeLogText;
        private RectTransform _sizeLogMark;
        private float _sizeLogNext;
        private string _sizeLogKey = "";
        private readonly List<string> _sizeLogHistory = new List<string>();
        private Vector2 _sizeLogPointer = new Vector2(-1, -1);
        private float _sizeLogPointerTime = -1f;
        private readonly float[] _sizeLogInfo = new float[31];

        /// <summary>Start から 1 回: スマホならページのずれを戻す見張りを始める。sizelog=1 なら記録を出す。</summary>
        private void StartViewportWatch()
        {
            string url = Application.absoluteURL ?? "";
            _sizeLogOn = url.IndexOf("sizelog=1", StringComparison.Ordinal) >= 0;
            InitViewportWatch(_sizeLogOn);
            if (_sizeLogOn) BuildSizeLog();
        }

        /// <summary>
        /// ページのずれを戻す見張り (スマホのみ) と、sizelog=1 の指の位置の記録を始める。何度呼んでも 1 回だけ動く (jslib 側で見る)。
        /// 新核の縦切り (LineGame) は GameUI を使わないので、そちらからもこれを呼ぶ。
        /// </summary>
        internal static void InitViewportWatch(bool log)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (Application.isMobilePlatform || log) WakuseiViewportInit(Application.isMobilePlatform ? 1 : 0, log ? 1 : 0);
#endif
        }

        /// <summary>記録の表示 (左上の文字と、Unity が受けた指の位置の十字)。どれもタップを受けない。</summary>
        private void BuildSizeLog()
        {
            var root = new GameObject("SizeLogCanvas", typeof(RectTransform));
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = PortraitLockSortingOrder + 100; // 縦画面のオーバーレイよりも手前
            _sizeLogScaler = root.AddComponent<CanvasScaler>();
            _sizeLogScaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            _sizeLogRoot = root;

            var bg = MakePanel(root.transform, new Color(0f, 0f, 0f, 0.6f));
            bg.name = "SizeLogPanel";
            bg.GetComponent<Image>().raycastTarget = false;
            var brt = (RectTransform)bg.transform;
            brt.anchorMin = new Vector2(0, 1);
            brt.anchorMax = new Vector2(0, 1);
            brt.pivot = new Vector2(0, 1);
            brt.anchoredPosition = new Vector2(4, -4);
            brt.sizeDelta = new Vector2(620, 290);
            _sizeLogPanel = brt;
            _sizeLogText = MakeText(bg.transform, "", 13);
            _sizeLogText.raycastTarget = false;
            _sizeLogText.color = Color.white;
            _sizeLogText.textWrappingMode = TextWrappingModes.Normal;
            var trt = _sizeLogText.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6, 4);
            trt.offsetMax = new Vector2(-6, -4);

            var mark = new GameObject("SizeLogMark", typeof(RectTransform));
            mark.transform.SetParent(root.transform, false);
            _sizeLogMark = (RectTransform)mark.transform;
            _sizeLogMark.anchorMin = _sizeLogMark.anchorMax = Vector2.zero;
            _sizeLogMark.sizeDelta = new Vector2(44, 44);
            var color = new Color(1f, 0.2f, 0.9f, 0.95f);
            foreach (var size in new[] { new Vector2(44, 3), new Vector2(3, 44) })
            {
                var bar = MakeImage(mark.transform, "Bar", null, color, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), preserveAspect: false);
                bar.raycastTarget = false;
                ((RectTransform)bar.transform).sizeDelta = size;
            }
            mark.SetActive(false);
        }

        /// <summary>毎フレーム (sizelog=1 のときだけ): 指の位置を覚え、記録を書き直す。</summary>
        private void UpdateSizeLog()
        {
            if (!_sizeLogOn || _sizeLogRoot == null) return;
            float scale = Mathf.Max(1f, Mathf.Min(Screen.width, Screen.height) / 420f);
            if (Mathf.Abs(_sizeLogScaler.scaleFactor - scale) > 0.001f) _sizeLogScaler.scaleFactor = scale;
            _sizeLogPanel.sizeDelta = new Vector2(Mathf.Min(620f, Screen.width / scale - 8f), 290f); // 縦画面でも横にはみ出さない
            bool pressed = false;
#if ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase != TouchPhase.Began) continue;
                _sizeLogPointer = t.position;
                pressed = true;
                break;
            }
            if (!pressed && Input.touchCount == 0 && Input.GetMouseButtonDown(0))
            {
                _sizeLogPointer = Input.mousePosition;
                pressed = true;
            }
#endif
            if (pressed)
            {
                _sizeLogPointerTime = Time.realtimeSinceStartup;
                _sizeLogMark.gameObject.SetActive(true);
                _sizeLogMark.anchoredPosition = _sizeLogPointer / scale;
            }
            if (!pressed && Time.realtimeSinceStartup < _sizeLogNext) return;
            _sizeLogNext = Time.realtimeSinceStartup + 0.2f;
            _sizeLogText.text = SizeLogText();
        }

        private string SizeLogText()
        {
            var inv = CultureInfo.InvariantCulture;
            var a = _sizeLogInfo;
            bool hasInfo = false;
#if UNITY_WEBGL && !UNITY_EDITOR
            var parts = (WakuseiViewportInfo() ?? "").Split(',');
            if (parts.Length >= a.Length)
            {
                hasInfo = true;
                for (int i = 0; i < a.Length; i++)
                    a[i] = float.TryParse(parts[i], NumberStyles.Float, inv, out var v) ? v : -1f;
            }
#endif
            string N(float v) => v.ToString("0.#", inv);
            var sb = new System.Text.StringBuilder(512);
            sb.Append("sizelog  ").Append(N(Time.realtimeSinceStartup)).Append(" s  frame ").Append(Time.frameCount).Append('\n');
            sb.Append("Unity 画面 ").Append(Screen.width).Append('x').Append(Screen.height)
              .Append("  向き ").Append(Screen.orientation).Append("  dpi ").Append(N(Screen.dpi)).Append('\n');
            string key = Screen.width + "x" + Screen.height;
            if (hasInfo)
            {
                sb.Append("窓 ").Append(N(a[1])).Append('x').Append(N(a[2]))
                  .Append("  visualViewport ").Append(N(a[3])).Append('x').Append(N(a[4])).Append(" 拡大 ").Append(N(a[5]))
                  .Append(" ずれ ").Append(N(a[6])).Append(',').Append(N(a[7]))
                  .Append("  スクロール ").Append(N(a[8])).Append(',').Append(N(a[9])).Append('\n');
                sb.Append("キャンバス CSS ").Append(N(a[12])).Append('x').Append(N(a[13])).Append(" @").Append(N(a[10])).Append(',').Append(N(a[11]))
                  .Append("  実ピクセル ").Append(N(a[14])).Append('x').Append(N(a[15]))
                  .Append("  dpr ").Append(N(a[16])).Append("  ずれを戻した ").Append(N(a[17])).Append(" 回\n");
                sb.Append("ホーム画面から ").Append(a[21] > 0.5f ? "はい" : "いいえ")
                  .Append("  入れ物 上端 ").Append(N(a[29])).Append(a[30] > 0.5f ? " (fixed)" : " (absolute)")
                  .Append(" 置き直し ").Append(N(a[22])).Append(" 回")
                  .Append("  screen ").Append(N(a[23])).Append('x').Append(N(a[24]))
                  .Append("  セーフエリア 上右下左 ").Append(N(a[25])).Append(',').Append(N(a[26])).Append(',').Append(N(a[27])).Append(',').Append(N(a[28])).Append('\n');
                key = string.Join(",", N(a[1]), N(a[2]), N(a[3]), N(a[4]), N(a[5]), N(a[6]), N(a[7]), N(a[8]), N(a[9]),
                    N(a[10]), N(a[11]), N(a[12]), N(a[13]), N(a[14]), N(a[15]), N(a[29]), key);
            }
            if (_sizeLogPointerTime >= 0f)
            {
                sb.Append("指: Unity ").Append(N(_sizeLogPointer.x)).Append(',').Append(N(_sizeLogPointer.y));
                if (hasInfo && a[18] >= 0f && Screen.width > 0 && Screen.height > 0)
                {
                    // Unity が受けた位置をページの CSS px に直して、ブラウザが受けた位置と比べる
                    float cx = a[10] + _sizeLogPointer.x * a[12] / Screen.width;
                    float cy = a[11] + (Screen.height - _sizeLogPointer.y) * a[13] / Screen.height;
                    sb.Append(" → CSS ").Append(N(cx)).Append(',').Append(N(cy))
                      .Append("  ブラウザ ").Append(N(a[18])).Append(',').Append(N(a[19]))
                      .Append("  差 ").Append(N(cx - a[18])).Append(',').Append(N(cy - a[19]));
                }
                sb.Append('\n');
            }
            if (key != _sizeLogKey)
            {
                _sizeLogKey = key;
                string line = N(Time.realtimeSinceStartup) + "s " + key;
                _sizeLogHistory.Add(line);
                if (_sizeLogHistory.Count > 6) _sizeLogHistory.RemoveAt(0);
                Debug.Log("[sizelog] " + line);
            }
            sb.Append("変化 (窓,vv 幅,高さ,拡大,ずれx,y,スクロールx,y,キャンバス左,上,幅,高さ,実幅,実高さ,入れ物の上端,Unity):\n");
            foreach (var h in _sizeLogHistory) sb.Append(h).Append('\n');
            return sb.ToString();
        }
    }
}
