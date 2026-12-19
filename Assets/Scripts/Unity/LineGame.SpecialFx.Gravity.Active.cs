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

        private const int GvBitMax = 60, GvChevronMax = 14;
        private readonly GvChevron[] _gvChev = new GvChevron[GvChevronMax];
        private readonly GvBit[] _gvBits = new GvBit[GvBitMax];
        private readonly GvShock[] _gvShocks = new GvShock[GravityFxDefs.ShockMax];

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
        }

        // ================= 部品を出す =================

        /// <summary>∨ の波を 1 本出す (空きがなければ出さない)。頂点が from → to (中心からの y) へ動き、幅が w0 → w1 になる。pow &gt; 1 は加速。</summary>
        private void GvSpawnChevron(float from, float to, float w0, float w1, float thick, Color color, float alpha, float dur, float pow = 1f, float delay = 0f)
        {
            foreach (var c in _gvChev)
            {
                if (c.Live) continue;
                c.Start = Time.unscaledTime + delay;
                c.Dur = dur; c.From = from; c.To = to; c.W0 = w0; c.W1 = w1; c.Thick = thick; c.Alpha = alpha; c.Color = color; c.Pow = pow;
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
            GvPlace(c.A, new Vector2(-h * 0.5f, apexY + h * 0.5f), new Vector2(arm, c.Thick), -45f);
            GvPlace(c.B, new Vector2(h * 0.5f, apexY + h * 0.5f), new Vector2(arm, c.Thick), 45f);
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

        // ================= 来た・効いている・終わり (次のコミットで足す) =================

        private void GvArrive() { }

        private void GravityEntranceFx() { }

        private void GvUpdateActive(double t, bool reduced, float flash, float now, Vector2 half) => GvTickParts(now);
    }
}
