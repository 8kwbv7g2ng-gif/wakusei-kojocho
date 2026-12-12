using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// スキルの画面 (元はスキルツリー。Issue #53、モック Tools/design-mock-skilltree)。チェーン画面の上に重ねるパネル。
    /// Issue #84 から見るだけ: スキルはスキルショップのカードでだけ買う (「購入」は押せない「スキルショップで買う」)
    /// (x96 y48 w1728 h984。横長は左右の余白 96 のまま広がり、広がった分は中央のツリー)。背面は暗くする。
    ///
    /// - 見出し: 「スキル」・惑星名の札・所持クレジット (オレンジの線。スクロールしても動かない)・閉じる
    /// - 左 (w240): 路線の一覧 (買った段 / 全段・進みバー)。押すとその路線へツリーをスクロール。下に4状態の凡例
    /// - 中: 路線ごとに見出し・説明・ノードの列 (間隔 152)。前提のつながりは線 (満たせばティール)
    /// - 右 (w420): 選んだノードの詳細。効き目の表 (割合と、今の工場の実際の数字)・値段・購入後の所持・「購入」
    ///
    /// ノードの見え方: 買える = オレンジの枠と光 / お金不足 = ティールの細線と「あと○」/ 前提不足 = 暗く (42%)、鍵 /
    /// 買い切り = ティールの塗りとチェック / 選択中 = 外側に白の枠。
    /// スキルのアイコン (skill_*.png) が Resources/Icons に無い間は、名前の頭の字を仮に出す。
    /// </summary>
    public sealed partial class LineGame
    {
        private const float TreePanelX = 96, TreePanelY = 48, TreePad = 32;
        private const float RouteW = 240, DetailW = 420, NodeSize = 96, NodePitch = 152;

        /// <summary>スキルのアイコンのファイル名 (Resources/Icons/ の下。Issue #53 の提案の名前)。工程の増速は設備のアイコン。</summary>
        private static readonly Dictionary<string, string> SkillIcon = new Dictionary<string, string>
        {
            { LineTree.BufferNode, "skill_storage" },
            { LineTree.SaleNode, "skill_sell_price" },
            { LineTree.DiscountNode, "skill_procure" },
            { LineTree.MergeTechNode, "skill_merge_tech" },
            { LineTree.ExtraSlotNode, "skill_extra_slot" },
        };

        private string _treeSel;
        private TextMeshProUGUI _treeCredits;
        private ScrollRect _treeScroll;
        private readonly Dictionary<string, NodeView> _nodes = new Dictionary<string, NodeView>();
        private readonly Dictionary<LineTreeGroup, RouteView> _routes = new Dictionary<LineTreeGroup, RouteView>();
        private readonly List<(Image line, string from, string to)> _links = new List<(Image, string, string)>();
        private RectTransform _detailIconBox;
        private string _detailIconFor;
        private TextMeshProUGUI _dGroup, _dName, _dLevel, _dPrice, _dAfter, _dAfterLabel;
        private RectTransform _dTicks;
        private readonly List<(TextMeshProUGUI label, TextMeshProUGUI value, GameObject row)> _dRows = new List<(TextMeshProUGUI, TextMeshProUGUI, GameObject)>();
        private Button _treeBuy;

        private sealed class NodeView
        {
            public LineTreeNode Node;
            public Button Button;
            public CanvasGroup Group;
            public Image Glow, Fill, Ring, Select;
            public readonly List<Image> Ticks = new List<Image>();
            public TextMeshProUGUI Name, Price;
            public GameObject Lock, Check;
        }

        private sealed class RouteView
        {
            public Image Fill, Edge;
            public TextMeshProUGUI Count;
            public RectTransform Bar;
            public float SectionY;
        }

        private void BuildTreePanel()
        {
            var scrim = S.Image(_root, "TreeDim", null, S.Scrim);
            scrim.raycastTarget = true;
            S.Stretch(scrim.rectTransform);
            _treePanel = scrim.gameObject;
            var panel = S.Panel(scrim.transform, "TreePanel", new Color(8 / 255f, 22 / 255f, 30 / 255f, 0.97f), S.TealDeep, 18);
            S.Stretch(panel.rectTransform, TreePanelX, TreePanelY, TreePanelX, TreePanelY);
            var corner = panel.transform.Find("Corner").GetComponent<Image>();
            corner.color = S.Orange;
            var t = panel.transform;

            // ---- 見出し ----
            // 見るだけ (Issue #84: スキルはスキルショップのカードでだけ買える)
            var title = L(t, "Title", "スキル", 40, S.Text);
            S.Place(title.rectTransform, TreePad, TreePad, 260, 64);
            var buyNote = L(t, "BuyNote", "持っているスキル<color=#9BB6B4>（買うのはスキルショップで）</color>", 22, S.Text);
            S.Place(buyNote.rectTransform, TreePad + 452, TreePad + 16, 520, 36);
            S.Fit(buyNote, 13);
            var chip = S.Image(t, "Planet", S.Cut(6), S.Cell);
            S.Place(chip.rectTransform, TreePad + 268, TreePad + 8, 170, 48);
            var chipEdge = S.Image(chip.transform, "Edge", S.CutRing(6, 1), S.Line);
            S.Stretch(chipEdge.rectTransform);
            var chipText = L(chip.transform, "Name", PlanetSetup.PlanetNames[Math.Max(0, _s.Planet) % PlanetSetup.PlanetNames.Length], 24, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(chipText.rectTransform, 8, 0, 8, 0);
            S.Fit(chipText, 14);

            var credits = S.Image(t, "Credits", S.Cut(8), S.Cell);
            var crt = credits.rectTransform;
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 1);
            crt.pivot = new Vector2(0.5f, 1);
            crt.anchoredPosition = new Vector2(0, -(TreePad + 4));
            crt.sizeDelta = new Vector2(360, 56);
            var cedge = S.Image(credits.transform, "Edge", S.CutRing(8, 2), S.Orange);
            S.Stretch(cedge.rectTransform);
            _treeCredits = L(credits.transform, "Value", "", 34, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_treeCredits.rectTransform, 12, 2, 12, 2);
            S.Fit(_treeCredits, 18);

            var close = S.Button(t, "TreeClose", "× 閉じる", S.ButtonKind.Normal, 26, () => { Sound(Sfx.Click); _treePanel.SetActive(false); }, _font);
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

            float bodyTop = TreePad + 96;
            BuildRoutes(t, bodyTop);
            BuildTreeBody(t, bodyTop);
            BuildDetail(t, bodyTop);
            _treePanel.SetActive(false);
        }

        private RectTransform Column(Transform parent, string name, float top, float left, float width, bool fromRight)
        {
            var rt = S.Rect(parent, name);
            rt.anchorMin = new Vector2(fromRight ? 1 : 0, 0);
            rt.anchorMax = new Vector2(fromRight ? 1 : 0, 1);
            rt.pivot = new Vector2(fromRight ? 1 : 0, 1);
            rt.offsetMin = new Vector2(fromRight ? -(left + width) : left, TreePad);
            rt.offsetMax = new Vector2(fromRight ? -left : left + width, -top);
            return rt;
        }

        private void BuildRoutes(Transform t, float top)
        {
            var col = Column(t, "Routes", top, TreePad, RouteW, false);
            var head = L(col, "Head", "路線", 18, S.Dim);
            S.Place(head.rectTransform, 0, 0, 120, 28);
            float y = 36;
            foreach (var g in LineTreeScreen.Groups(_s))
            {
                var r = new RouteView();
                var group = g;
                var btn = S.Image(col, "Route-" + g, S.Cut(8), S.Cell);
                btn.raycastTarget = true;
                S.Place(btn.rectTransform, 0, y, RouteW, 76);
                var b = btn.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.navigation = new Navigation { mode = Navigation.Mode.None };
                b.onClick.AddListener(() => ScrollToRoute(group));
                r.Fill = btn;
                r.Edge = S.Image(btn.transform, "Edge", S.CutRing(8, 2), S.Line);
                S.Stretch(r.Edge.rectTransform);
                var name = L(btn.transform, "Name", LineTree.GroupName(g), 22, S.Text);
                S.Place(name.rectTransform, 16, 12, 140, 32);
                S.Fit(name, 14);
                r.Count = L(btn.transform, "Count", "", 18, S.Sub, TextAlignmentOptions.Right);
                S.Place(r.Count.rectTransform, 140, 14, RouteW - 156, 28);
                S.Fit(r.Count, 12);
                r.Bar = Bar(btn.transform, "Bar", 16, 54, RouteW - 32, S.Teal);
                _routes[g] = r;
                y += 86;
            }

            // 凡例 (4状態)
            var legend = S.Rect(col, "Legend");
            legend.anchorMin = new Vector2(0, 0);
            legend.anchorMax = new Vector2(1, 0);
            legend.pivot = new Vector2(0, 0);
            legend.offsetMin = new Vector2(0, 0);
            legend.offsetMax = new Vector2(0, 128);
            (string text, Color edge, Color fill)[] items =
            {
                ("買える", S.Orange, new Color(0, 0, 0, 0)),
                ("お金不足 (あと○ Cr)", S.TealDeep, new Color(0, 0, 0, 0)),
                ("前提不足", S.WaitFill, new Color(0, 0, 0, 0)),
                ("買い切り", S.Teal, new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.35f)),
            };
            for (int i = 0; i < items.Length; i++)
            {
                var sq = S.Image(legend, "Sq" + i, S.Cut(2), items[i].fill);
                S.Place(sq.rectTransform, 0, i * 32 + 6, 20, 20);
                var e = S.Image(sq.transform, "E", S.CutRing(2, 2), items[i].edge);
                S.Stretch(e.rectTransform);
                var tx = L(legend, "T" + i, items[i].text, 18, S.Sub);
                S.Place(tx.rectTransform, 30, i * 32 + 2, RouteW - 30, 28);
                S.Fit(tx, 12);
            }
        }

        private void BuildTreeBody(Transform t, float top)
        {
            var body = S.Rect(t, "TreeBody");
            body.anchorMin = new Vector2(0, 0);
            body.anchorMax = new Vector2(1, 1);
            body.offsetMin = new Vector2(TreePad + RouteW + 24, TreePad);
            body.offsetMax = new Vector2(-(TreePad + DetailW + 24), -top);
            var vp = S.Rect(body, "Viewport");
            S.Stretch(vp);
            vp.gameObject.AddComponent<RectMask2D>();
            var hit = vp.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            var content = S.Rect(vp, "Content");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            _treeScroll = body.gameObject.AddComponent<ScrollRect>();
            _treeScroll.viewport = vp;
            _treeScroll.content = content;
            _treeScroll.horizontal = false;
            _treeScroll.vertical = true;
            _treeScroll.movementType = ScrollRect.MovementType.Clamped;
            _treeScroll.scrollSensitivity = 30;

            // 右端の縦線 (ツリーと詳細の区切り)
            var vline = S.Image(t, "DetailSep", null, S.Line);
            var vrt = vline.rectTransform;
            vrt.anchorMin = new Vector2(1, 0);
            vrt.anchorMax = new Vector2(1, 1);
            vrt.offsetMin = new Vector2(-(TreePad + DetailW + 13), TreePad);
            vrt.offsetMax = new Vector2(-(TreePad + DetailW + 12), -top);

            float y = 0;
            var groups = LineTreeScreen.Groups(_s);
            for (int gi = 0; gi < groups.Count; gi++)
            {
                var g = groups[gi];
                _routes[g].SectionY = y;
                y += 10;
                var title = L(content, "Group-" + g, LineTree.GroupName(g), 28, S.Teal);
                S.Place(title.rectTransform, 0, y, 200, 40);
                title.rectTransform.sizeDelta = new Vector2(title.preferredWidth + 4, 40);
                string note = LineTreeScreen.GroupNote(g);
                bool hasLinks = false;
                foreach (var n in LineTree.Nodes(_s)) if (n.Group == g && n.Requires.Length > 0) hasLinks = true;
                if (hasLinks) note += "   → 前提のつながり";
                var nt = L(content, "Note", note, 20, S.Dim);
                S.Place(nt.rectTransform, title.rectTransform.sizeDelta.x + 14, y + 6, 600, 32);
                y += 46;
                int i = 0;
                string prev = null;
                foreach (var n in LineTree.Nodes(_s))
                {
                    if (n.Group != g) continue;
                    float x = i * NodePitch;
                    BuildNode(content, n, x, y);
                    // 前提のつながり (同じ路線の左隣が前提のときだけ線でつなぐ)
                    if (prev != null && Array.Exists(n.Requires, r => r.id == prev))
                    {
                        var line = S.Image(content, "Link-" + n.Id, null, S.Line);
                        S.Place(line.rectTransform, x - NodePitch + 28 + NodeSize + 8, y + NodeSize / 2 - 2, NodePitch - NodeSize - 16, 4);
                        _links.Add((line, prev, n.Id));
                    }
                    prev = n.Id;
                    i++;
                }
                y += NodeSize + 92;
                if (gi < groups.Count - 1)
                {
                    var sep = S.Image(content, "Sep", null, S.Line);
                    var rt = sep.rectTransform;
                    rt.anchorMin = new Vector2(0, 1);
                    rt.anchorMax = new Vector2(1, 1);
                    rt.offsetMin = new Vector2(0, -(y + 1));
                    rt.offsetMax = new Vector2(0, -y);
                }
                y += 2;
            }
            content.sizeDelta = new Vector2(0, y);
        }

        private RectTransform NodeIcon(Transform parent, LineTreeNode n, float size)
        {
            Sprite sprite = null;
            if (n.Group == LineTreeGroup.Speed)
            {
                var stages = LineTreeScreen.StagesOf(_s, n.Id);
                if (stages.Count > 0) return MachineIcon(parent, stages[0], size);
            }
            else if (SkillIcon.TryGetValue(n.Id, out var file)) sprite = IconLibrary.LoadSprite(IconLibrary.IconFolder + file);
            if (sprite != null)
            {
                var img = S.Image(parent, "Icon", sprite, Color.white, false);
                img.preserveAspect = true;
                return img.rectTransform;
            }
            // アイコンがまだ無いスキル: 名前の頭の字を仮に出す (skill_*.png を入れれば自動でそちらになる)
            var box = S.Image(parent, "Icon", S.Cut(8), S.Well);
            var tx = L(box.transform, "Glyph", n.Name.Substring(0, 1), size * 0.5f, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(tx.rectTransform);
            return box.rectTransform;
        }

        private void BuildNode(RectTransform content, LineTreeNode n, float x, float y)
        {
            var v = new NodeView { Node = n };
            var cell = S.Rect(content, "NodeCell-" + n.Id);
            S.Place(cell, x, y, NodePitch, NodeSize + 90);
            var hit = S.Image(cell, "Node-" + n.Id, S.Cut(12), new Color(0, 0, 0, 0));
            hit.raycastTarget = true;
            S.Place(hit.rectTransform, 28, 0, NodeSize, NodeSize);
            v.Button = hit.gameObject.AddComponent<Button>();
            v.Button.transition = Selectable.Transition.None;
            v.Button.navigation = new Navigation { mode = Navigation.Mode.None };
            string id = n.Id;
            v.Button.onClick.AddListener(() => { Sound(Sfx.Click); _treeSel = id; RefreshTree(); });
            v.Group = cell.gameObject.AddComponent<CanvasGroup>();
            var ht = hit.transform;
            v.Glow = S.Image(ht, "Glow", S.Glow(), new Color(S.Orange.r, S.Orange.g, S.Orange.b, 0.45f));
            S.Stretch(v.Glow.rectTransform, -16, -16, -16, -16);
            v.Fill = S.Image(ht, "Fill", S.Cut(12), S.Cell);
            S.Stretch(v.Fill.rectTransform);
            var icon = NodeIcon(ht, n, 84);
            S.Stretch(icon, 6, 6, 6, 6);
            v.Ring = S.Image(ht, "Ring", S.CutRing(12, 2), S.Orange);
            S.Stretch(v.Ring.rectTransform);
            v.Select = S.Image(ht, "Select", S.CutRing(14, 3), Color.white);
            S.Stretch(v.Select.rectTransform, -8, -8, -8, -8);
            v.Lock = LockMark(ht);
            v.Check = CheckMark(ht);

            float tw = n.MaxLevel * 22 + (n.MaxLevel - 1) * 6;
            for (int i = 0; i < n.MaxLevel; i++)
            {
                var tick = S.Image(cell, "Tick", null, S.WaitFill);
                S.Place(tick.rectTransform, (NodePitch - tw) / 2 + i * 28, NodeSize + 10, 22, 8);
                v.Ticks.Add(tick);
            }
            v.Name = L(cell, "Name", n.Name, 20, S.Text, TextAlignmentOptions.Center);
            S.Place(v.Name.rectTransform, 0, NodeSize + 24, NodePitch, 30);
            S.Fit(v.Name, 13);
            v.Price = L(cell, "Price", "", 20, S.Sub, TextAlignmentOptions.Center);
            S.Place(v.Price.rectTransform, -4, NodeSize + 56, NodePitch + 8, 30);
            S.Fit(v.Price, 12);
            _nodes[n.Id] = v;
        }

        /// <summary>右上の鍵 (前提不足)。字が無いので四角で描く。</summary>
        private static GameObject LockMark(Transform parent)
        {
            var root = S.Rect(parent, "Lock");
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(1, 1);
            root.anchoredPosition = new Vector2(-4, -4);
            root.sizeDelta = new Vector2(22, 24);
            var body = S.Image(root, "Body", S.Cut(2), S.Sub);
            S.Place(body.rectTransform, 2, 10, 18, 14);
            var l = S.Image(root, "L", null, S.Sub);
            S.Place(l.rectTransform, 5, 2, 3, 10);
            var r = S.Image(root, "R", null, S.Sub);
            S.Place(r.rectTransform, 14, 2, 3, 10);
            var top = S.Image(root, "T", null, S.Sub);
            S.Place(top.rectTransform, 5, 1, 12, 3);
            return root.gameObject;
        }

        /// <summary>右上のチェック (買い切り)。</summary>
        private static GameObject CheckMark(Transform parent)
        {
            var root = S.Rect(parent, "Check");
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(1, 1);
            root.anchoredPosition = new Vector2(-4, -6);
            root.sizeDelta = new Vector2(24, 20);
            var a = S.Image(root, "A", null, Color.white);
            var art = a.rectTransform;
            art.anchorMin = art.anchorMax = new Vector2(0, 0);
            art.pivot = new Vector2(0.5f, 0);
            art.anchoredPosition = new Vector2(8, 2);
            art.sizeDelta = new Vector2(4, 10);
            art.localRotation = Quaternion.Euler(0, 0, 45);
            var b = S.Image(root, "B", null, Color.white);
            var brt = b.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(0, 0);
            brt.pivot = new Vector2(0.5f, 0);
            brt.anchoredPosition = new Vector2(8, 2);
            brt.sizeDelta = new Vector2(4, 20);
            brt.localRotation = Quaternion.Euler(0, 0, -40);
            return root.gameObject;
        }

        private void BuildDetail(Transform t, float top)
        {
            var col = Column(t, "Detail", top, TreePad, DetailW, true);
            var box = S.Image(col, "IconBox", S.Cut(8), S.Well);
            S.Place(box.rectTransform, 0, 8, 100, 100);
            var be = S.Image(box.transform, "Edge", S.CutRing(8, 1), S.Line);
            S.Stretch(be.rectTransform);
            _detailIconBox = box.rectTransform;
            _dGroup = L(col, "Group", "", 20, S.Sub);
            S.Place(_dGroup.rectTransform, 120, 6, DetailW - 120, 28);
            _dName = L(col, "Name", "", 34, S.Text);
            S.Place(_dName.rectTransform, 120, 34, DetailW - 120, 46);
            S.Fit(_dName, 18);
            _dTicks = S.Rect(col, "Ticks");
            S.Place(_dTicks, 120, 86, 200, 8);
            _dLevel = L(col, "Level", "", 20, S.Sub);
            S.Place(_dLevel.rectTransform, 120, 100, DetailW - 120, 30);
            S.Fit(_dLevel, 13);

            var eh = L(col, "EffectHead", "効き目", 22, S.Teal);
            S.Place(eh.rectTransform, 0, 150, 100, 32);
            var el = S.Image(col, "EffectLine", null, S.Line);
            S.Place(el.rectTransform, 80, 166, DetailW - 80, 1);
            var table = S.Image(col, "EffectTable", S.Cut(6), S.Cell);
            S.Place(table.rectTransform, 0, 192, DetailW, 120);
            var te = S.Image(table.transform, "Edge", S.CutRing(6, 1), S.Line);
            S.Stretch(te.rectTransform);
            for (int i = 0; i < 2; i++)
            {
                var row = S.Rect(table.transform, "Row" + i);
                S.Place(row, 0, i * 60, DetailW, 60);
                var lab = L(row, "Label", "", 20, S.Sub);
                S.Place(lab.rectTransform, 18, 14, 190, 32);
                S.Fit(lab, 12);
                var val = L(row, "Value", "", 30, S.Text, TextAlignmentOptions.Right);
                S.Place(val.rectTransform, 200, 10, DetailW - 218, 40);
                S.Fit(val, 16);
                if (i == 1)
                {
                    var sep = S.Image(row, "Sep", null, S.Line);
                    S.Place(sep.rectTransform, 12, 0, DetailW - 24, 1);
                }
                _dRows.Add((lab, val, row.gameObject));
            }
            var note = L(col, "Note", "この惑星でのみ有効 (スキルは惑星ごと)", 16, S.Dim);
            S.Place(note.rectTransform, 0, 320, DetailW, 26);

            // 下: 値段・購入後の所持・購入
            var bottom = S.Rect(col, "Buy");
            bottom.anchorMin = new Vector2(0, 0);
            bottom.anchorMax = new Vector2(1, 0);
            bottom.pivot = new Vector2(0.5f, 0);
            bottom.offsetMin = Vector2.zero;
            bottom.offsetMax = new Vector2(0, 186);
            var pl = L(bottom, "PriceLabel", "値段", 22, S.Sub);
            S.Place(pl.rectTransform, 0, 0, 120, 44);
            _dPrice = L(bottom, "Price", "", 36, S.Orange, TextAlignmentOptions.Right);
            S.Place(_dPrice.rectTransform, 110, 0, DetailW - 110, 44);
            S.Fit(_dPrice, 18);
            _dAfterLabel = L(bottom, "AfterLabel", "購入後の所持", 22, S.Sub);
            S.Place(_dAfterLabel.rectTransform, 0, 52, 160, 36);
            S.Fit(_dAfterLabel, 13);
            _dAfter = L(bottom, "After", "", 26, S.Text, TextAlignmentOptions.Right);
            S.Place(_dAfter.rectTransform, 150, 52, DetailW - 150, 36);
            S.Fit(_dAfter, 13);
            _treeBuy = S.Button(bottom, "TreeBuy", "購入", S.ButtonKind.Primary, 32, () => { if (_treeSel != null) OnTreeBuy(_treeSel); }, _font);
            var brt = (RectTransform)_treeBuy.transform;
            brt.anchorMin = new Vector2(0, 0);
            brt.anchorMax = new Vector2(1, 0);
            brt.pivot = new Vector2(0.5f, 0);
            brt.offsetMin = new Vector2(0, 0);
            brt.offsetMax = new Vector2(0, 72);
        }

        private void ShowTree()
        {
            if (_treeSel == null || LineTree.Find(_s.Layout, _treeSel) == null)
            {
                // 最初は律速の工程を速くするスキルを選んでおく (いちばん効く場所)
                string node = LineTree.SpeedNodeOf(_s, LineAnalysis.Bottleneck(_s));
                _treeSel = node ?? LineTree.Nodes(_s)[0].Id;
            }
            _treePanel.SetActive(true);
            RefreshTree();
        }

        private void ScrollToRoute(LineTreeGroup g)
        {
            Sound(Sfx.Click);
            if (!_routes.TryGetValue(g, out var r)) return;
            float max = Mathf.Max(0, _treeScroll.content.sizeDelta.y - _treeScroll.viewport.rect.height);
            _treeScroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(r.SectionY, 0, max));
            foreach (var n in LineTree.Nodes(_s))
                if (n.Group == g) { _treeSel = n.Id; break; }
            RefreshTree();
        }

        private void RefreshTree()
        {
            if (_treePanel == null || !_treePanel.activeSelf) return;
            _treeCredits.text = $"<size=60%><color=#9BB6B4>所持 </color></size>{Num(_s.Credits)}<size=58%><color=#9BB6B4> Cr</color></size>";
            var selNode = _treeSel != null ? LineTree.Find(_s.Layout, _treeSel) : null;

            foreach (var kv in _routes)
            {
                var (b, tot) = LineTreeScreen.GroupProgress(_s, kv.Key);
                kv.Value.Count.text = $"{b}/{tot}段";
                kv.Value.Bar.anchorMax = new Vector2(tot > 0 ? (float)b / tot : 0, 1);
                bool on = selNode != null && selNode.Group == kv.Key;
                kv.Value.Fill.color = on ? new Color(S.TealFill.r, S.TealFill.g, S.TealFill.b, 0.55f) : S.Cell;
                kv.Value.Edge.color = on ? S.Teal : S.Line;
            }

            foreach (var v in _nodes.Values)
            {
                var n = v.Node;
                var look = LineTreeScreen.Look(_s, n);
                int lv = LineTree.Level(_s, n.Id);
                double cost = LineTree.NextCost(_s, n);
                v.Glow.enabled = false; // ここでは買えないので光らせない
                v.Group.alpha = look == LineTreeLook.Locked ? 0.42f : 1f;
                v.Lock.SetActive(look == LineTreeLook.Locked);
                v.Check.SetActive(look == LineTreeLook.Maxed);
                v.Select.enabled = n.Id == _treeSel;
                switch (look)
                {
                    case LineTreeLook.CanBuy:
                        v.Ring.color = S.TealDeep; v.Fill.color = S.Cell;
                        v.Price.text = $"{Num(cost)} Cr";
                        break;
                    case LineTreeLook.NeedMoney:
                        v.Ring.color = new Color(S.TealDeep.r, S.TealDeep.g, S.TealDeep.b, 0.7f); v.Fill.color = S.Cell;
                        v.Price.text = $"{Num(cost)} Cr <size=80%><color=#FF8F84>あと{Num(cost - _s.Credits)}</color></size>";
                        break;
                    case LineTreeLook.Locked:
                        v.Ring.color = S.Line; v.Fill.color = S.Well;
                        v.Price.text = $"<size=80%><color=#5D7A7B>{Prereq(n)}</color></size>";
                        break;
                    default:
                        v.Ring.color = S.Teal; v.Fill.color = new Color(S.TealFill.r, S.TealFill.g, S.TealFill.b, 0.5f);
                        v.Price.text = "<color=#46D6C8>買い切り</color>";
                        break;
                }
                for (int i = 0; i < v.Ticks.Count; i++) v.Ticks[i].color = i < lv ? S.Teal : S.WaitFill;
            }
            foreach (var (line, from, _) in _links)
                line.color = LineTree.Level(_s, from) >= 1 && PrereqLevelMet(from) ? S.Teal : S.Line;

            RefreshDetail(selNode);
        }

        /// <summary>つながりの線の元のノードが、次のノードの前提の段まで上がっているか。</summary>
        private bool PrereqLevelMet(string from)
        {
            foreach (var n in LineTree.Nodes(_s))
                foreach (var (id, level) in n.Requires)
                    if (id == from && LineTree.Level(_s, id) < level) return false;
            return true;
        }

        private string Prereq(LineTreeNode n) => LineTree.MissingRequirementsText(_s, n).Replace("前提: ", "前提：");

        private void RefreshDetail(LineTreeNode n)
        {
            if (n == null) return;
            if (_detailIconFor != n.Id)
            {
                _detailIconFor = n.Id;
                for (int i = _detailIconBox.childCount - 1; i >= 0; i--)
                {
                    var ch = _detailIconBox.GetChild(i);
                    if (ch.name != "Edge") Destroy(ch.gameObject);
                }
                var icon = NodeIcon(_detailIconBox, n, 84);
                S.Stretch(icon, 8, 8, 8, 8);
                for (int i = _dTicks.childCount - 1; i >= 0; i--) Destroy(_dTicks.GetChild(i).gameObject);
                for (int i = 0; i < n.MaxLevel; i++)
                {
                    var tick = S.Image(_dTicks, "Tick" + i, null, S.WaitFill);
                    S.Place(tick.rectTransform, i * 28, 0, 22, 8);
                }
            }
            int lv = LineTree.Level(_s, n.Id);
            for (int i = 0; i < _dTicks.childCount; i++)
                _dTicks.GetChild(i).GetComponent<Image>().color = i < lv ? S.Teal : S.WaitFill;
            var look = LineTreeScreen.Look(_s, n);
            _dGroup.text = LineTree.GroupName(n.Group);
            _dName.text = n.Name;
            _dLevel.text = look == LineTreeLook.Maxed ? $"{lv}/{n.MaxLevel}段  <color=#46D6C8>買い切り</color>"
                : $"{lv}/{n.MaxLevel}段 → <color=#46D6C8>{lv + 1}/{n.MaxLevel}段</color>";

            var rows = LineTreeScreen.Effect(_s, n);
            for (int i = 0; i < _dRows.Count; i++)
            {
                bool on = i < rows.Count;
                _dRows[i].row.SetActive(on);
                if (!on) continue;
                var r = rows[i];
                _dRows[i].label.text = r.Label;
                string unit = r.Unit.Length > 0 ? $"<size=55%><color=#9BB6B4> {r.Unit}</color></size>" : "";
                _dRows[i].value.text = string.IsNullOrEmpty(r.After)
                    ? r.Now + unit
                    : $"{r.Now} <color=#9BB6B4>→</color> <color=#46D6C8>{r.After}</color>{unit}";
            }

            double cost = LineTree.NextCost(_s, n);
            switch (look)
            {
                case LineTreeLook.Maxed:
                    _dPrice.text = "<color=#46D6C8>買い切り</color>";
                    _dAfterLabel.text = "";
                    _dAfter.text = "";
                    S.SetLabel(_treeBuy, "買い切り");
                    S.SetEnabled(_treeBuy, false);
                    break;
                case LineTreeLook.Locked:
                    _dPrice.text = $"{Num(cost)} Cr";
                    _dAfterLabel.text = "";
                    _dAfter.text = $"<color=#5D7A7B>{Prereq(n)}</color>";
                    S.SetLabel(_treeBuy, "前提が足りない");
                    S.SetEnabled(_treeBuy, false);
                    break;
                case LineTreeLook.NeedMoney:
                    _dPrice.text = $"{Num(cost)} Cr";
                    _dAfterLabel.text = "買える場所";
                    _dAfter.text = "スキルショップのカード";
                    S.SetLabel(_treeBuy, "スキルショップで買う");
                    S.SetEnabled(_treeBuy, false);
                    break;
                default:
                    _dPrice.text = $"{Num(cost)} Cr";
                    _dAfterLabel.text = "買える場所";
                    _dAfter.text = "スキルショップのカード";
                    S.SetLabel(_treeBuy, "スキルショップで買う");
                    S.SetEnabled(_treeBuy, false);
                    break;
            }
        }
    }
}
