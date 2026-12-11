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
    /// 開拓ツリー画面 (Issue #77、Claude Design のモック Tools/design-mock-frontier)。チェーン画面の上に重ねるパネル
    /// (スキルツリー・設定と同じ枠: x96 y48、左右の余白 96 のまま広がる)。
    ///
    /// - 見出し: 「開拓ツリー」・脱出回数の札・所持の開拓データ (オレンジの線)・閉じる
    /// - 中: 「開拓本部」から3分類 (再出発 / 留守のあいだ / 生産と船) へ線。分類ごとにノードのカードを縦に並べる
    ///   (線は分類の目印。買う順番の縛りはない)。下に凡例
    /// - 右 (w440): 選んだノードの詳細。段 (今 → 買った後)・説明・効き目 (今 → 後)・「惑星をまたいで残る」・値段・購入後の所持・購入
    ///
    /// 入口はヘッダーの「開拓データ」ボタン。初めて開拓データを得るまでは鍵付きの「開拓ツリー 1回挑むと解放」(押すと説明だけ出す)。
    /// 買えるノードがあれば右上にオレンジの点。ノードはモックの旧7項目ではなく、新核向けに作り直したもの (LineFrontier)。
    /// </summary>
    public sealed partial class LineGame
    {
        private const float FrCardW = 360, FrCardH = 96, FrCardPitch = 122, FrColGap = 40, FrDetailW = 440;

        private GameObject _frPanel;
        private Button _frButton;
        private TextMeshProUGUI _frBtnLabel;
        private Image _frBtnIcon, _frBtnDot, _frBtnEdge;
        private string _frSel;
        private TextMeshProUGUI _frEscapes, _frData;
        private readonly Dictionary<string, FrCardView> _frCards = new Dictionary<string, FrCardView>();
        private readonly Dictionary<LineFrontierGroup, TextMeshProUGUI> _frGroupCounts = new Dictionary<LineFrontierGroup, TextMeshProUGUI>();
        private Image _frDIcon;
        private TextMeshProUGUI _frDGroup, _frDName, _frDLevel, _frDSummary, _frDEffLabel, _frDEffValue, _frDPrice, _frDAfter, _frDAfterLabel;
        private RectTransform _frDTicks;
        private string _frDTicksFor;
        private Button _frBuy;

        private sealed class FrCardView
        {
            public LineFrontierNode Node;
            public Image Fill, Edge, Select, Icon;
            public TextMeshProUGUI Name, Level, Price;
            public readonly List<Image> Ticks = new List<Image>();
        }

        private bool FrontierOpen => _frPanel != null && _frPanel.activeSelf;

        // ================= ヘッダーの入口 =================

        /// <summary>ヘッダーの右端の入口 (x, y は Right の中の左上)。</summary>
        private void BuildFrontierButton(RectTransform right, float x, float w)
        {
            _frButton = S.Button(right, "OpenFrontier", "", S.ButtonKind.Normal, 24, OpenFrontier, _font);
            var rt = (RectTransform)_frButton.transform;
            S.Place(rt, x, 2, w, 52);
            _frBtnEdge = S.Image(rt, "FrEdge", S.CutRing(8, 2), S.Teal);
            S.Stretch(_frBtnEdge.rectTransform);
            _frBtnEdge.raycastTarget = false;
            _frBtnIcon = S.Image(rt, "FrIcon", MaskSprite("fr-diamond", IconDiamond), S.Teal, false);
            S.Place(_frBtnIcon.rectTransform, 16, 14, 24, 24);
            _frBtnLabel = L(rt, "FrLabel", "", 24, S.Text, TextAlignmentOptions.Left);
            S.Stretch(_frBtnLabel.rectTransform, 48, 2, 12, 2);
            S.Fit(_frBtnLabel, 13);
            _frBtnLabel.raycastTarget = false;
            _frBtnDot = S.Image(rt, "FrDot", null, S.Orange);
            var drt = _frBtnDot.rectTransform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(1, 1);
            drt.anchoredPosition = new Vector2(6, 6);
            drt.sizeDelta = new Vector2(14, 14);
            _frBtnDot.raycastTarget = false;
            RefreshFrontierButton();
        }

        private void RefreshFrontierButton()
        {
            if (_frButton == null || _s == null) return;
            bool open = LineFrontier.Unlocked(_s);
            if (open)
            {
                _frBtnIcon.sprite = MaskSprite("fr-diamond", IconDiamond);
                _frBtnIcon.color = S.Teal;
                _frBtnEdge.color = S.Teal;
                _frBtnLabel.text = $"<size=72%><color=#9BB6B4>開拓データ</color></size> {Num(_s.Frontier)}";
            }
            else
            {
                _frBtnIcon.sprite = MaskSprite("fr-lock", IconLock);
                _frBtnIcon.color = S.Dim;
                _frBtnEdge.color = S.Line;
                _frBtnLabel.text = "<color=#5D7A7B>開拓ツリー <size=70%>1回挑むと解放</size></color>";
            }
            _frBtnDot.enabled = open && LineFrontier.AnyAffordable(_s);
        }

        private void OpenFrontier()
        {
            Sound(Sfx.Click);
            if (_s == null) return;
            if (!LineFrontier.Unlocked(_s))
            {
                Say("開拓ツリー (1回挑むと解放): 脱出するか酸素が切れると開拓データが手に入り、惑星をまたいで残る強化を買えるようになる");
                return;
            }
            ShowFrontier();
        }

        private void ShowFrontier()
        {
            if (_frPanel == null || !LineFrontier.Unlocked(_s)) return;
            if (_frSel == null || LineFrontier.Find(_frSel) == null)
            {
                // 最初は買えるノードのうち一番安いもの (無ければ先頭)
                double best = double.MaxValue;
                foreach (var n in LineFrontier.Nodes)
                {
                    double c = LineFrontier.NextCost(_s, n);
                    if (c >= 0 && c < best) { best = c; _frSel = n.Id; }
                }
                _frSel ??= LineFrontier.Nodes[0].Id;
            }
            if (_treePanel != null) _treePanel.SetActive(false);
            _frPanel.SetActive(true);
            _frPanel.transform.SetAsLastSibling();
            RefreshFrontier();
        }

        private void CloseFrontier()
        {
            if (_frPanel != null) _frPanel.SetActive(false);
        }

        private void OnFrontierBuy(string id)
        {
            var n = LineFrontier.Find(id);
            if (n == null) return;
            if (LineFrontier.TryBuy(_s, id))
            {
                Sound(Sfx.Purchase);
                Say($"{n.Name} を {LineFrontier.Level(_s, id)}/{n.MaxLevel}段にした。惑星をまたいで残る");
                Save();
            }
            else
            {
                Sound(Sfx.Fail);
                Say(LineFrontier.Maxed(_s, n) ? "これ以上は上げられない"
                    : $"開拓データが足りない (あと {Num(LineFrontier.NextCost(_s, n) - _s.Frontier)})");
            }
            Refresh();
        }

        // ================= パネル =================

        private void BuildFrontierPanel()
        {
            var scrim = S.Image(_root, "FrontierDim", null, S.Scrim);
            scrim.raycastTarget = true;
            S.Stretch(scrim.rectTransform);
            _frPanel = scrim.gameObject;
            var panel = S.Panel(scrim.transform, "FrontierPanel", new Color(8 / 255f, 22 / 255f, 30 / 255f, 0.97f), S.TealDeep, 18);
            S.Stretch(panel.rectTransform, TreePanelX, TreePanelY, TreePanelX, TreePanelY);
            panel.transform.Find("Corner").GetComponent<Image>().color = S.Orange;
            var t = panel.transform;

            // ---- 見出し ----
            var title = L(t, "Title", "開拓ツリー", 40, S.Text);
            S.Place(title.rectTransform, TreePad, TreePad, 220, 64);
            S.Fit(title, 24);
            var chip = S.Image(t, "Escapes", S.Cut(6), S.Cell);
            S.Place(chip.rectTransform, TreePad + 228, TreePad + 8, 140, 48);
            var chipEdge = S.Image(chip.transform, "Edge", S.CutRing(6, 1), S.Line);
            S.Stretch(chipEdge.rectTransform);
            _frEscapes = L(chip.transform, "Value", "", 24, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(_frEscapes.rectTransform, 8, 0, 8, 0);
            S.Fit(_frEscapes, 14);

            var data = S.Image(t, "Data", S.Cut(8), S.Cell);
            S.Place(data.rectTransform, TreePad + 388, TreePad + 4, 300, 56);
            var dedge = S.Image(data.transform, "Edge", S.CutRing(8, 2), S.Orange);
            S.Stretch(dedge.rectTransform);
            var dic = S.Image(data.transform, "Icon", MaskSprite("fr-diamond", IconDiamond), S.Teal, false);
            S.Place(dic.rectTransform, 18, 16, 24, 24);
            _frData = L(data.transform, "Value", "", 34, S.Text);
            S.Stretch(_frData.rectTransform, 52, 2, 12, 2);
            S.Fit(_frData, 18);

            var close = S.Button(t, "FrontierClose", "× 閉じる", S.ButtonKind.Normal, 26, () => { Sound(Sfx.Click); CloseFrontier(); }, _font);
            var clrt = (RectTransform)close.transform;
            clrt.anchorMin = clrt.anchorMax = clrt.pivot = new Vector2(1, 1);
            clrt.anchoredPosition = new Vector2(-TreePad, -(TreePad + 4));
            clrt.sizeDelta = new Vector2(200, 56);

            var sep = S.Image(t, "Sep", null, S.Line);
            var srt = sep.rectTransform;
            srt.anchorMin = new Vector2(0, 1);
            srt.anchorMax = new Vector2(1, 1);
            srt.offsetMin = new Vector2(TreePad, -(TreePad + 80));
            srt.offsetMax = new Vector2(-TreePad, -(TreePad + 79));

            float top = TreePad + 96;
            BuildFrontierBody(t, top);
            BuildFrontierDetail(t, top);
            _frPanel.SetActive(false);
        }

        private void BuildFrontierBody(Transform t, float top)
        {
            // ツリーの場所 (詳細の左。広い画面では真ん中に寄せる)
            var area = S.Rect(t, "FrontierBody");
            area.anchorMin = new Vector2(0, 0);
            area.anchorMax = new Vector2(1, 1);
            area.offsetMin = new Vector2(TreePad, TreePad);
            area.offsetMax = new Vector2(-(TreePad + FrDetailW + 24), -top);

            var vline = S.Image(t, "DetailSep", null, S.Line);
            var vrt = vline.rectTransform;
            vrt.anchorMin = new Vector2(1, 0);
            vrt.anchorMax = new Vector2(1, 1);
            vrt.offsetMin = new Vector2(-(TreePad + FrDetailW + 13), TreePad);
            vrt.offsetMax = new Vector2(-(TreePad + FrDetailW + 12), -top);

            float w = FrCardW * 3 + FrColGap * 2;
            var c = S.Rect(area, "Columns");
            c.anchorMin = c.anchorMax = new Vector2(0.5f, 1);
            c.pivot = new Vector2(0.5f, 1);
            c.anchoredPosition = Vector2.zero;
            c.sizeDelta = new Vector2(w, 720);

            // 開拓本部
            var hub = S.Image(c, "Hub", S.Cut(8), S.Cell);
            S.Place(hub.rectTransform, w / 2 - 210, 0, 420, 88);
            var hedge = S.Image(hub.transform, "Edge", S.CutRing(8, 2), S.Teal);
            S.Stretch(hedge.rectTransform);
            var hic = S.Image(hub.transform, "Icon", MaskSprite("fr-diamond", IconDiamond), S.Teal, false);
            S.Place(hic.rectTransform, 28, 26, 36, 36);
            var hn = L(hub.transform, "Name", "開拓本部", 30, S.Text);
            S.Place(hn.rectTransform, 88, 8, 320, 40);
            var hs = L(hub.transform, "Note", "ここで買った強化は、どの惑星でも残る", 18, S.Sub);
            S.Place(hs.rectTransform, 88, 50, 320, 28);
            S.Fit(hs, 12);

            // 本部から3分類への線
            float colX(int i) => i * (FrCardW + FrColGap);
            Line(c, w / 2 - 1, 88, 2, 30);
            Line(c, colX(0) + FrCardW / 2, 118, colX(2) - colX(0) + 2, 2);
            for (int i = 0; i < 3; i++) Line(c, colX(i) + FrCardW / 2, 118, 2, 30);

            var groups = new[] { LineFrontierGroup.Restart, LineFrontierGroup.Away, LineFrontierGroup.Production };
            for (int gi = 0; gi < groups.Length; gi++)
            {
                var g = groups[gi];
                float x = colX(gi);
                var hline = S.Image(c, "GroupLine", null, S.Line);
                S.Place(hline.rectTransform, x, 150, FrCardW, 1);
                var gn = L(c, "Group-" + g, LineFrontier.GroupName(g), 28, S.Teal, TextAlignmentOptions.Center);
                S.Place(gn.rectTransform, x, 156, FrCardW, 38);
                var gnote = L(c, "GroupNote-" + g, "", 18, S.Dim, TextAlignmentOptions.Center);
                S.Place(gnote.rectTransform, x, 194, FrCardW, 28);
                S.Fit(gnote, 12);
                _frGroupCounts[g] = gnote;
                var hline2 = S.Image(c, "GroupLine2", null, S.Line);
                S.Place(hline2.rectTransform, x, 228, FrCardW, 1);

                float y = 248;
                bool firstCard = true;
                foreach (var n in LineFrontier.Nodes)
                {
                    if (n.Group != g) continue;
                    Line(c, x + FrCardW / 2 - 1, firstCard ? 229 : y - (FrCardPitch - FrCardH), 2, firstCard ? 19 : FrCardPitch - FrCardH);
                    BuildFrontierCard(c, n, x, y);
                    y += FrCardPitch;
                    firstCard = false;
                }
            }

            // 凡例
            var legend = S.Rect(area, "Legend");
            legend.anchorMin = new Vector2(0, 0);
            legend.anchorMax = new Vector2(1, 0);
            legend.pivot = new Vector2(0, 0);
            legend.offsetMin = new Vector2(0, 0);
            legend.offsetMax = new Vector2(0, 32);
            (string text, Color edge, Color fill)[] items =
            {
                ("買える", S.Orange, new Color(0, 0, 0, 0)),
                ("データ不足 (あと○)", S.TealDeep, new Color(0, 0, 0, 0)),
                ("買い切り", S.Teal, new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.35f)),
            };
            float lx = 0;
            for (int i = 0; i < items.Length; i++)
            {
                var sq = S.Image(legend, "Sq" + i, S.Cut(2), items[i].fill);
                S.Place(sq.rectTransform, lx, 6, 20, 20);
                var e = S.Image(sq.transform, "E", S.CutRing(2, 2), items[i].edge);
                S.Stretch(e.rectTransform);
                var tx = L(legend, "T" + i, items[i].text, 18, S.Sub);
                S.Place(tx.rectTransform, lx + 28, 2, 220, 28);
                lx += 28 + tx.preferredWidth + 28;
            }
            var ln = L(legend, "Note", "線は分類の目印。買う順番の縛りはない", 18, S.Dim);
            S.Place(ln.rectTransform, lx, 2, 520, 28);
            S.Fit(ln, 12);
        }

        private static void Line(RectTransform parent, float x, float y, float w, float h)
        {
            var l = S.Image(parent, "Link", null, S.Line);
            S.Place(l.rectTransform, x, y, w, h);
        }

        private void BuildFrontierCard(RectTransform parent, LineFrontierNode n, float x, float y)
        {
            var v = new FrCardView { Node = n };
            v.Fill = S.Image(parent, "FrNode-" + n.Id, S.Cut(10), S.Cell);
            v.Fill.raycastTarget = true;
            var rt = v.Fill.rectTransform;
            S.Place(rt, x, y, FrCardW, FrCardH);
            var b = v.Fill.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            string id = n.Id;
            b.onClick.AddListener(() => { Sound(Sfx.Click); _frSel = id; RefreshFrontier(); });
            v.Edge = S.Image(rt, "Edge", S.CutRing(10, 2), S.Orange);
            S.Stretch(v.Edge.rectTransform);
            v.Select = S.Image(rt, "Select", S.CutRing(12, 3), Color.white);
            S.Stretch(v.Select.rectTransform, -6, -6, -6, -6);

            var box = S.Image(rt, "IconBox", S.Cut(6), S.Well);
            S.Place(box.rectTransform, 12, 12, 72, 72);
            v.Icon = S.Image(box.transform, "Icon", MaskSprite("fr-" + n.Icon, FrontierIcon(n.Icon)), S.Orange, false);
            S.Stretch(v.Icon.rectTransform, 16, 16, 16, 16);

            v.Name = L(rt, "Name", n.Name, 26, S.Text);
            S.Place(v.Name.rectTransform, 98, 10, FrCardW - 160, 36);
            S.Fit(v.Name, 14);
            v.Level = L(rt, "Level", "", 18, S.Sub, TextAlignmentOptions.Right);
            S.Place(v.Level.rectTransform, FrCardW - 76, 12, 64, 28);
            S.Fit(v.Level, 12);
            int ticks = Math.Min(n.MaxLevel, 10);
            float tw = Math.Min(24f, (FrCardW - 110) / ticks - 4);
            for (int i = 0; i < ticks; i++)
            {
                var tick = S.Image(rt, "Tick" + i, null, S.WaitFill);
                S.Place(tick.rectTransform, 98 + i * (tw + 4), 50, tw, 6);
                v.Ticks.Add(tick);
            }
            v.Price = L(rt, "Price", "", 22, S.Orange);
            S.Place(v.Price.rectTransform, 98, 60, FrCardW - 110, 30);
            S.Fit(v.Price, 13);
            _frCards[n.Id] = v;
        }

        private void BuildFrontierDetail(Transform t, float top)
        {
            var col = S.Rect(t, "FrontierDetail");
            col.anchorMin = new Vector2(1, 0);
            col.anchorMax = new Vector2(1, 1);
            col.pivot = new Vector2(1, 1);
            col.offsetMin = new Vector2(-(TreePad + FrDetailW), TreePad);
            col.offsetMax = new Vector2(-TreePad, -top);

            var box = S.Image(col, "IconBox", S.Cut(8), S.Well);
            S.Place(box.rectTransform, 0, 8, 100, 100);
            var be = S.Image(box.transform, "Edge", S.CutRing(8, 1), S.Line);
            S.Stretch(be.rectTransform);
            _frDIcon = S.Image(box.transform, "Icon", MaskSprite("fr-diamond", IconDiamond), S.Orange, false);
            S.Stretch(_frDIcon.rectTransform, 22, 22, 22, 22);
            _frDGroup = L(col, "Group", "", 20, S.Sub);
            S.Place(_frDGroup.rectTransform, 120, 6, FrDetailW - 120, 28);
            _frDName = L(col, "Name", "", 34, S.Text);
            S.Place(_frDName.rectTransform, 120, 34, FrDetailW - 120, 46);
            S.Fit(_frDName, 18);
            _frDTicks = S.Rect(col, "Ticks");
            S.Place(_frDTicks, 120, 86, FrDetailW - 120, 8);
            _frDLevel = L(col, "Level", "", 20, S.Sub);
            S.Place(_frDLevel.rectTransform, 120, 100, FrDetailW - 120, 30);
            S.Fit(_frDLevel, 13);

            _frDSummary = L(col, "Summary", "", 22, S.Text);
            S.Place(_frDSummary.rectTransform, 0, 146, FrDetailW, 64);
            _frDSummary.textWrappingMode = TextWrappingModes.Normal;
            S.Fit(_frDSummary, 14);

            var eh = L(col, "EffectHead", "効き目", 22, S.Teal);
            S.Place(eh.rectTransform, 0, 218, 100, 32);
            var el = S.Image(col, "EffectLine", null, S.Line);
            S.Place(el.rectTransform, 80, 234, FrDetailW - 80, 1);
            var table = S.Image(col, "EffectTable", S.Cut(6), S.Cell);
            S.Place(table.rectTransform, 0, 258, FrDetailW, 64);
            var te = S.Image(table.transform, "Edge", S.CutRing(6, 1), S.Line);
            S.Stretch(te.rectTransform);
            _frDEffLabel = L(table.transform, "Label", "", 20, S.Sub);
            S.Place(_frDEffLabel.rectTransform, 18, 16, 190, 32);
            S.Fit(_frDEffLabel, 12);
            _frDEffValue = L(table.transform, "Value", "", 28, S.Text, TextAlignmentOptions.Right);
            S.Place(_frDEffValue.rectTransform, 190, 12, FrDetailW - 208, 40);
            S.Fit(_frDEffValue, 14);
            var keep = L(col, "Keep", "◆ 惑星をまたいで残る (脱出しても消えない)", 18, S.Teal);
            S.Place(keep.rectTransform, 0, 332, FrDetailW, 28);
            S.Fit(keep, 12);

            var bottom = S.Rect(col, "Buy");
            bottom.anchorMin = new Vector2(0, 0);
            bottom.anchorMax = new Vector2(1, 0);
            bottom.pivot = new Vector2(0.5f, 0);
            bottom.offsetMin = Vector2.zero;
            bottom.offsetMax = new Vector2(0, 186);
            var pl = L(bottom, "PriceLabel", "値段", 22, S.Sub);
            S.Place(pl.rectTransform, 0, 0, 120, 44);
            _frDPrice = L(bottom, "Price", "", 36, S.Orange, TextAlignmentOptions.Right);
            S.Place(_frDPrice.rectTransform, 110, 0, FrDetailW - 110, 44);
            S.Fit(_frDPrice, 18);
            _frDAfterLabel = L(bottom, "AfterLabel", "購入後の所持", 22, S.Sub);
            S.Place(_frDAfterLabel.rectTransform, 0, 52, 160, 36);
            S.Fit(_frDAfterLabel, 13);
            _frDAfter = L(bottom, "After", "", 26, S.Text, TextAlignmentOptions.Right);
            S.Place(_frDAfter.rectTransform, 150, 52, FrDetailW - 150, 36);
            S.Fit(_frDAfter, 13);
            _frBuy = S.Button(bottom, "FrontierBuy", "購入", S.ButtonKind.Primary, 30, () => { if (_frSel != null) OnFrontierBuy(_frSel); }, _font);
            var brt = (RectTransform)_frBuy.transform;
            brt.anchorMin = new Vector2(0, 0);
            brt.anchorMax = new Vector2(1, 0);
            brt.pivot = new Vector2(0.5f, 0);
            brt.offsetMin = new Vector2(0, 0);
            brt.offsetMax = new Vector2(0, 72);
        }

        private void RefreshFrontier()
        {
            RefreshFrontierButton();
            if (!FrontierOpen || _s == null) return;
            _frEscapes.text = $"脱出 {_s.Escapes}回";
            _frData.text = $"<size=60%><color=#9BB6B4>開拓データ </color></size>{Num(_s.Frontier)}";
            foreach (var kv in _frGroupCounts)
            {
                var (b, tot) = LineFrontier.GroupLevels(_s, kv.Key);
                kv.Value.text = $"{LineFrontier.GroupNote(kv.Key)}   {b}/{tot}段";
            }

            foreach (var v in _frCards.Values)
            {
                var n = v.Node;
                int lv = LineFrontier.Level(_s, n.Id);
                double cost = LineFrontier.NextCost(_s, n);
                bool maxed = LineFrontier.Maxed(_s, n);
                bool can = !maxed && _s.Frontier >= cost - 1e-9;
                v.Select.enabled = n.Id == _frSel;
                v.Level.text = $"{lv}/{n.MaxLevel}";
                for (int i = 0; i < v.Ticks.Count; i++) v.Ticks[i].color = i < lv ? S.Teal : S.WaitFill;
                if (maxed)
                {
                    v.Edge.color = S.Teal;
                    v.Fill.color = new Color(S.TealFill.r, S.TealFill.g, S.TealFill.b, 0.5f);
                    v.Icon.color = S.Teal;
                    v.Price.text = "<color=#46D6C8>買い切り</color>";
                }
                else if (can)
                {
                    v.Edge.color = S.Orange;
                    v.Fill.color = S.Cell;
                    v.Icon.color = S.Orange;
                    v.Price.text = $"◆ {Num(cost)}";
                }
                else
                {
                    v.Edge.color = new Color(S.TealDeep.r, S.TealDeep.g, S.TealDeep.b, 0.8f);
                    v.Fill.color = S.Cell;
                    v.Icon.color = S.Sub;
                    v.Price.text = $"<color=#9BB6B4>◆ {Num(cost)}</color>  <size=85%><color=#FF8F84>あと {Num(cost - _s.Frontier)}</color></size>";
                }
            }

            var sel = LineFrontier.Find(_frSel);
            if (sel != null) RefreshFrontierDetail(sel);
        }

        private void RefreshFrontierDetail(LineFrontierNode n)
        {
            int lv = LineFrontier.Level(_s, n.Id);
            bool maxed = LineFrontier.Maxed(_s, n);
            double cost = LineFrontier.NextCost(_s, n);
            _frDIcon.sprite = MaskSprite("fr-" + n.Icon, FrontierIcon(n.Icon));
            _frDIcon.color = maxed ? S.Teal : S.Orange;
            if (_frDTicksFor != n.Id)
            {
                _frDTicksFor = n.Id;
                for (int i = _frDTicks.childCount - 1; i >= 0; i--) Destroy(_frDTicks.GetChild(i).gameObject);
                for (int i = 0; i < n.MaxLevel; i++)
                {
                    var tick = S.Image(_frDTicks, "Tick" + i, null, S.WaitFill);
                    S.Place(tick.rectTransform, i * 28, 0, 22, 8);
                }
            }
            for (int i = 0; i < _frDTicks.childCount; i++)
                _frDTicks.GetChild(i).GetComponent<Image>().color = i < lv ? S.Teal : S.WaitFill;
            _frDGroup.text = LineFrontier.GroupName(n.Group);
            _frDName.text = n.Name;
            _frDLevel.text = maxed ? $"{lv}/{n.MaxLevel}段  <color=#46D6C8>買い切り</color>"
                : $"{lv}/{n.MaxLevel}段 → <color=#46D6C8>{lv + 1}/{n.MaxLevel}段</color>";
            _frDSummary.text = n.Summary;
            _frDEffLabel.text = n.EffectLabel;
            _frDEffValue.text = maxed ? LineFrontier.EffectNow(_s, n)
                : $"{LineFrontier.EffectNow(_s, n)} <color=#9BB6B4>→</color> <color=#46D6C8>{LineFrontier.EffectAfter(_s, n)}</color>";

            if (maxed)
            {
                _frDPrice.text = "<color=#46D6C8>買い切り</color>";
                _frDAfterLabel.text = "";
                _frDAfter.text = "";
                S.SetLabel(_frBuy, "買い切り");
                S.SetEnabled(_frBuy, false);
            }
            else if (_s.Frontier < cost - 1e-9)
            {
                _frDPrice.text = $"◆ {Num(cost)}";
                _frDAfterLabel.text = "購入後の所持";
                _frDAfter.text = $"<color=#FF8F84>あと {Num(cost - _s.Frontier)} 足りない</color>";
                S.SetLabel(_frBuy, $"開拓データが あと {Num(cost - _s.Frontier)} 足りない");
                S.SetEnabled(_frBuy, false);
            }
            else
            {
                _frDPrice.text = $"◆ {Num(cost)}";
                _frDAfterLabel.text = "購入後の所持";
                _frDAfter.text = $"{Num(_s.Frontier)} → {Num(_s.Frontier - cost)}";
                S.SetLabel(_frBuy, $"◆ {Num(cost)} で購入");
                S.SetEnabled(_frBuy, true);
            }
        }

        /// <summary>プローブ: frontier:open / frontier:close / frontier:sel:&lt;id&gt; / frontier:buy:&lt;id&gt; / frontier:data:&lt;量&gt; (確かめ用に足す)。</summary>
        private void RunFrontierProbe(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "open") ShowFrontier();
            else if (a == "close") CloseFrontier();
            else if (a == "sel" && p.Length > 2 && LineFrontier.Find(p[2]) != null) { _frSel = p[2]; RefreshFrontier(); }
            else if (a == "buy" && p.Length > 2) { _frSel = p[2]; OnFrontierBuy(p[2]); }
            else if (a == "data" && p.Length > 2 && double.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d))
            {
                _s.Frontier = Math.Max(0, d);
                if (_s.Escapes == 0) _s.Escapes = 1; // 解放した状態を真似る
            }
        }

        // ---- ドット絵のアイコン (X が塗り) ----

        private static string[] FrontierIcon(string name) => name switch
        {
            "credits" => IconCoin,
            "discount" => IconTag,
            "away_rate" => IconClock,
            "away_cap" => IconMoon,
            "speed" => IconFast,
            "sale" => IconUp,
            "hull" => IconRocket,
            "slot" => IconPlus,
            _ => IconDiamond,
        };

        private static readonly string[] IconDiamond =
        {
            "......XX......",
            ".....XXXX.....",
            "....XXXXXX....",
            "...XXXXXXXX...",
            "..XXXXXXXXXX..",
            ".XXXXXXXXXXXX.",
            "XXXXXXXXXXXXXX",
            "XXXXXXXXXXXXXX",
            ".XXXXXXXXXXXX.",
            "..XXXXXXXXXX..",
            "...XXXXXXXX...",
            "....XXXXXX....",
            ".....XXXX.....",
            "......XX......",
        };

        private static readonly string[] IconLock =
        {
            "....XXXXXX....",
            "...XX....XX...",
            "...X......X...",
            "...X......X...",
            "...X......X...",
            ".XXXXXXXXXXXX.",
            ".XXXXXXXXXXXX.",
            ".XXXXX..XXXXX.",
            ".XXXXX..XXXXX.",
            ".XXXXX..XXXXX.",
            ".XXXXXXXXXXXX.",
            ".XXXXXXXXXXXX.",
        };

        private static readonly string[] IconCoin =
        {
            "....XXXXXX....",
            "..XX......XX..",
            ".X..........X.",
            ".X...XXXX...X.",
            "X...XX..XX...X",
            "X...XX.......X",
            "X...XX.......X",
            "X...XX.......X",
            "X...XX..XX...X",
            ".X...XXXX...X.",
            ".X..........X.",
            "..XX......XX..",
            "....XXXXXX....",
        };

        private static readonly string[] IconTag =
        {
            "XXXXXXX.......",
            "XXXXXXXX......",
            "XX..XXXXX.....",
            "XX..XXXXXX....",
            "XXXXXXXXXXX...",
            "XXXXXXXXXXXX..",
            ".XXXXXXXXXXXX.",
            "..XXXXXXXXXXXX",
            "...XXXXXXXXXX.",
            "....XXXXXXXX..",
            ".....XXXXXX...",
            "......XXXX....",
            ".......XX.....",
        };

        private static readonly string[] IconClock =
        {
            "....XXXXXX....",
            "..XX......XX..",
            ".X.....X....X.",
            ".X.....X....X.",
            "X......X.....X",
            "X......X.....X",
            "X......XXXX..X",
            "X............X",
            "X............X",
            ".X..........X.",
            ".X..........X.",
            "..XX......XX..",
            "....XXXXXX....",
        };

        private static readonly string[] IconMoon =
        {
            "....XXXXX.....",
            "..XXXXX.......",
            ".XXXXX........",
            ".XXXX.........",
            "XXXXX.........",
            "XXXX..........",
            "XXXX..........",
            "XXXX..........",
            "XXXXX.........",
            ".XXXXX......X.",
            ".XXXXXXX..XXX.",
            "..XXXXXXXXXX..",
            "....XXXXXX....",
        };

        private static readonly string[] IconFast =
        {
            "XX.....XX.....",
            "XXX....XXX....",
            ".XXX....XXX...",
            "..XXX....XXX..",
            "...XXX....XXX.",
            "....XXX....XXX",
            "....XXX....XXX",
            "...XXX....XXX.",
            "..XXX....XXX..",
            ".XXX....XXX...",
            "XXX....XXX....",
            "XX.....XX.....",
        };

        private static readonly string[] IconUp =
        {
            "......XX......",
            ".....XXXX.....",
            "....XXXXXX....",
            "...XXXXXXXX...",
            "..XXXXXXXXXX..",
            ".XXXXXXXXXXXX.",
            ".....XXXX.....",
            ".....XXXX.....",
            ".....XXXX.....",
            ".....XXXX.....",
            ".....XXXX.....",
            ".....XXXX.....",
        };

        private static readonly string[] IconRocket =
        {
            "......XX......",
            ".....XXXX.....",
            "....XXXXXX....",
            "....XX..XX....",
            "....XX..XX....",
            "....XXXXXX....",
            "....XXXXXX....",
            "...XXXXXXXX...",
            "..XXXXXXXXXX..",
            ".XXX.XXXX.XXX.",
            ".XX..XXXX..XX.",
            ".....X..X.....",
            "....X....X....",
        };

        private static readonly string[] IconPlus =
        {
            ".....XXXX.....",
            ".....XXXX.....",
            ".....XXXX.....",
            ".....XXXX.....",
            ".....XXXX.....",
            "XXXXXXXXXXXXXX",
            "XXXXXXXXXXXXXX",
            "XXXXXXXXXXXXXX",
            "XXXXXXXXXXXXXX",
            ".....XXXX.....",
            ".....XXXX.....",
            ".....XXXX.....",
            ".....XXXX.....",
            ".....XXXX.....",
        };
    }
}
