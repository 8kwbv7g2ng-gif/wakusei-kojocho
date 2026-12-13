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
        private RectTransform _toast;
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
                _chain.anchoredPosition = shake ? new Vector2(Mathf.Sin(now * 90f) * 6f * k, Mathf.Cos(now * 70f) * 4f * k) : Vector2.zero;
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
            if (gain > 0.05) FloatText($"+{Num(gain)}/分", c - new Vector2(0, size.y * 0.1f), 30, S.Teal, 1.6f, 70, 0.25f);

            // お知らせ
            bool solved = bnBefore == stage && pv.NextBottleneck != stage && pv.Gain > 0.005;
            string next = _s.Layout.Get(pv.NextBottleneck)?.Name ?? pv.NextBottleneck;
            string title = solved ? $"律速解消！ <size=70%><color=#9BB6B4>次の律速は</color> <color=#FF8A3D>{next}</color></size>" : $"{StageName(stage)} Lv{tier}";
            string line1 = $"{StageName(stage)}  {Num(pv.StageBefore)} → <color=#46D6C8>{Num(pv.StageAfter)}</color> /分";
            string line2 = pv.Gain > 0.005 ? $"ライン全体 <color=#46D6C8>+{pv.Gain * 100:0}%</color>" : "<color=#9BB6B4>ライン全体は変わらない (枠が1つ空いた)</color>";
            ShowToast(title, line1, line2, solved ? S.Orange : S.Teal, 3.6f);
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
                ShowToast($"{StageName(stage)}に1台", $"ライン全体  {Num(linePerMinBefore)} → <color=#46D6C8>{Num(after)}</color> /分", null, S.Teal, 2.4f);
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
                FloatText($"▲ +{pct:0}%", c + new Vector2(0, size.y * 0.3f), 34, S.Teal, 2.2f, 60, 0.2f);
            }
            string line = lineAfter > lineBefore + 1e-6
                ? $"ライン全体  {Num(lineBefore)} → <color=#46D6C8>{Num(lineAfter)}</color> /分"
                : "<color=#9BB6B4>ライン全体の速さは変わらない</color>";
            ShowToast($"スキル {level}段", nodeName, line, S.Teal, 3f);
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
