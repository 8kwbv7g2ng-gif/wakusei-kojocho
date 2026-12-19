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
    /// 交易UFO と消費アイテム (Issue #81。モック Tools/design-mock-ufo。整理「交易UFOは消費アイテムを売る」)。
    ///
    /// - 惑星ごとに来るかどうかと来る時間が決まっている (LineUfo.Plan)。来たら「交易UFOが来た！ あと m:ss で去る」
    /// - 「あとで」で札を閉じても、いる間は右上の札から交易できる。交易は1回だけ。交易中は工場も酸素も止まる
    /// - 買った品はステータスの「アイテム」の欄に入り、タップで使う (ブーストは60秒。次の惑星へも持っていける)
    /// </summary>
    public sealed partial class LineGame
    {
        private const float UfoW = 1440, UfoH = 780, UfoCardW = 316, UfoCardH = 420, UfoCardGap = 24;

        private RectTransform _ufoBanner;
        private TextMeshProUGUI _ufoBannerTime;
        private Button _ufoChip;
        private TextMeshProUGUI _ufoChipLabel;
        private GameObject _ufoPanel;
        private TextMeshProUGUI _ufoCredits, _ufoOx;
        private readonly UfoCardView[] _ufoCards = new UfoCardView[4];
        /// <summary>「あとで」で札を閉じたか (いる間は右上の札だけ出す)。</summary>
        private bool _ufoLater;

        private readonly ItemButtonView[] _itemButtons = new ItemButtonView[4];
        private TextMeshProUGUI _itemsNote;

        private sealed class UfoCardView
        {
            public Image Root, Edge;
            public TextMeshProUGUI Group, Name, Desc, Own;
            public Button Buy;
            public string Id;
        }

        private sealed class ItemButtonView
        {
            public Button Button;
            public Image Edge, Icon;
            public TextMeshProUGUI Name, Count, Badge;
            public GameObject Empty;
            /// <summary>この枠に入っている品 (持っている品を前から詰める。空きなら null)。</summary>
            public string Id;
        }

        private bool UfoTradeOpen => _s != null && LineUfo.IsTrading(_s);

        // ================= 作る =================

        /// <summary>ステータスの4つめの箱「アイテム」: 2×2 の枠に、持っている品を前から詰める (残りは点線の「空き」)。</summary>
        private void BuildItemsBlock(Transform box, float iw)
        {
            var head = L(box, "ItemsLabel", "アイテム", 22, S.Teal);
            S.Place(head.rectTransform, BoxPad, 14, 160, 30);
            _itemsNote = L(box, "ItemsNote", "", 17, S.Sub, TextAlignmentOptions.Right);
            S.Place(_itemsNote.rectTransform, BoxPad + 120, 18, iw - 120, 26);
            S.Fit(_itemsNote, 11);
            const float gap = 8, ch = 88;
            float cw = (iw - gap) / 2f;
            for (int i = 0; i < _itemButtons.Length; i++)
            {
                float x = BoxPad + (i % 2) * (cw + gap), y = 52 + (i / 2) * (ch + gap);
                var v = new ItemButtonView();
                var empty = S.Image(box, "ItemEmpty" + i, S.Dashed(), CellEdge);
                empty.type = Image.Type.Tiled;
                S.Place(empty.rectTransform, x, y, cw, ch);
                var el = L(empty.transform, "Label", "空き", 17, S.Dim, TextAlignmentOptions.Center);
                S.Stretch(el.rectTransform);
                v.Empty = empty.gameObject;

                v.Button = S.Button(box, "Item-" + i, "", S.ButtonKind.Normal, 18, null, _font);
                var rt = (RectTransform)v.Button.transform;
                S.Place(rt, x, y, cw, ch);
                v.Button.onClick.AddListener(() => { if (v.Id != null) OnUseItem(v.Id); });
                v.Edge = S.Image(rt, "ItemEdge", S.CutRing(8, 2), S.Line);
                S.Stretch(v.Edge.rectTransform);
                v.Edge.raycastTarget = false;
                var tile = S.Image(rt, "Tile", S.Cut(4), S.Hex(0x0F2A32));
                S.Place(tile.rectTransform, (cw - 50) / 2f, 8, 50, 50);
                tile.raycastTarget = false;
                var tileEdge = S.Image(tile.transform, "Edge", S.CutRing(4, 1), S.Line);
                S.Stretch(tileEdge.rectTransform);
                tileEdge.raycastTarget = false;
                v.Icon = S.Image(tile.transform, "Icon", MaskSprite("fr-diamond", FrontierIcon("diamond")), S.Teal, false);
                S.Place(v.Icon.rectTransform, 10, 5, 30, 30);
                v.Icon.raycastTarget = false;
                v.Badge = L(tile.transform, "Badge", "", 13, S.Text, TextAlignmentOptions.Right);
                S.Place(v.Badge.rectTransform, 0, 33, 47, 16);
                S.Fit(v.Badge, 9);
                v.Name = L(rt, "ItemName", "", 17, S.Text, TextAlignmentOptions.Center);
                S.Place(v.Name.rectTransform, 6, 60, cw - 12, 24);
                S.Fit(v.Name, 11);
                v.Name.raycastTarget = false;
                v.Count = L(rt, "ItemCount", "", 17, S.Gold, TextAlignmentOptions.Right);
                S.Place(v.Count.rectTransform, cw - 60, 4, 52, 24);
                v.Count.raycastTarget = false;
                v.Button.gameObject.SetActive(false);
                _itemButtons[i] = v;
            }
        }

        private static string ItemIcon(string id) => id switch
        {
            LineItems.LineBoost => "speed",
            LineItems.SaleBoost => "credits",
            LineItems.Oxygen => "clock",
            LineItems.BottleneckUp => "sale",
            _ => "diamond",
        };

        private static string ItemBadge(string id) => id switch
        {
            LineItems.LineBoost => "×2",
            LineItems.SaleBoost => "×2",
            LineItems.Oxygen => "+1分",
            LineItems.BottleneckUp => "+1Lv",
            _ => "",
        };

        private static string ItemShortName(string id) => id switch
        {
            LineItems.LineBoost => "ライン\n×2",
            LineItems.SaleBoost => "売値\n×2",
            LineItems.Oxygen => "酸素\n+1分",
            LineItems.BottleneckUp => "律速\n+1 Lv",
            _ => id,
        };

        private static string ItemGroup(string id) => id switch
        {
            LineItems.LineBoost or LineItems.SaleBoost => "ブースト",
            LineItems.Oxygen => "特殊",
            _ => "アップグレード",
        };

        /// <summary>来たときの札と、「あとで」のあとの右上の札と、交易の画面。</summary>
        private void BuildUfoLayers()
        {
            // ---- 来たときの札 (画面の上の中央。工場は動いたまま) ----
            var banner = S.Panel(_root, "UfoBanner", S.PanelFill, S.Gold, 14);
            _ufoBanner = banner.rectTransform;
            _ufoBanner.anchorMin = _ufoBanner.anchorMax = _ufoBanner.pivot = new Vector2(0.5f, 1);
            _ufoBanner.anchoredPosition = new Vector2(0, -(ColumnTop + 24));
            _ufoBanner.sizeDelta = new Vector2(820, 300);
            var b = banner.transform;
            BuildUfoBannerBack(b); // 走査線の地模様・上の金のぼかし (LineGame.Ufo.Fx.cs。Issue #268)
            var kicker = L(b, "Kicker", "交易のお知らせ", 22, S.Gold);
            S.Place(kicker.rectTransform, 196, 24, 300, 32);
            _ufoBannerTime = L(b, "Time", "", 24, S.Text, TextAlignmentOptions.Right);
            S.Place(_ufoBannerTime.rectTransform, 480, 24, 312, 32);
            S.Fit(_ufoBannerTime, 14);
            var title = L(b, "Title", "交易UFOが来た！", 44, S.Text);
            S.Place(title.rectTransform, 196, 60, 600, 58);
            S.Fit(title, 24);
            var body = L(b, "Body", "消費アイテムを Cr で売ってくれる。\n交易は1回だけ。交易中は酸素タイマーが止まる。", 21, S.Sub);
            body.textWrappingMode = TextWrappingModes.Normal;
            S.Place(body.rectTransform, 196, 122, 600, 66);
            S.Fit(body, 13);
            var later = S.Button(b, "UfoLater", "あとで", S.ButtonKind.Normal, 26, OnUfoLater, _font);
            S.Place((RectTransform)later.transform, 196, 206, 260, 70);
            var go = S.Button(b, "UfoTrade", "交易する", S.ButtonKind.Primary, 26, OnUfoOpen, _font);
            S.Place((RectTransform)go.transform, 472, 206, 320, 70);
            BuildUfoBannerFront(_ufoBanner); // 左の絵の枠・四隅のブラケット・見出しの線・残り時間の棒 (Issue #268)
            banner.gameObject.SetActive(false);

            // ---- 「あとで」のあと: 工程の並びの右上 (ステータスの列のすぐ左) ----
            _ufoChip = S.Button(_root, "UfoChip", "", S.ButtonKind.Normal, 22, OnUfoOpen, _font);
            var crt = (RectTransform)_ufoChip.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1, 1);
            crt.anchoredPosition = new Vector2(-(SideX + SideW + 16), -(ColumnTop + 8)); // 右の欄を畳んだら帯の左へ (UpdateUfo)
            crt.sizeDelta = new Vector2(300, 60);
            var cedge = S.Image(crt, "UfoEdge", S.CutRing(8, 2), S.Gold);
            S.Stretch(cedge.rectTransform);
            cedge.raycastTarget = false;
            _ufoChipLabel = L(crt, "UfoLabel", "", 22, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_ufoChipLabel.rectTransform, 10, 2, 10, 2);
            S.Fit(_ufoChipLabel, 12);
            _ufoChipLabel.raycastTarget = false;
            _ufoChip.gameObject.SetActive(false);
            BuildTradeUfoFx(); // 前兆・来た・いる間・去るの演出 (LineGame.Ufo.Fx.cs。Issue #268)

            // ---- 交易の画面 ----
            _ufoPanel = Dim("Ufo");
            var box = S.Panel(_ufoPanel.transform, "Box", S.PanelFill, S.Gold, 14);
            Center(box.rectTransform, UfoW, UfoH);
            var t = box.transform;
            var tt = L(t, "Title", "<color=#FFD36B>◆</color> 交易UFO", 40, S.Text);
            S.Place(tt.rectTransform, 32, 32, 300, 64);
            var credits = S.Image(t, "Credits", S.Cut(8), S.Cell);
            S.Place(credits.rectTransform, 340, 38, 220, 52);
            _ufoCredits = L(credits.transform, "Value", "", 32, S.Text, TextAlignmentOptions.Right);
            S.Stretch(_ufoCredits.rectTransform, 12, 2, 16, 2);
            S.Fit(_ufoCredits, 18);
            var ox = S.Image(t, "Oxygen", S.Cut(8), S.Cell);
            S.Place(ox.rectTransform, 576, 38, 320, 52);
            _ufoOx = L(ox.transform, "Value", "", 24, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_ufoOx.rectTransform, 10, 2, 10, 2);
            S.Fit(_ufoOx, 14);
            var hr = S.Image(t, "Line", null, S.Line);
            S.Place(hr.rectTransform, 32, 110, UfoW - 64, 2);

            var face = UfoGlyph(t, 120);
            S.Place(face, 40, 130, 120, 86);
            var say = L(t, "Say", "ピポ… イイ シナ ソロッテル。\nコウエキ ハ イチド ダケ。", 26, S.Gold);
            say.textWrappingMode = TextWrappingModes.Normal;
            S.Place(say.rectTransform, 184, 132, 560, 84);
            S.Fit(say, 16);
            var rules = L(t, "Rules", "交易中は酸素タイマーが止まる\n交易を終えると UFO は去る\nどの品も1つずつ。支払いは Cr", 20, S.Sub, TextAlignmentOptions.Right);
            rules.textWrappingMode = TextWrappingModes.Normal;
            S.Place(rules.rectTransform, 760, 128, UfoW - 792, 96);
            S.Fit(rules, 13);

            float total = _ufoCards.Length * UfoCardW + (_ufoCards.Length - 1) * UfoCardGap;
            float x0 = (UfoW - total) / 2f;
            for (int i = 0; i < _ufoCards.Length && i < LineUfo.Stock.Count; i++)
                _ufoCards[i] = BuildUfoCard(t, i, LineUfo.Stock[i].Id, x0 + i * (UfoCardW + UfoCardGap), 236);

            var back = S.Button(t, "UfoClose", "交易を終える", S.ButtonKind.Primary, 28, OnUfoClose, _font);
            S.Place((RectTransform)back.transform, UfoW - 332, UfoH - 100, 300, 76);
            var hint = L(t, "Hint", "買った品はステータスの「アイテム」からタップで使う", 22, S.Sub);
            S.Place(hint.rectTransform, 32, UfoH - 86, UfoW - 400, 48);
            S.Fit(hint, 14);
            _ufoPanel.SetActive(false);
        }

        private UfoCardView BuildUfoCard(Transform parent, int index, string id, float x, float y)
        {
            var def = LineItems.Find(id);
            var v = new UfoCardView { Id = id };
            v.Root = S.Image(parent, "UfoCard" + index, S.Cut(14), S.Hex(0x0F2A33));
            S.Place(v.Root.rectTransform, x, y, UfoCardW, UfoCardH);
            v.Edge = S.Image(v.Root.transform, "Edge", S.CutRing(14, 2), S.Line);
            S.Stretch(v.Edge.rectTransform);
            var c = v.Root.transform;
            float w = UfoCardW - 40;
            v.Group = L(c, "Group", ItemGroup(id), 18, S.Gold, TextAlignmentOptions.Center);
            S.Place(v.Group.rectTransform, 20, 18, w, 26);
            var well = S.Image(c, "Well", S.Cut(10), S.Hex(0x0A1A22));
            S.Place(well.rectTransform, (UfoCardW - 120) / 2f, 52, 120, 96);
            var glyph = L(well.transform, "Glyph", ItemShortName(id), 26, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(glyph.rectTransform, 6, 6, 6, 6);
            glyph.textWrappingMode = TextWrappingModes.Normal;
            S.Fit(glyph, 14);
            v.Name = L(c, "Name", def?.Name ?? id, 28, S.Text, TextAlignmentOptions.Center);
            S.Place(v.Name.rectTransform, 20, 160, w, 40);
            S.Fit(v.Name, 16);
            v.Desc = L(c, "Desc", def?.Description ?? "", 20, S.Sub, TextAlignmentOptions.Center);
            v.Desc.textWrappingMode = TextWrappingModes.Normal;
            S.Place(v.Desc.rectTransform, 20, 204, w, 80);
            S.Fit(v.Desc, 13);
            v.Own = L(c, "Own", "", 20, S.Dim, TextAlignmentOptions.Center);
            S.Place(v.Own.rectTransform, 20, 288, w, 28);
            v.Buy = S.Button(c, "UfoBuy" + index, "", S.ButtonKind.Primary, 24, () => OnUfoBuy(id), _font);
            S.Place((RectTransform)v.Buy.transform, 20, UfoCardH - 88, w, 68);
            return v;
        }

        /// <summary>UFO の絵 (円盤と窓。フォントに頼らず図形で)。</summary>
        private RectTransform UfoGlyph(Transform parent, float w)
        {
            var rt = S.Rect(parent, "Ufo");
            var dome = S.Image(rt, "Dome", S.Disc(), new Color(0.27f, 0.84f, 0.78f, 0.55f), false);
            var drt = dome.rectTransform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 0.5f);
            drt.anchoredPosition = new Vector2(0, w * 0.1f);
            drt.sizeDelta = new Vector2(w * 0.42f, w * 0.42f);
            var body = S.Image(rt, "Body", S.Cut(18), S.Gold, false);
            var brt = body.rectTransform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = new Vector2(0, -w * 0.06f);
            brt.sizeDelta = new Vector2(w, w * 0.22f);
            for (int i = -1; i <= 1; i++)
            {
                var light = S.Image(body.transform, "Light" + i, S.Disc(), S.Hex(0x1E1A0C), false);
                var lrt = light.rectTransform;
                lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0.5f, 0.5f);
                lrt.anchoredPosition = new Vector2(i * w * 0.26f, 0);
                lrt.sizeDelta = new Vector2(w * 0.08f, w * 0.08f);
            }
            return rt;
        }

        // ================= 毎フレーム =================

        private void UpdateUfo(bool playing)
        {
            if (_s == null || _ufoPanel == null) return;
            var was = _s.UfoState;
            if (playing && !OxygenPaused && LineUfo.Advance(_s))
            {
                _ufoLater = false;
                TradeUfoArrived();
                ClearSelectionQuiet();
                Sound(Sfx.Star);
                Save();
            }
            if (was == LineUfoState.Here && _s.UfoState == LineUfoState.Gone && !_ufoClosedByPlayer) Say("交易UFOは去った");
            _ufoClosedByPlayer = false;

            bool blocked = EscapeOpen || LineOxygen.Out(_s);
            bool here = LineUfo.IsHere(_s) && !blocked;
            bool trading = UfoTradeOpen && !blocked;
            if (_ufoPanel.activeSelf != trading)
            {
                _ufoPanel.SetActive(trading);
                if (trading) { _ufoPanel.transform.SetAsLastSibling(); RefreshUfo(); }
            }
            bool banner = here && !trading && !_ufoLater && !ShopOpen && !CodexOpen && TradeUfoBannerReady;
            if (_ufoBanner.gameObject.activeSelf != banner)
            {
                _ufoBanner.gameObject.SetActive(banner);
                if (banner) _ufoBanner.SetAsLastSibling();
            }
            bool chip = here && !trading && _ufoLater;
            if (_ufoChip.gameObject.activeSelf != chip) _ufoChip.gameObject.SetActive(chip);

            string clock = ShopClock(LineUfo.SecondsLeft(_s));
            if (banner) _ufoBannerTime.text = $"<color=#9BB6B4>あと</color> {clock} <color=#9BB6B4>で去る</color>";
            if (chip) ((RectTransform)_ufoChip.transform).anchoredPosition = new Vector2(-(SideX + (_sidesCollapsed ? RailW : SideW) + 16), -(ColumnTop + 8));
            if (chip) _ufoChipLabel.text = $"<color=#FFD36B>◆</color> 交易UFO <color=#9BB6B4>あと</color> {clock}";
            UpdateTradeUfoFx(playing); // 演出 (LineGame.Ufo.Fx.cs)
            if (trading)
            {
                _ufoOx.text = $"<size=80%><color=#46D6C8>酸素</color></size>  {LineOxygen.Text(_s.OxygenLeft)}  <size=70%><color=#46D6C8>停止中</color></size>";
                _ufoCredits.text = Num(_s.Credits) + "<size=58%><color=#9BB6B4> Cr</color></size>";
            }
        }

        private bool _ufoClosedByPlayer;

        private void RefreshUfo()
        {
            if (_ufoPanel == null || _s == null) return;
            _ufoCredits.text = Num(_s.Credits) + "<size=58%><color=#9BB6B4> Cr</color></size>";
            foreach (var v in _ufoCards)
            {
                if (v == null) continue;
                var st = LineUfo.StateOf(_s, v.Id);
                double price = LineItems.PriceOf(_s, v.Id);
                v.Edge.color = st == LineOfferState.CanBuy ? S.Gold : st == LineOfferState.Sold ? S.Teal : S.Line;
                v.Edge.sprite = S.CutRing(14, st == LineOfferState.CanBuy ? 3 : 2);
                v.Root.color = st == LineOfferState.Sold ? S.Hex(0x0C2229) : S.Hex(0x0F2A33);
                int own = LineItems.Count(_s, v.Id);
                v.Own.text = own > 0 ? $"持っている ×{own}" : "";
                S.SetLabel(v.Buy, st switch
                {
                    LineOfferState.CanBuy => $"{Num(price)} Cr で買う",
                    LineOfferState.Sold => "購入済み",
                    _ => $"{Num(price)} Cr  <size=80%><color=#FF8F84>あと {Num(price - _s.Credits)}</color></size>",
                });
                S.SetEnabled(v.Buy, st == LineOfferState.CanBuy);
            }
        }

        /// <summary>ステータスの「アイテム」の欄 (持っている品を前から詰める。効いている残り秒は「効いている効果」の箱)。Refresh から。</summary>
        private void RefreshItems()
        {
            if (_s == null) return;
            int k = 0;
            foreach (var def in LineItems.All)
            {
                int n = LineItems.Count(_s, def.Id);
                if (n <= 0 || k >= _itemButtons.Length) continue;
                var v = _itemButtons[k++];
                if (v == null) continue;
                if (v.Id != def.Id)
                {
                    v.Id = def.Id;
                    v.Button.gameObject.name = "Item-" + def.Id;
                    string icon = ItemIcon(def.Id);
                    v.Icon.sprite = MaskSprite("fr-" + icon, FrontierIcon(icon));
                    v.Icon.color = EffectIconColor(icon);
                    v.Badge.text = ItemBadge(def.Id);
                    v.Name.text = ItemShortName(def.Id).Replace("\n", " ");
                }
                bool can = LineItems.CanUse(_s, def.Id);
                v.Count.text = n >= 2 ? $"×{n}" : "";
                v.Edge.color = can ? S.Gold : S.Line;
                v.Name.color = can ? S.Text : S.Dim;
                if (!v.Button.gameObject.activeSelf) v.Button.gameObject.SetActive(true);
                if (v.Empty.activeSelf) v.Empty.SetActive(false);
            }
            for (int i = k; i < _itemButtons.Length; i++)
            {
                var v = _itemButtons[i];
                if (v == null) continue;
                v.Id = null;
                if (v.Button.gameObject.activeSelf) v.Button.gameObject.SetActive(false);
                if (!v.Empty.activeSelf) v.Empty.SetActive(true);
            }
            if (_itemsNote != null) _itemsNote.text = k > 0 ? "タップで使う" : "交易UFOで買える";
        }

        // ================= 操作 =================

        private void OnUfoLater()
        {
            Sound(Sfx.Click);
            _ufoLater = true;
            Say($"交易UFOはあと {ShopClock(LineUfo.SecondsLeft(_s))} いる。右上の札から交易できる");
        }

        private void OnUfoOpen()
        {
            if (!LineUfo.Open(_s)) { Sound(Sfx.Fail); return; }
            Sound(Sfx.Click);
            ClearSelectionQuiet();
            Save();
            RefreshUfo();
        }

        private void OnUfoBuy(string id)
        {
            var def = LineItems.Find(id);
            if (LineUfo.TryBuy(_s, id))
            {
                Sound(Sfx.Purchase);
                Say($"「{def?.Name}」を買った。ステータスの「アイテム」から使える");
                Save();
            }
            else
            {
                Sound(Sfx.Fail);
                Say(LineUfo.Sold(_s, id) ? "その品はもう買った" : $"お金が足りない (あと {Num(LineItems.PriceOf(_s, id) - _s.Credits)} Cr)");
            }
            RefreshUfo();
            Refresh();
        }

        private void OnUfoClose()
        {
            if (!UfoTradeOpen) return;
            Sound(Sfx.Click);
            _ufoClosedByPlayer = true;
            TradeUfoClosedByPlayer();
            LineUfo.Close(_s);
            Say("交易を終えた。UFO が帰っていく"); // (変更前「交易を終えた。交易UFOは去っていった」。Design の案の文言。Issue #268)
            Save();
            Refresh();
        }

        private void OnUseItem(string id)
        {
            var def = LineItems.Find(id);
            if (def == null) return;
            if (LineItems.Count(_s, id) <= 0)
            {
                Sound(Sfx.Fail);
                Say($"「{def.Name}」を持っていない (交易UFOで買える)");
                return;
            }
            string bn = LineAnalysis.Bottleneck(_s);
            double lineBefore = LineAnalysis.Report(_s).LineProductsPerMin;
            if (!LineItems.TryUse(_s, id))
            {
                Sound(Sfx.Fail);
                Say(id == LineItems.Oxygen ? "酸素はもう満タン" : $"「{def.Name}」は今は使えない");
                return;
            }
            Sound(Sfx.Boost);
            Save();
            Refresh();
            double lineAfter = LineAnalysis.Report(_s).LineProductsPerMin;
            string line2 = lineAfter > lineBefore + 1e-6 ? $"ライン全体  {Num(lineBefore)} → <color=#46D6C8>{Num(lineAfter)}</color> /分" : null;
            switch (id)
            {
                case LineItems.LineBoost: ShowToast("ライン ×2", "60秒間、全工程の速さ ×2", line2, S.Teal, 2.6f); break;
                case LineItems.SaleBoost: ShowToast("売値 ×2", "60秒間、出荷の売値 ×2", null, S.Teal, 2.6f); break;
                case LineItems.Oxygen: ShowToast("酸素 +1分", $"残り {LineOxygen.Text(_s.OxygenLeft)}", null, S.Teal, 2.4f); break;
                default: ShowToast("律速の工程 +1 Lv", $"{StageName(bn)}の設備を1つ上げた", line2, S.Teal, 2.6f); break;
            }
        }

        // ================= 確かめ用 =================

        /// <summary>ufo:arrive / ufo:later / ufo:open / ufo:buy:id / ufo:close。</summary>
        private void ProbeUfo(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "arrive") { LineUfo.ArriveNow(_s); _ufoLater = false; TradeUfoArrived(); }
            else if (a == "fx") ProbeUfoFx(p); // ufo:fx:omen|here|soon|leave[:秒] (LineGame.Ufo.Fx.cs)
            else if (a == "later") OnUfoLater();
            else if (a == "open") OnUfoOpen();
            else if (a == "buy" && p.Length > 2) OnUfoBuy(p[2]);
            else if (a == "close") OnUfoClose();
        }

        /// <summary>item:use:id / item:add:id:n (確かめ用に持ち物を足す)。</summary>
        private void ProbeItem(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "use" && p.Length > 2) OnUseItem(p[2]);
            else if (a == "add" && p.Length > 2 && LineItems.Find(p[2]) != null)
                LineItems.Add(_s, p[2], p.Length > 3 && int.TryParse(p[3], out int n) ? n : 1);
        }

        /// <summary>codex:open / codex:close / codex:add:種類:レア度 (確かめ用に枠を埋める)。</summary>
        private void ProbeCodex(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "open") OpenCodex();
            else if (a == "close") CloseCodex();
            else if (a == "add" && p.Length > 3 && int.TryParse(p[3], out int r))
            {
                string key = p[2] + ":" + r;
                if (LineCodex.IsKnownKey(key)) _s.Codex.Add(key);
                RefreshCodex();
                RefreshCodexButton();
            }
        }

        private void AppendUfoJson(StringBuilder sb)
        {
            if (_s == null) return;
            sb.Append(",\"ufo\":{\"state\":\"").Append(_s.UfoState.ToString()).Append('"')
              .Append(",\"at\":").Append(_s.UfoAt.ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"left\":").Append(LineUfo.SecondsLeft(_s).ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"trading\":").Append(UfoTradeOpen ? "true" : "false")
              .Append(",\"banner\":").Append(_ufoBanner != null && _ufoBanner.gameObject.activeSelf ? "true" : "false")
              .Append(",\"chip\":").Append(_ufoChip != null && _ufoChip.gameObject.activeSelf ? "true" : "false")
              .Append(",\"sold\":[");
            bool first = true;
            foreach (var id in _s.UfoSold) { if (!first) sb.Append(','); first = false; sb.Append('"').Append(id).Append('"'); }
            sb.Append("]}");
            AppendTradeUfoFxJson(sb); // 演出の場面と時計 (LineGame.Ufo.Fx.cs)。"ufoFx" として "ufo" の外に出す
            sb.Append(",\"items\":{");
            first = true;
            foreach (var d in LineItems.All)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(d.Id).Append("\":").Append(LineItems.Count(_s, d.Id));
            }
            sb.Append("},\"boosts\":{");
            first = true;
            foreach (var d in LineItems.All)
            {
                if (d.Seconds <= 0) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(d.Id).Append("\":").Append(LineItems.BoostLeft(_s, d.Id).ToString("0.##", CultureInfo.InvariantCulture));
            }
            sb.Append("},\"codex\":").Append(LineCodex.Count(_s));
            sb.Append(",\"codexOpen\":").Append(CodexOpen ? "true" : "false");
            sb.Append(",\"unitValues\":{");
            first = true;
            foreach (var def in _s.Layout.Stages)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(def.Id).Append("\":[").Append(string.Join(",", LineShop.UnitsOf(_s, def.Id))).Append(']');
            }
            sb.Append('}');
        }
    }
}
