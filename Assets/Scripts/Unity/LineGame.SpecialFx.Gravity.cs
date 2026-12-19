using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 重力異常の専用演出 (Issue #236。仕様 Tools/design-mock-gravity/spec.md)。#194 の共通の入場に重ねる。
    /// 数値は Core の <see cref="GravityFxDefs"/> (モックの仮置きのまま。ここでは確定しない)。
    ///
    /// - 時計は 1 本: 前兆 5 秒 (今の Notice に重ねる。新しい段階は足さない) → 来た → 効いている 30 秒 → 終わり (28.8 秒から)。
    ///   絵はどれも「前兆／本編の経過秒」だけで決まる (<see cref="GravityFx"/>) ので、途中で閉じて読み直しても残りから続きを描ける
    /// - 前兆 (このファイル): ∨ の波 (「ずん」の時刻)・浮きはじめる砂ぼこり・下の沈みの予告・左右下の L 字・降り積もる砂・重力の井戸
    /// - 来た・効いている・終わり: LineGame.SpecialFx.Gravity.Active.cs ／ 部品の浮き沈み: LineGame.SpecialFx.Gravity.Parts.cs
    /// - 演出はどれも raycastTarget = false (タップは下に通る)。工場も酸素もこの演出では止めない
    /// - 「動きを減らす」: 動かない絵 (下の沈み・覆い・L 字・左右の暗がり) だけ。「光の点滅」は入場の閃光と帯の光に掛ける
    /// - 色は ConsoleSkin のものだけ。赤黒 #590D1A は ConsoleSkin に無い (未決 5) ので、黒と SlowRed を混ぜた近い色にしてある
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>
        /// 赤黒の代わり (黒 66% + SlowRed 34%)。モックの #590D1A (0.35, 0.05, 0.10) は ConsoleSkin に無く、勝手に足さない約束 (spec「決めてほしいこと」5)。
        /// 赤は同じくらいだが、緑が強い (0.19 と 0.05) ぶん灰色寄りに見える。足すと決まったら、この 1 行を ConsoleSkin の色に差し替える。
        /// </summary>
        private static readonly Color GvDeep = Color.Lerp(Color.black, S.SlowRed, 0.34f);

        private RectTransform _gvRoot, _gvBox;
        private Image _gvVeil, _gvEdgeL, _gvEdgeR;
        private RawImage _gvFloor;
        private Texture2D _gvFloorTex;
        private int _gvFloorK = -1;
        private readonly Image[] _gvLBars = new Image[4];
        private readonly Image[] _gvSand = new Image[GravityFxDefs.SandMaxRows];
        private readonly Image[] _gvOmenDust = new Image[GravityFxDefs.OmenDust];
        private readonly Vector2[] _gvDustAt = new Vector2[GravityFxDefs.OmenDust]; // 0〜1 の位置 (箱の中)
        private readonly float[] _gvDustRise = new float[GravityFxDefs.OmenDust], _gvDustSpawn = new float[GravityFxDefs.OmenDust];
        private readonly Image[] _gvWell = new Image[GravityFxDefs.WellRings];
        private readonly RawImage[] _gvForce = new RawImage[GravityFxDefs.ForceLines];

        private GravityFxStage _gvStage;
        private double _gvT;
        private int _gvBeatDone = -1;
        private int _gvSaid = -1;
        private Image _gvStaticA, _gvStaticB; // 動きを減らすときの、静止した ∨ の線
        private bool _gvReleaseDone;
        /// <summary>工場 (層 1) に掛ける沈み (LineGame.Fx.cs の AnimateFx が足す)。</summary>
        private Vector2 _gvChainOffset;

        private static Sprite s_gvOct, s_gvHGrad, s_gvCell;

        // ================= 作る =================

        private void BuildGravityFx()
        {
            _gvRoot = S.Rect(_spFxRoot, "Gravity");
            S.Stretch(_gvRoot);

            _gvVeil = S.Image(_gvRoot, "Veil", null, Color.clear, false);
            S.Stretch(_gvVeil.rectTransform);

            // 下の沈み: 12px ごとの段 (なめらかなグラデーションではなく、ドット絵の階段)。1×40 の細い絵を、段の数だけ縦に見せる
            var fr = S.Rect(_gvRoot, "Floor");
            fr.anchorMin = new Vector2(0, 0);
            fr.anchorMax = new Vector2(1, 0);
            fr.pivot = new Vector2(0.5f, 0);
            fr.anchoredPosition = Vector2.zero;
            fr.sizeDelta = new Vector2(0, 0);
            _gvFloorTex = new Texture2D(1, FloorRows, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            _gvFloor = fr.gameObject.AddComponent<RawImage>();
            _gvFloor.texture = _gvFloorTex;
            _gvFloor.raycastTarget = false;
            _gvFloor.color = Color.clear;

            // 左右の縁の暗がり (画面が内側から押されて重くなる)
            _gvEdgeL = GvEdgeShade("EdgeL", true);
            _gvEdgeR = GvEdgeShade("EdgeR", false);

            // 工程の枠の範囲 (x0〜右から 420・y100〜下から 104) だけに描く箱: 重力の井戸・力線・砂ぼこりの縦線 (右のステータス・ひとことの文字の上を通らない)
            _gvBox = S.Rect(_gvRoot, "Box");
            _gvBox.anchorMin = Vector2.zero;
            _gvBox.anchorMax = Vector2.one;
            _gvBox.offsetMin = new Vector2(0, GravityFxDefs.BoxBottom);
            _gvBox.offsetMax = new Vector2(-GravityFxDefs.BoxRight, -GravityFxDefs.BoxTop);
            _gvBox.gameObject.AddComponent<RectMask2D>();

            var rng = new System.Random(236); // 毎回同じ並び (モックと同じ考え方)
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            for (int i = 0; i < _gvOmenDust.Length; i++)
            {
                _gvDustAt[i] = new Vector2(R(0.03f, 0.97f), R(0.12f, 0.92f));
                _gvDustRise[i] = R(6f, 14f);
                _gvDustSpawn[i] = GravityFxDefs.OmenDustFrom + (GravityFxDefs.OmenDustTo - GravityFxDefs.OmenDustFrom) * i / (_gvOmenDust.Length - 1f);
                _gvOmenDust[i] = GvImage(_gvBox, "OmenDust", null, Color.clear);
            }
            for (int i = 0; i < _gvWell.Length; i++) _gvWell[i] = GvImage(_gvBox, "WellRing", GvOctSprite(), Color.clear, true);
            for (int i = 0; i < _gvForce.Length; i++)
            {
                var rt = S.Rect(_gvBox, "ForceLine");
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0, 0.5f);
                _gvForce[i] = rt.gameObject.AddComponent<RawImage>();
                _gvForce[i].texture = S.DashLine().texture;
                _gvForce[i].raycastTarget = false;
                _gvForce[i].color = Color.clear;
            }

            // 降り積もる砂 (画面の下の縁。段ごとに 22px の四角が並ぶ)
            for (int i = 0; i < _gvSand.Length; i++)
            {
                _gvSand[i] = S.Image(_gvRoot, "Sand" + i, GvCellSprite(), Color.clear, false);
                _gvSand[i].type = Image.Type.Tiled;
                var rt = _gvSand[i].rectTransform;
                rt.anchorMin = new Vector2(0, 0);
                rt.anchorMax = new Vector2(1, 0);
                rt.pivot = new Vector2(0.5f, 0);
            }

            // 下の角の L 字 (「下へ引かれる」の目印)
            for (int i = 0; i < _gvLBars.Length; i++) _gvLBars[i] = GvImage(_gvRoot, "L", null, Color.clear);

            _gvStaticA = GvImage(_gvRoot, "StaticL", null, Color.clear);
            _gvStaticB = GvImage(_gvRoot, "StaticR", null, Color.clear);
            BuildGravityActive(); // 来た・効いている・終わりの部品 (LineGame.SpecialFx.Gravity.Active.cs)
            _gvRoot.gameObject.SetActive(false);
        }

        private const int FloorRows = 40;

        private Image GvEdgeShade(string name, bool left)
        {
            var img = S.Image(_gvRoot, name, GvHGrad(), Color.clear, false);
            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(left ? 0 : 1, 0);
            rt.anchorMax = new Vector2(left ? 0 : 1, 1);
            rt.pivot = new Vector2(left ? 0 : 1, 0.5f);
            rt.sizeDelta = new Vector2(GravityFxDefs.EdgeShadeWidth, 0);
            rt.anchoredPosition = Vector2.zero;
            if (!left) rt.localScale = new Vector3(-1, 1, 1); // 右は左右を反転
            return img;
        }

        /// <summary>中心アンカーの絵を 1 枚作る (置くのは <see cref="GvPlace"/>)。</summary>
        private Image GvImage(Transform parent, string name, Sprite sprite, Color color, bool sliced = false)
        {
            var img = S.Image(parent, name, sprite, color, sliced);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            img.raycastTarget = false;
            return img;
        }

        private static void GvPlace(Image img, Vector2 at, Vector2 size, float rotation = 0f)
        {
            var rt = img.rectTransform;
            rt.anchoredPosition = at;
            rt.sizeDelta = size;
            rt.localRotation = rotation == 0f ? Quaternion.identity : Quaternion.Euler(0, 0, rotation);
        }

        private static void GvShow(Image img, bool on)
        {
            if (img != null && img.gameObject.activeSelf != on) img.gameObject.SetActive(on);
        }

        /// <summary>全部の角を斜めに切った平たい枠 (9 分割。角の切りと縁の太さは固定)。井戸の輪・衝撃の輪に使う。</summary>
        private static Sprite GvOctSprite()
        {
            if (s_gvOct != null) return s_gvOct;
            const int size = 48, cut = 16, thick = 3;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float ex = Mathf.Min(fx, size - fx), ey = Mathf.Min(fy, size - fy);
                float d = Mathf.Max(-Mathf.Min(ex, ey), (cut - (ex + ey)) / 1.41421f);
                float a = Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + thick + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
            int b = cut + thick + 2;
            s_gvOct = S.Make(px, size, size, new Vector4(b, b, b, b), FilterMode.Bilinear);
            return s_gvOct;
        }

        /// <summary>左が濃く右へ消える帯 (左右の縁の暗がり)。</summary>
        private static Sprite GvHGrad()
        {
            if (s_gvHGrad != null) return s_gvHGrad;
            const int w = 32, h = 2;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Pow(1f - x / (w - 1f), 1.5f) * 255f));
            s_gvHGrad = S.Make(px, w, h, Vector4.zero, FilterMode.Bilinear);
            return s_gvHGrad;
        }

        /// <summary>降り積もる砂の 1 段 (22px の四角と 2px のすき間。横にタイル貼り)。</summary>
        private static Sprite GvCellSprite()
        {
            if (s_gvCell != null) return s_gvCell;
            const int w = 24, h = 6;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color32(255, 255, 255, (byte)(x < 22 ? 255 : 0));
            s_gvCell = S.Make(px, w, h, Vector4.zero, FilterMode.Point);
            return s_gvCell;
        }

        // ================= 毎フレーム =================

        /// <summary>
        /// 重力異常の画面 (UpdateSpecial から毎フレーム)。visible = 画面を開いていない・脱出中でない。
        /// 前ぶれのあいだ = 前兆、効いているあいだ = 本編。経過秒は Core の残り秒から出す。
        /// </summary>
        private void UpdateGravityFx(bool visible)
        {
            if (_gvRoot == null) return;
            var stage = GravityFxStage.None;
            double t = 0;
            if (visible && _s != null && _s.SpecialId == "gravity")
            {
                stage = GravityFx.StageOf(_s.SpecialPhase);
                t = stage == GravityFxStage.Omen ? GravityFx.OmenElapsed(_s.SpecialLeft) : GravityFx.ActiveElapsed(_s.SpecialLeft);
            }
            if (stage != _gvStage) GvStageChanged(_gvStage, stage, t);
            _gvStage = stage;
            _gvT = t;
            // 曲は画面の時計と同じ位置から (動きを減らす設定とは関係なく鳴る)。鳴らさない段階では止めて、ふだんの曲を戻す
            if (_audio != null) _audio.SyncGravity(GravitySound.OmenPosition(stage, t), GravitySound.MainPosition(stage, t));

            bool on = stage != GravityFxStage.None;
            // 終わりの ∧ が昇っているあいだ (とほかの粒が消えるまで) は、絵だけ出しつづける
            bool tail = !on && GvAnyLive();
            if (_gvRoot.gameObject.activeSelf != (on || tail)) _gvRoot.gameObject.SetActive(on || tail);
            if (!on)
            {
                _gvChainOffset = Vector2.zero;
                _gvBeatDone = -1;
                _gvSaid = -1;
                GvUpdateParts(GravityFxStage.None, 0, false); // 動かしていた部品を元の位置へ戻す
                if (tail) { GvTickParts(Time.unscaledTime); GvTickExtras(Time.unscaledTime, FxHalf); }
                return;
            }

            bool reduced = MotionPrefs.Reduced;
            float flash = MotionPrefs.FlashScale;
            float now = Time.unscaledTime;
            var half = FxHalf;

            // 層 1 の沈み (整数 px。動きを減らす・ゆれ 0 では沈まない)
            int sag = reduced ? 0 : GravityFx.ChainSag(stage, t);
            if (sag != 0 && GravityFxDefs.ChainSagFollowsShake) sag = Mathf.RoundToInt(sag * MotionPrefs.ShakeScale);
            _gvChainOffset = new Vector2(0, -sag);

            GvDrawBase(stage, t, reduced, flash, half);
            GvDrawStatic(reduced, half);
            if (stage == GravityFxStage.Omen) { GvUpdateOmen(t, reduced, flash, now, half); GvTickParts(now); }
            else GvUpdateActive(t, reduced, flash, now, half);
            GvUpdateParts(stage, t, reduced); // まわりの部品の浮き沈み (LineGame.SpecialFx.Gravity.Parts.cs)
        }

        /// <summary>前兆と本編に共通の絵 (覆い・下の沈み・左右の暗がり・降り積もる砂・井戸と力線)。</summary>
        private void GvDrawBase(GravityFxStage stage, double t, bool reduced, float flash, Vector2 half)
        {
            bool omen = stage == GravityFxStage.Omen;
            // 覆い・下の沈み (動きを減らすときは静止した値だけ)
            float veil, floorAlpha, floorH;
            if (reduced)
            {
                veil = omen ? GravityFxDefs.ReducedOmenVeil : GravityFxDefs.ActiveVeil;
                floorAlpha = omen ? GravityFxDefs.ReducedOmenFloorAlpha : GravityFxDefs.ReducedActiveFloorAlpha;
                floorH = omen ? GravityFxDefs.ReducedOmenFloorHeight : GravityFxDefs.FloorHeightActive;
                if (!omen) { double r = 1 - GravityFx.Release(t); veil *= (float)r; floorAlpha *= (float)r; } // 終わりは静かに引く
            }
            else
            {
                veil = GravityFx.VeilAlpha(stage, t);
                floorAlpha = GravityFx.FloorAlpha(stage, t, flash);
                floorH = GravityFx.FloorHeight(stage, t);
            }
            _gvVeil.color = Alpha(GvDeep, veil);
            GvSetFloor(floorH, floorAlpha);

            // 左右の縁の暗がり: 小節の頭に +35% (前兆はゆるく育つ)
            float edge;
            if (reduced) edge = GravityFxDefs.ReducedEdgeAlpha * (omen ? 1f : (float)(1 - GravityFx.Release(t)));
            else if (omen) edge = GravityFxDefs.EdgeShadeAlpha * 0.6f * (float)GravityFx.Ease(t / GravityFxDefs.OmenSeconds);
            else edge = GravityFxDefs.EdgeShadeAlpha * (1f + GravityFxDefs.EdgeShadeHeadScale * (float)GravityFx.Head(GravityFx.BarTime(t), GravityFxDefs.FloorHeadRise, GravityFxDefs.FloorHeadFall)) * (float)(1 - GravityFx.Release(t));
            _gvEdgeL.color = Alpha(GvDeep, edge);
            _gvEdgeR.color = Alpha(GvDeep, edge);

            // 下の角の L 字 (前兆だけ。動きを減らすときも静止した絵として残す)
            bool showL = omen;
            for (int i = 0; i < _gvLBars.Length; i++) GvShow(_gvLBars[i], showL);
            if (showL)
            {
                float k = reduced ? 1f : Mathf.Clamp01((float)((t - GravityFxDefs.LFrom) / (GravityFxDefs.OmenSeconds - GravityFxDefs.LFrom)));
                float arm = reduced ? GravityFxDefs.LArmTo : Mathf.Lerp(GravityFxDefs.LArmFrom, GravityFxDefs.LArmTo, k);
                float a = (reduced ? GravityFxDefs.ReducedLAlpha : GravityFxDefs.LAlpha * k) * flash;
                if (reduced) a = GravityFxDefs.ReducedLAlpha;
                Color c = Alpha(S.SlowRed, a);
                float th = GravityFxDefs.LThick, m = 24f;
                // 左下: 横の腕と縦の腕。右下: 左右を反対に
                GvPlace(_gvLBars[0], new Vector2(-half.x + m + arm * 0.5f, -half.y + m + th * 0.5f), new Vector2(arm, th));
                GvPlace(_gvLBars[1], new Vector2(-half.x + m + th * 0.5f, -half.y + m + arm * 0.5f), new Vector2(th, arm));
                GvPlace(_gvLBars[2], new Vector2(half.x - m - arm * 0.5f, -half.y + m + th * 0.5f), new Vector2(arm, th));
                GvPlace(_gvLBars[3], new Vector2(half.x - m - th * 0.5f, -half.y + m + arm * 0.5f), new Vector2(th, arm));
                for (int i = 0; i < _gvLBars.Length; i++) _gvLBars[i].color = c;
            }

            // 降り積もる砂 (動きを減らすときは出さない)
            double rows = reduced ? 0 : GravityFx.SandRows(stage, t);
            double head = omen ? 0 : GravityFx.Head(GravityFx.BarTime(t), GravityFxDefs.SlamDown, 0.5);
            for (int i = 0; i < _gvSand.Length; i++)
            {
                double have = rows - i;
                bool show = have > 0.001;
                GvShow(_gvSand[i], show);
                if (!show) continue;
                var rt = _gvSand[i].rectTransform;
                float h = GravityFxDefs.SandRowHeight;
                bool top = have < 1.0 || i == Mathf.FloorToInt((float)rows - 0.0001f); // いちばん上の段だけ濃い
                float jump = top ? (float)head * GravityFxDefs.SandRowHeight : 0f; // 小節の頭に 6px 跳ねる
                rt.sizeDelta = new Vector2(0, h * (float)Mathf.Clamp01((float)have));
                rt.anchoredPosition = new Vector2(0, i * h + jump);
                _gvSand[i].color = Alpha(S.SlowRed, (top ? 0.8f : 0.35f) * Mathf.Clamp01((float)have));
            }

            GvDrawWell(stage, t, reduced, half);
        }

        /// <summary>下の沈みの段 (12px ごと)。高さを段の数にそろえ、細い絵の上から k 段ぶんだけ見せる。</summary>
        private void GvSetFloor(float height, float alpha)
        {
            int k = Mathf.Clamp(Mathf.RoundToInt(height / GravityFxDefs.FloorStep), 0, FloorRows);
            bool show = k > 0 && alpha > 0.002f;
            if (_gvFloor.gameObject.activeSelf != show) _gvFloor.gameObject.SetActive(show);
            if (!show) return;
            if (k != _gvFloorK)
            {
                _gvFloorK = k;
                var px = new Color32[FloorRows];
                for (int j = 0; j < FloorRows; j++)
                {
                    float a = j < k ? Mathf.Pow(1f - j / (float)k, 1.3f) : 0f; // 下ほど濃い。j = 0 が画面の下の縁
                    var c = (Color32)Alpha(GvDeep, a);
                    px[j] = c;
                }
                _gvFloorTex.SetPixels32(px);
                _gvFloorTex.Apply(false);
            }
            _gvFloor.uvRect = new Rect(0, 0, 1, k / (float)FloorRows);
            _gvFloor.rectTransform.sizeDelta = new Vector2(0, k * GravityFxDefs.FloorStep);
            _gvFloor.color = new Color(1, 1, 1, Mathf.Clamp01(alpha));
        }

        /// <summary>
        /// 重力の井戸 (工程の枠の下の中央を中心に、平たい八角形の輪が外から吸い込まれる。1 小節に 1 周) と力線 (上の縁から井戸へすぼまる破線)。
        /// 前兆は 0〜0.13 まで育つ。動きを減らすときは出さない。
        /// </summary>
        private void GvDrawWell(GravityFxStage stage, double t, bool reduced, Vector2 half)
        {
            bool on = !reduced;
            float grow = stage == GravityFxStage.Omen ? 0.33f * (float)GravityFx.Ease(t / GravityFxDefs.OmenSeconds) : 1f;
            if (stage == GravityFxStage.Active) grow *= (float)(1 - GravityFx.Release(t));
            var size = _gvBox.rect.size;
            // 井戸の中心: 箱の左から 750px、上から 990px (= 画面の外の下 10px)
            var center = new Vector2(GravityFxDefs.WellX - size.x * 0.5f, size.y * 0.5f - GravityFxDefs.WellYFromBoxTop);
            double barT = stage == GravityFxStage.Active ? GravityFx.BarTime(t) : t % GravityFxDefs.BarSeconds;
            double head = GravityFx.Head(barT, GravityFxDefs.FloorHeadRise, GravityFxDefs.FloorHeadFall);
            // 小節の頭に一瞬だけ速く: 周回の進みに頭のパルスを足す
            double lap = (barT + 0.35 * head * GravityFxDefs.FloorHeadRise) / GravityFxDefs.BarSeconds;
            for (int i = 0; i < _gvWell.Length; i++)
            {
                double ph = (lap + i / (double)_gvWell.Length) % 1.0;
                float r = GravityFxDefs.WellRadius * (1f - (float)ph);
                bool show = on && grow > 0.001f && r > 40f;
                GvShow(_gvWell[i], show);
                if (!show) continue;
                float a = GravityFxDefs.WellAlpha * Mathf.Sin(Mathf.PI * (float)ph) * grow; // 輪の中ほどで最大
                GvPlace(_gvWell[i], center, new Vector2(r * 2f, r));
                _gvWell[i].color = Alpha(S.SlowRed, a);
            }
            // 力線: 上の縁から井戸の中心へ。下へ流れる (秒速 90px。小節の頭に加速)
            for (int i = 0; i < _gvForce.Length; i++)
            {
                bool show = on && grow > 0.001f;
                if (_gvForce[i].gameObject.activeSelf != show) _gvForce[i].gameObject.SetActive(show);
                if (!show) continue;
                float topX = Mathf.Lerp(-size.x * 0.5f + 60f, size.x * 0.5f - 60f, i / (_gvForce.Length - 1f));
                var from = new Vector2(topX, size.y * 0.5f);
                var d = center - from;
                float len = d.magnitude;
                var rt = _gvForce[i].rectTransform;
                rt.anchoredPosition = from;
                rt.sizeDelta = new Vector2(len, GravityFxDefs.ForceThick);
                rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                double flow = t * GravityFxDefs.ForceSpeed + 40.0 * head;
                _gvForce[i].uvRect = new Rect((float)(-flow / 32.0), 0, len / 32f, 1);
                _gvForce[i].color = Alpha(S.SlowRed, (GravityFxDefs.ForceAlpha + GravityFxDefs.ForceHeadAdd * (float)head) * grow);
            }
        }

        private void GvStageChanged(GravityFxStage from, GravityFxStage to, double t)
        {
            if (to == GravityFxStage.Omen) _gvBeatDone = -1;
            if (to != GravityFxStage.None && _audio != null) _audio.PrepareGravity(); // 曲を先に読んでおく
            if (from == GravityFxStage.Omen && to == GravityFxStage.Active) GvArrive();
            // 途中から読み直したときは、出し終えた演出は出さない (来た・小節の頭・抜ける波)
            if (to == GravityFxStage.Active && from != GravityFxStage.Omen)
            {
                _gvLandDone = true;
                _gvBarDone = GravityFx.BarIndex(t);
            }
            _gvReleaseDone = to == GravityFxStage.Active && t >= GravityFxDefs.ReleaseFrom;
            if (to == GravityFxStage.None)
            {
                GvHideBase();
                // 終わり: 30 秒まで効いて終わったとき (画面を開いただけで消えたときは出さない)、ティールの「∧」が下から 1 本昇る
                bool ended = from == GravityFxStage.Active && (_s == null || _s.SpecialId != "gravity" || _s.SpecialPhase != LineSpecialPhase.Active);
                if (ended && !MotionPrefs.Reduced) GvEnd();
            }
        }

        /// <summary>前兆・本編の絵をぜんぶ隠す (段階が None になったとき)。</summary>
        private void GvHideBase()
        {
            _gvVeil.color = Color.clear;
            _gvFloor.gameObject.SetActive(false);
            _gvEdgeL.color = Color.clear;
            _gvEdgeR.color = Color.clear;
            foreach (var l in _gvLBars) GvShow(l, false);
            foreach (var s in _gvSand) GvShow(s, false);
            foreach (var d in _gvOmenDust) GvShow(d, false);
            foreach (var w in _gvWell) GvShow(w, false);
            foreach (var f in _gvForce) f.gameObject.SetActive(false);
            GvShow(_gvStaticA, false);
            GvShow(_gvStaticB, false);
        }

        /// <summary>
        /// 動きを減らす: 静止した ∨ の線だけ (前兆・効いている間。惑星の歌の「動かない・光を弱める」と同じ扱い。重さの線と ▼ は出さない)。
        /// 28.8 秒からは濃さを引く。
        /// </summary>
        private void GvDrawStatic(bool reduced, Vector2 half)
        {
            GvShow(_gvStaticA, reduced);
            GvShow(_gvStaticB, reduced);
            if (!reduced) return;
            float a = GravityFxDefs.ReducedWaveAlpha * (_gvStage == GravityFxStage.Active ? (float)(1 - GravityFx.Release(_gvT)) : 1f);
            float h = GravityFxDefs.WaveWidth * 0.5f;
            GvPlace(_gvStaticA, new Vector2(-h * 0.5f, -half.y + GravityFxDefs.ReducedWaveApexY + h * 0.5f), new Vector2(h * 1.41421f, 2f), -45f);
            GvPlace(_gvStaticB, new Vector2(h * 0.5f, -half.y + GravityFxDefs.ReducedWaveApexY + h * 0.5f), new Vector2(h * 1.41421f, 2f), 45f);
            _gvStaticA.color = Alpha(S.SlowRed, a);
            _gvStaticB.color = Alpha(S.SlowRed, a);
        }

        /// <summary>ひとこと (下の欄)。同じ番号は 1 度だけ。</summary>
        private void GvSay(int key, string text)
        {
            if (key == _gvSaid) return;
            _gvSaid = key;
            Say(text);
        }

        // ================= 前兆 =================

        private void GvUpdateOmen(double t, bool reduced, float flash, float now, Vector2 half)
        {
            if (t < 2.5) GvSay(0, "床がかすかに揺れている……重力が乱れはじめた");
            else GvSay(1, "足もとが重くなってきた。まもなく全工程の速さが −30%");

            var size = _gvBox.rect.size;
            // 浮いている砂ぼこり: 0.2〜3.2 秒に 1 つずつ出て、ゆっくり上へ。「ずん」のたびに 5px 下へ引かれる。濃さが脈打つ (4.4 秒から 1.5 倍)
            double pull = 0;
            for (int i = 0; i < GravityFxDefs.OmenBeats.Length; i++)
            {
                double d = t - GravityFxDefs.OmenBeats[i];
                if (d >= 0) pull += 5.0 * (d < 0.4 ? d / 0.4 : 1.0);
            }
            for (int i = 0; i < _gvOmenDust.Length; i++)
            {
                bool show = !reduced && t >= _gvDustSpawn[i];
                GvShow(_gvOmenDust[i], show);
                if (!show) continue;
                float age = (float)(t - _gvDustSpawn[i]);
                var at = new Vector2((_gvDustAt[i].x - 0.5f) * size.x, (_gvDustAt[i].y - 0.5f) * size.y);
                at.y += _gvDustRise[i] * age - (float)pull;
                float px = i % 4 == 3 ? 6f : 4f;
                float pulse = 0.37f + 0.11f * Mathf.Sin(now * 2.2f + i);
                if (t > GravityFxDefs.OmenFloorLastFrom) pulse *= 1.5f;
                GvPlace(_gvOmenDust[i], at, new Vector2(px, px));
                _gvOmenDust[i].color = Alpha(S.SlowRed, Mathf.Clamp01(pulse) * Mathf.Lerp(1f, flash, 0.6f));
            }

            // 「ずん」: ∨ の波・重さの縁・小さい輪 (出すのは時刻を通りすぎた 1 回だけ。読み直しで古い「ずん」は出さない)
            for (int i = _gvBeatDone + 1; i < GravityFxDefs.OmenBeats.Length; i++)
            {
                if (t < GravityFxDefs.OmenBeats[i]) break;
                _gvBeatDone = i;
                if (reduced || t - GravityFxDefs.OmenBeats[i] > 0.5) continue;
                GvOmenBeat(i, flash, half);
            }
        }
    }
}
