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
    /// 右のステータスの列 (モック Tools/design-mock-status)。上から 船の完成度 → 残り酸素 → 効いている効果 → アイテム の4つの箱。
    /// 「詰まりなし・スキルを見る」の欄とライン効率はなくし、詰まりは律速の工程の枠の「▼ 律速」で見せる (LineGame.Chain.cs の RefreshBlock)。
    /// 酸素の箱は LineGame.Oxygen.cs、アイテムの箱は LineGame.Ufo.cs、脱出のボタンは LineGame.Escape.cs。
    /// </summary>
    public sealed partial class LineGame
    {
        private static readonly Color BoxFill = new Color(8 / 255f, 24 / 255f, 32 / 255f, 0.82f);
        private static readonly Color BarBack = S.Hex(0x173038);
        private static readonly Color FxRowFill = S.Hex(0x0A1E27);
        private static readonly Color FxRowFillBad = S.Hex(0x1E0F12);
        private static readonly Color BadRed = S.Hex(0xFF6B5E);
        private static readonly Color CellEdge = S.Hex(0x2E5E66);
        private const float ShipH = 178, OxH = 196, ItemsH = 252, BoxGap = 10, BoxPad = 18;
        private const float FxTop = 52, FxRowH = 62, FxRowGap = 8, FxMoreH = 30;

        private RectTransform _complArea; // 船の箱 (案内の手順5で囲む)
        private RectTransform _complFill;
        private TextMeshProUGUI _shipPct, _shipGoal, _shipNow, _etaLabel, _etaValue;

        private sealed class FxRowView
        {
            public RectTransform Rect;
            public Image Back, Bar, Icon, Fill;
            public TextMeshProUGUI Name, Time, Detail, Badge;
            public string IconKey;
        }

        private RectTransform _fxBox;
        private TextMeshProUGUI _fxCount, _fxMoreText;
        private GameObject _fxEmpty, _fxMore;
        private readonly FxRowView[] _fxRows = new FxRowView[8];
        private readonly Dictionary<string, double> _fxMax = new Dictionary<string, double>();

        // ================= 作る =================

        private void BuildStatus()
        {
            var rt = S.Rect(_root, "Status");
            _statusPanel = rt;
            rt.anchorMin = new Vector2(1, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(1, 1);
            rt.offsetMin = new Vector2(-(SideX + SideW), SideX);
            rt.offsetMax = new Vector2(-SideX, -ColumnTop);
            var t = rt.transform;
            const float iw = SideW - BoxPad * 2;

            // ---- 船の完成度 ----
            var ship = StatusBox(t, "Ship");
            Row(ship.rectTransform, 0, ShipH);
            _complArea = ship.rectTransform;
            var sb = ship.transform;
            var lb = L(sb, "ShipLabel", "船の完成度", 22, S.Teal);
            S.Place(lb.rectTransform, BoxPad, 38, 200, 30);
            _shipPct = L(sb, "ShipPct", "", 60, S.Text, TextAlignmentOptions.Right);
            S.Place(_shipPct.rectTransform, BoxPad + 150, 8, iw - 150, 64);
            S.Fit(_shipPct, 30);
            _complFill = BarIn(sb, "ShipBar", BoxPad, 80, iw, 10, S.Orange);
            _shipGoal = L(sb, "ShipGoal", "", 18, S.Sub);
            S.Place(_shipGoal.rectTransform, BoxPad, 102, iw / 2, 26);
            S.Fit(_shipGoal, 11);
            _shipNow = L(sb, "ShipNow", "", 18, S.Sub, TextAlignmentOptions.Right);
            S.Place(_shipNow.rectTransform, BoxPad + iw / 2, 102, iw / 2, 26);
            S.Fit(_shipNow, 11);
            _etaLabel = L(sb, "EtaLabel", "完成まで", 18, S.Sub);
            S.Place(_etaLabel.rectTransform, BoxPad, 136, 120, 28);
            _etaValue = L(sb, "EtaValue", "", 22, S.Text, TextAlignmentOptions.Right);
            S.Place(_etaValue.rectTransform, BoxPad + 96, 134, iw - 96, 30);
            S.Fit(_etaValue, 12);
            BuildEscapeButton(sb, iw); // 完成したら「脱出する」(Issue #76)。目標・完成までの欄に重ねる

            // ---- 残り酸素 (Issue #80) ----
            var ox = StatusBox(t, "Oxygen");
            Row(ox.rectTransform, ShipH + BoxGap, OxH);
            BuildOxygenBlock(ox, iw); // LineGame.Oxygen.cs

            // ---- アイテム (Issue #81。下に寄せる) ----
            var items = StatusBox(t, "Items");
            var irt = items.rectTransform;
            irt.anchorMin = new Vector2(0, 0);
            irt.anchorMax = new Vector2(1, 0);
            irt.pivot = new Vector2(0.5f, 0);
            irt.offsetMin = Vector2.zero;
            irt.offsetMax = new Vector2(0, ItemsH);
            BuildItemsBlock(items.transform, iw); // LineGame.Ufo.cs

            // ---- 効いている効果 (酸素とアイテムのあいだを埋める) ----
            var fx = StatusBox(t, "Effects");
            _fxBox = fx.rectTransform;
            _fxBox.anchorMin = Vector2.zero;
            _fxBox.anchorMax = Vector2.one;
            _fxBox.pivot = new Vector2(0.5f, 0.5f);
            _fxBox.offsetMin = new Vector2(0, ItemsH + BoxGap);
            _fxBox.offsetMax = new Vector2(0, -(ShipH + OxH + BoxGap * 2));
            BuildEffectsBlock(fx.transform, iw);
        }

        /// <summary>ステータスの箱: 半透明の塗り・細い縁・角カット (モックの .sx)。</summary>
        private static Image StatusBox(Transform parent, string name)
        {
            var p = S.Panel(parent, name, BoxFill, S.Line, 10);
            var corner = p.transform.Find("Corner");
            if (corner != null) corner.gameObject.SetActive(false);
            return p;
        }

        /// <summary>太さ h の棒 (地の色 #173038)。返すのは中身 (anchorMax.x で長さを変える)。</summary>
        private static RectTransform BarIn(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var back = S.Image(parent, name, null, BarBack);
            S.Place(back.rectTransform, x, y, w, h);
            var fill = S.Image(back.transform, "Fill", null, color);
            var rt = fill.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(0, 1);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        private void BuildEffectsBlock(Transform box, float iw)
        {
            var head = L(box, "FxLabel", "効いている効果", 22, S.Teal);
            S.Place(head.rectTransform, BoxPad, 14, 220, 30);
            _fxCount = L(box, "FxCount", "", 18, S.Sub, TextAlignmentOptions.Right);
            S.Place(_fxCount.rectTransform, BoxPad + 200, 18, iw - 200, 26);

            for (int i = 0; i < _fxRows.Length; i++)
            {
                var v = new FxRowView();
                v.Back = S.Image(box, "Fx" + i, null, FxRowFill);
                v.Rect = v.Back.rectTransform;
                S.Place(v.Rect, BoxPad, FxTop + i * (FxRowH + FxRowGap), iw, FxRowH);
                var r = v.Rect.transform;
                v.Bar = S.Image(r, "Bar", null, S.Teal);
                S.Place(v.Bar.rectTransform, 0, 0, 3, FxRowH);
                var tile = S.Image(r, "Tile", S.Cut(4), S.Hex(0x0F2A32));
                S.Place(tile.rectTransform, 10, 9, 44, 44);
                var tileEdge = S.Image(tile.transform, "Edge", S.CutRing(4, 1), S.Line);
                S.Stretch(tileEdge.rectTransform);
                v.Icon = S.Image(tile.transform, "Icon", MaskSprite("fr-diamond", FrontierIcon("diamond")), S.Teal, false);
                S.Place(v.Icon.rectTransform, 9, 5, 26, 26);
                v.IconKey = "diamond";
                v.Badge = L(tile.transform, "Badge", "", 13, S.Text, TextAlignmentOptions.Right);
                S.Place(v.Badge.rectTransform, 0, 28, 42, 16);
                S.Fit(v.Badge, 9);
                v.Name = L(r, "Name", "", 19, S.Text);
                S.Place(v.Name.rectTransform, 64, 6, iw - 64 - 76, 26);
                S.Fit(v.Name, 12);
                v.Time = L(r, "Time", "", 18, S.Teal, TextAlignmentOptions.Right);
                S.Place(v.Time.rectTransform, iw - 84, 7, 76, 26);
                v.Detail = L(r, "Detail", "", 14, S.Sub);
                S.Place(v.Detail.rectTransform, 64, 32, iw - 72, 20);
                S.Fit(v.Detail, 10);
                v.Fill = S.Image(r, "Progress", null, BarBack);
                S.Place(v.Fill.rectTransform, 64, 53, iw - 72, 4);
                var pf = S.Image(v.Fill.transform, "Fill", null, S.Teal);
                pf.rectTransform.anchorMin = Vector2.zero;
                pf.rectTransform.anchorMax = new Vector2(0, 1);
                pf.rectTransform.offsetMin = pf.rectTransform.offsetMax = Vector2.zero;
                v.Back.gameObject.SetActive(false);
                _fxRows[i] = v;
            }

            var more = S.Image(box, "FxMore", S.CutRing(2, 1), S.Line);
            S.Place(more.rectTransform, BoxPad, FxTop, iw, FxMoreH);
            _fxMore = more.gameObject;
            _fxMoreText = L(more.transform, "Label", "", 16, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(_fxMoreText.rectTransform);
            _fxMore.SetActive(false);

            // 何も効いていないとき: 点線の箱
            var empty = S.Image(box, "FxEmpty", S.Dashed(), CellEdge);
            empty.type = Image.Type.Tiled;
            var ert = empty.rectTransform;
            ert.anchorMin = Vector2.zero;
            ert.anchorMax = Vector2.one;
            ert.pivot = new Vector2(0.5f, 0.5f);
            ert.offsetMin = new Vector2(BoxPad, 16);
            ert.offsetMax = new Vector2(-BoxPad, -FxTop);
            _fxEmpty = empty.gameObject;
            var e1 = L(empty.transform, "Title", "効いている効果はない", 20, S.Sub, TextAlignmentOptions.Center);
            e1.rectTransform.anchorMin = new Vector2(0, 0.5f);
            e1.rectTransform.anchorMax = new Vector2(1, 0.5f);
            e1.rectTransform.offsetMin = new Vector2(8, 2);
            e1.rectTransform.offsetMax = new Vector2(-8, 30);
            S.Fit(e1, 12);
            var e2 = L(empty.transform, "Sub", "商船団・宝箱などで手に入る", 15, S.Dim, TextAlignmentOptions.Center);
            e2.rectTransform.anchorMin = new Vector2(0, 0.5f);
            e2.rectTransform.anchorMax = new Vector2(1, 0.5f);
            e2.rectTransform.offsetMin = new Vector2(8, -28);
            e2.rectTransform.offsetMax = new Vector2(-8, -4);
            S.Fit(e2, 10);
        }

        // ================= 表示の更新 =================

        private void RefreshStatus(LineReport r)
        {
            double c = Math.Max(0, Math.Min(1, _s.Completion));
            _shipPct.text = $"{Math.Floor(c * 100):0}<size=40%>%</size>";
            _complFill.anchorMax = new Vector2((float)c, 1);
            _shipGoal.text = $"目標 {Num(_s.ShipNeed)} Cr";
            _shipNow.text = $"いま {Num(Math.Min(_s.Earned, _s.ShipNeed))} Cr";
            string eta = _s.ShipComplete ? "完成" : LineScreen.EtaText(r.EtaSeconds);
            if (_preview != null && !_s.ShipComplete) eta += $" <color=#46D6C8>→ {LineScreen.EtaText(_preview.EtaAfterSeconds)}</color>"; // マージしたあとの目安
            _etaValue.text = eta;
            RefreshEscapeButton();
            RefreshEffects();
        }

        private void RefreshEffects()
        {
            if (_fxBox == null) return;
            var rows = LineEffects.Active(_s);
            _fxCount.text = $"{rows.Count} 件";
            _fxEmpty.SetActive(rows.Count == 0);

            // 棒の長さの元: はじめの秒数が分からない効果は、見えた中でいちばん長い残りにする
            var seen = new HashSet<string>();
            foreach (var row in rows)
            {
                seen.Add(row.Key);
                _fxMax[row.Key] = Math.Max(row.Left, _fxMax.TryGetValue(row.Key, out var m) ? m : 0);
            }
            if (_fxMax.Count > seen.Count)
            {
                var gone = new List<string>();
                foreach (var k in _fxMax.Keys) if (!seen.Contains(k)) gone.Add(k);
                foreach (var k in gone) _fxMax.Remove(k);
            }

            // 箱に入るだけ出し、入らなければ最後の1段を「ほかに N 件」にする
            float h = _fxBox.rect.height;
            int fit = Mathf.Max(0, Mathf.FloorToInt((h - FxTop - 12 + FxRowGap) / (FxRowH + FxRowGap)));
            int show = rows.Count;
            if (show > fit) show = Mathf.Max(0, Mathf.FloorToInt((h - FxTop - 12 - FxMoreH) / (FxRowH + FxRowGap)));
            show = Mathf.Min(show, _fxRows.Length);
            for (int i = 0; i < _fxRows.Length; i++)
            {
                var v = _fxRows[i];
                bool on = i < show;
                if (v.Back.gameObject.activeSelf != on) v.Back.gameObject.SetActive(on);
                if (on) FillFxRow(v, rows[i]);
            }
            bool more = show < rows.Count;
            _fxMore.SetActive(more);
            if (more)
            {
                _fxMoreText.text = $"ほかに {rows.Count - show} 件 ▼";
                ((RectTransform)_fxMore.transform).anchoredPosition = new Vector2(BoxPad, -(FxTop + show * (FxRowH + FxRowGap)));
            }
        }

        private void FillFxRow(FxRowView v, LineEffectRow row)
        {
            Color tone = row.Bad ? BadRed : row.Timeless ? S.Gold : S.Teal; // 惑星の歌は金 (レアの色。Issue #358)
            v.Back.color = row.Bad ? FxRowFillBad : FxRowFill;
            v.Bar.color = tone;
            if (v.IconKey != row.Icon)
            {
                v.IconKey = row.Icon;
                v.Icon.sprite = MaskSprite("fr-" + row.Icon, FrontierIcon(row.Icon));
            }
            v.Icon.color = row.Bad ? S.SlowRed : row.Timeless ? S.Gold : EffectIconColor(row.Icon);
            v.Badge.text = row.Badge;
            v.Name.text = (MotionPrefs.ColorAssist ? (row.Bad ? "▲ " : "＋ ") : "") + (row.Timeless ? "♪ " : "") + row.Name; // 設定「色を見分けるサポート」: 色のほかに記号でも分ける
            v.Time.text = row.Timeless ? "" : (row.LeftText ?? ShopClock(row.Left)); // 時間で切れない効果は時間も棒も出さない。闇市の行は「惑星中」(Issue #271)
            v.Time.color = row.Bad ? S.SlowRed : S.Teal;
            v.Fill.gameObject.SetActive(!row.Timeless);
            v.Detail.text = row.Detail;
            double total = Math.Max(row.Total, _fxMax.TryGetValue(row.Key, out var m) ? m : row.Left);
            var fill = (RectTransform)v.Fill.transform.GetChild(0);
            fill.anchorMax = new Vector2(total > 0 ? Mathf.Clamp01((float)(row.Left / total)) : 0, 1);
            fill.GetComponent<Image>().color = tone;
        }

        private static Color EffectIconColor(string icon) => icon switch
        {
            "speed" => S.Hex(0xFFA25A),
            "rocket" => S.Orange,
            "sale" => S.Gold,
            "credits" => S.Gold,
            "box" => S.Gold,
            "merge" => S.Hex(0xB07CFF),
            _ => S.Teal,
        };
    }
}
