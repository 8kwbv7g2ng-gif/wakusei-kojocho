using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// マスの稼働アニメーション (グラフィック第2弾)。GameUI の続き (partial)。
    /// - 精錬炉: 炉の口がほんのり明滅する (稼働率で明るさと速さが変わる)
    /// - 採掘機: 本体が小刻みに上下する (稼働率で速さが変わる)
    /// - 出荷ポート (採掘場の中央に固定): 1個出荷するたびに小さな光が広がって消える
    /// フェーズ2でベルトは廃止 (粒の流れのアニメも撤去)。
    ///
    /// 決まり:
    /// - 見た目だけ。GameState は読むだけで書き換えない (稼働率・出荷数を見るだけ)。
    /// - 止まっている設備 (稼働率が StopUtilization 未満) は動かさない。
    /// - 1マスのアニメは RectTransform の位置・回転・拡大と Image の色だけ (レイアウトの再計算や生成をしない)。
    /// - アイコン表示のマスだけ (Use Icons を外した従来表示では何もしない)。
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>これ未満の稼働率の設備は止まっているとみなし、動かさない。</summary>
        internal const float StopUtilization = 0.05f;
        /// <summary>ポートの光の長さ (秒)。</summary>
        internal const float PortFlashSeconds = 0.45f;

        private enum CellFxKind { Smelter, Miner, Port }

        private sealed class CellFx
        {
            public int Cell;
            public CellFxKind Kind;
            public float Phase;          // マスごとにずらす (全部が同時に動かないように)
            public float Speed;          // 0 = 止まっている。0.25 秒ごとに稼働率から決め直す
            public RectTransform Root;   // 採掘機のアイコン
            public Image Glow;           // 精錬炉の炉の口 / ポートの光
            public Vector2 IconBase;     // 採掘機のアイコンの元の位置
            public float FlashLeft;      // ポートの光の残り (秒)
            public double ShipCarry;     // ポートの出荷の端数 (1 を超えたら光らせる)
        }

        private readonly List<CellFx> _cellFx = new List<CellFx>();
        private double _fxShippedSeen = -1;
        private static Sprite _softGlow;

        /// <summary>演出全体のスイッチ (演出の設定。既定は ON)。</summary>
        internal static bool CellFxEnabled = true;

        /// <summary>中心が明るく外へ消えていく丸 (光の表現用)。コードで1回だけ作る。</summary>
        private static Sprite SoftGlow()
        {
            if (_softGlow != null) return _softGlow;
            const int size = 64;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * a * 255f));
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "SoftGlow"
            };
            tex.SetPixels32(px);
            tex.Apply();
            _softGlow = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _softGlow;
        }

        /// <summary>マスを作るときに呼ぶ (RebuildGrid)。アニメの部品を足して一覧に積む。</summary>
        private void SetupCellFx(GameState s, int cell, CellView view)
        {
            if (!view.IconMode || view.Icon == null) return;
            FacilityKind kind;
            if (cell == Board.PortCell) kind = FacilityKind.Port; // 中央の固定ポート (設備ではないが光らせる)
            else if (s.Facilities.TryGetValue(cell, out var fac)) kind = fac.Kind;
            else return;
            var root = view.Button.transform;
            int iconIndex = view.Icon.transform.GetSiblingIndex();
            var fx = new CellFx { Cell = cell, Phase = (cell * 0.618f) % 1f };
            switch (kind)
            {
                case FacilityKind.Smelter:
                    fx.Kind = CellFxKind.Smelter;
                    fx.Glow = MakeImage(root, "FurnaceGlow", SoftGlow(), new Color(1f, 0.62f, 0.25f, 0f),
                        new Vector2(0.30f, 0.30f), new Vector2(0.70f, 0.72f), preserveAspect: false);
                    fx.Glow.transform.SetSiblingIndex(iconIndex + 1);
                    break;
                case FacilityKind.Miner:
                    fx.Kind = CellFxKind.Miner;
                    fx.Root = view.Icon.rectTransform;
                    fx.IconBase = fx.Root.anchoredPosition;
                    break;
                case FacilityKind.Port:
                    fx.Kind = CellFxKind.Port;
                    fx.Glow = MakeImage(root, "ShipFlash", SoftGlow(), new Color(0.75f, 0.98f, 0.95f, 0f),
                        new Vector2(0.05f, 0.25f), new Vector2(0.95f, 1.0f), preserveAspect: false);
                    fx.Glow.transform.SetSiblingIndex(iconIndex + 1);
                    break;
                default:
                    return; // 加工機・組立機は今回は動かさない
            }
            _cellFx.Add(fx);
        }

        /// <summary>
        /// 稼働率からアニメの速さ (0 = 止める)。止まっている設備は 0、動いていれば 0.35〜1 (稼働率に比例。下限は
        /// 少しでも動いていると分かるように)。
        /// </summary>
        internal static float FxSpeed(double utilization)
        {
            if (utilization < StopUtilization) return 0f;
            return Mathf.Lerp(0.35f, 1f, Mathf.Clamp01((float)utilization));
        }

        /// <summary>0.25 秒ごと (RefreshCellLabels の後): 稼働率からアニメの速さを決め直す。</summary>
        private void RefreshCellFxSpeeds(GameState s)
        {
            if (_cellFx.Count == 0) return;
            foreach (var fx in _cellFx)
            {
                if (fx.Kind == CellFxKind.Port) { fx.Speed = 1f; continue; }
                fx.Speed = s.Facilities.TryGetValue(fx.Cell, out var f) ? FxSpeed(f.Utilization) : 0f;
            }
        }

        /// <summary>
        /// ポートの光: 前回からの出荷数を積み、1個ぶん溜まるごとにポートを光らせる
        /// (フェーズ2でポートは中央の1つだけ。表示中のステージに無ければ光らない)。
        /// </summary>
        internal static int FlashesFor(ref double carry, double shippedShare)
        {
            carry += System.Math.Max(0, shippedShare);
            int n = (int)System.Math.Floor(carry);
            carry -= n;
            return n;
        }

        /// <summary>毎フレーム: 位置・回転・拡大・色だけを動かす。</summary>
        private void AnimateCellFx(GameState s)
        {
            if (_cellFx.Count == 0) return;
            float dt = Time.deltaTime, t = Time.time;
            bool on = CellFxEnabled;

            // 出荷数の差分 (脱出で 0 に戻ったら基準を取り直す)
            double shipped = s.TotalShippedProducts;
            double delta = _fxShippedSeen < 0 || shipped < _fxShippedSeen ? 0 : shipped - _fxShippedSeen;
            _fxShippedSeen = shipped;
            int ports = 0;
            foreach (var fx in _cellFx) if (fx.Kind == CellFxKind.Port && fx.Speed > 0) ports++;

            foreach (var fx in _cellFx)
            {
                float speed = on ? fx.Speed : 0f;
                switch (fx.Kind)
                {
                    case CellFxKind.Smelter:
                    {
                        float a = speed > 0 ? speed * (0.22f + 0.14f * Mathf.Sin((t * (1.5f + 2f * speed) + fx.Phase * 6.28f))) : 0f;
                        var c = fx.Glow.color;
                        if (!Mathf.Approximately(c.a, a)) fx.Glow.color = new Color(c.r, c.g, c.b, a);
                        break;
                    }
                    case CellFxKind.Miner:
                    {
                        // 掘る動き: 下へ押し込んで戻る (振幅はマスの高さの 1.5%)
                        float amp = fx.Root.rect.height * 0.02f;
                        float y = speed > 0 ? -amp * Mathf.Abs(Mathf.Sin(t * (6f + 8f * speed) + fx.Phase * 6.28f)) : 0f;
                        fx.Root.anchoredPosition = fx.IconBase + new Vector2(0f, y);
                        break;
                    }
                    case CellFxKind.Port:
                    {
                        if (speed > 0 && ports > 0 && FlashesFor(ref fx.ShipCarry, delta / ports) > 0) fx.FlashLeft = PortFlashSeconds;
                        if (!on) fx.FlashLeft = 0;
                        fx.FlashLeft = Mathf.Max(0f, fx.FlashLeft - dt);
                        float k = fx.FlashLeft / PortFlashSeconds;           // 1 → 0
                        var c = fx.Glow.color;
                        float a = 0.55f * k;
                        if (!Mathf.Approximately(c.a, a)) fx.Glow.color = new Color(c.r, c.g, c.b, a);
                        float sc = 0.85f + 0.3f * (1f - k);
                        fx.Glow.rectTransform.localScale = new Vector3(sc, sc, 1f);
                        break;
                    }
                }
            }
        }
    }
}
