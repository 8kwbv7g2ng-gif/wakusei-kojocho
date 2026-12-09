using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// タップと生産の演出 (グラフィック第2弾の2本目)。GameUI の続き (partial)。
    /// - タップ: 獲得量の数字がふわっと浮いて消える (鉱脈・設備の手伝い/整備。コンボの段で色と大きさが変わる)
    /// - 鉱脈のタップ: マスから小さな星の粒が放射状に飛んで消える (バースト。段が上がるほど暖色で多め。
    ///   クリティカルは一回り大きく、星のかけらは金色のバーストを強めに重ねる)
    /// - ライン復旧 (材料不足が解けた瞬間): そのマスに小さな光
    /// - 装飾品のドロップ・ブーストの発動: 既存のバナーに加えて、対象マスを少し強く光らせる
    /// - 演出の設定 (ON/OFF): 中央パネルの右上と、設定パネル (タイトル画面・本編の「設定」。GameUI.Title.cs) の2か所。
    ///   PlayerPrefs に持つ (セーブ形式は変えない。全スロット共通)。
    ///   OFF にすると、この演出とマスの稼働アニメ (GameUI.CellFx.cs) が止まる。バナーや枠など情報の表示はそのまま
    ///
    /// 決まり: 見た目だけ。GameState は読むだけ。部品は使い回し (数字 12 個・光 8 個・粒 40 個) で、毎フレームは
    /// 位置・拡大・色だけを動かす。
    /// </summary>
    public sealed partial class GameUI
    {
        public const string FxPrefKey = "wk_fx_enabled";
        private const int PopupPool = 12;
        private const int GlowPool = 8;
        private const int SparkPool = 40;
        internal const float PopupSeconds = 0.85f;
        internal const float PopupRise = 46f;
        private static readonly Color RecoveryGlowColor = new Color(0.56f, 0.84f, 0.81f, 1f); // ティールの明るい色 (#8FD6CF)
        private static readonly Color DropGlowColor = new Color(1f, 0.86f, 0.45f, 1f);

        private sealed class Popup
        {
            public TextMeshProUGUI Text;
            public float Age = -1f;      // -1 = 使っていない
            public Vector2 From;
            public float Scale = 1f;
            public Color Color;
        }

        private sealed class Glow
        {
            public Image Image;
            public float Age = -1f;
            public float Duration;
            public float Strength;       // 最大の不透明度
            public Color Color;
        }

        /// <summary>バーストの粒1つ (星形の Image)。</summary>
        private sealed class Spark
        {
            public Image Image;
            public float Age = -1f;
            public float Duration;
            public Vector2 From;
            public Vector2 Dir;          // 飛ぶ向き (長さ1)
            public float Distance;       // 飛ぶ距離
            public float Size;
            public float Spin;           // 回る角度 (度。寿命の間に)
            public float Angle0;
            public Color Color;
        }

        /// <summary>バースト1回の中身 (粒の数・色・飛ぶ距離・大きさ・長さ)。</summary>
        internal readonly struct BurstSpec
        {
            public readonly int Count;
            public readonly Color Color;
            public readonly float Distance;
            public readonly float Size;
            public readonly float Seconds;
            public BurstSpec(int count, Color color, float distance, float size, float seconds)
            {
                Count = count; Color = color; Distance = distance; Size = size; Seconds = seconds;
            }
        }

        private RectTransform _fxLayer;
        private readonly List<Popup> _popups = new List<Popup>();
        private readonly List<Glow> _glows = new List<Glow>();
        private readonly List<Spark> _sparks = new List<Spark>();
        private static readonly System.Random BurstRng = new System.Random();
        private static Sprite _sparkSprite;
        private Button _fxToggle;

        /// <summary>演出の設定 (既定は ON)。</summary>
        private static bool FxOn => CellFxEnabled;

        /// <summary>BuildUI から: 演出の層 (グリッドと同じ範囲で、グリッドより手前) と設定のボタン。</summary>
        private void BuildFxLayer(Transform center, RectTransform gridArea)
        {
            CellFxEnabled = PlayerPrefs.GetInt(FxPrefKey, 1) != 0;
            var go = new GameObject("FxLayer", typeof(RectTransform));
            go.transform.SetParent(center, false);
            _fxLayer = (RectTransform)go.transform;
            SetAnchors(_fxLayer, gridArea.anchorMin, gridArea.anchorMax, Vector2.zero, Vector2.zero);
            // Graphic を持たないのでタップを横取りしない (中の部品も raycastTarget = false)

            _fxToggle = MakeButton(center, "", CellColor, ToggleFx, 14, 30);
            var rt = (RectTransform)_fxToggle.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.sizeDelta = new Vector2(88f, 30f);
            rt.anchoredPosition = new Vector2(-8f, -8f);
            RefreshFxToggle();
        }

        private void ToggleFx() => SetFxEnabled(!CellFxEnabled);

        /// <summary>演出の ON/OFF を変えて保存する (中央パネルのボタン・設定パネル共通。どちらの表示も合わせる)。</summary>
        private void SetFxEnabled(bool on)
        {
            CellFxEnabled = on;
            PlayerPrefs.SetInt(FxPrefKey, on ? 1 : 0);
            PlayerPrefs.Save();
            if (!on) ClearFx();
            RefreshFxToggle();
            RefreshSettingsPanel();
        }

        private void RefreshFxToggle()
        {
            if (_fxToggle == null) return;
            var label = _fxToggle.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null) label.text = CellFxEnabled ? "演出 ON" : "演出 OFF";
            ((Image)_fxToggle.targetGraphic).color = CellFxEnabled ? CellColor : new Color(0.14f, 0.18f, 0.22f);
        }

        // ---------------- 浮かぶ数字 ----------------

        /// <summary>
        /// コンボの段 (0..3) と色・大きさ。倍率 x1.0〜x1.3 未満 / x1.3〜1.7 未満 / x1.7〜2.0 未満 / x2.0 (最大)。
        /// 段が上がるほど暖かい色で大きくなる。
        /// </summary>
        internal static int ComboTier(double comboMultiplier)
            => comboMultiplier >= 2.0 - 1e-9 ? 3 : comboMultiplier >= 1.7 ? 2 : comboMultiplier >= 1.3 ? 1 : 0;

        private static readonly Color[] TierColors =
        {
            new Color(0.95f, 0.93f, 0.86f), // クリーム
            new Color(0.56f, 0.84f, 0.81f), // ティール
            new Color(0.95f, 0.66f, 0.36f), // オレンジ
            new Color(1f, 0.86f, 0.35f),    // 金
        };
        private static readonly float[] TierScale = { 1f, 1.08f, 1.18f, 1.3f };

        /// <summary>鉱脈のタップの数字 (例: 「+12」、クリティカルは「+120!」)。星のかけらは別に「★+1」。</summary>
        internal static string TapPopupText(TapResult tap)
            => "+" + NumFormat.Jp(tap.Amount) + (tap.IsCritical ? "!" : "");

        private void PopTap(int cell, TapResult tap)
        {
            if (!FxOn) return;
            int tier = ComboTier(tap.ComboMultiplier);
            // 粒を先に出す (数字は後から出して手前に重ねる)
            SpawnBurst(cell, TapBurst(tier, tap.IsCritical));
            if (tap.GotStarFragment) SpawnBurst(cell, StarBurst());
            var color = tap.IsCritical ? new Color(1f, 0.48f, 0.30f) : TierColors[tier];
            float scale = TierScale[tier] * (tap.IsCritical ? 1.25f : 1f);
            SpawnPopup(cell, TapPopupText(tap), color, scale, 0f);
            if (tap.GotStarFragment) SpawnPopup(cell, "★+1", new Color(1f, 0.92f, 0.55f), 1.1f, 22f);
        }

        /// <summary>設備のタップ: 手伝いを始めたら「≫ x2」、整備で満タンにしたら「整備 満タン」。</summary>
        private void PopFacilityTap(GameState s, int cell, bool helped, bool maintained)
        {
            if (!FxOn) return;
            float y = 0f;
            if (helped && s.Facilities.TryGetValue(cell, out var f))
            {
                double mult = FactorySim.HelpMultiplier(s, f);
                int tier = ComboTier(TapSystem.ComboMultiplier(s));
                SpawnPopup(cell, $"{Glyph.Help} x{mult:0.#}", TierColors[tier], TierScale[tier], y);
                y += 22f;
            }
            if (maintained) SpawnPopup(cell, "整備 満タン", new Color(0.72f, 0.95f, 0.72f), 0.85f, y);
        }

        private void SpawnPopup(int cell, string text, Color color, float scale, float yOffset)
        {
            if (_fxLayer == null || !_cells.TryGetValue(cell, out var view)) return;
            if (_popups.Count < PopupPool && !_popups.Exists(x => x.Age < 0f))
            {
                var t = MakeText(_fxLayer, "", 24, TextAlignmentOptions.Center);
                t.raycastTarget = false;
                t.fontStyle = FontStyles.Bold;
                t.outlineWidth = 0.22f;
                t.outlineColor = new Color32(0x1d, 0x2b, 0x33, 0xff);
                t.textWrappingMode = TextWrappingModes.NoWrap;
                var rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(200f, 40f);
                _popups.Add(new Popup { Text = t });
            }
            var p = _popups[PickSlot(_popups.ConvertAll(x => x.Age))];
            p.Text.text = text;
            p.Color = color;
            p.Scale = scale;
            p.Age = 0f;
            p.From = CellCenterInLayer(view) + new Vector2(0f, yOffset);
            p.Text.gameObject.SetActive(true);
            p.Text.transform.SetAsLastSibling();
            ApplyPopup(p);
        }

        /// <summary>使い回す部品を選ぶ: 空き (Age &lt; 0) の最初、無ければ一番古い (Age が最大) もの。</summary>
        internal static int PickSlot(IReadOnlyList<float> ages)
        {
            int oldest = 0;
            for (int i = 0; i < ages.Count; i++)
            {
                if (ages[i] < 0f) return i;
                if (ages[i] > ages[oldest]) oldest = i;
            }
            return oldest;
        }

        /// <summary>経過の割合 k (0..1) から、浮き上がり・不透明度・拡大 (出だしだけ少し大きく)。</summary>
        internal static (float rise, float alpha, float scale) PopupCurve(float k)
        {
            k = Mathf.Clamp01(k);
            float rise = PopupRise * (1f - (1f - k) * (1f - k));     // だんだん遅く
            float alpha = k < 0.5f ? 1f : 1f - (k - 0.5f) / 0.5f;    // 後半で消える
            float pop = k < 0.12f ? 1.25f - 0.25f * (k / 0.12f) : 1f; // 出た瞬間だけ少し大きい
            return (rise, alpha, pop);
        }

        private static void ApplyPopup(Popup p)
        {
            var (rise, alpha, pop) = PopupCurve(p.Age / PopupSeconds);
            p.Text.rectTransform.anchoredPosition = p.From + new Vector2(0f, rise);
            float sc = p.Scale * pop;
            p.Text.rectTransform.localScale = new Vector3(sc, sc, 1f);
            p.Text.color = new Color(p.Color.r, p.Color.g, p.Color.b, alpha);
        }

        // ---------------- バースト (星の粒) ----------------

        /// <summary>段ごとの粒の色 (段が上がるほど暖色: 白っぽい水色 → 薄い黄 → オレンジ → 濃いオレンジ)。</summary>
        private static readonly Color[] BurstColors =
        {
            new Color(0.80f, 0.94f, 0.98f),
            new Color(1f, 0.92f, 0.62f),
            new Color(1f, 0.74f, 0.38f),
            new Color(1f, 0.58f, 0.28f),
        };
        private static readonly Color CriticalBurstColor = new Color(1f, 0.48f, 0.30f);
        private static readonly Color StarBurstColor = new Color(1f, 0.86f, 0.35f);

        /// <summary>
        /// 鉱脈のタップのバースト。粒は段 0..3 で 4 / 5 / 5 / 6 個、段が上がるほど遠く・大きく・暖色に。
        /// クリティカルは6個で一回り大きく遠くまで (色は数字の「+120!」と同じ赤みのオレンジ)。
        /// </summary>
        internal static BurstSpec TapBurst(int tier, bool critical)
        {
            tier = Math.Max(0, Math.Min(BurstColors.Length - 1, tier));
            if (critical) return new BurstSpec(6, CriticalBurstColor, 58f, 19f, 0.58f);
            int[] counts = { 4, 5, 5, 6 };
            return new BurstSpec(counts[tier], BurstColors[tier], 30f + 6f * tier, 12f + 2f * tier, 0.45f + 0.03f * tier);
        }

        /// <summary>星のかけらを見つけたときの金色のバースト (粒が多く、大きく、長く)。</summary>
        internal static BurstSpec StarBurst() => new BurstSpec(8, StarBurstColor, 64f, 21f, 0.75f);

        /// <summary>i 番目の粒の向き (ラジアン)。全体を offset だけ回し、ほぼ等間隔に散らす。</summary>
        internal static float BurstAngle(int i, int count, float offset)
            => offset + (float)(2 * Math.PI) * i / Math.Max(1, count);

        /// <summary>経過の割合 k (0..1) から、飛んだ割合 (勢いよく出て止まる)・不透明度 (後半で消える)・大きさの倍率 (縮む)。</summary>
        internal static (float travel, float alpha, float scale) SparkCurve(float k)
        {
            k = Math.Max(0f, Math.Min(1f, k));
            float travel = 1f - (1f - k) * (1f - k) * (1f - k);
            float alpha = k < 0.55f ? 1f : 1f - (k - 0.55f) / 0.45f;
            float scale = 1f - 0.55f * k;
            return (travel, alpha, scale);
        }

        private void SpawnBurst(int cell, BurstSpec spec)
        {
            if (_fxLayer == null || !_cells.TryGetValue(cell, out var view)) return;
            Vector2 from = CellCenterInLayer(view);
            float offset = (float)(BurstRng.NextDouble() * 2 * Math.PI);
            for (int i = 0; i < spec.Count; i++)
            {
                if (_sparks.Count < SparkPool && !_sparks.Exists(x => x.Age < 0f))
                {
                    var img = MakeImage(_fxLayer, "Spark", SparkSprite(), new Color(1f, 1f, 1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), preserveAspect: false);
                    _sparks.Add(new Spark { Image = img });
                }
                var p = _sparks[PickSlot(_sparks.ConvertAll(x => x.Age))];
                float jitter = (float)(BurstRng.NextDouble() - 0.5) * 0.5f;      // 向きを少しばらす (±0.25 rad)
                float angle = BurstAngle(i, spec.Count, offset) + jitter;
                p.Dir = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
                p.Distance = spec.Distance * (0.8f + 0.4f * (float)BurstRng.NextDouble());
                p.Size = spec.Size * (0.85f + 0.3f * (float)BurstRng.NextDouble());
                p.Duration = spec.Seconds;
                p.Spin = (BurstRng.NextDouble() < 0.5 ? -1f : 1f) * (90f + 90f * (float)BurstRng.NextDouble());
                p.Angle0 = (float)(BurstRng.NextDouble() * 90.0);
                p.Color = spec.Color;
                p.From = from;
                p.Age = 0f;
                p.Image.gameObject.SetActive(true);
                p.Image.transform.SetAsLastSibling();
                ApplySpark(p);
            }
        }

        private static void ApplySpark(Spark p)
        {
            var (travel, alpha, scale) = SparkCurve(p.Age / p.Duration);
            var rt = p.Image.rectTransform;
            rt.anchoredPosition = p.From + p.Dir * (p.Distance * travel);
            float size = p.Size * scale;
            rt.sizeDelta = new Vector2(size, size);
            rt.localRotation = Quaternion.Euler(0f, 0f, p.Angle0 + p.Spin * (p.Age / p.Duration));
            p.Image.color = new Color(p.Color.r, p.Color.g, p.Color.b, alpha);
        }

        /// <summary>星の粒の形の濃さ (x, y は -1..1)。4本のとがった光と、真ん中の丸い芯。</summary>
        internal static float SparkAlpha(float x, float y)
        {
            float ax = Math.Abs(x), ay = Math.Abs(y);
            // (√|x| + √|y|)² ≤ 1 が4方向にとがった星 (アステロイド)
            float s = (float)(Math.Sqrt(ax) + Math.Sqrt(ay));
            float star = Math.Max(0f, Math.Min(1f, (1f - s * s) * 2.2f));
            float core = Math.Max(0f, Math.Min(1f, 1f - (float)Math.Sqrt(ax * ax + ay * ay) * 2.6f));
            return Math.Max(star, core);
        }

        /// <summary>星の粒 (白。Image.color で色を付ける)。コードで1回だけ作る。</summary>
        private static Sprite SparkSprite()
        {
            if (_sparkSprite != null) return _sparkSprite;
            const int size = 32;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float a = SparkAlpha((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Math.Round(a * 255f));
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Spark"
            };
            tex.SetPixels32(px);
            tex.Apply();
            _sparkSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _sparkSprite;
        }

        // ---------------- マスの光 ----------------

        /// <summary>ライン復旧の光 (弱め・短め)。</summary>
        private void GlowRecovery(int cell) => GlowCell(cell, RecoveryGlowColor, 0.45f, 0.7f);

        /// <summary>装飾品のドロップ・ブーストの発動の光 (強め・長め)。</summary>
        private void GlowStrong(int cell, Color color) => GlowCell(cell, color, 0.8f, 1.2f);

        private void GlowCell(int cell, Color color, float strength, float seconds)
        {
            if (!FxOn || _fxLayer == null || !_cells.TryGetValue(cell, out var view)) return;
            if (_glows.Count < GlowPool && !_glows.Exists(x => x.Age < 0f))
            {
                var img = MakeImage(_fxLayer, "CellGlow", SoftGlow(), new Color(1f, 1f, 1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), preserveAspect: false);
                _glows.Add(new Glow { Image = img });
            }
            var g = _glows[PickSlot(_glows.ConvertAll(x => x.Age))];
            var cellRt = (RectTransform)view.Button.transform;
            float size = Mathf.Max(cellRt.rect.width, cellRt.rect.height) * 1.6f;
            g.Image.rectTransform.sizeDelta = new Vector2(size, size);
            g.Image.rectTransform.anchoredPosition = CellCenterInLayer(view);
            g.Color = color;
            g.Strength = strength;
            g.Duration = seconds;
            g.Age = 0f;
            g.Image.gameObject.SetActive(true);
            g.Image.transform.SetAsFirstSibling(); // 数字より奥
            ApplyGlow(g);
        }

        /// <summary>光の明るさの山: 素早く明るくなり、ゆっくり消える。</summary>
        internal static float GlowCurve(float k)
        {
            k = Mathf.Clamp01(k);
            return k < 0.15f ? k / 0.15f : 1f - (k - 0.15f) / 0.85f;
        }

        private static void ApplyGlow(Glow g)
        {
            float a = g.Strength * GlowCurve(g.Age / g.Duration);
            g.Image.color = new Color(g.Color.r, g.Color.g, g.Color.b, a);
            float sc = 0.85f + 0.2f * Mathf.Clamp01(g.Age / g.Duration);
            g.Image.rectTransform.localScale = new Vector3(sc, sc, 1f);
        }

        /// <summary>マスの中心を演出の層の座標で (層とグリッドは同じ範囲・同じ中心)。</summary>
        private Vector2 CellCenterInLayer(CellView view)
        {
            var cellRt = (RectTransform)view.Button.transform;
            Vector3 world = cellRt.TransformPoint(cellRt.rect.center);
            return _fxLayer.InverseTransformPoint(world);
        }

        // ---------------- 毎フレーム ----------------

        private void AnimateJuice()
        {
            if (_popups.Count == 0 && _glows.Count == 0 && _sparks.Count == 0) return;
            float dt = Time.deltaTime;
            foreach (var p in _popups)
            {
                if (p.Age < 0f) continue;
                p.Age += dt;
                if (p.Age >= PopupSeconds) { p.Age = -1f; p.Text.gameObject.SetActive(false); continue; }
                ApplyPopup(p);
            }
            foreach (var g in _glows)
            {
                if (g.Age < 0f) continue;
                g.Age += dt;
                if (g.Age >= g.Duration) { g.Age = -1f; g.Image.gameObject.SetActive(false); continue; }
                ApplyGlow(g);
            }
            foreach (var p in _sparks)
            {
                if (p.Age < 0f) continue;
                p.Age += dt;
                if (p.Age >= p.Duration) { p.Age = -1f; p.Image.gameObject.SetActive(false); continue; }
                ApplySpark(p);
            }
        }

        private void ClearFx()
        {
            foreach (var p in _popups) { p.Age = -1f; p.Text.gameObject.SetActive(false); }
            foreach (var g in _glows) { g.Age = -1f; g.Image.gameObject.SetActive(false); }
            foreach (var p in _sparks) { p.Age = -1f; p.Image.gameObject.SetActive(false); }
        }
    }
}
