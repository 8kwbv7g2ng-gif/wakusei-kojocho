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
    /// 着陸プロトコル (Issue #132。Tools/design-mock-landing-protocol)。
    ///
    /// - 惑星に着いたら (はじめから・脱出のあと) 3 枚から 1 つ選ぶ。選ぶまで工場も酸素も止まっている
    /// - 選んだものはランが終わるまで効く。同じものを引けば重ねがけ (II・III)
    /// - 下の帯の右に、持っているプロトコルの小さな札。タップで一覧
    /// - プロトコルの絵はまだ無いので、札の文字 (×2・½ など) を大きく出す
    /// </summary>
    public sealed partial class LineGame
    {
        private const float ProtoCardW = 440, ProtoCardH = 580, ProtoCardGap = 40;

        private GameObject _protoPick, _protoList;
        private TextMeshProUGUI _protoPickSub;
        private RectTransform _protoPickOwned, _protoStripIcons, _protoListBox;
        private TextMeshProUGUI _protoStripLabel;
        private readonly ProtoCardView[] _protoCards = new ProtoCardView[LineProtocols.Choices];
        private string _protoPickSig, _protoStripSig;
        private RectTransform _protoRow, _protoStripRt; // 案内の手順1で囲む (LineGame.Tutorial.cs)

        private sealed class ProtoCardView
        {
            public Image Root, Edge;
            public RectTransform Well;
            public TextMeshProUGUI Rarity, Group, Name, Effect, Stack, Cost, StackTag;
            public GameObject CostBox, TagBox;
            public Button Pick;
        }

        /// <summary>選んでいる途中 (カードを出している間は、工場・酸素・案内を止める)。</summary>
        private bool ProtocolOpen => !_demo && LineProtocols.IsPicking(_s);

        private static Color RarityColor(int r) => r >= 3 ? S.Hex(0xFFE9A8) : r == 2 ? S.Gold : S.Hex(0xD9B860);
        private static Color RarityEdge(int r) => r >= 3 ? S.Gold : r == 2 ? S.Gold : S.Hex(0xB8963E);
        private static string RarityLabel(int r) => (r >= 3 ? "伝説 " : r == 2 ? "エピック " : "レア ") + new string('◆', Mathf.Clamp(r, 1, 3));
        private static readonly Color CostRed = S.Hex(0xFF6B5E);

        private static Color GroupColor(LineProtocolGroup g) => g switch
        {
            LineProtocolGroup.Line => S.Hex(0xFFA25A),
            LineProtocolGroup.Merge => S.Hex(0x8FB8FF),
            LineProtocolGroup.Money => S.Gold,
            LineProtocolGroup.Shop => S.Hex(0xFF8FB8),
            LineProtocolGroup.OxygenShip => S.Hex(0xCFF6F2),
            LineProtocolGroup.Event => S.Hex(0x9CC4FF),
            _ => CostRed,
        };

        private string PlanetLabel => LineLayouts.PlanetName(_s.Planet);

        // ================= 作る =================

        private void BuildProtocolLayers()
        {
            BuildProtocolPick();
            BuildProtocolList();
        }

        private void BuildProtocolPick()
        {
            _protoPick = new GameObject("ProtocolPick", typeof(RectTransform));
            _protoPick.transform.SetParent(_root, false);
            S.Stretch((RectTransform)_protoPick.transform);
            var dim = _protoPick.AddComponent<Image>();
            dim.color = new Color(2 / 255f, 8 / 255f, 12 / 255f, 0.86f);
            var t = _protoPick.transform;

            var en = L(t, "Eyebrow", "LANDING PROTOCOL", 18, S.Sub, TextAlignmentOptions.Center);
            en.characterSpacing = 30;
            TopBand(en.rectTransform, 40, 26, 0, 0);
            var title = L(t, "Title", "着陸プロトコル", 48, S.Text, TextAlignmentOptions.Center);
            TopBand(title.rectTransform, 70, 60, 0, 0);
            _protoPickSub = L(t, "Sub", "", 24, S.Text, TextAlignmentOptions.Center);
            TopBand(_protoPickSub.rectTransform, 136, 34, 200, 200);
            S.Fit(_protoPickSub, 16);
            var stop = L(t, "Stop", "選ばないと始まらない（工場は止まっている）", 18, S.Sub, TextAlignmentOptions.Center);
            TopBand(stop.rectTransform, 174, 26, 0, 0);

            // 右上: 酸素は止まっている
            var pause = S.Image(t, "Paused", S.Cut(4), new Color(0, 0, 0, 0));
            var prt = pause.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(1, 1);
            prt.anchoredPosition = new Vector2(-40, -40);
            prt.sizeDelta = new Vector2(196, 36);
            var pe = S.Image(prt, "Edge", S.CutRing(4, 1), S.Hex(0x2E7E78));
            S.Stretch(pe.rectTransform);
            var pl = L(prt, "Label", "酸素は止まっている", 18, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(pl.rectTransform);

            var row = S.Rect(t, "Cards");
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 1);
            row.pivot = new Vector2(0.5f, 1);
            float total = LineProtocols.Choices * ProtoCardW + (LineProtocols.Choices - 1) * ProtoCardGap;
            row.sizeDelta = new Vector2(total, ProtoCardH);
            row.anchoredPosition = new Vector2(0, -228);
            _protoRow = row;
            for (int i = 0; i < _protoCards.Length; i++)
                _protoCards[i] = BuildProtoCard(row, i, i * (ProtoCardW + ProtoCardGap));

            // 下: このランのプロトコル
            var strip = S.Image(t, "Owned", S.Cut(10), new Color(8 / 255f, 22 / 255f, 30 / 255f, 0.95f));
            var srt = strip.rectTransform;
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 1);
            srt.pivot = new Vector2(0.5f, 1);
            srt.anchoredPosition = new Vector2(0, -900);
            srt.sizeDelta = new Vector2(760, 88);
            var se = S.Image(srt, "Edge", S.CutRing(10, 1), S.Line);
            S.Stretch(se.rectTransform);
            var sl = L(srt, "Label", "このランのプロトコル", 18, S.Sub);
            S.Place(sl.rectTransform, 20, 30, 190, 28);
            _protoPickOwned = S.Rect(srt, "Icons");
            S.Place(_protoPickOwned, 216, 12, 530, 64);
            _protoPick.SetActive(false);
        }

        private ProtoCardView BuildProtoCard(Transform row, int index, float x)
        {
            var v = new ProtoCardView();
            v.Root = S.Image(row, "ProtoCard" + index, S.Cut(16), S.Hex(0x0A1C24, 0.97f));
            S.Place(v.Root.rectTransform, x, 0, ProtoCardW, ProtoCardH);
            v.Edge = S.Image(v.Root.transform, "Edge", S.CutRing(16, 2), S.Hex(0xB8963E));
            S.Stretch(v.Edge.rectTransform);
            var c = v.Root.transform;
            float w = ProtoCardW - 56;
            v.Rarity = L(c, "Rarity", "", 20, S.Gold);
            S.Place(v.Rarity.rectTransform, 28, 22, w * 0.6f, 28);
            v.Group = L(c, "Group", "", 18, S.Sub, TextAlignmentOptions.Right);
            S.Place(v.Group.rectTransform, 28 + w * 0.4f, 22, w * 0.6f, 28);

            v.Well = S.Rect(c, "Well");
            S.Place(v.Well, (ProtoCardW - 150) / 2f, 66, 150, 150);

            v.Name = L(c, "Name", "", 36, S.Text, TextAlignmentOptions.Center);
            S.Place(v.Name.rectTransform, 28, 236, w, 48);
            S.Fit(v.Name, 20);
            v.Effect = L(c, "Effect", "", 24, S.Teal, TextAlignmentOptions.Center);
            S.Place(v.Effect.rectTransform, 28, 290, w, 76);
            v.Effect.textWrappingMode = TextWrappingModes.Normal;
            S.Fit(v.Effect, 16);

            var cost = S.Image(c, "CostBox", null, new Color(0, 0, 0, 0));
            S.Place(cost.rectTransform, 28, 372, w, 44);
            var ce = S.Image(cost.transform, "Edge", S.CutRing(4, 1), S.Hex(0x7A3330));
            S.Stretch(ce.rectTransform);
            v.Cost = L(cost.transform, "Text", "", 19, S.Hex(0xFFD0CB), TextAlignmentOptions.Center);
            S.Stretch(v.Cost.rectTransform, 10, 0, 10, 0);
            S.Fit(v.Cost, 13);
            v.CostBox = cost.gameObject;

            v.Stack = L(c, "Stack", "", 16, S.Sub, TextAlignmentOptions.Center);
            S.Place(v.Stack.rectTransform, 28, 432, w, 40);
            v.Stack.textWrappingMode = TextWrappingModes.Normal;
            S.Fit(v.Stack, 12);

            int i = index;
            v.Pick = S.Button(c, "Pick", "これにする", S.ButtonKind.Primary, 26, () => OnPickProtocol(i), _font);
            S.Place((RectTransform)v.Pick.transform, 28, ProtoCardH - 24 - 64, w, 64);

            // 重ねがけの札 (持っているものを引いたとき。カードの上の縁に掛ける)
            var tag = S.Image(c, "StackTag", S.Cut(4), S.Teal);
            var trt = tag.rectTransform;
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 1);
            trt.anchoredPosition = new Vector2(0, 16);
            trt.sizeDelta = new Vector2(180, 32);
            v.StackTag = L(trt, "Text", "", 18, S.Bg, TextAlignmentOptions.Center);
            S.Stretch(v.StackTag.rectTransform);
            v.TagBox = tag.gameObject;
            return v;
        }

        /// <summary>プロトコルの絵の代わり: 枠 (レア度の色・代償つきは赤) に札の文字、右上に ◆、右下に II・III。</summary>
        private RectTransform ProtoIcon(Transform parent, LineProtocolDef d, int level, float size)
        {
            bool cost = d.Group == LineProtocolGroup.Cost;
            var well = S.Image(parent, "P-" + d.Id, S.Cut(size >= 100 ? 10 : 4),
                d.Rarity >= 3 ? S.Hex(0x3A2E10) : d.Rarity == 2 ? S.Hex(0x1E2418) : S.Hex(0x081820));
            var rt = well.rectTransform;
            var edge = S.Image(rt, "Edge", S.CutRing(size >= 100 ? 10 : 4, size >= 100 ? 3 : 2), cost ? CostRed : RarityEdge(d.Rarity));
            S.Stretch(edge.rectTransform);
            if (d.Rarity >= 3 && size >= 100)
            {
                var glow = S.Image(rt, "Glow", S.Glow(), new Color(1f, 0.83f, 0.42f, 0.35f));
                S.Stretch(glow.rectTransform, -18, -18, -18, -18);
                glow.transform.SetAsFirstSibling();
            }
            var badge = L(rt, "Badge", d.Badge, size * 0.34f, cost ? S.Hex(0xFFD0CB) : S.Text, TextAlignmentOptions.Center);
            S.Stretch(badge.rectTransform, 4, 4, 4, 4);
            S.Fit(badge, 10);
            var dia = L(rt, "Dia", new string('◆', Mathf.Clamp(d.Rarity, 1, 3)), Mathf.Max(9, size * 0.12f), S.Gold, TextAlignmentOptions.TopRight, false);
            S.Stretch(dia.rectTransform, 2, 1, 4, 0);
            if (cost)
            {
                var bang = L(rt, "Cost", "!", Mathf.Max(10, size * 0.16f), CostRed, TextAlignmentOptions.TopLeft, false);
                S.Stretch(bang.rectTransform, 5, 1, 2, 0);
            }
            string roman = LineProtocols.Roman(level);
            if (roman.Length > 0)
            {
                var rm = L(rt, "Roman", roman, Mathf.Max(11, size * 0.2f), S.Teal, TextAlignmentOptions.BottomRight, false);
                S.Stretch(rm.rectTransform, 2, 0, 5, 2);
            }
            return rt;
        }

        // ================= 選ぶ =================

        private void RefreshProtocolPick()
        {
            if (_protoPick == null) return;
            bool show = ProtocolOpen && !EscapeOpen;
            if (_protoPick.activeSelf != show) _protoPick.SetActive(show);
            if (!show) { _protoPickSig = null; return; }
            string sig = string.Join(",", _s.ProtocolOffer) + "|" + string.Join(",", _s.ProtocolOrder) + "|" + _s.Protocols.Count;
            if (sig == _protoPickSig) return;
            _protoPickSig = sig;
            _protoPickSub.text = $"{PlanetLabel} に着陸（惑星 {_s.Planet}）　<color=#46D6C8>1 つ選ぶ・無料・ランが終わるまで効く</color>";
            float total = _s.ProtocolOffer.Count * ProtoCardW + Math.Max(0, _s.ProtocolOffer.Count - 1) * ProtoCardGap;
            float x0 = (LineProtocols.Choices * ProtoCardW + (LineProtocols.Choices - 1) * ProtoCardGap - total) / 2f;
            for (int i = 0; i < _protoCards.Length; i++)
            {
                var v = _protoCards[i];
                var d = i < _s.ProtocolOffer.Count ? LineProtocols.Find(_s.ProtocolOffer[i]) : null;
                v.Root.gameObject.SetActive(d != null);
                if (d == null) continue;
                S.Place(v.Root.rectTransform, x0 + i * (ProtoCardW + ProtoCardGap), 0, ProtoCardW, ProtoCardH);
                int have = LineProtocols.Level(_s, d.Id), next = have + 1;
                bool cost = d.Group == LineProtocolGroup.Cost;
                v.Rarity.text = RarityLabel(d.Rarity);
                v.Rarity.color = RarityColor(d.Rarity);
                v.Group.text = cost ? "代償つき" : LineProtocols.GroupName(d.Group);
                v.Group.color = GroupColor(d.Group);
                v.Edge.color = cost ? CostRed : RarityEdge(d.Rarity);
                v.Edge.sprite = S.CutRing(16, d.Rarity >= 2 || cost ? 3 : 2);
                v.Root.color = d.Rarity >= 3 ? S.Hex(0x2A2410, 0.97f) : S.Hex(0x0A1C24, 0.97f);
                for (int k = v.Well.childCount - 1; k >= 0; k--) Destroy(v.Well.GetChild(k).gameObject);
                var icon = ProtoIcon(v.Well, d, next, 150);
                S.Stretch(icon);
                string roman = LineProtocols.Roman(next);
                v.Name.text = roman.Length > 0 ? $"{d.Name} {roman}" : d.Name;
                v.Effect.text = d.EffectAt(next);
                v.CostBox.SetActive(!string.IsNullOrEmpty(d.Cost));
                v.Cost.text = string.IsNullOrEmpty(d.Cost) ? "" : $"<color=#FF6B5E>代償</color>　{d.Cost}";
                v.Stack.text = "重ねると　" + d.StackText;
                v.TagBox.SetActive(have > 0);
                v.StackTag.text = have > 0 ? $"重ねがけ → {roman}" : "";
            }
            FillOwnedIcons(_protoPickOwned, 56, 64, 8);
        }

        /// <summary>持っているプロトコルの小さな札を並べる (足りない分は空の枠)。</summary>
        private void FillOwnedIcons(RectTransform box, float size, float step, int slots)
        {
            if (box == null) return;
            for (int k = box.childCount - 1; k >= 0; k--) Destroy(box.GetChild(k).gameObject);
            var owned = LineProtocols.Owned(_s);
            int n = Math.Max(slots, owned.Count);
            float k2 = Mathf.Min(1f, box.rect.width > 0 ? box.rect.width / (n * step) : 1f);
            for (int i = 0; i < n; i++)
            {
                if (i < owned.Count)
                {
                    var rt = ProtoIcon(box, owned[i], LineProtocols.Level(_s, owned[i].Id), size * k2);
                    S.Place(rt, i * step * k2, (box.rect.height - size * k2) / 2f, size * k2, size * k2);
                }
                else
                {
                    var em = S.Image(box, "Empty", S.CutRing(4, 1), S.Hex(0x24434C));
                    S.Place(em.rectTransform, i * step * k2, (box.rect.height - size * k2) / 2f, size * k2, size * k2);
                }
            }
        }

        private void OnPickProtocol(int index)
        {
            if (!ProtocolOpen || index < 0 || index >= _s.ProtocolOffer.Count) return;
            var c = LineProtocols.Find(_s.ProtocolOffer[index]);
            // 設定「危ない操作の確認」: 代償つきは確かめてから
            if (c != null && !string.IsNullOrEmpty(c.Cost))
                ConfirmDanger($"「{c.Name}」を選びますか？", c.EffectAt(LineProtocols.Level(_s, c.Id) + 1), $"代償：{c.Cost}", "選ぶ", () => PickProtocol(index));
            else PickProtocol(index);
        }

        private void PickProtocol(int index)
        {
            if (!ProtocolOpen || index < 0 || index >= _s.ProtocolOffer.Count) return;
            var d = LineProtocols.Find(_s.ProtocolOffer[index]);
            if (d == null || !LineProtocols.Pick(_s, index)) { Sound(Sfx.Fail); return; }
            Sound(Sfx.Purchase);
            int lv = LineProtocols.Level(_s, d.Id);
            string roman = LineProtocols.Roman(lv);
            _protoPickSig = null;
            _protoStripSig = null;
            RefreshProtocolPick();
            ShowToast($"{d.Name}{(roman.Length > 0 ? " " + roman : "")} を手に入れた", d.EffectAt(lv),
                string.IsNullOrEmpty(d.Cost) ? null : $"<color=#FF6B5E>代償</color>　{d.Cost}", GroupColor(d.Group), 3.2f);
            Say($"着陸プロトコル「{d.Name}{(roman.Length > 0 ? " " + roman : "")}」: {d.EffectAt(lv)}");
            Save();
            Refresh();
        }

        // ================= 下の帯の札・一覧 =================

        private void BuildProtocolStrip(RectTransform parent)
        {
            var btn = S.Image(parent, "ProtocolStrip", S.Cut(6), S.Hex(0x0B1F27, 0.8f));
            btn.raycastTarget = true;
            var rt = btn.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0.5f);
            rt.anchoredPosition = new Vector2(-12, 0);
            rt.sizeDelta = new Vector2(312, 60);
            _protoStripRt = rt;
            var e = S.Image(rt, "Edge", S.CutRing(6, 1), S.Line);
            S.Stretch(e.rectTransform);
            var b = btn.gameObject.AddComponent<Button>();
            b.targetGraphic = btn;
            b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => { Sound(Sfx.Click); OpenProtocolList(); });
            _protoStripLabel = L(rt, "Label", "プロトコル", 16, S.Sub); // 「プロトコル」が1行に収まる幅
            S.Place(_protoStripLabel.rectTransform, 8, 4, 92, 52);
            _protoStripLabel.textWrappingMode = TextWrappingModes.Normal;
            _protoStripLabel.lineSpacing = -10;
            _protoStripIcons = S.Rect(rt, "Icons");
            S.Place(_protoStripIcons, 102, 8, 202, 44);
        }

        private void RefreshProtocolStrip()
        {
            if (_protoStripIcons == null) return;
            string sig = string.Join(",", _s.ProtocolOrder) + "|" + string.Join(",", _s.Protocols.Values);
            if (sig == _protoStripSig) return;
            _protoStripSig = sig;
            for (int k = _protoStripIcons.childCount - 1; k >= 0; k--) Destroy(_protoStripIcons.GetChild(k).gameObject);
            var owned = LineProtocols.Owned(_s);
            _protoStripLabel.text = owned.Count == 0 ? "プロトコル\n<color=#5D7A7B>なし</color>" : $"プロトコル\n<color=#E8F3F1>{owned.Count}</color>";
            const int max = 4;
            for (int i = 0; i < owned.Count && i < max; i++)
            {
                var rt = ProtoIcon(_protoStripIcons, owned[i], LineProtocols.Level(_s, owned[i].Id), 44);
                S.Place(rt, i * 52, 0, 44, 44);
            }
            if (owned.Count > max)
            {
                var more = L(_protoStripIcons, "More", $"+{owned.Count - max}", 20, S.Sub, TextAlignmentOptions.Center);
                S.Place(more.rectTransform, max * 52, 0, 44, 44);
            }
        }

        private void BuildProtocolList()
        {
            _protoList = new GameObject("ProtocolList", typeof(RectTransform));
            _protoList.transform.SetParent(_root, false);
            S.Stretch((RectTransform)_protoList.transform);
            var dim = _protoList.AddComponent<Image>();
            dim.color = new Color(0, 0, 0, 0.45f);
            var close = _protoList.AddComponent<Button>();
            close.targetGraphic = dim;
            close.transition = Selectable.Transition.None;
            close.navigation = new Navigation { mode = Navigation.Mode.None };
            close.onClick.AddListener(() => { Sound(Sfx.Click); _protoList.SetActive(false); });
            var box = S.Panel(_protoList.transform, "Box", S.Hex(0x081820, 0.97f), S.Line, 12);
            _protoListBox = box.rectTransform;
            _protoListBox.anchorMin = _protoListBox.anchorMax = _protoListBox.pivot = new Vector2(1, 0);
            _protoListBox.anchoredPosition = new Vector2(-ChainR - 12, SideX + BottomH + 12);
            _protoListBox.sizeDelta = new Vector2(640, 200);
            box.raycastTarget = true; // 中を押しても閉じない
            _protoList.SetActive(false);
        }

        private void OpenProtocolList()
        {
            if (_protoList == null) return;
            var box = _protoListBox;
            for (int k = box.childCount - 1; k >= 0; k--)
                if (box.GetChild(k).name != "Edge" && box.GetChild(k).name != "Corner") Destroy(box.GetChild(k).gameObject);
            var owned = LineProtocols.Owned(_s);
            var title = L(box, "Title", $"このランのプロトコル（{owned.Count}）", 26, S.Text);
            S.Place(title.rectTransform, 24, 18, 592, 36);
            float y = 66;
            if (owned.Count == 0)
            {
                var none = L(box, "None", "まだ無い。惑星に着いたら 3 枚から 1 つ選べる", 20, S.Sub);
                S.Place(none.rectTransform, 24, y, 592, 30);
                y += 40;
            }
            foreach (var d in owned)
            {
                int lv = LineProtocols.Level(_s, d.Id);
                bool hasCost = !string.IsNullOrEmpty(d.Cost);
                float rowH = hasCost ? 92 : 72;
                var icon = ProtoIcon(box, d, lv, 60);
                S.Place(icon, 24, y + (rowH - 60) / 2f - 4, 60, 60);
                string roman = LineProtocols.Roman(lv);
                var nm = L(box, "Name", roman.Length > 0 ? $"{d.Name} {roman}" : d.Name, 22, S.Text);
                S.Place(nm.rectTransform, 100, y, 516, 30);
                var ef = L(box, "Effect", d.EffectAt(lv), 18, S.Teal);
                S.Place(ef.rectTransform, 100, y + 30, 516, 26);
                S.Fit(ef, 12);
                if (hasCost)
                {
                    var co = L(box, "Cost", $"代償：{d.Cost}", 17, S.Hex(0xFF8F84));
                    S.Place(co.rectTransform, 100, y + 56, 516, 26);
                    S.Fit(co, 12);
                }
                y += rowH;
            }
            var foot = L(box, "Foot", "次の惑星に着いたら、また 1 つ選べる", 17, S.Dim);
            S.Place(foot.rectTransform, 24, y + 4, 592, 26);
            box.sizeDelta = new Vector2(640, Mathf.Min(900, y + 44));
            _protoList.SetActive(true);
            _protoList.transform.SetAsLastSibling();
        }

        // ================= 確かめ用 =================

        private void ProbeProtocol(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "deal")
            {
                if (_s.RunSeed == 0) _s.RunSeed = 1;
                LineProtocols.Deal(_s);
            }
            else if (a == "pick" && p.Length > 2 && int.TryParse(p[2], out int i)) PickProtocol(i); // 確認用の操作は、代償つきの確認ダイアログを飛ばして直接選ぶ (出るカードが変わっても、確認用の画面が止まらないように)
            else if (a == "add" && p.Length > 2)
            {
                var d = LineProtocols.Find(p[2]);
                if (d == null) return;
                _s.Protocols[d.Id] = Math.Min(d.MaxLevel, LineProtocols.Level(_s, d.Id) + 1);
                if (!_s.ProtocolOrder.Contains(d.Id)) _s.ProtocolOrder.Add(d.Id);
            }
            else if (a == "list") OpenProtocolList();
            else if (a == "close" && _protoList != null) _protoList.SetActive(false);
            else if (a == "clear") _s.ProtocolOffer.Clear();
        }

        private void AppendProtocolProbe(System.Text.StringBuilder sb)
        {
            sb.Append(",\"protocols\":{\"picking\":").Append(ProtocolOpen ? "true" : "false")
              .Append(",\"offer\":[");
            for (int i = 0; i < _s.ProtocolOffer.Count; i++) sb.Append(i > 0 ? "," : "").Append('"').Append(_s.ProtocolOffer[i]).Append('"');
            sb.Append("],\"owned\":[");
            var owned = LineProtocols.Owned(_s);
            for (int i = 0; i < owned.Count; i++)
                sb.Append(i > 0 ? "," : "").Append("{\"id\":\"").Append(owned[i].Id).Append("\",\"lv\":").Append(LineProtocols.Level(_s, owned[i].Id)).Append('}');
            sb.Append("]}");
        }
    }
}
