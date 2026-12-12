using System;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// ラウンド (酸素の1分ごと) のショップ (Issue #84 のモック design-mock-skillshop。設備はここでだけ買える: Issue #89)。
    ///
    /// - 次のショップまでの時間はヘッダーの札に出す。0 になったら勝手に開く
    /// - 開いている間は工場も酸素も止まる (「停止中」)
    /// - カードは4枚 (今は設備のカードだけ。スキルのカードは #84 で足す)。買える分だけ何枚でも買える
    /// - 「入れ替え」で売れ残りのカードを配り直す (回すたびに値段が倍)
    /// - 「工場へ戻る」で閉じる。残りのカードは消え、次のショップまでの1分が始まる
    /// </summary>
    public sealed partial class LineGame
    {
        private const float ShopW = 1440, ShopH = 800, ShopCardW = 316, ShopCardH = 520, ShopCardGap = 24;

        private sealed class ShopCardView
        {
            public Image Root, Edge;
            public RectTransform Well;
            public TextMeshProUGUI Group, Name, Tag, Sub, Desc, Rate, Stamp;
            public Button Buy;
            public string IconStage;
            public int IconTier;
        }

        private GameObject _shopPanel;
        private readonly ShopCardView[] _shopCards = new ShopCardView[LineStore.Cards];
        private TextMeshProUGUI _shopCredits, _shopOx, _shopNext, _hdrShop;
        private Button _shopReroll;
        private Image _hdrShopBox;
        private float _shopStampUntil;
        private int _shopStampIndex = -1;

        /// <summary>ショップを開いている間 (カードが配られている間)。工場と酸素を止める。</summary>
        private bool ShopOpen => _s != null && LineStore.IsOpen(_s);

        // ---------------- 組み立て ----------------

        /// <summary>ヘッダーの「ショップ 0:42」の札 (右の並びの左隣)。</summary>
        private void BuildShopChip(RectTransform right)
        {
            _hdrShopBox = S.Image(right, "ShopChip", S.Cut(8), S.Cell);
            S.Place(_hdrShopBox.rectTransform, -186, 0, 178, 56);
            var edge = S.Image(_hdrShopBox.transform, "Edge", S.CutRing(8, 1), S.Line);
            S.Stretch(edge.rectTransform);
            _hdrShop = L(_hdrShopBox.transform, "Value", "", 24, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_hdrShop.rectTransform, 8, 2, 8, 2);
            S.Fit(_hdrShop, 14);
        }

        private void BuildShopPanel()
        {
            _shopPanel = Dim("Shop");
            var box = S.Panel(_shopPanel.transform, "Box", S.PanelFill, S.TealDeep, 14);
            Center(box.rectTransform, ShopW, ShopH);
            var b = box.transform;

            var title = L(b, "Title", "ショップ", 40, S.Text);
            S.Place(title.rectTransform, 32, 32, 220, 64);
            var credits = S.Image(b, "Credits", S.Cut(8), S.Cell);
            S.Place(credits.rectTransform, 260, 38, 220, 52);
            _shopCredits = L(credits.transform, "Value", "", 32, S.Text, TextAlignmentOptions.Right);
            S.Stretch(_shopCredits.rectTransform, 12, 2, 16, 2);
            S.Fit(_shopCredits, 18);
            var ox = S.Image(b, "Oxygen", S.Cut(8), S.Cell);
            S.Place(ox.rectTransform, 496, 38, 320, 52);
            _shopOx = L(ox.transform, "Value", "", 24, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_shopOx.rectTransform, 10, 2, 10, 2);
            S.Fit(_shopOx, 14);
            _shopNext = L(b, "Next", "", 22, S.Sub, TextAlignmentOptions.Right);
            S.Place(_shopNext.rectTransform, 840, 46, 568, 36);
            S.Fit(_shopNext, 14);
            var hr = S.Image(b, "Line", null, S.Line);
            S.Place(hr.rectTransform, 32, 110, ShopW - 64, 2);

            float total = LineStore.Cards * ShopCardW + (LineStore.Cards - 1) * ShopCardGap;
            float x0 = (ShopW - total) / 2f;
            for (int i = 0; i < LineStore.Cards; i++)
                _shopCards[i] = BuildShopCard(b, i, x0 + i * (ShopCardW + ShopCardGap), 134);

            var note = L(b, "Note", "買える分だけ何枚でも買える。工場に戻ると、残りのカードは消える。", 20, S.Dim);
            note.textWrappingMode = TextWrappingModes.Normal;
            S.Place(note.rectTransform, 32, 690, 640, 64);
            S.Fit(note, 14);
            _shopReroll = S.Button(b, "ShopReroll", "", S.ButtonKind.Normal, 24, OnShopReroll, _font);
            S.Place((RectTransform)_shopReroll.transform, 880, 694, 260, 64);
            var back = S.Button(b, "ShopBack", "工場へ戻る", S.ButtonKind.Primary, 28, OnShopClose, _font);
            S.Place((RectTransform)back.transform, 1156, 688, 252, 76);
            _shopPanel.SetActive(false);
        }

        private ShopCardView BuildShopCard(Transform parent, int index, float x, float y)
        {
            var v = new ShopCardView();
            v.Root = S.Image(parent, "ShopCard" + index, S.Cut(14), S.Hex(0x0F2A33));
            S.Place(v.Root.rectTransform, x, y, ShopCardW, ShopCardH);
            v.Edge = S.Image(v.Root.transform, "Edge", S.CutRing(14, 2), S.Line);
            S.Stretch(v.Edge.rectTransform);
            var c = v.Root.transform;
            float w = ShopCardW - 40;

            v.Group = L(c, "Group", "設備", 16, S.Sub, TextAlignmentOptions.Center);
            S.Place(v.Group.rectTransform, 20, 20, w, 26);
            var well = S.Image(c, "Well", null, S.Hex(0x0A1A22));
            S.Place(well.rectTransform, (ShopCardW - 132) / 2f, 52, 132, 132);
            var wellEdge = S.Image(well.transform, "Edge", S.CutRing(1, 1), S.TealDeep);
            S.Stretch(wellEdge.rectTransform);
            v.Well = well.rectTransform;
            v.Name = L(c, "Name", "", 28, S.Text, TextAlignmentOptions.Center);
            S.Place(v.Name.rectTransform, 20, 196, w, 40);
            S.Fit(v.Name, 16);
            v.Tag = L(c, "Tag", "", 18, S.Sub, TextAlignmentOptions.Center);
            S.Place(v.Tag.rectTransform, 20, 240, w, 30);
            S.Fit(v.Tag, 12);
            v.Sub = L(c, "Sub", "", 16, S.Sub, TextAlignmentOptions.Center);
            S.Place(v.Sub.rectTransform, 20, 272, w, 26);
            S.Fit(v.Sub, 11);
            v.Desc = L(c, "Desc", "", 20, S.Sub, TextAlignmentOptions.Center);
            v.Desc.textWrappingMode = TextWrappingModes.Normal;
            S.Place(v.Desc.rectTransform, 20, 302, w, 56);
            S.Fit(v.Desc, 13);
            v.Rate = L(c, "Rate", "", 32, S.Teal, TextAlignmentOptions.Center);
            S.Place(v.Rate.rectTransform, 20, 362, w, 48);
            S.Fit(v.Rate, 16);
            int i = index;
            v.Buy = S.Button(c, "ShopBuy" + index, "", S.ButtonKind.Normal, 24, () => OnShopBuy(i), _font);
            S.Place((RectTransform)v.Buy.transform, 20, ShopCardH - 22 - 64, w, 64);
            v.Stamp = L(c, "Stamp", "購入！", 44, S.Orange, TextAlignmentOptions.Center);
            S.Place(v.Stamp.rectTransform, 20, 120, w, 70);
            v.Stamp.rectTransform.localRotation = Quaternion.Euler(0, 0, 12);
            v.Stamp.gameObject.SetActive(false);
            return v;
        }

        // ---------------- 毎フレーム ----------------

        /// <summary>酸素がラウンドの区切り (1分ごと) を過ぎたら開く。表示もここで合わせる。</summary>
        private void UpdateShop(float dt, bool playing)
        {
            if (_s == null || _shopPanel == null) return;
            if (playing && !OxygenPaused && !_s.ShipComplete && LineStore.Advance(_s))
            {
                ClearSelectionQuiet();
                Sound(Sfx.Boost);
                Save();
                RefreshShop();
            }
            bool open = ShopOpen && !EscapeOpen && !LineOxygen.Out(_s);
            if (_shopPanel.activeSelf != open)
            {
                _shopPanel.SetActive(open);
                if (open) { _shopPanel.transform.SetAsLastSibling(); RefreshShop(); }
            }
            if (_hdrShop != null)
            {
                double left = LineStore.SecondsLeft(_s);
                bool soon = !ShopOpen && left >= 0 && left <= 5;
                string round = $"<size=75%><color=#9BB6B4>R</color></size>{LineStore.Round(_s)}<size=60%><color=#9BB6B4>/{LineStore.Rounds}</color></size>  ";
                _hdrShop.text = ShopOpen ? round + "<size=75%><color=#9BB6B4>ショップ</color></size> 開店中"
                    : left < 0 ? round + "<size=75%><color=#9BB6B4>最後のラウンド</color></size>"
                    : round + $"<size=75%><color={(soon ? "#FF8A3D" : "#9BB6B4")}>ショップ</color></size> {ShopClock(left)}";
            }
            if (open)
            {
                _shopOx.text = $"<size=80%><color=#46D6C8>酸素</color></size>  {LineOxygen.Text(_s.OxygenLeft)}  <size=70%><color=#46D6C8>停止中</color></size>"; // O₂・❚❚ はフォントに無い
                if (_shopStampIndex >= 0 && Time.unscaledTime >= _shopStampUntil)
                {
                    _shopCards[_shopStampIndex].Stamp.gameObject.SetActive(false);
                    _shopStampIndex = -1;
                }
            }
        }

        private static string ShopClock(double seconds)
        {
            int n = Mathf.CeilToInt((float)Math.Max(0, seconds));
            return $"{n / 60}:{n % 60:00}";
        }

        /// <summary>カードの中身を今の状態に合わせる (開いたとき・買ったとき・入れ替えたとき・お金が変わったとき)。</summary>
        private void RefreshShop()
        {
            if (_shopPanel == null || !ShopOpen) return;
            _shopCredits.text = $"{Num(_s.Credits)} <size=60%><color=#9BB6B4>Cr</color></size>";
            int nextRound = LineStore.Round(_s);
            _shopNext.text = nextRound >= LineStore.Rounds
                ? $"ラウンド {nextRound - 1} 終了  <color=#FF8A3D>次は最後のラウンド</color>"
                : $"ラウンド {nextRound - 1} 終了  次はラウンド {nextRound}/{LineStore.Rounds}";
            var report = LineAnalysis.Report(_s);
            for (int i = 0; i < _shopCards.Length; i++)
            {
                var v = _shopCards[i];
                if (i >= _s.Offers.Count) { v.Root.gameObject.SetActive(false); continue; }
                v.Root.gameObject.SetActive(true);
                var o = _s.Offers[i];
                var def = _s.Layout.Get(o.Stage);
                var sr = report.Stages.Find(x => x.Id == o.Stage);
                var st = LineStore.StateOf(_s, o);
                string machine = def != null ? LineScreen.MachineName(LineScreen.Machine(def)) : o.Stage;
                string stage = def?.Name ?? o.Stage;

                if (def != null && (v.IconStage != o.Stage || v.IconTier != o.Tier))
                {
                    for (int k = v.Well.childCount - 1; k >= 0; k--)
                        if (v.Well.GetChild(k).name != "Edge") Destroy(v.Well.GetChild(k).gameObject);
                    var icon = MachineIcon(v.Well, def, 108);
                    icon.anchorMin = icon.anchorMax = icon.pivot = new Vector2(0.5f, 0.5f);
                    icon.anchoredPosition = Vector2.zero;
                    v.IconStage = o.Stage;
                    v.IconTier = o.Tier;
                }
                v.Group.text = o.Tier >= 3 ? $"設備 <color=#FF8AD8>{LineStore.RarityName(o.Tier)}</color>"
                    : o.Tier == 2 ? $"設備 <color=#FFD36B>{LineStore.RarityName(o.Tier)}</color>" : "設備";
                v.Name.text = $"{machine} Lv{o.Tier} を1台";
                int units = sr?.Units ?? 0, cap = sr?.SlotCap ?? LineShop.SlotCap(_s);
                v.Tag.text = st == LineOfferState.Full
                    ? $"<color=#FF8F84>{stage} {units}/{cap}台 満杯</color>"
                    : $"{stage} {units}/{cap}台";
                v.Sub.text = st == LineOfferState.Full ? "マージで空けると買える"
                    : o.Tier >= 2 ? $"Lv1 の{LineDefs.TierMultiplier(o.Tier, LineTree.MergeMultiplier(_s)):0.##}台分の速さ (値段は{LineStore.UnitsOf(o.Tier)}台分)" : "";
                v.Desc.text = $"{stage}の空き枠に1台置く";
                double now = sr?.CapacityPerMin ?? 0;
                double after = now + LineScreen.UnitPerMin(_s, o.Stage, o.Tier);
                v.Rate.text = $"<color=#9BB6B4><size=85%>{Num(now)}</size> →</color> {Num(after)}<size=50%><color=#9BB6B4> /分</color></size>";

                Color edge = st == LineOfferState.CanBuy ? S.Orange
                    : st == LineOfferState.Sold ? S.Teal
                    : st == LineOfferState.Full ? S.Hex(0x2E5E66) : S.Line;
                v.Edge.color = edge;
                v.Edge.sprite = S.CutRing(14, st == LineOfferState.CanBuy ? 3 : 2);
                v.Root.color = st == LineOfferState.Sold ? S.Hex(0x0C2229) : S.Hex(0x0F2A33);
                string label = st switch
                {
                    LineOfferState.CanBuy => $"{Num(o.Price)} Cr で買う",
                    LineOfferState.Sold => "購入済み",
                    LineOfferState.Full => "置き場がない",
                    _ => $"{Num(o.Price)} Cr  <size=80%><color=#FF8F84>あと {Num(o.Price - _s.Credits)}</color></size>",
                };
                S.SetLabel(v.Buy, label);
                S.SetEnabled(v.Buy, st == LineOfferState.CanBuy);
            }
            double cost = LineStore.RerollCost(_s);
            S.SetLabel(_shopReroll, $"入れ替え {Num(cost)} Cr");
            S.SetEnabled(_shopReroll, LineStore.CanReroll(_s));
        }

        // ---------------- 操作 ----------------

        private void OnShopBuy(int index)
        {
            if (!ShopOpen || index < 0 || index >= _s.Offers.Count) return;
            var o = _s.Offers[index];
            string stage = o.Stage;
            double lineBefore = LineAnalysis.Report(_s).LineProductsPerMin;
            var st = LineStore.StateOf(_s, o);
            if (LineStore.TryBuy(_s, index))
            {
                Sound(Sfx.Purchase);
                Say($"{StageName(stage)}に Lv{o.Tier} の設備を1台置いた");
                if (_shopStampIndex >= 0) _shopCards[_shopStampIndex].Stamp.gameObject.SetActive(false);
                _shopStampIndex = index;
                _shopStampUntil = Time.unscaledTime + 1.2f;
                _shopCards[index].Stamp.gameObject.SetActive(true);
                Save();
                Refresh();
                RefreshShop();
                _pendingBuyFx = stage;
                _pendingBuyLine = lineBefore;
                return;
            }
            Sound(Sfx.Fail);
            Say(st == LineOfferState.Full
                ? $"{StageName(stage)}は満杯 ({LineShop.SlotCap(_s)}台まで)。同じ Lv の2台をマージすると枠が空く"
                : st == LineOfferState.Sold ? "そのカードはもう買った"
                : $"お金が足りない (あと {Num(o.Price - _s.Credits)} Cr)");
            RefreshShop();
        }

        private void OnShopReroll()
        {
            if (LineStore.TryReroll(_s))
            {
                Sound(Sfx.Click);
                Save();
                Refresh();
            }
            else Sound(Sfx.Fail);
            RefreshShop();
        }

        private void OnShopClose()
        {
            if (!ShopOpen) return;
            LineStore.Close(_s);
            if (_shopStampIndex >= 0) { _shopCards[_shopStampIndex].Stamp.gameObject.SetActive(false); _shopStampIndex = -1; }
            _shopPanel.SetActive(false);
            Sound(Sfx.Click);
            Save();
            Refresh();
            // 閉じたあとで、最後に買った設備の演出を出す (ショップの裏では見えないので)
            if (_pendingBuyFx != null) { PlayBuyFx(_pendingBuyFx, _pendingBuyLine); _pendingBuyFx = null; }
        }

        private string _pendingBuyFx;
        private double _pendingBuyLine;

        /// <summary>工程の空き枠・律速のカードから: 設備はショップでだけ買える (Issue #89)。</summary>
        private void OnBuy(string id)
        {
            ClearSelectionQuiet();
            Sound(Sfx.Click);
            Say(ShopOpen ? "ショップのカードで買う"
                : LineStore.SecondsLeft(_s) < 0 ? "最後のラウンド。ショップはもう来ない"
                : $"設備は1分ごとのショップで買う。次のショップまで {Mathf.CeilToInt((float)LineStore.SecondsLeft(_s))}秒");
            Refresh();
        }

        // ---------------- 確かめ用 ----------------

        /// <summary>shop:open / shop:buy:i / shop:reroll / shop:close / shop:in:秒。</summary>
        private void ProbeShop(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "open") { if (!ShopOpen) LineStore.Open(_s); RefreshShop(); }
            else if (a == "buy" && p.Length > 2 && int.TryParse(p[2], out int i)) OnShopBuy(i);
            else if (a == "reroll") OnShopReroll();
            else if (a == "close") OnShopClose();
            else if (a == "in") _s.ShopVisits = LineStore.Rounds - 1; // 確かめ用: この惑星ではもう開かない (shop:in:秒 の秒は見ない)
        }

        private void AppendShopJson(StringBuilder sb)
        {
            sb.Append(",\"shop\":{\"open\":").Append(ShopOpen ? "true" : "false");
            sb.Append(",\"in\":").Append(LineStore.SecondsLeft(_s).ToString("0.###", CultureInfo.InvariantCulture));
            sb.Append(",\"round\":").Append(LineStore.Round(_s)).Append(",\"visits\":").Append(_s.ShopVisits);
            sb.Append(",\"visits\":").Append(_s.ShopVisits);
            sb.Append(",\"offers\":[");
            for (int i = 0; i < _s.Offers.Count; i++)
            {
                var o = _s.Offers[i];
                if (i > 0) sb.Append(',');
                sb.Append("{\"stage\":\"").Append(o.Stage).Append("\",\"tier\":").Append(o.Tier)
                  .Append(",\"price\":").Append(o.Price.ToString("0.###", CultureInfo.InvariantCulture))
                  .Append(",\"state\":\"").Append(LineStore.StateOf(_s, o)).Append("\"}");
            }
            sb.Append("]}");
        }
    }
}
