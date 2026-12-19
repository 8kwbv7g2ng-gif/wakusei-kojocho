using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 停電の専用演出の数値 (Issue #237。仕様 Tools/design-mock-blackout/spec.md。時刻表はモックの BO・CRK・DARK と、
    /// Tools/bgm-proto/make_bgm_blackout.py と同じ。数値はすべて仮)。秒は場面の始まりから。px は 1920×1080 の基準の大きさ。
    /// </summary>
    internal static class BlackoutFxDefs
    {
        // ---- 色 ----
        /// <summary>四隅の非常灯の琥珀 #FFAA3C。演出専用の色で、UiSkin には足さない (spec.md の決めてほしいこと 5。決まるまで仮)。</summary>
        public static readonly Color Amber = new Color(1f, 170f / 255f, 60f / 255f, 1f);

        // ---- 覆いの濃さ ----
        /// <summary>停電中の覆いの濃さ (変更前 0.46)。</summary>
        public const float Dark = 0.82f;
        /// <summary>電気がたまりきったとき、覆いが薄くなる割合 (0.82 → 0.70。画面が明るくなるのは復旧のときだけ)。</summary>
        public const float DarkFullCut = 0.15f;
        /// <summary>帯・発電機のパネル・ヒント欄にかける覆いの濃さ (工場の覆いに対する割合。読めて操作できる暗さ)。</summary>
        public const float PanelToneRatio = 0.62f;

        // ---- ① 前兆 (6 秒。長さは Core の LineSpecial.BlackoutOmenSeconds) ----
        /// <summary>電圧の落ち込み (画面の暗転・ジッ・音の途切れ)。</summary>
        public static readonly float[] Sags = { 1.8f, 3.1f, 4.1f, 4.8f, 5.3f, 5.7f };
        public const float SagSeconds = 0.32f, SagFrom = 0.30f, SagStep = 0.07f;      // 暗さの足し (0.30 → 0.65)
        public const float SagGlitchSeconds = 0.22f, SagLampSeconds = 0.30f, SagLamp = 0.30f; // 黒い横線・非常灯
        public const float GlitchRow = 12f, GlitchAlpha = 0.5f;
        public const float DimFrom = 3.0f, DimSeconds = 3.0f, DimPower = 1.2f;        // 3 秒から 3 秒かけて暗くなる
        public const float FlickerAmount = 0.38f, FlickerFadeIn = 0.6f, FlickerEnd = 4.2f, FlickerFadeOut = 1.2f; // 最初のちかちか

        // ---- ② 来たとき (「ブツッ」) ----
        /// <summary>真っ暗に落ちる時刻 (3 回。0.82 に落ち着く)。</summary>
        public static readonly float[] PowerDown = { 0.00f, 0.22f, 0.42f };
        public const float Entrance = 1.3f;
        public const float FlashSeconds = 0.7f, FlashAlpha = 0.22f, BracketSeconds = 1.1f, ScanSeconds = 0.8f;

        // ---- ③ 効いている間 ----
        public const float LampPeriod = 2.0f, LampPhase = 1.2f;
        public const float FlickerHigh = 0.40f, LampSwing = 0.22f;
        public const float SparkSeconds = 0.18f, SparkStep = 0.06f, SparkSize = 12f;
        public static readonly float[] Crackle = { 2.9f, 5.3f, 5.6f, 8.8f, 12.4f, 12.7f, 15.9f, 18.3f };
        public const float LampStep = 36f, LampSize = 168f, LampDot = 24f, LampMargin = 24f;
        public const float ReducedLamp = 0.35f;

        // ---- ④ 復旧 ----
        public const float RestoreSeconds = 2.6f;
        public static readonly float[] RestoreFlicker = { 0.08f, 0.26f, 0.44f };
        public const float RestoreFlickerSeconds = 0.08f, RestoreFlickerAmount = 0.22f;
        public const float RestoreFadeSeconds = 0.9f, RestoreLampSeconds = 0.5f, RestoreLamp = 0.3f;
        public const float RestoreFlashFrom = 0.5f, RestoreFlashAlpha = 0.18f, RestoreFlashSeconds = 0.5f;
        public const float RestoreScanFrom = 0.5f, RestoreScanSeconds = 1.1f, RestoreBracketSeconds = 1.0f;

        // ---- 札 ----
        public const float TagW = 260f, TagH = 52f;
    }

    /// <summary>
    /// 停電の専用演出 (Issue #237。モック Tools/design-mock-blackout)。#194 の共通の入場に重ねて、前兆・来たとき・効いている間・復旧を描く。
    ///
    /// - 場面は Core の状態から決める: 前兆 (Notice)・来た (Active で札を開いている)・効いている (Active)・復旧 (終わったあと 2.6 秒)
    /// - 画面は「覆い」(層 2。工場の上) と、四角だけで描く演出 (非常灯の段・火花・横線・角・走査線。層 3)、
    ///   帯・発電機のパネル・ヒント欄にかける覆い (層 5。工場の 0.62 倍の濃さ。タップは通す)
    /// - 演出はどれも raycastTarget = false。タップを受けるのは発電機のハンドル盤 (LineGame.BlackoutGen.cs) と来たときの札だけ
    /// - 「動きを減らす」: ちらつき・電圧の落ち込み・ブツッ・閃光・角・走査線・火花・横線を出さない。非常灯は一定、覆いは前兆でゆっくり 0.82 に
    /// - 設定「光の点滅」(0〜100%) は、落ち込みの深さ・ブツッ・閃光・走査線・非常灯の振れ・ちらつき・火花に掛ける
    /// </summary>
    public sealed partial class LineGame
    {
        private enum BoScene { None, Omen, Popup, Active, Restore }

        private RectTransform _boFxRoot;
        private Image _boTone2, _boFlash;
        private readonly Image[] _boLamp = new Image[20];   // 隅 4 つ × (段 4 + 点 1)
        private readonly Image[] _boSpark = new Image[3];
        private readonly Image[] _boGlitch = new Image[8];
        private readonly Image[] _boBracket = new Image[8];
        private readonly Image[] _boScan = new Image[7];
        private RectTransform _boTag, _boRes;
        private TextMeshProUGUI _boTagLabel, _boResRight, _boResBody;
        private Image _boResEdge;

        private BoScene _boScene;
        private float _boT, _boLastT;
        private bool _boRestoreOk, _boHintLive;

        /// <summary>覆い・黒い横線の色 (UiSkin の最も暗い色)。</summary>
        private static readonly Color BoInk = S.MachineInk;

        // ================= 作る =================

        /// <summary>BuildSpecialFx から。層 3 の演出の部品を作っておく (使うときだけ enabled にする)。</summary>
        private void BuildBlackoutFx()
        {
            _boFxRoot = S.Rect(_spFxRoot, "BlackoutFx");
            S.Stretch(_boFxRoot);
            _boFlash = S.Image(_boFxRoot, "Flash", null, Color.clear, false);
            S.Stretch(_boFlash.rectTransform);
            _boFlash.enabled = false;
            for (int c = 0; c < 4; c++)
            {
                int cx = c & 1, cy = c >> 1;
                for (int i = 0; i < 5; i++)
                {
                    var img = BoCorner("Lamp", cx, cy);
                    float size = i < 4 ? BlackoutFxDefs.LampSize - BlackoutFxDefs.LampStep * i : BlackoutFxDefs.LampDot;
                    img.rectTransform.sizeDelta = new Vector2(size, size);
                    if (i == 4) img.rectTransform.anchoredPosition = new Vector2(cx == 0 ? BlackoutFxDefs.LampMargin : -BlackoutFxDefs.LampMargin, cy == 1 ? -BlackoutFxDefs.LampMargin : BlackoutFxDefs.LampMargin);
                    _boLamp[c * 5 + i] = img;
                }
            }
            for (int i = 0; i < _boSpark.Length; i++)
            {
                _boSpark[i] = BoCorner("Spark", 0, 1);
                _boSpark[i].rectTransform.sizeDelta = new Vector2(BlackoutFxDefs.SparkSize, BlackoutFxDefs.SparkSize);
            }
            for (int i = 0; i < _boGlitch.Length; i++) _boGlitch[i] = BoCorner("Glitch", 0, 1);
            for (int c = 0; c < 4; c++)
            {
                int cx = c & 1, cy = c >> 1;
                _boBracket[c * 2] = BoCorner("BracketH", cx, cy);
                _boBracket[c * 2 + 1] = BoCorner("BracketV", cx, cy);
            }
            for (int i = 0; i < _boScan.Length; i++)
            {
                var img = BoCorner("Scan", 0, 1);
                var rt = img.rectTransform;
                rt.anchorMin = new Vector2(0, 1);   // 横いっぱい
                rt.anchorMax = new Vector2(1, 1);
                rt.pivot = new Vector2(0.5f, 1);
                _boScan[i] = img;
            }
        }

        /// <summary>隅 (cx, cy = 0 か 1。左下が 0,0) に錨を置いた四角 (1920×1080 でなくても、隅からの距離で置ける)。</summary>
        private Image BoCorner(string name, int cx, int cy)
        {
            var img = S.Image(_boFxRoot, name, null, Color.clear, false);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(cx, cy);
            img.enabled = false;
            return img;
        }

        /// <summary>層 5 (帯・パネル・ヒント欄にかける覆い) と、ヒント欄の「前兆」の札・結果の札。画面の用意ができてから (最初に使うとき) 作る。</summary>
        private void EnsureBlackoutOverlay()
        {
            if (_boTone2 == null && _root != null)
            {
                _boTone2 = S.Image(_root, "BlackoutTone2", null, Color.clear, false);
                S.Stretch(_boTone2.rectTransform);
                _boTone2.raycastTarget = false; // タップは通す
                _boTone2.enabled = false;
            }
            if (_boTag == null && _hintRt != null)
            {
                var tag = S.Image(_hintRt, "BlackoutOmenTag", S.Cut(8), new Color(S.Bg.r, S.Bg.g, S.Bg.b, 0.95f));
                _boTag = tag.rectTransform;
                _boTag.anchorMin = _boTag.anchorMax = _boTag.pivot = new Vector2(1, 0.5f);
                _boTag.anchoredPosition = new Vector2(-16, 0);
                _boTag.sizeDelta = new Vector2(BlackoutFxDefs.TagW, BlackoutFxDefs.TagH);
                var edge = S.Image(_boTag, "Edge", S.CutRing(8, 2), S.SlowRed);
                S.Stretch(edge.rectTransform);
                _boTagLabel = L(_boTag, "Label", "", 24, S.SlowRed, TextAlignmentOptions.Center);
                S.Stretch(_boTagLabel.rectTransform, 8, 2, 8, 2);
                S.Fit(_boTagLabel, 18);
                _boTagLabel.raycastTarget = false;
                _boTag.gameObject.SetActive(false);
            }
            if (_boRes == null && _root != null)
            {
                // 結果の札 (復旧したとき。帯と同じ場所に 2.6 秒)
                var res = S.Panel(_root, "BlackoutResult", S.PanelFill, S.Teal, 12);
                _boRes = res.rectTransform;
                _boRes.anchorMin = _boRes.anchorMax = _boRes.pivot = new Vector2(0.5f, 1);
                _boRes.anchoredPosition = new Vector2(0, -(ColumnTop + 12));
                _boRes.sizeDelta = new Vector2(860, 112);
                _boResEdge = S.Image(_boRes, "Edge", S.CutRing(12, 2), S.Teal);
                S.Stretch(_boResEdge.rectTransform);
                var title = L(_boRes, "Title", "停電", 36, S.Text);
                S.Place(title.rectTransform, 24, 12, 520, 40);
                _boResRight = L(_boRes, "Right", "", 24, S.Teal, TextAlignmentOptions.Right);
                S.Place(_boResRight.rectTransform, 460, 12, 376, 40);
                _boResBody = L(_boRes, "Body", "", 24, S.Text);
                S.Place(_boResBody.rectTransform, 24, 60, 812, 36);
                S.Fit(_boResBody, 18);
                _boRes.gameObject.SetActive(false);
            }
        }

        // ================= 毎フレーム =================

        /// <summary>
        /// UpdateSpecial から。allowed = 脱出中・酸素切れでない。dt = ゲームの時間 (倍速で大きくなる。止まっている間は 0)。
        /// 場面は Core の状態から決め、前兆・効いている間の時刻は Core の残り秒から求める (工場と同じ時計。音もこの時刻にそろえる)。
        /// </summary>
        private void UpdateBlackoutFx(bool allowed, float dt)
        {
            if (_boFxRoot == null || _s == null) return;
            EnsureBlackoutOverlay();
            float real = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var def = LineSpecial.Find("blackout");
            bool omen = allowed && LineSpecial.IsBlackoutOmen(_s);
            bool active = allowed && LineSpecial.IsActive(_s, "blackout");
            BoScene want = BoScene.None;
            if (omen) want = BoScene.Omen;
            else if (active) want = SpecialIntroOpen ? BoScene.Popup : BoScene.Active;
            else if (allowed && _boScene == BoScene.Restore && _boT < BlackoutFxDefs.RestoreSeconds) want = BoScene.Restore;
            if (want != _boScene) BoEnter(want);

            switch (_boScene)
            {
                case BoScene.Omen:
                    _boT = Mathf.Max(0f, (float)(LineSpecial.BlackoutOmenSeconds - _s.SpecialLeft));
                    break;
                case BoScene.Active:
                    _boT = Mathf.Max(0f, (float)(LineSpecial.ActiveOf(_s, def) - _s.SpecialLeft));
                    break;
                case BoScene.Popup:
                    _boT = 0f;
                    break;
                case BoScene.Restore:
                    _boT += real;
                    break;
            }

            if (_audio != null && (_boScene == BoScene.Omen || _boScene == BoScene.Active))
            {
                bool run = Mathf.Abs(_boT - _boLastT) > 1e-5f; // 時間が進んでいる間だけ鳴らす (店・設定を開いて止まっている間は止める)
                _audio.SyncBlackoutBgm(_boT, run);
            }
            _boLastT = _boT;

            UpdateBlackoutGen(_boScene == BoScene.Active, real, _boScene == BoScene.Active ? dt : 0f);
            BoRender();
            if (_boScene == BoScene.None && _audio != null && _audio.BlackoutHold) _audio.SetBlackoutHold(false); // どの経路で終わっても、ふだんの BGM を戻す
        }

        /// <summary>場面が変わった (最初の 1 回だけ。音とヒントを始める)。</summary>
        private void BoEnter(BoScene to)
        {
            var from = _boScene;
            _boScene = to;
            if (to == BoScene.None)
            {
                BoHide();
                if (from != BoScene.None && from != BoScene.Restore && _audio != null) _audio.StopBlackoutBgm(0.3f); // 途中でやめた (脱出など)
                return;
            }
            if (to == BoScene.Restore) return; // 復旧は BoOnEnded が始める
            EnsureBlackoutOverlay();
            if (to == BoScene.Omen && from == BoScene.None)
            {
                if (_audio != null)
                {
                    _audio.PrepareBlackoutBgm();
                    _audio.PlayBlackoutBgm(GameAudio.BlackoutOmen, Mathf.Max(0f, (float)(LineSpecial.BlackoutOmenSeconds - _s.SpecialLeft)));
                }
                Say("電気の調子が悪い。まもなく停電する");
            }
            else if (to == BoScene.Popup)
            {
                Say("停電が来た");
            }
            else if (to == BoScene.Active)
            {
                var def = LineSpecial.Find("blackout");
                float t = Mathf.Max(0f, (float)(LineSpecial.ActiveOf(_s, def) - _s.SpecialLeft));
                if (_audio != null) _audio.PlayBlackoutBgm(GameAudio.BlackoutMain, t);
                Say("停電！ 全工程が止まった");
                _boHintLive = false;
            }
            if (_boTone2 != null) _boTone2.transform.SetAsLastSibling();
        }

        /// <summary>停電が終わった (NoticeSpecialChange から)。復旧の演出と結果の札、音を始める。</summary>
        private void BoOnEnded(string result)
        {
            EnsureBlackoutOverlay();
            _boRestoreOk = _s.SpecialScore >= 1.0 - 1e-6;
            _boScene = BoScene.Restore;
            _boT = 0f;
            string[] parts = string.IsNullOrEmpty(result) ? new string[0] : result.Split('（');
            string head = parts.Length > 0 ? parts[0].Trim() : "電気が戻った";
            string tail = parts.Length > 1 ? "（" + parts[1] : "";
            string tone = _boRestoreOk ? "#46D6C8" : "#9BB6B4";
            _boResRight.text = _boRestoreOk ? "復旧" : "終了";
            _boResRight.color = _boRestoreOk ? S.Teal : S.Sub;
            _boResEdge.color = _boRestoreOk ? S.Teal : S.Sub;
            _boResBody.text = $"{head} <color={tone}>{tail}</color>";
            _boRes.gameObject.SetActive(true);
            _boRes.SetAsLastSibling();
            if (_boTone2 != null) _boTone2.transform.SetAsLastSibling();
            // 早く復旧したら main は 0.4 秒で消して、復旧の音を鳴らす (自然に復旧したときも同じ音)
            if (_audio != null) _audio.PlayBlackoutBgm(GameAudio.BlackoutRestore, 0f, _boRestoreOk ? 0.4f : 0.3f);
            Say("電気が戻った");
        }

        private void BoHide()
        {
            if (_boFxRoot == null) return;
            foreach (var img in _boLamp) img.enabled = false;
            foreach (var img in _boSpark) img.enabled = false;
            foreach (var img in _boGlitch) img.enabled = false;
            foreach (var img in _boBracket) img.enabled = false;
            foreach (var img in _boScan) img.enabled = false;
            _boFlash.enabled = false;
            if (_boTone2 != null) _boTone2.enabled = false;
            if (_boTag != null) _boTag.gameObject.SetActive(false);
            if (_boRes != null) _boRes.gameObject.SetActive(false);
            if (_spFxTone != null) _spFxTone.color = Alpha(_spFxTone.color, 0f);
        }

        // ================= 暗さ =================

        private static float BoLamp(float t)
        {
            float p = Mathf.Repeat(t - BlackoutFxDefs.LampPhase, BlackoutFxDefs.LampPeriod);
            float s = Mathf.Sin(Mathf.PI * p / BlackoutFxDefs.LampPeriod);
            return 0.25f + 0.25f * s * s;
        }

        /// <summary>画面の覆いの濃さ (モックの toneAt)。</summary>
        private float BoToneAt(BoScene scene, float t, bool reduced, float f, float charge)
        {
            float dark = BlackoutFxDefs.Dark, a = 0f;
            if (scene == BoScene.Omen)
            {
                // 前半はちかちか (明暗が不規則に切り替わる)、3 秒から暗くなっていき、6 秒で 0.82 (来たときにつながる)
                a = dark * Mathf.Pow(Mathf.Clamp01((t - BlackoutFxDefs.DimFrom) / BlackoutFxDefs.DimSeconds), BlackoutFxDefs.DimPower);
                if (!reduced)
                {
                    float fe = Mathf.Clamp01(t / BlackoutFxDefs.FlickerFadeIn) * Mathf.Clamp01((BlackoutFxDefs.FlickerEnd - t) / BlackoutFxDefs.FlickerFadeOut);
                    if (Mathf.Sin(31f * t) * Mathf.Sin(11.3f * t) + 0.1f * Mathf.Sin(5f * t) > 0f) a += BlackoutFxDefs.FlickerAmount * f * fe;
                    // 電圧の落ち込み: 一瞬さらに暗くなり、すぐ戻る。だんだん深く
                    for (int i = 0; i < BlackoutFxDefs.Sags.Length; i++)
                    {
                        float d = t - BlackoutFxDefs.Sags[i];
                        if (d < 0f || d >= BlackoutFxDefs.SagSeconds) continue;
                        float e = 1f - d / BlackoutFxDefs.SagSeconds;
                        a += Mathf.Pow(e, 1.5f) * (BlackoutFxDefs.SagFrom + BlackoutFxDefs.SagStep * i) * f;
                    }
                }
            }
            else if (scene == BoScene.Popup) a = dark;
            else if (scene == BoScene.Active)
            {
                float cut = 1f - BlackoutFxDefs.DarkFullCut * charge;
                float basis = dark * cut;
                var pd = BlackoutFxDefs.PowerDown;
                if (t < BlackoutFxDefs.Entrance && !reduced)
                {
                    // ブツッ: 3 回、真っ暗に落ちて少し戻り、0.82 に落ち着く
                    float v;
                    if (t < pd[1]) v = t < 0.08f ? 1f : Mathf.Lerp(1f, 0.5f, Mathf.Clamp01((t - 0.08f) / 0.14f));
                    else if (t < pd[2]) v = t - pd[1] < 0.08f ? 1f : Mathf.Lerp(1f, 0.5f, Mathf.Clamp01((t - pd[1] - 0.08f) / 0.12f));
                    else v = t - pd[2] < 0.1f ? 1f : Mathf.Lerp(1f, dark, Mathf.Clamp01((t - pd[2] - 0.1f) / 0.6f));
                    basis = Mathf.Lerp(dark, v, f) * cut;
                }
                float fl = 0f;
                if (!reduced)
                {
                    fl = BlackoutFxDefs.FlickerHigh * f * (0.6f + 0.4f * charge) * Mathf.Clamp01(Mathf.Sin(23f * t) * Mathf.Sin(7.3f * t) + 0.3f);
                    fl += BlackoutFxDefs.LampSwing * f * (BoLamp(t) - 0.25f) / 0.25f; // 非常灯が明るい間は少し明るく、暗い間は沈む (2 秒周期)
                }
                a = Mathf.Clamp01(basis - fl);
            }
            else if (scene == BoScene.Restore)
            {
                float u = Mathf.Clamp01(t / BlackoutFxDefs.RestoreFadeSeconds);
                float b2 = _boRestoreOk ? Mathf.Lerp(dark * 0.85f, 0f, u) : Mathf.Lerp(dark, 0f, u);
                if (!reduced && t < 0.6f)
                    foreach (float k in BlackoutFxDefs.RestoreFlicker)
                        if (t >= k && t < k + BlackoutFxDefs.RestoreFlickerSeconds) b2 += BlackoutFxDefs.RestoreFlickerAmount * f;
                a = Mathf.Clamp01(b2);
            }
            return Mathf.Clamp01(a);
        }

        // ================= 描く =================

        private void BoRender()
        {
            if (_boScene == BoScene.None) return;
            bool reduced = MotionPrefs.Reduced;
            float f = MotionPrefs.FlashScale;
            float t = _boT;
            float charge = Mathf.Clamp01((float)_s.SpecialScore);
            float a = BoToneAt(_boScene, t, reduced, f, charge);
            _spFxTone.color = Alpha(BoInk, a);
            if (_boTone2 != null) { _boTone2.enabled = a > 0.002f; _boTone2.color = Alpha(BoInk, a * BlackoutFxDefs.PanelToneRatio); }

            // いったん全部消して、場面ごとに必要なものだけ出す (どれも四角。数が少ないので毎フレームでよい)
            foreach (var img in _boLamp) img.enabled = false;
            foreach (var img in _boSpark) img.enabled = false;
            foreach (var img in _boGlitch) img.enabled = false;
            foreach (var img in _boBracket) img.enabled = false;
            foreach (var img in _boScan) img.enabled = false;
            _boFlash.enabled = false;
            if (_boTag != null) _boTag.gameObject.SetActive(_boScene == BoScene.Omen);
            if (_boRes != null && _boScene != BoScene.Restore) _boRes.gameObject.SetActive(false);

            switch (_boScene)
            {
                case BoScene.Omen:
                    RenderOmen(t, reduced, f);
                    break;
                case BoScene.Popup:
                    BoLamps(reduced ? BlackoutFxDefs.ReducedLamp : BoLamp(0f));
                    break;
                case BoScene.Active:
                    RenderActive(t, reduced, f);
                    break;
                case BoScene.Restore:
                    RenderRestore(t, reduced, f);
                    break;
            }
        }

        private void RenderOmen(float t, bool reduced, float f)
        {
            if (_boTagLabel != null) _boTagLabel.text = $"▲ 前兆 {ShopClock(_s.SpecialLeft)}"; // 札は出さず、右下のヒント欄にこれだけ
            if (reduced || f <= 0f) return;
            for (int i = 0; i < BlackoutFxDefs.Sags.Length; i++)
            {
                float d = t - BlackoutFxDefs.Sags[i];
                if (d >= 0f && d < BlackoutFxDefs.SagGlitchSeconds) BoGlitch(i + 1, Mathf.RoundToInt((2 + i) * f), BlackoutFxDefs.GlitchAlpha * f);
                if (d >= 0f && d < BlackoutFxDefs.SagLampSeconds) BoLamps(BlackoutFxDefs.SagLamp * (1f - d / BlackoutFxDefs.SagLampSeconds) * f); // 非常灯が一瞬だけ点く (まだ弱い)
            }
        }

        private void RenderActive(float t, bool reduced, float f)
        {
            BoLamps(reduced ? BlackoutFxDefs.ReducedLamp : 0.25f + (BoLamp(t) - 0.25f) * f);
            if (reduced || f <= 0f) return;
            // 入場: 赤の閃光・角・走査線 (#194 共通の入場と同じ作り。色は UiSkin の赤)
            if (t < BlackoutFxDefs.BracketSeconds)
            {
                float u = t / BlackoutFxDefs.BracketSeconds;
                float fu = 1f - Mathf.Clamp01(t / BlackoutFxDefs.FlashSeconds);
                _boFlash.enabled = fu > 0f;
                _boFlash.color = Alpha(S.SlowRed, BlackoutFxDefs.FlashAlpha * f * fu * fu);
                BoBrackets(0.9f * (1f - u) * f, Mathf.Lerp(120f, 180f, u), S.SlowRed);
            }
            if (t < BlackoutFxDefs.ScanSeconds) BoScanLine(t / BlackoutFxDefs.ScanSeconds, S.SlowRed, 0.7f * f);
            // パチッ: 小さな火花 (12px の琥珀の四角が 3 コマ)
            for (int i = 0; i < BlackoutFxDefs.Crackle.Length; i++)
            {
                float d = t - BlackoutFxDefs.Crackle[i];
                if (d < 0f || d >= BlackoutFxDefs.SparkSeconds) continue;
                float x = Mathf.Floor((180 + ((i * 397) % 1100)) / 12f) * 12f, y = Mathf.Floor((140 + ((i * 211) % 640)) / 12f) * 12f;
                int n = Mathf.FloorToInt(d / BlackoutFxDefs.SparkStep);
                BoSpark(0, x, y, f);
                if (n >= 1) BoSpark(1, x + 12f, y - 12f, f);
                if (n >= 2) BoSpark(2, x - 12f, y + 12f, f);
            }
        }

        private void RenderRestore(float t, bool reduced, float f)
        {
            if (_boRestoreOk && !reduced) BoLamps(Mathf.Max(0f, BlackoutFxDefs.RestoreLamp * (1f - Mathf.Clamp01(t / BlackoutFxDefs.RestoreLampSeconds))));
            if (reduced || f <= 0f) return;
            Color col = _boRestoreOk ? S.Teal : S.Sub;
            if (t >= BlackoutFxDefs.RestoreFlashFrom)
            {
                float k = 1f - Mathf.Clamp01((t - BlackoutFxDefs.RestoreFlashFrom) / BlackoutFxDefs.RestoreFlashSeconds);
                _boFlash.enabled = k > 0f;
                _boFlash.color = Alpha(col, BlackoutFxDefs.RestoreFlashAlpha * f * k * k);
            }
            if (t >= BlackoutFxDefs.RestoreScanFrom && t < BlackoutFxDefs.RestoreScanFrom + BlackoutFxDefs.RestoreScanSeconds)
                BoScanLine(1f - (t - BlackoutFxDefs.RestoreScanFrom) / BlackoutFxDefs.RestoreScanSeconds, col, 0.8f * f);
            if (t >= BlackoutFxDefs.RestoreScanFrom && t < BlackoutFxDefs.RestoreScanFrom + BlackoutFxDefs.RestoreBracketSeconds)
            {
                float u = (t - BlackoutFxDefs.RestoreScanFrom) / BlackoutFxDefs.RestoreBracketSeconds;
                BoBrackets(0.9f * (1f - u) * f, Mathf.Lerp(180f, 120f, u), col);
            }
        }

        /// <summary>四隅の非常灯 (琥珀。168px から 36px ずつ小さくなる 4 枚の四角を重ねた段と、角の小さな点。ぼかさない)。</summary>
        private void BoLamps(float al)
        {
            if (al <= 0.001f) return;
            for (int c = 0; c < 4; c++)
            {
                for (int i = 0; i < 4; i++)
                {
                    var img = _boLamp[c * 5 + i];
                    img.enabled = true;
                    img.color = Alpha(BlackoutFxDefs.Amber, al * (0.10f + 0.09f * i));
                }
                var dot = _boLamp[c * 5 + 4];
                dot.enabled = true;
                dot.color = Alpha(BlackoutFxDefs.Amber, Mathf.Clamp01(al * 1.7f));
            }
        }

        /// <summary>火花の四角 1 つ。(x, y) は左上から (1920×1080 の基準)。</summary>
        private void BoSpark(int k, float x, float y, float f)
        {
            var img = _boSpark[k];
            img.enabled = true;
            img.rectTransform.anchoredPosition = new Vector2(x, -y);
            img.color = Alpha(BlackoutFxDefs.Amber, 0.9f * f);
        }

        /// <summary>電圧が落ちたときの細い黒い横線 (12px の高さ。モックの glitchLines と同じ決め打ち)。</summary>
        private void BoGlitch(int seed, int n, float al)
        {
            n = Mathf.Min(n, _boGlitch.Length);
            for (int i = 0; i < n; i++)
            {
                float r = Mathf.Abs(Mathf.Sin(seed * 12.9898f + i * 78.233f) * 43758.5453f) % 1f;
                float r2 = Mathf.Abs(Mathf.Sin(seed * 4.1f + i * 9.7f) * 9301.3f) % 1f;
                float y = Mathf.Floor(r * 90f) * BlackoutFxDefs.GlitchRow;
                float w = 300f + Mathf.Floor(r2 * 10f) * 100f;
                float x = Mathf.Floor((r2 * 1920f - w / 2f) / 12f) * 12f;
                var img = _boGlitch[i];
                img.enabled = true;
                img.rectTransform.sizeDelta = new Vector2(w, BlackoutFxDefs.GlitchRow);
                img.rectTransform.anchoredPosition = new Vector2(x, -y);
                img.color = Alpha(BoInk, al);
            }
        }

        /// <summary>四隅の角ブラケット (腕 arm・太さ 4px・隅から 24px)。</summary>
        private void BoBrackets(float al, float arm, Color col)
        {
            if (al <= 0.001f) return;
            for (int c = 0; c < 4; c++)
            {
                int cx = c & 1, cy = c >> 1;
                var pos = new Vector2(cx == 0 ? 24f : -24f, cy == 0 ? 24f : -24f);
                var h = _boBracket[c * 2];
                h.enabled = true;
                h.rectTransform.anchoredPosition = pos;
                h.rectTransform.sizeDelta = new Vector2(arm, 4f);
                h.color = Alpha(col, al);
                var v = _boBracket[c * 2 + 1];
                v.enabled = true;
                v.rectTransform.anchoredPosition = pos;
                v.rectTransform.sizeDelta = new Vector2(4f, arm);
                v.color = Alpha(col, al);
            }
        }

        /// <summary>走査線 (2px の線と、上に 10px×6 段の薄い尾)。u = 0 (上) → 1 (下)。</summary>
        private void BoScanLine(float u, Color col, float al)
        {
            float height = _boFxRoot.rect.height > 1f ? _boFxRoot.rect.height : 1080f;
            float y = Mathf.Lerp(-20f, height + 20f, Mathf.Clamp01(u));
            var line = _boScan[0];
            line.enabled = true;
            line.rectTransform.sizeDelta = new Vector2(0, 2f);
            line.rectTransform.anchoredPosition = new Vector2(0, -y);
            line.color = Alpha(col, al);
            for (int i = 0; i < 6; i++)
            {
                var tail = _boScan[1 + i];
                tail.enabled = true;
                tail.rectTransform.sizeDelta = new Vector2(0, 10f);
                tail.rectTransform.anchoredPosition = new Vector2(0, -(y - i * 10f - 10f));
                tail.color = Alpha(col, al * (1f - i / 6f) * 0.35f);
            }
        }
    }
}
