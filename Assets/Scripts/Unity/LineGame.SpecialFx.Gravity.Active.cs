using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 重力異常の専用演出のうち、波 (∨)・粒・輪の部品と、来た・効いている・終わり (Issue #236。LineGame.SpecialFx.Gravity.cs の続き)。
    /// 部品は最初に作った数だけを使い回す (出しすぎない。粒は同時に 60 まで)。
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>∨ の波 1 本 (左右の腕 2 本。頂点が下)。</summary>
        private sealed class GvChevron
        {
            public Image A, B;
            public float Start = -1f, Dur, From, To, W0, W1, Thick, Alpha, Pow = 1f;
            /// <summary>true = ∧ (頂点が上。終わりのティールの波)。</summary>
            public bool Up;
            public Color Color;
            public bool Live => Start > -0.5f;
        }

        /// <summary>落ちる・浮く粒 1 つ (四角・菱形・縦線)。</summary>
        private sealed class GvBit
        {
            public Image Img;
            public bool On;
            public Vector2 P, V;
            public float Ay, T0, Life, A0;
            public Color Color;
        }

        /// <summary>衝撃の輪 1 本 (画面の下の中央から広がる平たい八角形)。</summary>
        private sealed class GvShock
        {
            public Image Img;
            public float Start = -1f, Dur, R0, R1, Alpha;
            public bool Live => Start > -0.5f;
        }

        /// <summary>▼ の印 1 つ (ゆっくり落ちる。箱の中だけに出る)。</summary>
        private sealed class GvMark
        {
            public TextMeshProUGUI T;
            public float Start = -1f, Dur, Speed;
            public Vector2 P;
            public bool Live => Start > -0.5f;
        }

        private const int GvBitMax = 60, GvChevronMax = 14;
        private readonly GvChevron[] _gvChev = new GvChevron[GvChevronMax];
        private readonly GvBit[] _gvBits = new GvBit[GvBitMax];
        private readonly GvShock[] _gvShocks = new GvShock[GravityFxDefs.ShockMax];
        private readonly GvBit[] _gvDustBits = new GvBit[GravityFxDefs.DustMax]; // 砂ぼこりの縦線 (箱の中)
        private readonly GvMark[] _gvMarks = new GvMark[6];                      // 小節ごとの ▼ (1 小節 3 つ)
        private readonly Image[] _gvHeavy = new Image[GravityFxDefs.HeavyLines]; // 重さの線
        private readonly TextMeshProUGUI[] _gvHeavyMarks = new TextMeshProUGUI[GravityFxDefs.HeavyMarks]; // 線が運ぶ ▼
        private readonly Vector2[] _gvHeavyMarkAt = new Vector2[GravityFxDefs.HeavyMarks]; // x = 0〜1 の位置、y = どの線に乗るか
        private Image _gvHeavyTail;
        private readonly Image[] _gvSlip = new Image[8]; // ずれ線 (4 本と、それぞれにそえる細い線)
        private float _gvHeavyAt = -10f, _gvSlipAt = -10f, _gvNextDust;
        private int _gvSlipBar, _gvBarDone = -1;

        private void BuildGravityActive()
        {
            for (int i = 0; i < _gvChev.Length; i++)
            {
                var c = new GvChevron();
                c.A = GvImage(_gvRoot, "ChevronL", null, Color.clear);
                c.B = GvImage(_gvRoot, "ChevronR", null, Color.clear);
                c.A.gameObject.SetActive(false);
                c.B.gameObject.SetActive(false);
                _gvChev[i] = c;
            }
            for (int i = 0; i < _gvBits.Length; i++)
            {
                var b = new GvBit { Img = GvImage(_gvRoot, "Bit", null, Color.clear) };
                b.Img.gameObject.SetActive(false);
                _gvBits[i] = b;
            }
            for (int i = 0; i < _gvShocks.Length; i++)
            {
                var s = new GvShock { Img = GvImage(_gvRoot, "Shock", GvOctSprite(), Color.clear, true) };
                s.Img.gameObject.SetActive(false);
                _gvShocks[i] = s;
            }
            for (int i = 0; i < _gvDustBits.Length; i++)
            {
                var b = new GvBit { Img = GvImage(_gvBox, "DustLine", null, Color.clear) };
                b.Img.gameObject.SetActive(false);
                _gvDustBits[i] = b;
            }
            for (int i = 0; i < _gvMarks.Length; i++)
            {
                var m = new GvMark { T = GvMarkText(_gvBox, 24f) };
                m.T.gameObject.SetActive(false);
                _gvMarks[i] = m;
            }
            // 重さの線 5 本 (24px 間隔) と、うしろの薄い赤の尾、運ぶ ▼ 8 つ
            _gvHeavyTail = GvImage(_gvRoot, "HeavyTail", S.VerticalGradient(Alpha(S.SlowRed, 0f), Alpha(S.SlowRed, 1f)), Color.clear);
            _gvHeavyTail.gameObject.SetActive(false);
            for (int i = 0; i < _gvHeavy.Length; i++)
            {
                _gvHeavy[i] = GvImage(_gvRoot, "HeavyLine", null, Color.clear);
                _gvHeavy[i].gameObject.SetActive(false);
            }
            var rng = new System.Random(2360);
            for (int i = 0; i < _gvHeavyMarks.Length; i++)
            {
                _gvHeavyMarks[i] = GvMarkText(_gvRoot, 24f);
                _gvHeavyMarks[i].gameObject.SetActive(false);
                _gvHeavyMarkAt[i] = new Vector2((i + 0.5f) / _gvHeavyMarks.Length * 0.88f + 0.04f, rng.Next(1, GravityFxDefs.HeavyLines));
            }
            for (int i = 0; i < _gvSlip.Length; i++)
            {
                _gvSlip[i] = GvImage(_gvRoot, "Slip", null, Color.clear);
                _gvSlip[i].gameObject.SetActive(false);
            }
        }

        /// <summary>▼ の印の文字 (JIS X 0208 にある。飾りなので小さい指定のまま)。</summary>
        private TextMeshProUGUI GvMarkText(Transform parent, float size)
        {
            var t = L(parent, "Mark", "▼", size, S.SlowRed, TextAlignmentOptions.Center, false);
            t.raycastTarget = false;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(40f, 40f);
            return t;
        }

        // ================= 部品を出す =================

        /// <summary>∨ の波を 1 本出す (空きがなければ出さない)。頂点が from → to (中心からの y) へ動き、幅が w0 → w1 になる。pow &gt; 1 は加速。</summary>
        private void GvSpawnChevron(float from, float to, float w0, float w1, float thick, Color color, float alpha, float dur, float pow = 1f, float delay = 0f, bool up = false)
        {
            foreach (var c in _gvChev)
            {
                if (c.Live) continue;
                c.Start = Time.unscaledTime + delay;
                c.Dur = dur; c.From = from; c.To = to; c.W0 = w0; c.W1 = w1; c.Thick = thick; c.Alpha = alpha; c.Color = color; c.Pow = pow; c.Up = up;
                return;
            }
        }

        /// <summary>粒を 1 つ出す (空きがなければ出さない)。size = 幅×高さ、rot = 度。</summary>
        private void GvSpawnBit(Vector2 at, Vector2 vel, float ay, Vector2 size, float rot, Color color, float alpha, float life)
        {
            foreach (var b in _gvBits)
            {
                if (b.On) continue;
                b.On = true; b.P = at; b.V = vel; b.Ay = ay; b.T0 = Time.unscaledTime; b.Life = life; b.A0 = alpha; b.Color = color;
                GvPlace(b.Img, at, size, rot);
                b.Img.color = Alpha(color, alpha);
                b.Img.gameObject.SetActive(true);
                return;
            }
        }

        /// <summary>衝撃の輪を 1 本出す (半径 r0 → r1。画面の下の中央から)。</summary>
        private void GvSpawnShock(float r0, float r1, float alpha, float dur, float delay = 0f)
        {
            foreach (var s in _gvShocks)
            {
                if (s.Live) continue;
                s.Start = Time.unscaledTime + delay; s.Dur = dur; s.R0 = r0; s.R1 = r1; s.Alpha = alpha;
                return;
            }
        }

        private void GvDrawChevron(GvChevron c, float apexY, float width, Color color)
        {
            float h = width * 0.5f;
            float arm = h * 1.41421f;
            float dir = c.Up ? -1f : 1f; // ∨ は頂点から上へ開く、∧ は下へ開く
            GvPlace(c.A, new Vector2(-h * 0.5f, apexY + dir * h * 0.5f), new Vector2(arm, c.Thick), -45f * dir);
            GvPlace(c.B, new Vector2(h * 0.5f, apexY + dir * h * 0.5f), new Vector2(arm, c.Thick), 45f * dir);
            c.A.color = color;
            c.B.color = color;
        }

        /// <summary>毎フレーム: 出している波・粒・輪を進める。</summary>
        private void GvTickParts(float now)
        {
            foreach (var c in _gvChev)
            {
                if (!c.Live) continue;
                float u = (now - c.Start) / c.Dur;
                bool show = u >= 0f && u < 1f;
                if (u >= 1f) c.Start = -1f;
                if (c.A.gameObject.activeSelf != show) { c.A.gameObject.SetActive(show); c.B.gameObject.SetActive(show); }
                if (!show) continue;
                GvDrawChevron(c, Mathf.Lerp(c.From, c.To, Mathf.Pow(u, c.Pow)), Mathf.Lerp(c.W0, c.W1, u), Alpha(c.Color, c.Alpha * (1f - u)));
            }
            foreach (var b in _gvBits)
            {
                if (!b.On) continue;
                float t = now - b.T0;
                float u = t / b.Life;
                if (u >= 1f) { b.On = false; b.Img.gameObject.SetActive(false); continue; }
                b.Img.rectTransform.anchoredPosition = b.P + b.V * t + new Vector2(0, 0.5f * b.Ay * t * t);
                b.Img.color = Alpha(b.Color, b.A0 * (1f - u) * Mathf.Clamp01(t / 0.08f));
            }
            foreach (var s in _gvShocks)
            {
                if (!s.Live) continue;
                float u = (now - s.Start) / s.Dur;
                bool show = u >= 0f && u < 1f;
                if (u >= 1f) s.Start = -1f;
                if (s.Img.gameObject.activeSelf != show) s.Img.gameObject.SetActive(show);
                if (!show) continue;
                float r = Mathf.Lerp(s.R0, s.R1, 1f - (1f - u) * (1f - u)); // 速く広がって、ゆっくり止まる
                GvPlace(s.Img, new Vector2(0, -FxHalf.y), new Vector2(r * 2f, r));
                s.Img.color = Alpha(S.SlowRed, s.Alpha * (1f - u));
            }
        }

        // ================= 前兆の「ずん」 =================

        /// <summary>前兆の i 番目の「ずん」: 細い赤の ∨ の波が上から下へ広がる・重さの縁が y600 から落ちる・小さい輪 (BGM の低い一打と同じ時刻)。</summary>
        private void GvOmenBeat(int i, float flash, Vector2 half)
        {
            float k = i / (GravityFxDefs.OmenBeats.Length - 1f);
            GvSpawnChevron(half.y + 40f, -half.y - 120f, 700f, GravityFxDefs.WaveWidth, 2f, S.SlowRed, GravityFxDefs.OmenWaveAlpha + GravityFxDefs.OmenWaveStep * i, GravityFxDefs.WaveSeconds, 1.6f);
            // 重さの縁: 画面いっぱいの 2px の線が y600 から下の縁へ 0.55 秒で落ちる
            float y0 = half.y - GravityFxDefs.EdgeStartY;
            float fall = (y0 + half.y) / GravityFxDefs.EdgeSeconds;
            GvSpawnBit(new Vector2(0, y0), new Vector2(0, -fall), 0f, new Vector2(half.x * 2f + 40f, GravityFxDefs.EdgeThick), 0f, S.SlowRed,
                Mathf.Lerp(GravityFxDefs.EdgeAlphaFrom, GravityFxDefs.EdgeAlphaTo, k) * flash, GravityFxDefs.EdgeSeconds);
            GvSpawnShock(160f, Mathf.Lerp(GravityFxDefs.OmenRingFrom, GravityFxDefs.OmenRingTo, k),
                Mathf.Lerp(GravityFxDefs.OmenRingAlphaFrom, GravityFxDefs.OmenRingAlphaTo, k), GravityFxDefs.ShockSeconds);
        }

        /// <summary>出している波・粒・輪が、まだ残っているか (終わりの絵を出しきるまで、根を閉じない)。</summary>
        private bool GvAnyLive()
        {
            foreach (var c in _gvChev) if (c.Live) return true;
            foreach (var b in _gvBits) if (b.On) return true;
            foreach (var s in _gvShocks) if (s.Live) return true;
            foreach (var b in _gvDustBits) if (b.On) return true;
            return false;
        }

        // ================= 終わり =================

        /// <summary>
        /// 28.8 秒: ∨ の波が画面の中心へ縮む (0.9 秒。重さが抜ける。BGM の昇る音と同じ時刻)。沈み・覆い・砂ぼこり・浮きは、同じ 1.2 秒で
        /// 元へ戻る (時計から計算している)。動きを減らすときは出さない。
        /// </summary>
        private void GvRelease()
        {
            GvSpawnChevron(0f, 0f, GravityFxDefs.WaveWidth, 0f, 3f, S.SlowRed, GravityFxDefs.ShrinkAlpha, GravityFxDefs.ShrinkSeconds);
        }

        /// <summary>30 秒: ティールの「∧」が下から 1 本昇る (情報の色。赤は警告だけ)。ひとことは NoticeSpecialChange が出す。</summary>
        private void GvEnd()
        {
            var half = FxHalf;
            GvSpawnChevron(-half.y, half.y + GravityFxDefs.UpWidth * 0.5f + 20f, GravityFxDefs.UpWidth, GravityFxDefs.UpWidth, GravityFxDefs.UpThick, S.Teal, GravityFxDefs.UpAlpha, GravityFxDefs.UpSeconds, 1f, 0f, true);
        }

        // ================= 来た (前ぶれが終わった瞬間) =================

        /// <summary>
        /// 来た: 共通の入場のうち角ブラケットと走査線 (閃光は SpecialEntranceFx が出した)、∨ の筋 3 本、衝撃の輪、落ちる粒。
        /// 動きを減らすときは呼ばれない (SpecialEntranceFx が先に返る)。
        /// </summary>
        private void GravityEntranceFx()
        {
            var half = FxHalf;
            Color red = S.SlowRed;

            // 画面の四隅の角ブラケット (太さ 4px・腕 120 → 180・1.1 秒) と、上から下へ走る走査線 (0.8 秒)。#194 の共通の入場と同じ
            var frame = S.Rect(_spFxRoot, "GvEntranceBracket");
            S.Stretch(frame);
            var bk = new BhBracket();
            for (int i = 0; i < bk.Bars.Length; i++)
            {
                bk.Bars[i] = S.Image(frame, "Bar", null, Color.clear, false);
                bk.Bars[i].raycastTarget = false;
                var rt = bk.Bars[i].rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            }
            float flash = MotionPrefs.FlashScale;
            AddFx(frame, 1.1f, u =>
            {
                float a = 0.9f * (u < 0.2f ? u / 0.2f : 1 - (u - 0.2f) / 0.8f);
                bk.Set(Vector2.zero, half * 2f - new Vector2(36, 36), 120 + 60 * (1 - u), 4, Alpha(red, a));
            });
            var scan = S.Rect(_spFxRoot, "GvEntranceScan");
            scan.anchorMin = scan.anchorMax = scan.pivot = new Vector2(0.5f, 0.5f);
            scan.sizeDelta = new Vector2(half.x * 2f, 62);
            var glow = S.Image(scan, "Glow", S.VerticalGradient(Alpha(red, 0f), Alpha(red, 1f)), Color.white, false);
            S.Stretch(glow.rectTransform, 0, 0, 0, 2);
            glow.raycastTarget = false;
            var line = S.Image(scan, "Line", null, red, false);
            line.rectTransform.anchorMin = new Vector2(0, 0);
            line.rectTransform.anchorMax = new Vector2(1, 0);
            line.rectTransform.pivot = new Vector2(0.5f, 0);
            line.rectTransform.sizeDelta = new Vector2(0, 2);
            line.raycastTarget = false;
            AddFx(scan, 0.8f, u =>
            {
                scan.anchoredPosition = new Vector2(0, half.y - u * half.y * 2f + 30f);
                glow.color = new Color(1, 1, 1, 0.35f * (1 - u));
                line.color = Alpha(red, 0.6f * (1 - u));
            });

            // 「∨」の筋 3 本 (0・0.25・0.5 秒。加速しながら落ちる) と、内側にそえるティールの細い筋 (26px 上)
            float from = half.y + 20f, to = -half.y - 720f;
            for (int i = 0; i < GravityFxDefs.StreakStart.Length; i++)
            {
                float delay = GravityFxDefs.StreakStart[i];
                GvSpawnChevron(from, to, GravityFxDefs.StreakWidth, GravityFxDefs.StreakWidth, GravityFxDefs.StreakThick[i], red, GravityFxDefs.StreakAlpha, GravityFxDefs.StreakSeconds, 2.2f, delay);
                GvSpawnChevron(from + 26f, to + 26f, GravityFxDefs.StreakWidth, GravityFxDefs.StreakWidth, 3f - i, S.Teal, 0.22f, GravityFxDefs.StreakSeconds, 2.2f, delay);
            }
            // 衝撃の輪: 来たときは大きい 2 重
            GvSpawnShock(200f, GravityFxDefs.ShockRadius, GravityFxDefs.ArriveShockAlpha1, GravityFxDefs.ArriveShockSeconds);
            GvSpawnShock(200f, GravityFxDefs.ShockRadius * 0.8f, GravityFxDefs.ArriveShockAlpha2, GravityFxDefs.ArriveShockSeconds, 0.08f);
            // 重さの線 5 本と ▼ 8 つが画面を下りる
            _gvHeavyAt = Time.unscaledTime;
            // 落ちる粒 22 個 (四角 4・6px、菱形、白が 2 割)。画面の上のほう (y100〜520) から加速して落ちる
            for (int i = 0; i < GravityFxDefs.ArriveGrains; i++)
            {
                float x = Random.Range(-half.x + 40f, half.x - 40f);
                float y = half.y - Random.Range(100f, 520f);
                bool diamond = i % 3 == 1;
                float sz = i % 2 == 0 ? 4f : 6f;
                Color c = i % 5 == 4 ? S.Text : red;
                GvSpawnBit(new Vector2(x, y), new Vector2(0, -Random.Range(0f, 60f)), -Random.Range(1500f, 2400f), new Vector2(sz, sz), diamond ? 45f : 0f, c, 0.8f * Mathf.Lerp(1f, flash, 0.5f), Random.Range(0.8f, 1.4f));
            }
        }

        /// <summary>
        /// 前ぶれが終わった瞬間 (UpdateGravityFx の段の切り替わり): 前兆の浮いていた砂ぼこりが、いっせいに落ちる (1.1 秒)。
        /// 部品の「いっせいに落ちる」は <see cref="GvUpdateParts"/> が、本編の時計の頭から描く。
        /// </summary>
        private void GvArrive()
        {
            _gvBarDone = -1;
            _gvNextDust = 0f;
            _gvLandDone = false;
            if (MotionPrefs.Reduced) return;
            for (int i = 0; i < _gvOmenDust.Length; i++)
            {
                if (!_gvOmenDust[i].gameObject.activeSelf) continue;
                var world = _gvOmenDust[i].rectTransform.TransformPoint(Vector3.zero);
                Vector2 at = _gvRoot.InverseTransformPoint(world);
                float sz = i % 4 == 3 ? 6f : 4f;
                GvSpawnBit(at, new Vector2(0, 0), -1800f, new Vector2(sz, sz), 0f, S.SlowRed, 0.5f, 1.1f);
            }
        }

        // ================= 効いている (30 秒) =================

        private void GvUpdateActive(double t, bool reduced, float flash, float now, Vector2 half)
        {
            string pct = $"−{(1 - LineSpecial.GravitySpeedOf(_s)) * 100:0}%";
            if (t < 2.4) GvSay(10, $"重力異常が来た！　{GravityFxDefs.ActiveSeconds:0} 秒のあいだ、全工程の速さが {pct}");
            else if (t < GravityFxDefs.DustSlowFrom)
                GvSay(20 + (int)((t - 2.4) / 5.0), $"工場が重い。全工程の速さ {pct}（のこり {ShopClock(System.Math.Max(0, _s.SpecialLeft))}）");
            else GvSay(30, "重さが抜けていく。もうすぐ元の速さにもどる");

            if (!reduced)
            {
                if (!_gvReleaseDone && t >= GravityFxDefs.ReleaseFrom)
                {
                    _gvReleaseDone = true;
                    GvRelease();
                }
                // 小節の頭 (3.75 秒ごと。最初の頭は「来た」の演出がやる)
                int bar = GravityFx.BarIndex(t);
                if (bar > _gvBarDone)
                {
                    _gvBarDone = bar;
                    if (bar > 0 && GravityFx.BarTime(t) < 0.5) GvBarHead(bar, flash, now, half);
                }
                GvSpawnDust(t, flash, now);
                // 来たとき: 浮いていた部品が落ちて着地するころ (0.45 秒) に、ブロックの底から砂ぼこりが飛ぶ
                if (!_gvLandDone && t >= 0.45)
                {
                    _gvLandDone = true;
                    if (t < 1.5) GvBlockPuffs(flash);
                }
            }
            GvTickParts(now);
            GvTickExtras(now, half);
        }

        /// <summary>小節の頭: ∨ の波・衝撃の輪・ずれ線・追加の砂ぼこり 7 本・▼ 3 つ (BGM の低い一打と同じ時刻)。</summary>
        private void GvBarHead(int bar, float flash, float now, Vector2 half)
        {
            GvSpawnChevron(half.y + 40f, -half.y - 120f, 900f, GravityFxDefs.WaveWidth, 2f, S.SlowRed, 0.26f, GravityFxDefs.WaveSeconds, 1.6f);
            GvSpawnShock(160f, GravityFxDefs.ShockRadius, GravityFxDefs.ShockAlpha, GravityFxDefs.ShockSeconds);
            _gvSlipAt = now;
            _gvSlipBar = bar;
            GvBlockPuffs(flash); // ブロックは叩きつけられるたびに砂ぼこり
            for (int i = 0; i < GravityFxDefs.DustHeadExtra; i++) GvSpawnDustLine(now, 330f, 530f, flash);
            // ▼: 小節に 3 つ。ゆっくり落ちる (BGM の低い音に合わせる)
            var rng = new System.Random(2361 + bar);
            var size = _gvBox.rect.size;
            int placed = 0;
            foreach (var m in _gvMarks)
            {
                if (m.Live || placed >= 3) continue;
                m.Start = now + placed * 0.9f;
                m.Dur = 2.6f;
                m.Speed = 150f;
                m.P = new Vector2((float)(rng.NextDouble() - 0.5) * (size.x - 160f), size.y * 0.5f + 20f);
                placed++;
            }
        }

        /// <summary>砂ぼこりの縦線を 0.3 秒ごとに 1 本 (25 秒から間が伸びて、29 秒には 3 倍。28.8 秒から新しく出さない)。</summary>
        private void GvSpawnDust(double t, float flash, float now)
        {
            if (t >= GravityFxDefs.ReleaseFrom || now < _gvNextDust) return;
            _gvNextDust = now + (float)GravityFx.DustInterval(t);
            GvSpawnDustLine(now, 250f, 420f, 1f);
        }

        private void GvSpawnDustLine(float now, float speedMin, float speedMax, float flash)
        {
            foreach (var b in _gvDustBits)
            {
                if (b.On) continue;
                var size = _gvBox.rect.size;
                float len = Random.Range(40f, 80f), speed = Random.Range(speedMin, speedMax);
                // x は工程の枠の範囲 (箱の左から 40px〜右の端の手前)。箱の外 (ひとこと・右のステータス) へは出ない
                float x = Random.Range(-size.x * 0.5f + GravityFxDefs.DustMinX, size.x * 0.5f - 12f);
                b.On = true; b.T0 = now;
                b.P = new Vector2(x, size.y * 0.5f + len * 0.5f);
                b.V = new Vector2(0, -speed); b.Ay = 0f;
                b.Life = (size.y + len) / speed;
                b.A0 = Random.Range(0.30f, 0.40f) * flash;
                b.Color = S.SlowRed;
                GvPlace(b.Img, b.P, new Vector2(2f, len));
                b.Img.color = Alpha(b.Color, 0f);
                b.Img.gameObject.SetActive(true);
                return;
            }
        }

        /// <summary>毎フレーム: 砂ぼこりの縦線・▼・重さの線・ずれ線を進める。</summary>
        private void GvTickExtras(float now, Vector2 half)
        {
            foreach (var b in _gvDustBits)
            {
                if (!b.On) continue;
                float t = now - b.T0;
                if (t >= b.Life) { b.On = false; b.Img.gameObject.SetActive(false); continue; }
                b.Img.rectTransform.anchoredPosition = b.P + b.V * t;
                b.Img.color = Alpha(b.Color, b.A0 * Mathf.Clamp01(t / 0.1f));
            }
            var box = _gvBox.rect.size;
            foreach (var m in _gvMarks)
            {
                if (!m.Live) continue;
                float u = (now - m.Start) / m.Dur;
                bool show = u >= 0f && u < 1f;
                if (u >= 1f) m.Start = -1f;
                if (m.T.gameObject.activeSelf != show) m.T.gameObject.SetActive(show);
                if (!show) continue;
                m.T.rectTransform.anchoredPosition = m.P + new Vector2(0, -m.Speed * (now - m.Start));
                m.T.color = Alpha(S.SlowRed, 0.55f * (u < 0.15f ? u / 0.15f : 1f - (u - 0.15f) / 0.85f));
            }
            // 重さの線 5 本 (24px 間隔) が 1.3 秒で画面を下り、▼ 8 つを運ぶ。うしろに薄い赤の尾
            float hu = (now - _gvHeavyAt) / GravityFxDefs.HeavySeconds;
            bool heavy = hu >= 0f && hu < 1f;
            for (int i = 0; i < _gvHeavy.Length; i++) GvShow(_gvHeavy[i], heavy);
            GvShow(_gvHeavyTail, heavy);
            for (int i = 0; i < _gvHeavyMarks.Length; i++)
                if (_gvHeavyMarks[i].gameObject.activeSelf != heavy) _gvHeavyMarks[i].gameObject.SetActive(heavy);
            if (heavy)
            {
                float lead = Mathf.Lerp(half.y + 140f, -half.y - 40f, hu * hu * 0.35f + hu * 0.65f); // 先頭の線の高さ (ゆるく加速)
                float env = hu < 0.1f ? hu / 0.1f : hu > 0.8f ? (1f - hu) / 0.2f : 1f;
                for (int i = 0; i < _gvHeavy.Length; i++)
                {
                    GvPlace(_gvHeavy[i], new Vector2(0, lead + i * GravityFxDefs.HeavyGap), new Vector2(half.x * 2f + 40f, i == 0 ? 3f : 2f));
                    _gvHeavy[i].color = Alpha(S.SlowRed, (0.6f - 0.08f * i) * env);
                }
                float tail = 360f;
                GvPlace(_gvHeavyTail, new Vector2(0, lead + (_gvHeavy.Length - 1) * GravityFxDefs.HeavyGap + tail * 0.5f), new Vector2(half.x * 2f + 40f, tail));
                _gvHeavyTail.color = Alpha(Color.white, 0.22f * env);
                for (int i = 0; i < _gvHeavyMarks.Length; i++)
                {
                    float x = Mathf.Lerp(-half.x, half.x, _gvHeavyMarkAt[i].x);
                    float y = lead + _gvHeavyMarkAt[i].y * GravityFxDefs.HeavyGap - 18f;
                    _gvHeavyMarks[i].rectTransform.anchoredPosition = new Vector2(x, y);
                    _gvHeavyMarks[i].color = Alpha(S.SlowRed, 0.7f * env);
                }
            }
            // ずれ線: 小節の頭の 0.14 秒だけ、横に走る細い線 4 本と、少しずれた細い線 (重さで画面が割れる感じ)
            float su = (now - _gvSlipAt) / 0.14f;
            bool slip = su >= 0f && su < 1f;
            for (int i = 0; i < _gvSlip.Length; i++) GvShow(_gvSlip[i], slip);
            if (slip)
            {
                var rng = new System.Random(2362 + _gvSlipBar); // 位置は小節ごとに決まっている
                for (int k = 0; k < 4; k++)
                {
                    float len = 180f + (float)rng.NextDouble() * 420f;
                    float xMax = half.x - GravityFxDefs.BoxRight - len * 0.5f, xMin = -half.x + 40f + len * 0.5f;
                    float x = Mathf.Lerp(xMin, Mathf.Max(xMin, xMax), (float)rng.NextDouble());
                    float y = Mathf.Lerp(-half.y + GravityFxDefs.BoxBottom + 20f, half.y - GravityFxDefs.BoxTop - 20f, (float)rng.NextDouble());
                    float fade = 1f - su;
                    GvPlace(_gvSlip[k * 2], new Vector2(x, y), new Vector2(len, 2f));
                    _gvSlip[k * 2].color = Alpha(S.SlowRed, 0.55f * fade);
                    GvPlace(_gvSlip[k * 2 + 1], new Vector2(x + 6f, y - 4f), new Vector2(len * 0.7f, 1f));
                    _gvSlip[k * 2 + 1].color = Alpha(S.SlowRed, 0.28f * fade);
                }
            }
        }
    }
}
