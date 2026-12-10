using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// チュートリアルの「次に操作すべき対象」の強調 (UI 修正 第2弾)。GameUI の続き (partial)。
    /// - 強調する対象はステップの定義側 (Core の TutorialDirector.Focus / Targets) で決める。ここはそれをボタン・マスに読み替えるだけ
    /// - 対象は操作する順に並んでいて、画面の状態でもう済んでいるもの (アップグレード画面を開いた・パレットで選んだ・
    ///   精錬のステージを見ている・鉱脈を選んだ) を飛ばし、最初の1つだけを光らせる。ステップが進めば強調も次へ移る
    /// - 演出 ON: 黄色の枠が脈打つ (明るさが周期的に変わる)。演出 OFF: 点滅しない静かな枠線だけ
    /// - 対象がたたんだカラムの中にあれば、そのカラムの帯を光らせる
    /// 以前はピッケルのボタン・鉱脈のマス・精錬のタブだけを個別に光らせていた (この仕組みにまとめた)。
    /// </summary>
    public sealed partial class GameUI
    {
        private const string TutorialFocusFrameName = TutorialVeinFrameName;
        /// <summary>吹き出しに出しているステップ (脱出の説明の割り込み中は EscapeReady。案内・チュートリアル後は null)。</summary>
        private TutorialStep? _tutorialShownStep;
        private readonly List<Component> _tutorialLit = new List<Component>();
        private readonly List<Component> _tutorialNext = new List<Component>();
        private readonly Dictionary<ResourceId, Button> _sellAllButtons = new Dictionary<ResourceId, Button>();
        /// <summary>チュートリアルで見える所へ動かしたツリーのノード (同じノードで何度も動かして、指のパンとぶつからないように)。</summary>
        private Button _treeRevealedFor;
        private Button _upgradeButton;

        /// <summary>毎フレーム: いまの対象を光らせ、前に光らせていた物の枠を消す。</summary>
        private void UpdateTutorialFocus(GameState s)
        {
            _tutorialNext.Clear();
            if (s != null && _tutorialShownStep.HasValue && !IsModalOpenExceptUpgrade())
            {
                foreach (var target in TutorialDirector.Targets(s, _tutorialShownStep.Value))
                {
                    if (IsTargetDone(s, target)) continue;
                    var c = ResolveTarget(s, target);
                    if (c != null) _tutorialNext.Add(c);
                    break; // 済んでいない最初の1つだけ
                }
            }
            foreach (var old in _tutorialLit)
                if (old != null && !_tutorialNext.Contains(old)) UiSkin.SetFrame(old, TutorialFocusFrameName, TutorialVeinColor, false);
            _tutorialLit.Clear();
            float pulse = FxOn ? 0.5f + 0.5f * Mathf.Sin(Time.time * 6f) : 1f; // 演出 OFF は点滅させない
            foreach (var c in _tutorialNext)
            {
                bool cell = c is Button b && _cellByObject.ContainsKey(b.gameObject);
                UiSkin.SetFrame(c, TutorialFocusFrameName, TutorialVeinColor, true, cell ? 10 : 12, 4, inset: 1f);
                var frame = c.transform.Find(TutorialFocusFrameName);
                var img = frame != null ? frame.GetComponent<Image>() : null;
                if (img != null) img.color = new Color(TutorialVeinColor.r, TutorialVeinColor.g, TutorialVeinColor.b, 0.35f + 0.65f * pulse);
                _tutorialLit.Add(c);
            }
        }

        /// <summary>アップグレード画面以外のパネル (装飾品・レポート・設定など) を開いている間は光らせない。</summary>
        private bool IsModalOpenExceptUpgrade() =>
            (_reportPanel != null && _reportPanel.activeSelf)
            || IsQuitDialogOpen() || IsOrnamentPanelOpen() || IsQuestPanelOpen() || IsSharedPanelOpen() || IsNamePanelOpen();

        /// <summary>画面の状態で、その対象の操作がもう済んでいるか (済んでいれば次の対象へ)。</summary>
        private bool IsTargetDone(GameState s, TutorialTarget target)
        {
            bool upgradeOpen = _upgradePanel != null && _upgradePanel.activeSelf;
            switch (target)
            {
                case TutorialTarget.UpgradeButton: return upgradeOpen;
                case TutorialTarget.PaletteMiner: return _buildMode && _paletteKind == FacilityKind.Miner;
                case TutorialTarget.PaletteSmelter: return _buildMode && _paletteKind == FacilityKind.Smelter;
                case TutorialTarget.StageTabSmelting: return _stage == Stage.Smelting;
                // 「鉱脈を選んでピッケル」: 鉱脈を選んだら次はピッケル (採掘機を置くステップでは選んでも済みにしない)
                case TutorialTarget.TutorialVein: return s.TutorialStep == TutorialStep.TapVein && PickaxeTarget(s) >= 0;
                default: return false;
            }
        }

        /// <summary>対象を光らせる部品 (ボタン・マス)。たたんだカラムの中なら帯。画面に無ければ null。</summary>
        private Component ResolveTarget(GameState s, TutorialTarget target)
        {
            switch (target)
            {
                case TutorialTarget.AckButton:
                    return _tutorialAckButton != null && _tutorialAckButton.gameObject.activeInHierarchy ? _tutorialAckButton : null;
                case TutorialTarget.SellButton:
                    if (_leftCollapsed) return _leftStrip;
                    return _sellAllButtons.TryGetValue(ResourceId.IronOre, out var sell) && sell != null && sell.gameObject.activeInHierarchy ? sell : null;
                case TutorialTarget.UpgradeButton:
                    return _rightCollapsed ? _rightStrip : _upgradeButton;
                case TutorialTarget.EscapeButton:
                    if (_rightCollapsed) return _rightStrip;
                    return _escapeButton != null && _escapeButton.gameObject.activeInHierarchy ? _escapeButton : null;
                case TutorialTarget.PickaxeUpgradeRow:
                case TutorialTarget.UnlockOreRow:
                    // アップグレード画面を開いていなければ、まず開くボタン
                    if (_upgradePanel == null || !_upgradePanel.activeSelf) return _rightCollapsed ? _rightStrip : _upgradeButton;
                {
                    // 第4弾: ツリーのノード (選んだら購入ボタン)。ノードが窓の外なら一度だけ見える所へ動かす
                    var b = TreeTargetButton(s, target);
                    if (b != null && b != _treeBuyButton && b != _treeTabButton && _treeRevealedFor != b)
                    {
                        _treeRevealedFor = b;
                        RevealTreeNode(b);
                    }
                    return b;
                }
                case TutorialTarget.PaletteMiner:
                    return _paletteButtons.TryGetValue(FacilityKind.Miner, out var pm) ? pm : null;
                case TutorialTarget.PaletteSmelter:
                    return _paletteButtons.TryGetValue(FacilityKind.Smelter, out var ps) ? ps : null;
                case TutorialTarget.StageTabSmelting:
                    return _stageTabs.TryGetValue(Stage.Smelting, out var tab) ? tab : null;
                case TutorialTarget.PickaxeButton:
                    return _pickaxeButton;
                case TutorialTarget.TutorialVein:
                    if (_stage != Stage.Mining) return _stageTabs.TryGetValue(Stage.Mining, out var mt) ? mt : null;
                    return CellButton(TutorialVeinCell(s));
                case TutorialTarget.EmptyCell:
                    foreach (int cell in Board.FreeCells(s, _stage))
                        if (!s.Veins.ContainsKey(cell) && cell != Board.PortCell) return CellButton(cell);
                    return null;
                case TutorialTarget.StockCell:
                {
                    // たまっている設備 (無ければ精錬炉) のマス。別のステージを見ていれば精錬のタブ
                    int best = -1;
                    double most = -1;
                    foreach (var kv in s.Facilities)
                    {
                        if (!Collection.UsesStock(kv.Value.Kind) || Board.StageOf(kv.Key) != Stage.Smelting) continue;
                        if (kv.Value.Stock > most) { most = kv.Value.Stock; best = kv.Key; }
                    }
                    if (best < 0) return null;
                    if (_stage != Stage.Smelting) return _stageTabs.TryGetValue(Stage.Smelting, out var st) ? st : null;
                    return CellButton(best);
                }
                case TutorialTarget.AnyFacility:
                    foreach (var kv in s.Facilities)
                        if (Board.StageOf(kv.Key) == _stage && kv.Value.MaintainedSecondsLeft <= 0) return CellButton(kv.Key);
                    return null;
                default:
                    return null;
            }
        }

        private Button CellButton(int cell)
            => cell >= 0 && _cells.TryGetValue(cell, out var v) && v.Button != null ? v.Button : null;
    }
}
