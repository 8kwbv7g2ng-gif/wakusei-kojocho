using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 来たときの共通演出の数値 (Issue #235・#384。Design のモック Tools/design-mock-event-fx/spec.md の見直し案。
    /// 2026-12-21 ユーザーが見直し案をすべて採ると決定。数値はモックの仮のまま。ずれたらここだけ直す)。
    /// </summary>
    public static class SpecialFxDefs
    {
        // 色の閃光: 縁を濃く、中央を薄く (変更前: 全面ひと色 0.22)
        public const float FlashSeconds = 0.7f, FlashEdgePeak = 0.22f, FlashCenterPeak = 0.08f, FlashEdgeDepth = 320f;

        // 角ブラケット: 角の外側を斜めに切った L。腕は 180 から 120 へしぼむ (ブラックホールの向きに統一)
        public const float BracketSeconds = 1.1f, BracketRise = 0.2f, BracketThick = 4f, BracketInset = 18f, BracketCut = 10f;
        public const float BracketArmFrom = 180f, BracketArmTo = 120f, BracketAlpha = 0.9f;
        // 「動きを減らす」: 角だけ動かさずに出す (腕 120 固定・濃さ 0.7 から 0 へゆっくり)
        public const float BracketReducedAlpha = 0.7f;

        // 走査線: 上から下へ。ゆるやかに加速・減速し、線の上に 96px ごとの目盛り
        public const float ScanSeconds = 0.8f, ScanTail = 62f, ScanLineAlpha = 0.75f, ScanTailAlpha = 0.30f;
        public const float ScanTickEvery = 96f, ScanTickW = 2f, ScanTickH = 10f, ScanTickAlpha = 0.5f;
    }

    /// <summary>
    /// 特殊イベントが来たときの共通演出 (色の閃光・角ブラケット・走査線。Issue #235・#384)。
    /// ブラックホール・賭博師・惑星の歌・重力異常・闇市・日食は、それぞれ専用の角と走査線を持つ (後で共通の部品に置き換える)。
    /// ここでは、専用の無いイベントにだけ出す (二重に出さない)。
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>専用の角・走査線を持つイベント (共通の角・走査線を出さない)。</summary>
        private static bool HasOwnEntranceFrame(string id)
            => id == "blackhole" || id == "gamble" || id == "song" || id == "gravity" || id == "blackmarket" || id == "eclipse";

        /// <summary>
        /// 色の閃光。全面に中央の薄い色を敷き、縁 4 辺に濃いぶんを足す。閃光の瞬間に盤とひとことが読めなくなるのを防ぐ。
        /// 縁 4 辺の角は 2 本が重なるので、四隅だけ少し濃くなる (数値はモックの仮)。
        /// </summary>
        private void CommonFlashFx(Color color, float flash)
        {
            var half = FxHalf;
            float depth = SpecialFxDefs.FlashEdgeDepth * (half.y / 540f);
            var root = S.Rect(_spFxRoot, "Flash");
            S.Stretch(root);
            var baseImg = root.gameObject.AddComponent<Image>();
            baseImg.raycastTarget = false;
            baseImg.color = Color.clear;

            // 上から下へ 白 → 透明 の 1 枚を、回して 4 辺に使う (上=0°、左=90°、下=180°、右=-90°)
            var grad = S.VerticalGradient(Color.white, new Color(1f, 1f, 1f, 0f));
            var edges = new Image[4];
            float[] rot = { 0f, 90f, 180f, -90f };
            for (int i = 0; i < 4; i++)
            {
                bool side = i == 1 || i == 3;
                var e = S.Image(root, "Edge", grad, Color.clear, false);
                var rt = e.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(side ? half.y * 2f : half.x * 2f, depth);
                rt.localRotation = Quaternion.Euler(0, 0, rot[i]);
                rt.anchoredPosition = i == 0 ? new Vector2(0, half.y - depth * 0.5f)
                    : i == 1 ? new Vector2(-half.x + depth * 0.5f, 0)
                    : i == 2 ? new Vector2(0, -half.y + depth * 0.5f)
                    : new Vector2(half.x - depth * 0.5f, 0);
                edges[i] = e;
            }
            float edgeExtra = Mathf.Max(0f, SpecialFxDefs.FlashEdgePeak - SpecialFxDefs.FlashCenterPeak);
            AddFx(root, SpecialFxDefs.FlashSeconds, u =>
            {
                float f = (1 - u) * (1 - u) * flash; // 2 乗で減る (変更前と同じ)
                baseImg.color = Alpha(color, SpecialFxDefs.FlashCenterPeak * f);
                for (int i = 0; i < 4; i++) edges[i].color = Alpha(color, edgeExtra * f);
            });
        }

        /// <summary>
        /// 共通の入場の角ブラケットと走査線 (専用の無いイベントだけ。SpecialEntranceFx から)。
        /// 動きを減らすときは、角ブラケットだけ動かさずに出す (走査線は出さない)。
        /// </summary>
        private void CommonEntranceFrameFx(LineSpecialDef def, bool reduced)
        {
            Color tone = def.Plus ? S.Teal : S.SlowRed;
            CommonBracketFx(tone, reduced);
            if (!reduced) CommonScanFx(tone);
        }

        /// <summary>
        /// 四隅の角ブラケット。角の外側を斜めに切った L (横の腕・縦の腕・斜めの 3 本)。端から 18px。
        /// 腕は 180 から 120 へしぼむ。濃さは 0.2 秒で立ち上がり、1.1 秒で消える。
        /// </summary>
        private void CommonBracketFx(Color color, bool reduced)
        {
            var half = FxHalf;
            float k = half.y / 540f;
            var frame = S.Rect(_spFxRoot, "CommonBracket");
            S.Stretch(frame);
            var hBars = new Image[4];
            var vBars = new Image[4];
            var dBars = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                hBars[i] = CommonBar(frame, "H");
                vBars[i] = CommonBar(frame, "V");
                dBars[i] = CommonBar(frame, "D");
            }
            float thick = SpecialFxDefs.BracketThick * k, cut = SpecialFxDefs.BracketCut * k, m = SpecialFxDefs.BracketInset * k;
            AddFx(frame, SpecialFxDefs.BracketSeconds, u =>
            {
                float arm = (reduced ? SpecialFxDefs.BracketArmTo : Mathf.Lerp(SpecialFxDefs.BracketArmFrom, SpecialFxDefs.BracketArmTo, EaseOut(u))) * k;
                float a = reduced
                    ? SpecialFxDefs.BracketReducedAlpha * (1 - u)
                    : SpecialFxDefs.BracketAlpha * InHoldOut(u, SpecialFxDefs.BracketRise / SpecialFxDefs.BracketSeconds, 0.35f);
                var c = Alpha(color, a);
                float legLen = Mathf.Max(0f, arm - cut);
                for (int i = 0; i < 4; i++)
                {
                    float sx = (i & 1) == 0 ? -1 : 1, sy = i < 2 ? 1 : -1;
                    var corner = new Vector2(sx * (half.x - m), sy * (half.y - m));
                    // 横の腕: 角から cut だけ内側を始点に、内向きへ legLen
                    hBars[i].rectTransform.sizeDelta = new Vector2(legLen, thick);
                    hBars[i].rectTransform.anchoredPosition = corner + new Vector2(-sx * (cut + legLen * 0.5f), 0);
                    // 縦の腕
                    vBars[i].rectTransform.sizeDelta = new Vector2(thick, legLen);
                    vBars[i].rectTransform.anchoredPosition = corner + new Vector2(0, -sy * (cut + legLen * 0.5f));
                    // 斜め: 横の腕の始点 (cut, 0) と縦の腕の始点 (0, cut) を結ぶ
                    var p0 = corner + new Vector2(-sx * cut, 0);
                    var p1 = corner + new Vector2(0, -sy * cut);
                    var d = p1 - p0;
                    dBars[i].rectTransform.sizeDelta = new Vector2(d.magnitude + thick, thick);
                    dBars[i].rectTransform.anchoredPosition = (p0 + p1) * 0.5f;
                    dBars[i].rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                    hBars[i].color = vBars[i].color = dBars[i].color = c;
                }
            });
        }

        /// <summary>角ブラケットの 1 本 (中心基準・色は呼び出し側が毎フレーム決める)。</summary>
        private static Image CommonBar(RectTransform parent, string name)
        {
            var img = S.Image(parent, name, null, Color.clear, false);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            return img;
        }

        /// <summary>
        /// 上から下へ走る走査線。長さ・太さ・尾は今のまま、動きだけゆるやかに加速・減速 (smoothstep)。
        /// 線の上に 96px ごとの目盛りを置く (距離を測っている感じ。航法コンソールの目盛りと同じ)。
        /// </summary>
        private void CommonScanFx(Color color)
        {
            var half = FxHalf;
            float k = half.y / 540f;
            var scan = S.Rect(_spFxRoot, "CommonScan");
            scan.anchorMin = scan.anchorMax = scan.pivot = new Vector2(0.5f, 0.5f);
            scan.sizeDelta = new Vector2(half.x * 2f, SpecialFxDefs.ScanTail * k);
            // 尾 (線より上に向かって薄くなる)
            var glow = S.Image(scan, "Tail", S.VerticalGradient(Alpha(color, 0f), Alpha(color, 1f)), Color.white, false);
            S.Stretch(glow.rectTransform, 0, 0, 0, 2);
            glow.raycastTarget = false;
            // 線 (尾の下端)
            var line = S.Image(scan, "Line", null, color, false);
            line.rectTransform.anchorMin = new Vector2(0, 0);
            line.rectTransform.anchorMax = new Vector2(1, 0);
            line.rectTransform.pivot = new Vector2(0.5f, 0);
            line.rectTransform.sizeDelta = new Vector2(0, 2);
            line.raycastTarget = false;
            // 目盛り (線の上に立つ短い縦の帯。中央から左右へ 96px ごと)
            float step = SpecialFxDefs.ScanTickEvery * k;
            int n = Mathf.CeilToInt(half.x / step);
            var ticks = new Image[n * 2 + 1];
            for (int i = -n; i <= n; i++)
            {
                var t = S.Image(scan, "Tick", null, Color.clear, false);
                var rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0);
                rt.pivot = new Vector2(0.5f, 0);
                rt.sizeDelta = new Vector2(SpecialFxDefs.ScanTickW * k, SpecialFxDefs.ScanTickH * k);
                rt.anchoredPosition = new Vector2(i * step, 2);
                t.raycastTarget = false;
                ticks[i + n] = t;
            }
            AddFx(scan, SpecialFxDefs.ScanSeconds, u =>
            {
                float e = u * u * (3f - 2f * u); // smoothstep: ゆるやかに加速・減速
                scan.anchoredPosition = new Vector2(0, half.y - e * half.y * 2f + SpecialFxDefs.ScanTail * k * 0.5f);
                float fade = 1 - u;
                glow.color = new Color(1, 1, 1, SpecialFxDefs.ScanTailAlpha * fade);
                line.color = Alpha(color, SpecialFxDefs.ScanLineAlpha * fade);
                var tc = Alpha(color, SpecialFxDefs.ScanTickAlpha * fade);
                for (int i = 0; i < ticks.Length; i++) ticks[i].color = tc;
            });
        }
    }
}
