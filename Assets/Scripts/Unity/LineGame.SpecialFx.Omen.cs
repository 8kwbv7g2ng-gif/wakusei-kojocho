using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 共通の前兆の数値 (Issue #384 の3。Design のモック Tools/design-mock-event-fx/spec.md の「前兆」。数値は仮。決めるのはマックス)。
    /// 対象は 2026-12-21 のユーザー決定で オーロラ・時空のゆがみ・地震・凍結 の4つ (Core の LineSpecial.CommonOmen = 6 秒)。
    /// </summary>
    public static class CommonOmenDefs
    {
        // 縁の色: 四辺に深さ 150px の帯。濃さは 0.035 から 0.105 へ増える (脈で ×0.8〜1.0)
        public const float EdgeDepth = 150f, EdgeFrom = 0.035f, EdgeTo = 0.105f, EdgePulseMin = 0.8f;
        // 角ブラケット: 角を斜めに切った L・太さ 3・端から 18px。腕 28 から 64 へ伸び (脈で 0〜+4)、濃さ 0.22 から 0.60 へ
        public const float BracketThick = 3f, BracketInset = 18f, BracketCut = 10f;
        public const float ArmFrom = 28f, ArmTo = 64f, ArmPulse = 4f, BracketFrom = 0.22f, BracketToAlpha = 0.60f;
        // 脈の間隔 (秒): 1.6 から 0.5 へつまっていく
        public const float PulseFrom = 1.6f, PulseTo = 0.5f;
        // 走査線の予告: この秒に 1 本ずつ、0.9 秒で上から下へ。細い線 (1px。3 本目から 2px)、濃さ 0.16 から 0.26 へ、後ろに 36px の尾 (線の 6 割)
        public static readonly float[] ScanAt = { 1.4f, 3.0f, 4.2f, 5.0f, 5.6f };
        public const float ScanSeconds = 0.9f, ScanTail = 36f, ScanAlphaFrom = 0.16f, ScanAlphaTo = 0.26f, ScanTailShare = 0.6f;
        // 「動きを減らす」・光の点滅 0%: 脈と走査線なし。縁と角は弱い固定の値 (角は腕 48・太さ 3・濃さ 0.45)
        public const float CalmEdge = 0.05f, CalmArm = 48f, CalmBracket = 0.45f;
        // ひとこと: 最初の何秒かは気配だけ、そのあとは名前を出す
        public const float HintSwitchAt = 3f;
        // 札 (ヒントバーの右端。幅 300・高さ 56。#264 の決定と同じ置き場)
        public const float TagW = 300f, TagH = 56f;
    }

    /// <summary>
    /// 共通の前兆 (来る 6 秒前。Issue #384 の3)。静かに始めて、最後の 1 秒で少し盛り上げ、来たときの閃光につなぐ。
    /// 工場も酸素も止めない。タップは通る (raycastTarget = false)。専用の前兆を持つイベント (日食・闇市・惑星の歌・重力異常・ブラックホールなど)
    /// は Core の LineSpecialDef.Omen が 0 か、専用の演出が出すので、ここでは出さない。
    /// 色はプラス＝ティール、マイナス＝SlowRed。金・オレンジは使わない。
    /// </summary>
    public sealed partial class LineGame
    {
        private RectTransform _omRoot, _omTagRt;
        private Image _omTagBack, _omTagEdge;
        private TextMeshProUGUI _omTag;
        private readonly Image[] _omEdge = new Image[4];
        private CornerSet _omCorner;
        private RectTransform[] _omScan;
        private Image[] _omScanLine, _omScanTail;
        private int _omHintKey;
        private string _omHintId;

        /// <summary>共通の前兆を出すイベントか (Core で Omen が付いていて、日食・闇市の専用の前兆ではないもの)。</summary>
        private static bool IsCommonOmen(LineSpecialDef d) => d != null && d.Omen > 0 && d.Id != "eclipse" && d.Id != "blackmarket";

        /// <summary>絵の部品を作る (BuildSpecialFx から)。縁の 4 辺・角ブラケット・走査線 5 本。出さないあいだは根ごと隠す。</summary>
        private void BuildCommonOmenFx()
        {
            _omRoot = S.Rect(_spFxRoot, "CommonOmen");
            S.Stretch(_omRoot);
            var grad = S.VerticalGradient(Color.white, new Color(1f, 1f, 1f, 0f));
            for (int i = 0; i < 4; i++)
            {
                var e = S.Image(_omRoot, "Edge", grad, Color.clear, false);
                var rt = e.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                _omEdge[i] = e;
            }
            _omCorner = new CornerSet(_omRoot, "Corner");
            int n = CommonOmenDefs.ScanAt.Length;
            _omScan = new RectTransform[n];
            _omScanLine = new Image[n];
            _omScanTail = new Image[n];
            for (int i = 0; i < n; i++)
            {
                var rt = S.Rect(_omRoot, "Scan");
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                _omScanTail[i] = S.Image(rt, "Tail", S.VerticalGradient(new Color(1f, 1f, 1f, 0f), Color.white), Color.clear, false);
                S.Stretch(_omScanTail[i].rectTransform);
                _omScanLine[i] = S.Image(rt, "Line", null, Color.clear, false);
                var lr = _omScanLine[i].rectTransform;
                lr.anchorMin = new Vector2(0, 0);
                lr.anchorMax = new Vector2(1, 0);
                lr.pivot = new Vector2(0.5f, 0);
                _omScan[i] = rt;
            }
            _omRoot.gameObject.SetActive(false);
        }

        /// <summary>ヒントバーの右端の前兆の札 (幅 300・高さ 56)。惑星の歌の札と同じ置き場で、同時には出ない。</summary>
        private void BuildCommonOmenTag(RectTransform hint)
        {
            _omTagBack = S.Image(hint, "CommonOmenTag", S.Cut(6), S.Hex(0x0B1F27));
            _omTagRt = _omTagBack.rectTransform;
            _omTagRt.anchorMin = _omTagRt.anchorMax = _omTagRt.pivot = new Vector2(1, 0.5f);
            _omTagRt.anchoredPosition = new Vector2(-8, 0);
            _omTagRt.sizeDelta = new Vector2(CommonOmenDefs.TagW, CommonOmenDefs.TagH);
            _omTagEdge = S.Image(_omTagRt, "Edge", S.CutRing(6, 2), S.Teal);
            S.Stretch(_omTagEdge.rectTransform);
            _omTag = L(_omTagRt, "Text", "", 24, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(_omTag.rectTransform, 8, 2, 8, 2);
            _omTagRt.gameObject.SetActive(false);
        }

        /// <summary>
        /// ヒントバーの文 (null = 出さない)。前兆の頭は気配だけ、HintSwitchAt 秒からは名前を出す。
        /// 変わったときだけ UpdateCommonOmenFx が RefreshBottom する。
        /// </summary>
        private string CommonOmenHintText()
        {
            if (_omHintKey == 0) return null;
            var d = LineSpecial.Find(_omHintId);
            if (d == null) return null;
            if (d.Plus) return _omHintKey == 1 ? "どこかで、よいことが起きそうな気配がする……" : $"「{d.Name}」が近づいている。まもなく来る";
            return _omHintKey == 1 ? "空気が張りつめている……" : $"<color=#FF8F84>警告：</color>「{d.Name}」が近づいている。備えよう";
        }

        /// <summary>毎フレーム (UpdateSpecial から)。前兆のあいだだけ、縁の色・角ブラケット・走査線の予告・札を出す。</summary>
        private void UpdateCommonOmenFx(bool canShow)
        {
            if (_omRoot == null || _s == null) return;
            var def = _s.SpecialPhase == LineSpecialPhase.Omen ? LineSpecial.Find(_s.SpecialId) : null;
            bool inOmen = IsCommonOmen(def) && !EscapeOpen && !LineOxygen.Out(_s);

            // ひとこと (画面を開いていても、時計は進める)
            float len = def != null ? (float)def.Omen : 6f;
            float t = inOmen ? Mathf.Clamp((float)(len - _s.SpecialLeft), 0f, len) : 0f;
            int key = !inOmen ? 0 : t < CommonOmenDefs.HintSwitchAt ? 1 : 2;
            string id = inOmen ? def.Id : null;
            if (key != _omHintKey || id != _omHintId)
            {
                _omHintKey = key;
                _omHintId = id;
                RefreshBottom();
            }

            bool draw = inOmen && canShow;
            if (_omRoot.gameObject.activeSelf != draw) _omRoot.gameObject.SetActive(draw);
            if (_omTagRt != null)
            {
                if (_omTagRt.gameObject.activeSelf != draw) { _omTagRt.gameObject.SetActive(draw); if (draw) _omTagRt.SetAsLastSibling(); }
            }
            if (!draw) return;

            Color tone = def.Plus ? S.Teal : S.SlowRed;
            if (_omTagEdge != null) _omTagEdge.color = tone;
            if (_omTag != null)
            {
                _omTag.color = tone;
                _omTag.text = (def.Plus ? "◆ 前兆　" : "！ 前兆　") + ShopClock(Math.Max(0, _s.SpecialLeft));
            }

            var half = FxHalf;
            float k = half.y / 540f;
            float u = Mathf.Clamp01(t / len);
            bool calm = MotionPrefs.Reduced || MotionPrefs.FlashScale <= 0f; // 動きを減らす・光の点滅 0%: 脈と走査線なし、縁と角は弱い固定の値
            float flash = MotionPrefs.FlashScale;

            // 脈: 間隔が 1.6 秒から 0.5 秒へつまっていく (間隔が時間で直線に変わるので、位相は対数で積む)
            float pulse = 0f;
            if (!calm)
            {
                float a0 = CommonOmenDefs.PulseFrom, b = (CommonOmenDefs.PulseTo - CommonOmenDefs.PulseFrom) / len;
                float phase = Mathf.Abs(b) < 1e-5f ? t / a0 : Mathf.Log((a0 + b * t) / a0) / b;
                pulse = 0.5f + 0.5f * Mathf.Cos(phase * Mathf.PI * 2f);
            }

            // 縁の色 (四辺に深さ 150px の帯)
            float edgeA = calm ? CommonOmenDefs.CalmEdge
                : Mathf.Lerp(CommonOmenDefs.EdgeFrom, CommonOmenDefs.EdgeTo, u) * Mathf.Lerp(CommonOmenDefs.EdgePulseMin, 1f, pulse) * flash;
            float depth = CommonOmenDefs.EdgeDepth * k;
            float[] rot = { 0f, 90f, 180f, -90f };
            for (int i = 0; i < 4; i++)
            {
                bool side = i == 1 || i == 3;
                var rt = _omEdge[i].rectTransform;
                rt.sizeDelta = new Vector2(side ? half.y * 2f : half.x * 2f, depth);
                rt.localRotation = Quaternion.Euler(0, 0, rot[i]);
                rt.anchoredPosition = i == 0 ? new Vector2(0, half.y - depth * 0.5f)
                    : i == 1 ? new Vector2(-half.x + depth * 0.5f, 0)
                    : i == 2 ? new Vector2(0, -half.y + depth * 0.5f)
                    : new Vector2(half.x - depth * 0.5f, 0);
                _omEdge[i].color = Alpha(tone, edgeA);
            }

            // 角ブラケット (腕は伸びる。脈で 0〜+4)
            float arm = calm ? CommonOmenDefs.CalmArm : Mathf.Lerp(CommonOmenDefs.ArmFrom, CommonOmenDefs.ArmTo, u) + CommonOmenDefs.ArmPulse * pulse;
            float bracketA = calm ? CommonOmenDefs.CalmBracket : Mathf.Lerp(CommonOmenDefs.BracketFrom, CommonOmenDefs.BracketToAlpha, u);
            _omCorner.Set(half, k, CommonOmenDefs.BracketInset, CommonOmenDefs.BracketCut, arm, CommonOmenDefs.BracketThick, Alpha(tone, bracketA));

            // 走査線の予告 (上から下へ 1 本ずつ)
            int n = _omScan.Length;
            for (int i = 0; i < n; i++)
            {
                float p = (t - CommonOmenDefs.ScanAt[i]) / CommonOmenDefs.ScanSeconds;
                bool on = !calm && p >= 0f && p <= 1f;
                if (_omScan[i].gameObject.activeSelf != on) _omScan[i].gameObject.SetActive(on);
                if (!on) continue;
                float la = Mathf.Lerp(CommonOmenDefs.ScanAlphaFrom, CommonOmenDefs.ScanAlphaTo, n > 1 ? i / (float)(n - 1) : 1f);
                float thick = (i < 2 ? 1f : 2f) * k;
                var rt = _omScan[i];
                rt.sizeDelta = new Vector2(half.x * 2f, CommonOmenDefs.ScanTail * k);
                rt.anchoredPosition = new Vector2(0, half.y - p * half.y * 2f + CommonOmenDefs.ScanTail * k * 0.5f);
                _omScanLine[i].rectTransform.sizeDelta = new Vector2(0, thick);
                _omScanLine[i].color = Alpha(tone, la);
                _omScanTail[i].color = Alpha(tone, la * CommonOmenDefs.ScanTailShare);
            }
        }
    }
}
