using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// チェーン画面の演出 (Issue #85、モック Tools/design-mock-chain)。
    ///
    /// - マージ (3.6秒): 新しいタイルが弾んで光り、輪が広がり、粒が飛ぶ。「LvN！」と「+X/分」が浮き、
    ///   上にお知らせ (律速が解消したら「律速解消！ 次の律速は X」、工程の a → b /分、ライン全体 +N%)。音は段位で上がる和音
    /// - 購入 (1.2秒): 新しいタイルが上から落ちて土ぼこり、「+X/分」
    /// - スキル (3秒): 速くなった工程の枠を光が走り、「▲ +N%」。お知らせ「スキル N段 / 名前 / a → b /分」。
    ///   スキルツリーを開いている間はためておき、閉じたら出す
    ///
    /// 演出の動き「控えめ」(Issue #60) では、揺れと粒を出さない (光とお知らせだけ)。
    /// どれも押せる部品ではない (タップは下の部品に通る)。
    /// </summary>
    public sealed partial class LineGame
    {
        private RectTransform _fxLayer;
        private readonly List<FxItem> _fx = new List<FxItem>();
        private readonly List<Action> _fxQueue = new List<Action>();
        private RectTransform _toast, _chainBanner;
        private string _chainBannerTitle = ""; // プローブ用: 最後に出したチェーンの下のお知らせ
        private float _shakeUntil;

        private sealed class FxItem
        {
            public RectTransform Rt;
            public float T0, Dur;
            public Action<float> Step;
            public bool KeepRect; // 既存の部品を動かしただけ (消さずに戻す)
        }

        private void BuildFxLayer()
        {
            _fxLayer = S.Rect(_root, "Fx");
            S.Stretch(_fxLayer);
        }

        private bool Reduced => MotionPrefs.Reduced;

        private void AddFx(RectTransform rt, float dur, Action<float> step, float delay = 0, bool keep = false)
        {
            _fx.Add(new FxItem { Rt = rt, T0 = Time.unscaledTime + delay, Dur = dur, Step = step, KeepRect = keep });
            step(0);
        }

        /// <summary>毎フレーム: 演出を進める。ためておいたスキルの演出は、ツリーを閉じてから。</summary>
        private void AnimateFx()
        {
            float now = Time.unscaledTime;
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                var f = _fx[i];
                if (f.Rt == null) { _fx.RemoveAt(i); continue; }
                float u = (now - f.T0) / f.Dur;
                if (u < 0) continue;
                if (u >= 1)
                {
                    f.Step(1);
                    if (!f.KeepRect) Destroy(f.Rt.gameObject);
                    _fx.RemoveAt(i);
                    continue;
                }
                f.Step(u);
            }
            if (_chain != null)
            {
                float amp = MotionPrefs.ShakeScale; // 設定「画面のゆれ」(控えめ・切るなら 0)
                bool shake = now < _shakeUntil && amp > 0;
                float k = shake ? (_shakeUntil - now) / 0.3f * amp : 0;
                _chain.anchoredPosition = (shake ? new Vector2(Mathf.Sin(now * 90f) * 6f * k, Mathf.Cos(now * 70f) * 4f * k) : Vector2.zero)
                                          + _bhChainOffset; // ブラックホールの沈み込みとゆれ (LineGame.SpecialFx.Blackhole.cs。Issue #272)
            }
            if (_fxQueue.Count > 0 && !ShopOpen && (_treePanel == null || !_treePanel.activeSelf))
            {
                var q = new List<Action>(_fxQueue);
                _fxQueue.Clear();
                foreach (var a in q) a();
            }
        }

        /// <summary>タイルの位置 (演出の層の中の、中心と大きさ)。</summary>
        private bool TileRect(RectTransform tile, out Vector2 center, out Vector2 size)
        {
            center = size = Vector2.zero;
            if (tile == null || _fxLayer == null) return false;
            var c = new Vector3[4];
            tile.GetWorldCorners(c);
            Vector2 a = _fxLayer.InverseTransformPoint(c[0]);
            Vector2 b = _fxLayer.InverseTransformPoint(c[2]);
            center = (a + b) * 0.5f - _fxLayer.rect.center;
            size = new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
            return true;
        }

        private RectTransform FxRect(string name, Vector2 center, Vector2 size)
        {
            var rt = S.Rect(_fxLayer, name);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = center;
            rt.sizeDelta = size;
            return rt;
        }

        private static float EaseOut(float u) => 1 - (1 - u) * (1 - u) * (1 - u);

        /// <summary>出て、待って、消える (0→1 の u に対する不透明度)。</summary>
        private static float InHoldOut(float u, float inEnd, float outStart)
            => u < inEnd ? u / inEnd : u > outStart ? Mathf.Clamp01((1 - u) / (1 - outStart)) : 1f;

        /// <summary>浮かんで消える文字。</summary>
        private void FloatText(string text, Vector2 at, float size, Color color, float dur, float rise, float delay = 0)
        {
            var rt = FxRect("Float", at, new Vector2(320, size * 1.6f));
            var g = rt.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            var l = L(rt, "T", text, size, color, TextAlignmentOptions.Center);
            S.Stretch(l.rectTransform);
            var sh = l.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.85f);
            sh.effectDistance = new Vector2(2, -2);
            AddFx(rt, dur, u =>
            {
                rt.anchoredPosition = at + new Vector2(0, rise * EaseOut(u));
                float s = u < 0.15f ? Mathf.Lerp(0.6f, 1.1f, u / 0.15f) : u < 0.25f ? Mathf.Lerp(1.1f, 1f, (u - 0.15f) / 0.1f) : 1f;
                rt.localScale = Vector3.one * s;
                g.alpha = InHoldOut(u, 0.1f, 0.7f);
            }, delay);
        }

        private TileView NewestTile(string stage, int tier, bool last)
        {
            if (!_blocks.TryGetValue(stage, out var v)) return null;
            TileView hit = null;
            foreach (var t in v.Tiles)
            {
                if (t.Tier != tier) continue;
                hit = t;
                if (!last) break;
            }
            return hit;
        }

        // ================= マージ =================

        private void PlayMergeFx(string stage, int tier, LineMergePreview pv, string bnBefore)
        {
            var tile = NewestTile(stage, tier, false);
            if (tile == null || !TileRect(tile.Rect, out var c, out var size)) return;
            if (_blocks.TryGetValue(stage, out var v) && v.Scroll.vertical) ScrollTo(v, v.Tiles.IndexOf(tile));
            var look = S.Level(tier);

            // 弾む (既存のタイルを動かして戻す)
            var tr = tile.Rect;
            AddFx(tr, 0.55f, u =>
            {
                float s = u < 0.3f ? Mathf.Lerp(0.55f, 1.18f, EaseOut(u / 0.3f)) : Mathf.Lerp(1.18f, 1f, (u - 0.3f) / 0.7f);
                tr.localScale = Vector3.one * s;
            }, 0, true);

            // 光 (白く光ってから消える)
            var flash = FxRect("Flash", c, size);
            var fi = S.Image(flash, "F", S.Cut(10), Color.white);
            S.Stretch(fi.rectTransform);
            AddFx(flash, 0.5f, u => fi.color = new Color(1, 1, 1, 0.75f * (1 - u)));

            // 輪 (段位の色で広がる)
            var ring = FxRect("Ring", c, size);
            var ri = S.Image(ring, "R", S.CutRing(10, 3), look.Frame);
            S.Stretch(ri.rectTransform);
            AddFx(ring, 0.8f, u =>
            {
                ring.localScale = Vector3.one * Mathf.Lerp(1f, 1.55f, EaseOut(u));
                ri.color = new Color(look.Frame.r, look.Frame.g, look.Frame.b, 1 - u);
            }, 0.05f);

            if (!Reduced)
            {
                // 光の筋と粒
                for (int k = 0; k < 8; k++)
                {
                    float ang = k * Mathf.PI / 4 + 0.2f;
                    var ray = FxRect("Ray", c, new Vector2(6, 90));
                    ray.localRotation = Quaternion.Euler(0, 0, ang * Mathf.Rad2Deg - 90);
                    var ry = S.Image(ray, "R", null, new Color(1f, 0.92f, 0.6f, 0.8f));
                    S.Stretch(ry.rectTransform);
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    AddFx(ray, 0.6f, u =>
                    {
                        ray.anchoredPosition = c + dir * Mathf.Lerp(size.x * 0.3f, size.x * 0.9f, EaseOut(u));
                        ry.color = new Color(1f, 0.92f, 0.6f, 0.8f * (1 - u));
                    }, 0.05f);
                }
                for (int k = 0; k < 16; k++)
                {
                    float ang = k * 0.39f + 0.3f * (k % 3);
                    float dist = 110 + 50 * (k % 4);
                    var dot = FxRect("Dot", c, new Vector2(8, 8));
                    var di = S.Image(dot, "D", null, k % 2 == 0 ? look.Frame : S.Gold);
                    S.Stretch(di.rectTransform);
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    var col = di.color;
                    AddFx(dot, 0.9f, u =>
                    {
                        dot.anchoredPosition = c + dir * dist * EaseOut(u) + new Vector2(0, -60 * u * u);
                        di.color = new Color(col.r, col.g, col.b, 1 - u);
                    });
                }
                _shakeUntil = Time.unscaledTime + 0.3f;
            }

            FloatText($"Lv{tier}！", c + new Vector2(0, size.y * 0.25f), 46, tier <= 1 ? S.Text : look.Frame, 1.6f, 90);
            double gain = pv.StageAfter - pv.StageBefore;
            if (gain > 0.05) HeaderGain(stage, $"+{Num(gain)}/分"); // 枠の見出しの速さの横に (モックの merge)
            if (pv.Gain > 0.005) PlayFlowFx(); // ベルトが速く流れて「▶▶」

            // お知らせ (チェーンの下)
            bool solved = bnBefore == stage && pv.NextBottleneck != stage && pv.Gain > 0.005;
            string next = _s.Layout.Get(pv.NextBottleneck)?.Name ?? pv.NextBottleneck;
            string title = solved ? "律速解消！" : $"{StageName(stage)} Lv{tier}";
            string sub = solved ? $"次の律速は <color=#FF8A3D>{next}</color>" : "マージ";
            string rate = $"<color=#9BB6B4>{Num(pv.StageBefore)} →</color> {Num(pv.StageAfter)}<size=60%><color=#9BB6B4> /分</color></size>";
            string line = pv.Gain > 0.005 ? $"ライン全体 <color=#46D6C8>+{pv.Gain * 100:0}%</color>" : "ライン全体は変わらない (枠が1つ空いた)";
            ShowChainBanner(null, title, sub, rate, line, solved ? S.Orange : S.Teal, 3.6f);
        }

        // ================= 購入 =================

        private void PlayBuyFx(string stage, double linePerMinBefore, int tier = 1)
        {
            var tile = NewestTile(stage, tier, true);
            if (tile == null) return;
            if (_blocks.TryGetValue(stage, out var v) && v.Scroll.vertical) ScrollTo(v, v.Tiles.IndexOf(tile));
            if (!TileRect(tile.Rect, out var c, out var size)) return;
            var tr = tile.Rect;
            var home = tr.anchoredPosition;
            AddFx(tr, 0.45f, u =>
            {
                // 上から落ちて、少し弾む
                float y = u < 0.6f ? Mathf.Lerp(70, 0, (u / 0.6f) * (u / 0.6f)) : Mathf.Sin((u - 0.6f) / 0.4f * Mathf.PI) * 8f;
                tr.anchoredPosition = home + new Vector2(0, Reduced ? 0 : y);
                tile.Group.alpha = Mathf.Clamp01(u * 4);
            }, 0, true);
            if (!Reduced)
            {
                for (int k = 0; k < 6; k++)
                {
                    float dx = (k - 2.5f) * 0.36f * size.x / 2.5f;
                    var at = c + new Vector2(dx * 0.4f, -size.y * 0.5f + 6);
                    var puff = FxRect("Dust", at, new Vector2(22, 22));
                    var pi = S.Image(puff, "P", S.Disc(), new Color(0.75f, 0.85f, 0.85f, 0.5f));
                    S.Stretch(pi.rectTransform);
                    AddFx(puff, 0.6f, u =>
                    {
                        puff.anchoredPosition = at + new Vector2(dx * EaseOut(u), 14 * EaseOut(u));
                        puff.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.6f, u);
                        pi.color = new Color(0.75f, 0.85f, 0.85f, 0.5f * (1 - u));
                    }, 0.26f);
                }
            }
            double unit = LineScreen.UnitPerMin(_s, stage, tier);
            if (unit > 0.05) FloatText($"+{Num(unit)}/分", c + new Vector2(0, size.y * 0.1f), 30, S.Teal, 1.3f, 70, 0.3f);
            double after = LineAnalysis.Report(_s).LineProductsPerMin;
            if (after > linePerMinBefore + 1e-6)
            {
                PlayFlowFx();
                ShowChainBanner(null, $"{StageName(stage)}に1台", "購入",
                    $"<color=#9BB6B4>{Num(linePerMinBefore)} →</color> {Num(after)}<size=60%><color=#9BB6B4> /分</color></size>",
                    $"ライン全体 <color=#46D6C8>+{(after / Math.Max(1e-9, linePerMinBefore) - 1) * 100:0}%</color>", S.Teal, 2.4f);
            }
        }

        // ================= スキル =================

        /// <summary>スキルを上げる前の工程ごとの速さの倍率とライン全体 (OnTreeBuy で上げる前に呼ぶ)。</summary>
        private (Dictionary<string, double> mult, double line) SkillSnapshot()
        {
            var d = new Dictionary<string, double>();
            foreach (var def in _s.Layout.Stages) d[def.Id] = LineTree.StageSpeedMultiplier(_s, def.Id);
            return (d, LineAnalysis.Report(_s).LineProductsPerMin);
        }

        /// <summary>上げたあと: 速くなった工程を光らせ、お知らせを出す (ツリーが開いている間はためておく)。</summary>
        private void QueueSkillFx(string nodeName, int level, (Dictionary<string, double> mult, double line) before)
        {
            var ups = new List<(string id, double pct)>();
            foreach (var def in _s.Layout.Stages)
            {
                double a = before.mult.TryGetValue(def.Id, out var x) ? x : 1, b = LineTree.StageSpeedMultiplier(_s, def.Id);
                if (b > a + 1e-9) ups.Add((def.Id, (b / a - 1) * 100));
            }
            double lineAfter = LineAnalysis.Report(_s).LineProductsPerMin;
            _fxQueue.Add(() => PlaySkillFx(nodeName, level, ups, before.line, lineAfter));
        }

        private void PlaySkillFx(string nodeName, int level, List<(string id, double pct)> ups, double lineBefore, double lineAfter)
        {
            Sound(Sfx.SkillUp);
            foreach (var (id, pct) in ups)
            {
                if (!_blocks.TryGetValue(id, out var v) || !TileRect(v.Root, out var c, out var size)) continue;
                // 枠を下から上へ光が走る
                var sweep = FxRect("Sweep", c, size);
                sweep.gameObject.AddComponent<RectMask2D>();
                var band = S.Image(sweep, "Band", S.VerticalGradient(new Color(0.27f, 0.84f, 0.78f, 0f), new Color(0.27f, 0.84f, 0.78f, 0.45f)), Color.white, false);
                var brt = band.rectTransform;
                brt.anchorMin = new Vector2(0, 0);
                brt.anchorMax = new Vector2(1, 0);
                brt.pivot = new Vector2(0.5f, 0);
                brt.sizeDelta = new Vector2(0, 160);
                var edge = S.Image(sweep, "Edge", S.CutRing(12, 3), S.Teal);
                S.Stretch(edge.rectTransform);
                AddFx(sweep, Reduced ? 1.2f : 1.4f, u =>
                {
                    brt.anchoredPosition = new Vector2(0, Mathf.Lerp(-160, size.y, Reduced ? 1 : u));
                    band.color = new Color(1, 1, 1, Reduced ? 0 : 1);
                    edge.color = new Color(S.Teal.r, S.Teal.g, S.Teal.b, InHoldOut(u, 0.1f, 0.6f));
                });
                // 設備ごとに「+N%」、まわりに「▲」が昇っていく (モックの upgrade)
                int shown = 0;
                foreach (var t in v.Tiles)
                {
                    if (shown >= 6 || !TileRect(t.Rect, out var tc, out var ts)) continue;
                    if (ts.y < 8) continue; // スクロールで隠れている
                    FloatText($"+{pct:0}%", tc + new Vector2(0, ts.y * 0.18f), 26, S.Teal, 1.8f, 34, 0.15f + 0.08f * shown);
                    if (!Reduced)
                        for (int k = 0; k < 3; k++)
                        {
                            float dx = (k - 1) * ts.x * 0.32f + (shown % 2 == 0 ? 6 : -6);
                            var at = tc + new Vector2(dx, -ts.y * 0.25f);
                            var up = FxRect("Up", at, new Vector2(28, 28));
                            var ul = L(up, "T", "▲", 22, S.Teal, TextAlignmentOptions.Center);
                            S.Stretch(ul.rectTransform);
                            float d0 = 0.1f + 0.12f * k + 0.08f * shown;
                            AddFx(up, 1.1f, u =>
                            {
                                up.anchoredPosition = at + new Vector2(0, ts.y * 0.55f * EaseOut(u));
                                ul.color = new Color(S.Teal.r, S.Teal.g, S.Teal.b, InHoldOut(u, 0.15f, 0.55f) * 0.85f);
                            }, d0);
                        }
                    shown++;
                }
                if (shown == 0) FloatText($"▲ +{pct:0}%", c + new Vector2(0, size.y * 0.3f), 34, S.Teal, 2.2f, 60, 0.2f);
                HeaderGain(id, $"+{pct:0}%");
            }
            if (lineAfter > lineBefore + 1e-6) PlayFlowFx();
            string first = ups.Count > 0 ? $"{StageName(ups[0].id)} <color=#46D6C8>+{ups[0].pct:0}%</color>" : "";
            string rate = lineAfter > lineBefore + 1e-6
                ? $"<color=#9BB6B4>{Num(lineBefore)} →</color> {Num(lineAfter)}<size=60%><color=#9BB6B4> /分</color></size>"
                : "<size=60%><color=#9BB6B4>ライン全体の速さは変わらない</color></size>";
            ShowChainBanner($"スキル {level}段", nodeName, null, rate, first, S.Teal, 3f);
        }

        // ================= 見出しの速さ・ベルト =================

        /// <summary>工程の枠の見出しの速さを少しのあいだ水色にして、横に「+X」を浮かべる。</summary>
        private void HeaderGain(string stage, string text)
        {
            if (!_blocks.TryGetValue(stage, out var v) || v.Rate == null) return;
            v.RateFlashUntil = Time.unscaledTime + 2.2f;
            v.Rate.color = S.Teal;
            if (!TileRect(v.Rate.rectTransform, out var c, out var size)) return;
            float w = Mathf.Max(120, size.x * 0.5f);
            FloatText(text, c + new Vector2(size.x * 0.5f - w * 0.5f, size.y * 0.1f), v.Compact ? 20 : 28, S.Teal, 2f, 26, 0.2f);
        }

        /// <summary>ライン全体が速くなったとき: ベルトの品物を速く流し、上に「▶▶」を流す。</summary>
        private void PlayFlowFx()
        {
            float until = Time.unscaledTime + 1.8f;
            foreach (var b in _belts)
            {
                b.FastUntil = until;
                if (!b.Rect.gameObject.activeInHierarchy || b.Rect.rect.width < 40) continue;
                if (!TileRect(b.Rect, out var c, out var size)) continue;
                var at = c + new Vector2(0, size.y * 0.5f + 16);
                var row = FxRect("Flow", at, new Vector2(40, 20));
                var g = row.gameObject.AddComponent<CanvasGroup>();
                g.blocksRaycasts = false;
                for (int k = 0; k < 2; k++)
                {
                    var tri = S.Image(row, "Tri", S.RightTriangle(), S.Teal, false);
                    var trt = tri.rectTransform;
                    trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0.5f);
                    trt.sizeDelta = new Vector2(18, 18);
                    trt.anchoredPosition = new Vector2(-9 + 16 * k, 0);
                }
                float span = Mathf.Max(0, size.x * 0.5f - 24);
                AddFx(row, 1.8f, u =>
                {
                    float blink = Reduced ? 1 : (Mathf.Repeat(u * 6f, 1f) < 0.65f ? 1f : 0.45f);
                    g.alpha = InHoldOut(u, 0.08f, 0.75f) * blink;
                    row.anchoredPosition = at + new Vector2(Reduced ? 0 : Mathf.Lerp(-span, span, Mathf.Repeat(u * 2f, 1f)) * 0.4f, 0);
                });
            }
        }

        /// <summary>
        /// チェーンの下に出る横長のお知らせ (マージ・購入・スキル。モック design-mock-chain の merge / upgrade)。
        /// 左に kicker (小)・title (大)・sub (小)、右に rate (大)・line (小)。前のものは差し替え。
        /// </summary>
        private void ShowChainBanner(string kicker, string title, string sub, string rate, string line, Color tone, float dur)
        {
            if (_chainBanner != null) Destroy(_chainBanner.gameObject);
            float chainW = 1920f - ChainL - ChainR;
            float w = Mathf.Min(820, chainW - 40), h = 112;
            var rt = S.Rect(_fxLayer, "ChainBanner");
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0);
            float y0 = BlockBottom + 28;
            rt.anchoredPosition = new Vector2((ChainL - ChainR) / 2f, y0);
            rt.sizeDelta = new Vector2(w, h);
            _chainBanner = rt;
            _chainBannerTitle = title ?? "";
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            var p = S.Panel(rt, "Panel", S.PanelFill, tone, 12);
            S.Stretch(p.rectTransform);
            p.raycastTarget = false;
            var bar = S.Image(rt, "Bar", null, tone, false);
            S.Place(bar.rectTransform, 0, 14, 6, h - 28);
            float leftW = w * 0.52f;
            if (!string.IsNullOrEmpty(kicker))
            {
                var k = L(rt, "Kicker", kicker, 20, S.Sub);
                S.Place(k.rectTransform, 28, 10, leftW, 28);
                S.Fit(k, 12);
            }
            var t = L(rt, "Title", title, 40, tone);
            S.Place(t.rectTransform, 28, string.IsNullOrEmpty(kicker) ? 12 : 34, leftW, 50);
            S.Fit(t, 20);
            if (!string.IsNullOrEmpty(sub))
            {
                var sl = L(rt, "Sub", sub, 22, S.Sub);
                S.Place(sl.rectTransform, 28, 68, leftW, 32);
                S.Fit(sl, 12);
            }
            var r = L(rt, "Rate", rate, 40, S.Teal, TextAlignmentOptions.Right);
            S.Place(r.rectTransform, w - 24 - (w - leftW - 48), 12, w - leftW - 48, 52);
            S.Fit(r, 18);
            if (!string.IsNullOrEmpty(line))
            {
                var ln = L(rt, "Line", line, 22, S.Sub, TextAlignmentOptions.Right);
                S.Place(ln.rectTransform, w - 24 - (w - leftW - 48), 68, w - leftW - 48, 32);
                S.Fit(ln, 12);
            }
            foreach (var g in rt.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            AddFx(rt, dur, u =>
            {
                group.alpha = InHoldOut(u, 0.08f, 0.85f);
                rt.anchoredPosition = new Vector2((ChainL - ChainR) / 2f, y0 - (u < 0.08f ? 24 * (1 - u / 0.08f) : 0));
            });
        }

        // ================= お知らせ =================

        /// <summary>チェーンの上の中央に出るお知らせ (前のものは差し替え)。</summary>
        private void ShowToast(string title, string line1, string line2, Color tone, float dur)
        {
            if (_toast != null) Destroy(_toast.gameObject);
            float h = line2 == null ? 116 : 152;
            var rt = S.Rect(_fxLayer, "Toast");
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1);
            rt.anchoredPosition = new Vector2(0, -132);
            rt.sizeDelta = new Vector2(620, h);
            _toast = rt;
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            var p = S.Panel(rt, "Panel", S.PanelFill, tone, 12);
            S.Stretch(p.rectTransform);
            var t1 = L(rt, "Title", title, 36, tone, TextAlignmentOptions.Center);
            S.Place(t1.rectTransform, 20, 14, 580, 48);
            S.Fit(t1, 18);
            var t2 = L(rt, "Line1", line1, 26, S.Text, TextAlignmentOptions.Center);
            S.Place(t2.rectTransform, 20, 64, 580, 36);
            S.Fit(t2, 14);
            if (line2 != null)
            {
                var t3 = L(rt, "Line2", line2, 24, S.Sub, TextAlignmentOptions.Center);
                S.Place(t3.rectTransform, 20, 102, 580, 34);
                S.Fit(t3, 14);
            }
            AddFx(rt, dur, u =>
            {
                group.alpha = InHoldOut(u, 0.08f, 0.85f);
                rt.anchoredPosition = new Vector2(0, -132 + (u < 0.08f ? 24 * (1 - u / 0.08f) : 0));
            });
        }
    }
}
