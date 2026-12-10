using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 収取場所とベルト輸送の画面 (UI 修正 第3弾。GameUI の続き)。判定・数値は Core (Collection / Belts)。
    /// - 精錬・加工・組立のマスの右上に「たまっている数」のバッジ。上限 (Collection.Cap) に達したら
    ///   オレンジの「満杯」になり、マスの文字も「満杯 タップで受取」に変わる (設備は止まっている)
    /// - たまっている設備のマスをタップすると全部受け取る (チャリンの音 + 「+123」の数字)。
    ///   受け取ったタップでは手伝い・整備も今まで通り発動する
    /// - ベルト輸送を解放すると、パレットに「ベルト」が出る (採掘場以外のステージに置ける)。
    ///   ステージの外周につながったベルトの帯 = 搬出口。そのベルトに上下左右で隣り合う設備は、作った物が自動で在庫に入る。
    ///   つながったベルトはティール、外周に届いていないベルトは灰色 + 「未接続」
    /// </summary>
    public sealed partial class GameUI
    {
        private static readonly Color StockBadgeColor = new Color(0.10f, 0.16f, 0.20f, 0.92f);
        private static readonly Color StockFullColor = new Color(0.94f, 0.50f, 0.22f, 1f);
        private static readonly Color BeltOnColor = new Color(0.18f, 0.52f, 0.55f, 1f);
        private static readonly Color BeltOffColor = new Color(0.30f, 0.33f, 0.36f, 1f);
        private const string StockFullFrameName = "StockFullFrame";

        /// <summary>RebuildGrid から: 収取場所のある設備のマスに、たまっている数のバッジを作る。</summary>
        private void SetupStockBadge(GameState s, int cell, CellView view)
        {
            if (!s.Facilities.TryGetValue(cell, out var fac) || !Collection.UsesStock(fac.Kind) || !fac.Recipe.HasValue) return;
            var pill = MakeImage(view.Button.transform, "StockBadge", UiSkin.Rounded(8), StockBadgeColor,
                new Vector2(0.50f, 0.72f), new Vector2(0.99f, 0.99f), preserveAspect: false);
            pill.type = Image.Type.Sliced;
            pill.raycastTarget = false; // タップはマスのボタンが受ける (バッジで押せない所を作らない)
            view.StockBadge = pill.gameObject;
            view.StockText = MakeText(pill.transform, "", 15, TextAlignmentOptions.Center);
            view.StockText.raycastTarget = false;
            view.StockText.fontStyle = FontStyles.Bold;
            view.StockText.enableAutoSizing = true;
            view.StockText.fontSizeMin = 8;
            view.StockText.fontSizeMax = 15;
            view.StockText.textWrappingMode = TextWrappingModes.NoWrap;
            SetAnchors((RectTransform)view.StockText.transform, Vector2.zero, Vector2.one, new Vector2(3, 1), new Vector2(-3, -1));
            view.StockBadge.SetActive(false);
        }

        /// <summary>UpdateCell の続き: たまっている数・満杯の印、ベルトのつながり。</summary>
        private void UpdateCollectionCell(GameState s, int cell, CellView v, float pulse)
        {
            if (!s.Facilities.TryGetValue(cell, out var fac)) return;
            if (fac.Kind == FacilityKind.Belt)
            {
                // 下地の色と文字は UpdateCell (つながっていればティール、外周に届いていなければ灰色 + 未接続)
                bool on = Belts.IsBeltConnected(s, cell);
                if (v.Icon != null) v.Icon.color = on ? Color.white : new Color(1f, 1f, 1f, 0.5f);
                return;
            }
            if (v.StockBadge == null) return;
            int count = (int)Math.Floor(fac.Stock + 1e-9);
            bool full = Collection.IsFull(s, fac);
            bool show = count > 0;
            if (v.StockBadge.activeSelf != show) v.StockBadge.SetActive(show);
            if (show)
            {
                string t = full ? $"満 {NumFormat.Jp(count)}" : NumFormat.Jp(count);
                if (v.StockText.text != t) v.StockText.text = t;
                var img = v.StockBadge.GetComponent<Image>();
                if (img != null) img.color = full ? StockFullColor : StockBadgeColor;
                v.StockText.color = full ? new Color(0.15f, 0.10f, 0.06f) : Color.white;
                v.StockBadge.transform.SetAsLastSibling();
            }
            // 満杯で止まっている設備: オレンジの枠を脈動させる (「止まっている・タップで受け取れる」が遠目に分かるように)
            UiSkin.SetFrame(v.Button, StockFullFrameName, StockFullColor, full, 10, 3, inset: 1f);
            if (full)
            {
                var frame = v.Button.transform.Find(StockFullFrameName);
                var img = frame != null ? frame.GetComponent<Image>() : null;
                if (img != null) img.color = new Color(StockFullColor.r, StockFullColor.g, StockFullColor.b, 0.45f + 0.55f * pulse);
            }
        }

        /// <summary>
        /// マスのタップで、その設備にたまった物を全部受け取る (音と数字)。受け取ったら true。
        /// 受け取った数は「+123」(製品が複数あるときは資源名付き) で出す。
        /// </summary>
        private bool CollectStockAt(GameState s, int cell, bool quiet = false)
        {
            if (!s.Facilities.TryGetValue(cell, out var fac) || !fac.Recipe.HasValue) return false;
            var res = fac.Recipe.Value;
            double got = Collection.Collect(s, cell);
            if (got <= 0) return false;
            if (!quiet)
            {
                Sound(Sfx.Collect);
                string text = $"+{NumFormat.Jp(Math.Floor(got + 1e-9))} {ResourceCatalog.All[res].Name}";
                if (FxOn)
                {
                    SpawnPopup(cell, text, new Color(1f, 0.86f, 0.45f), 1.1f, 26f);
                    SpawnBurst(cell, TapBurst(false));
                }
                else ShowBanner($"受け取った: {text}", 1.5f);
            }
            if (_cells.TryGetValue(cell, out var view)) UpdateCollectionCell(s, cell, view, 0f);
            return true;
        }

        /// <summary>選んだ設備の情報の後ろに足す「たまっている数 / 上限」(収取場所のある設備だけ)。</summary>
        private static string StockInfoText(GameState s, int cell, PlacedFacility fac)
        {
            if (!Collection.UsesStock(fac.Kind) || !fac.Recipe.HasValue) return "";
            if (s.BeltTransport && Belts.IsConnected(s, cell)) return "  /  ベルトで自動搬出中";
            double cap = Collection.Cap(s, fac);
            string head = Collection.IsFull(s, fac) ? $"{Glyph.Warn}満杯で停止中" : "収取場所";
            return $"  /  {head} {NumFormat.Jp(Math.Floor(fac.Stock + 1e-9))}/{NumFormat.Jp(cap)} (タップで受け取る)";
        }

        /// <summary>ベルトを選んだときの一言。</summary>
        private static string BeltInfoText(GameState s, int cell)
        {
            bool on = Belts.IsBeltConnected(s, cell);
            return on
                ? "ベルト (搬出中): 上下左右に隣り合う設備の生産物を自動で在庫へ運ぶ"
                : $"ベルト ({Glyph.Warn}未接続): ステージの外周 (いちばん外のマス) までベルトをつなぐと搬出が始まる";
        }

        /// <summary>パレットの「ベルト」ボタンは解放してからだけ出す (0.25 秒ごと)。</summary>
        private void RefreshBeltPalette(GameState s)
        {
            if (!_paletteButtons.TryGetValue(FacilityKind.Belt, out var btn) || btn == null) return;
            bool show = s.BeltTransport;
            if (btn.gameObject.activeSelf != show) btn.gameObject.SetActive(show);
            if (!show && _paletteKind == FacilityKind.Belt)
            {
                _paletteKind = Board.KindFor(_stage);
                RefreshSelectionVisuals();
            }
        }

        /// <summary>アップグレードの行: 「ベルト輸送」の解放 (部品の累計生産が条件。解放後は1行の説明だけ)。</summary>
        private void AddBeltUpgradeRow(GameState s)
        {
            if (s.BeltTransport)
            {
                AddUpgradeRow("ベルト輸送: 解放済み — パレットの「ベルト」を精錬・加工・組立のステージに置き、外周までつなぐ", "済", false, () => { });
                return;
            }
            bool partsOk = s.TotalPartsProduced >= Belts.RequiredParts;
            string cond = partsOk ? "" : $" (部品の累計生産 {NumFormat.Jp(s.TotalPartsProduced)}/{NumFormat.Jp(Belts.RequiredParts)} で解放できる)";
            AddUpgradeRow($"ベルト輸送 — 外周につないだベルトの隣の設備は、作った物が自動で在庫に入る (タップで受け取らなくてよい){cond}",
                $"{NumFormat.Jp(Belts.UnlockCost)} Cr", partsOk && s.Credits >= Belts.UnlockCost,
                () =>
                {
                    if (!Belts.TryUnlock(s)) return;
                    ShowBanner($"{Glyph.Sparkle} ベルト輸送を解放した！ パレットの「ベルト」を外周までつなごう", 3f, important: true);
                    RefreshBeltPalette(s);
                });
        }
    }
}
