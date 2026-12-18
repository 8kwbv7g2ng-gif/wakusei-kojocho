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
    /// ラウンド (酸素の1分ごと) のスキルショップ (Issue #84 のモック design-mock-skillshop。設備はここでだけ買える: Issue #89)。
    ///
    /// - 次のショップまでの時間はヘッダーの札に出す。0 になったら勝手に開く
    /// - 開いている間は工場も酸素も止まる (「停止中」)
    /// - カードは6枚 (設備4枚 + スキル2枚。最初のショップは設備だけ)。買える分だけ何枚でも買える
    /// - 設備のカードはまれにレア設備 (金の◆。Issue #88)。買うとレア設備の演出と図鑑の NEW (LineGame.Codex.cs)
    /// - どのショップにも、いちばん右に品物のカードが1枚 (消費アイテムか効果アイテム。Issue #187。見た目は仮: モックに無い)
    /// - 「入れ替え」で売れ残りのカードを配り直す (回すたびに値段が倍)
    /// - 「工場へ戻る」で閉じる。残りのカードは消え、次のショップまでの1分が始まる
    /// </summary>
    public sealed partial class LineGame
    {
        private const float ShopW = 1720, ShopH = 800, ShopCardW = 258, ShopCardH = 520, ShopCardGap = 16;
        /// <summary>カードの形のプレビューの板の一辺 (4マスの直線が入る大きさ。Issue #287)。</summary>
        private const float ShapePlate = 66, ShapeCell = 12, ShapeGap = 2;

        private sealed class ShopCardView
        {
            public Image Root, Edge;
            public RectTransform Well;
            public TextMeshProUGUI Group, Name, Tag, Sub, Desc, Rate, Stamp;
            public Button Buy;
            public TextMeshProUGUI Rare;
            public string IconKey;
            /// <summary>形のプレビュー (小さな格子。Issue #287。見た目は仮: モックに無い)。形・レア度が変わったときだけ作り直す。</summary>
            public RectTransform ShapeBox;
            public string ShapeKey;
            /// <summary>「マージ可」の札 (盤に同じ形・同じ種類の設備がある。Issue #287。見た目は仮)。</summary>
            public Image MergeBadge;
        }

        private GameObject _shopPanel;
        private readonly ShopCardView[] _shopCards = new ShopCardView[LineStore.MaxOffers]; // 枚数は着陸プロトコルで 3〜9 枚 (Issue #132) + 品物 (Issue #187)
        private TextMeshProUGUI _shopCredits, _shopOx, _shopNext, _hdrShop;
        private Button _shopReroll, _shopBack;
        private Image _hdrShopBox;
        private GameObject _shopPeekBar;      // ショップを一時的に隠しているときの「ショップに戻る」 (Issue #216)
        private TextMeshProUGUI _shopPeekCredits;
        private bool _shopPeek;
        private float _shopStampUntil;
        private int _shopStampIndex = -1;

        /// <summary>ショップを開いている間 (カードが配られている間)。工場と酸素を止める。</summary>
        private bool ShopOpen => _s != null && LineStore.IsOpen(_s);

        /// <summary>ショップを開いたまま画面だけ隠している間 (後ろの設備を見るため。Issue #216)。工場も酸素も止まったまま。</summary>
        private bool ShopPeeking => _shopPeek && ShopOpen;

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

            var title = L(b, "Title", "<color=#FF8A3D>★</color> スキルショップ", 40, S.Text);
            S.Place(title.rectTransform, 32, 32, 320, 64);
            S.Fit(title, 24);
            var credits = S.Image(b, "Credits", S.Cut(8), S.Cell);
            S.Place(credits.rectTransform, 360, 38, 220, 52);
            _shopCredits = L(credits.transform, "Value", "", 32, S.Text, TextAlignmentOptions.Right);
            S.Stretch(_shopCredits.rectTransform, 12, 2, 16, 2);
            S.Fit(_shopCredits, 18);
            var ox = S.Image(b, "Oxygen", S.Cut(8), S.Cell);
            S.Place(ox.rectTransform, 596, 38, 320, 52);
            _shopOx = L(ox.transform, "Value", "", 24, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_shopOx.rectTransform, 10, 2, 10, 2);
            S.Fit(_shopOx, 14);
            _shopNext = L(b, "Next", "", 22, S.Sub, TextAlignmentOptions.Right);
            S.Place(_shopNext.rectTransform, 940, 46, ShopW - 972, 36);
            S.Fit(_shopNext, 14);
            var hr = S.Image(b, "Line", null, S.Line);
            S.Place(hr.rectTransform, 32, 110, ShopW - 64, 2);

            for (int i = 0; i < LineStore.MaxOffers; i++)
                _shopCards[i] = BuildShopCard(b, i, 0, 134);
            LayoutShopCards(LineStore.Cards);

            var note = L(b, "Note", "買える分だけ何枚でも買える。工場に戻ると、残りのカードは消える。", 20, S.Dim);
            note.textWrappingMode = TextWrappingModes.Normal;
            S.Place(note.rectTransform, 32, 690, 640, 64);
            S.Fit(note, 14);
            // 持っているスキルを見る (見るだけ。Issue #193: ヘッダーの「スキル」を外した代わり)。見た目は仮 (モックに無い)
            var owned = S.Button(b, "ShopSkills", "持っているスキル", S.ButtonKind.Normal, 22, OpenTree, _font);
            S.Place((RectTransform)owned.transform, ShopW - 572 - 24 - 252, 694, 252, 64);
            // 後ろの設備を見ながら買うため、ショップを一時的に隠す (Issue #216)。見た目は仮 (モックに無い)
            var peek = S.Button(b, "ShopPeek", "工場を見る", S.ButtonKind.Chip, 22, () => SetShopPeek(true), _font);
            S.Place((RectTransform)peek.transform, ShopW - 24 - 196, 36, 196, 56);
            BuildShopPeekBar();
            _shopReroll = S.Button(b, "ShopReroll", "", S.ButtonKind.Normal, 24, OnShopReroll, _font);
            S.Place((RectTransform)_shopReroll.transform, ShopW - 572, 694, 260, 64);
            var back = S.Button(b, "ShopBack", "工場へ戻る", S.ButtonKind.Primary, 28, OnShopClose, _font);
            S.Place((RectTransform)back.transform, ShopW - 296, 688, 252, 76);
            _shopBack = back; // 案内の手順2で、買ったあとに囲む
            _shopPanel.SetActive(false);
        }

        /// <summary>隠しているあいだ、画面の下に出す細い帯 (持っている Cr と「ショップに戻る」)。工場は帯の外を触れる。</summary>
        private void BuildShopPeekBar()
        {
            var bar = new GameObject("ShopPeekBar", typeof(RectTransform));
            bar.transform.SetParent(_root, false);
            var rt = (RectTransform)bar.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0);
            rt.anchoredPosition = new Vector2(0, 24);
            rt.sizeDelta = new Vector2(760, 84);
            var bg = S.Panel(bar.transform, "Bg", S.PanelFill, S.Orange, 10);
            S.Stretch(bg.rectTransform);
            _shopPeekCredits = L(bar.transform, "Credits", "", 30, S.Text, TextAlignmentOptions.Left);
            S.Place(_shopPeekCredits.rectTransform, 28, 20, 330, 44);
            S.Fit(_shopPeekCredits, 18);
            var back = S.Button(bar.transform, "PeekBack", "ショップに戻る", S.ButtonKind.Primary, 28, () => SetShopPeek(false), _font);
            S.Place((RectTransform)back.transform, 380, 10, 352, 64);
            _shopPeekBar = bar;
            bar.SetActive(false);
        }

        private void SetShopPeek(bool on)
        {
            if (!ShopOpen) { _shopPeek = false; return; }
            _shopPeek = on;
            Sound(Sfx.Click);
            UpdateShopPeekView();
        }

        /// <summary>隠す／出すに合わせて、ショップの画面と帯を切り替える。ショップが閉じたら隠すのもやめる。</summary>
        private void UpdateShopPeekView()
        {
            if (!ShopOpen) _shopPeek = false;
            bool open = ShopOpen && !_shopPeek && !EscapeOpen && !LineOxygen.Out(_s);
            if (_shopPanel != null && _shopPanel.activeSelf != open)
            {
                _shopPanel.SetActive(open);
                if (open) { _shopPanel.transform.SetAsLastSibling(); RefreshShop(); }
            }
            bool bar = ShopPeeking && !EscapeOpen && !LineOxygen.Out(_s);
            if (_shopPeekBar != null)
            {
                if (_shopPeekBar.activeSelf != bar) { _shopPeekBar.SetActive(bar); if (bar) _shopPeekBar.transform.SetAsLastSibling(); }
                if (bar && _shopPeekCredits != null) _shopPeekCredits.text = $"{Num(_s.Credits)} <size=60%><color=#9BB6B4>Cr</color></size>";
            }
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
            S.Fit(v.Group, 11);
            var well = S.Image(c, "Well", null, S.Hex(0x0A1A22));
            S.Place(well.rectTransform, (ShopCardW - 132) / 2f, 52, 132, 132);
            // レア設備の金の◆ (Issue #88)。アイコンの左上に重ねる
            v.Rare = L(c, "Rare", "", 26, S.Gold, TextAlignmentOptions.Left);
            S.Place(v.Rare.rectTransform, (ShopCardW - 132) / 2f + 6, 56, 120, 30);
            var wellEdge = S.Image(well.transform, "Edge", S.CutRing(1, 1), S.TealDeep);
            S.Stretch(wellEdge.rectTransform);
            v.Well = well.rectTransform;
            // 形のプレビュー (Issue #287): アイコンの右下に、暗い板つきで重ねる (アイコンを作り直しても消えないよう、井戸の外 = カード直下に置く)
            float wellX = (ShopCardW - 132) / 2f;
            var plate = S.Image(c, "ShapePlate", S.Cut(6), S.Hex(0x0A1A22));
            S.Place(plate.rectTransform, wellX + 132 - ShapePlate - 4, 52 + 132 - ShapePlate - 4, ShapePlate, ShapePlate);
            var plateEdge = S.Image(plate.transform, "Edge", S.CutRing(6, 1), S.TealDeep);
            S.Stretch(plateEdge.rectTransform);
            v.ShapeBox = plate.rectTransform;
            // 「マージ可」の札: アイコンの右上 (左上はレアの◆)
            v.MergeBadge = S.Image(c, "MergeBadge", S.Cut(6), S.TealFill);
            S.Place(v.MergeBadge.rectTransform, wellX + 132 - 88 - 4, 56, 88, 30);
            var mergeEdge = S.Image(v.MergeBadge.transform, "Edge", S.CutRing(6, 1), S.Teal);
            S.Stretch(mergeEdge.rectTransform);
            var mergeText = L(v.MergeBadge.transform, "Text", "マージ可", 18, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(mergeText.rectTransform, 2, 0, 2, 0);
            S.Fit(mergeText, 12);
            v.MergeBadge.gameObject.SetActive(false);
            plate.gameObject.SetActive(false);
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
            v.Stamp = L(c, "Stamp", "購入！", 40, S.Orange, TextAlignmentOptions.Center);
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
            UpdateShopPeekView(); // 隠しているあいだ (Issue #216) は、画面を出さず帯だけ出す
            if (_hdrShop != null)
            {
                double left = LineStore.SecondsLeft(_s);
                bool soon = !ShopOpen && left >= 0 && left <= 5;
                string round = $"<size=75%><color=#9BB6B4>R</color></size>{LineStore.Round(_s)}<size=60%><color=#9BB6B4>/{LineStore.Rounds}</color></size>  ";
                _hdrShop.text = ShopOpen ? round + "<size=75%><color=#9BB6B4>ショップ</color></size> 開店中"
                    : left < 0 ? round + "<size=75%><color=#9BB6B4>最後のラウンド</color></size>"
                    : round + $"<size=75%><color={(soon ? "#FF8A3D" : "#9BB6B4")}>ショップ</color></size> {ShopClock(left)}";
            }
            if (ShopOpen) // 隠している間 (Issue #216) も文字は合わせておく。変数 open は UpdateShopPeekView の中だけにある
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

        private int _shopLaidOut = -1;

        /// <summary>
        /// カードを n 枚ぶん横に並べる (6 枚より多いときは、横幅に収まるよう縮める。着陸プロトコルの
        /// 品ぞろえの特権・黒字の賭けで 3〜9 枚になる。Issue #132)。
        /// </summary>
        private void LayoutShopCards(int n)
        {
            n = Mathf.Clamp(n, 1, LineStore.MaxOffers);
            if (n == _shopLaidOut) return;
            _shopLaidOut = n;
            float total = n * ShopCardW + (n - 1) * ShopCardGap;
            float k = Mathf.Min(1f, (ShopW - 64) / total);
            float x0 = (ShopW - total * k) / 2f;
            for (int i = 0; i < _shopCards.Length; i++)
            {
                var rt = _shopCards[i].Root.rectTransform;
                rt.anchoredPosition = new Vector2(x0 + i * (ShopCardW + ShopCardGap) * k, -134);
                rt.localScale = Vector3.one * k;
            }
        }

        /// <summary>カードの中身を今の状態に合わせる (開いたとき・買ったとき・入れ替えたとき・お金が変わったとき)。</summary>
        private void RefreshShop()
        {
            if (_shopPanel == null || !ShopOpen || _shopPeek) return; // 隠しているあいだは更新しない (出すときに更新する)
            _shopCredits.text = $"{Num(_s.Credits)} <size=60%><color=#9BB6B4>Cr</color></size>";
            int nextRound = LineStore.Round(_s);
            _shopNext.text = nextRound >= LineStore.Rounds
                ? $"ラウンド {nextRound - 1} 終了  <color=#FF8A3D>次は最後のラウンド</color>"
                : $"ラウンド {nextRound - 1} 終了  次はラウンド {nextRound}/{LineStore.Rounds}";
            var report = LineAnalysis.Report(_s);
            LayoutShopCards(_s.Offers.Count);
            for (int i = 0; i < _shopCards.Length; i++)
            {
                var v = _shopCards[i];
                if (i >= _s.Offers.Count) { v.Root.gameObject.SetActive(false); continue; }
                v.Root.gameObject.SetActive(true);
                var o = _s.Offers[i];
                var st = LineStore.StateOf(_s, o);
                if (o.IsItem) RefreshItemCard(v, o);
                else if (o.IsSkill) RefreshSkillCard(v, o, st);
                else RefreshUnitCard(v, o, st, report);

                bool rare = o.IsUnit && o.Rarity > 0;
                Color edge = st == LineOfferState.CanBuy ? S.Orange
                    : st == LineOfferState.Sold ? S.Teal
                    : st == LineOfferState.NoRoom || st == LineOfferState.Locked ? S.Hex(0x2E5E66)
                    : rare ? S.Gold : S.Line;
                v.Edge.color = edge;
                v.Edge.sprite = S.CutRing(14, st == LineOfferState.CanBuy || rare ? 3 : 2);
                v.Root.color = st == LineOfferState.Sold ? S.Hex(0x0C2229) : rare ? S.Hex(0x2A2410) : S.Hex(0x0F2A33);
                double price = LineStore.PriceFor(_s, o); // ショップの常連 (開拓ツリー): 最初の1枚は 0
                string label = st switch
                {
                    LineOfferState.CanBuy => price <= 0 ? "無料で買う" : $"{Num(price)} Cr で買う",
                    LineOfferState.Sold => "購入済み",
                    LineOfferState.NoRoom => "置く場所がない", // 盤にその形を置く場所も手持ちの空きも無い (Issue #287。変更前: 「枠が満杯」＝台数の上限)。「置き場」は工程の間の在庫と紛らわしいので使わない (Issue #170)
                    LineOfferState.Locked => "買えない",
                    _ => $"{Num(price)} Cr  <size=80%><color=#FF8F84>あと {Num(price - _s.Credits)}</color></size>",
                };
                S.SetLabel(v.Buy, label);
                S.SetEnabled(v.Buy, st == LineOfferState.CanBuy);
            }
            double cost = LineStore.RerollCost(_s);
            S.SetLabel(_shopReroll, $"入れ替え {Num(cost)} Cr");
            S.SetEnabled(_shopReroll, LineStore.CanReroll(_s));
        }

        /// <summary>設備のカード (段位・レア度・置ける数・速さの変わり方)。</summary>
        private void RefreshUnitCard(ShopCardView v, LineOffer o, LineOfferState st, LineReport report)
        {
            var def = _s.Layout.Get(o.Stage);
            var sr = report.Stages.Find(x => x.Id == o.Stage);
            string machine = def != null ? LineScreen.MachineName(LineScreen.Machine(def)) : o.Stage;
            string stage = def?.Name ?? o.Stage;
            string key = "u:" + o.Stage;
            if (def != null && v.IconKey != key)
            {
                ClearWell(v);
                var icon = MachineIcon(v.Well, def, 108);
                icon.anchorMin = icon.anchorMax = icon.pivot = new Vector2(0.5f, 0.5f);
                icon.anchoredPosition = Vector2.zero;
                icon.sizeDelta = new Vector2(108, 108);
                v.IconKey = key;
            }
            v.Rare.text = o.Rarity > 0 ? LineUnit.Diamonds(o.Rarity) : "";
            var shape = LineStore.ShapeOf(_s, o);
            ShowShapePreview(v, shape, o.Rarity > 0 ? S.Gold : S.Teal);
            bool merge = LineStore.CanMergeOnBoard(_s, o); // 盤に同じ形・同じ種類の設備がある (レベル不問。Issue #287)
            v.MergeBadge.gameObject.SetActive(merge);
            // いまの律速の工程に効くカードには印を付ける (Issue #164。どのカードを買えばラインが速くなるか)
            string fix = report != null && report.Bottleneck == o.Stage && LineScreen.HasJam(report)
                ? "  <color=#FF8A3D>▲律速に効く</color>" : "";
            v.Group.text = (o.Rarity > 0
                ? $"設備 <color=#FFD36B>{LineUnit.Diamonds(o.Rarity)} {LineUnit.RarityName(o.Rarity)}</color>"
                : "設備") + fix;
            int tier = LineStore.TierOnBuy(_s, o); // 生まれつき Lv3 (着陸プロトコル) なら Lv3 で置く
            // 同じ種類の設備を使う工程が2つあれば (鉄板とパイプの加工機など) 何を作るかを添える (Issue #164)
            v.Name.text = $"{LineScreen.UnitCardName(_s.Layout, o.Stage)} Lv{tier} を1台";
            // 台数の上限は無くなった (#280): 置けるかは盤の空きと手持ちで決まる。(変更前: 「n/上限台」)
            int units = sr?.Units ?? 0;
            int cells = LineShapes.CellCount(shape);
            v.Tag.text = st == LineOfferState.NoRoom
                ? $"<color=#FF8F84>{stage} {units}台 {cells}マス 置けない</color>"
                : $"{stage} {units}台　{cells}マス";
            v.Sub.text = st == LineOfferState.NoRoom ? $"<color=#FF8A3D>盤にも手持ちにも置けない。マージでマスを空けると買える</color>" // 目立たせる (Issue #169)
                : o.Rarity > 0 ? $"<color=#FFD36B>速さ ×{LineUnit.RareMultiplier(o.Rarity):0.#}</color> (ふつうの{machine}の)"
                : tier > o.Tier ? $"<color=#46D6C8>生まれつき Lv{tier}</color> (値段は Lv{o.Tier} のまま)"
                : o.Tier >= 2 ? $"Lv1 の{LineDefs.TierMultiplier(o.Tier, LineTree.MergeMultiplier(_s)):0.##}台分の速さ (値段は{LineStore.UnitsOf(o.Tier)}台分)" : "";
            v.Desc.text = merge ? "盤に同じ形がある。置いて重ねるとマージできる"
                : $"買うと手持ちに入る (手持ち {_s.Hand.Count}/{LineDefs.HandCap})。盤に置くと動く";
            double now = sr?.CapacityPerMin ?? 0;
            double after = now + LineScreen.UnitPerMin(_s, o.Stage, LineUnit.Make(tier, o.Rarity));
            v.Rate.text = $"<color=#9BB6B4><size=85%>{Num(now)}</size> →</color> {Num(after)}<size=50%><color=#9BB6B4> /分</color></size>";
        }

        /// <summary>スキルのカード (Issue #84。路線・段・効き目・今 → 買った後)。</summary>
        private void RefreshSkillCard(ShopCardView v, LineOffer o, LineOfferState st)
        {
            var n = LineTree.Find(_s.Layout, o.Node);
            if (n == null) return;
            string key = "s:" + n.Id;
            if (v.IconKey != key)
            {
                ClearWell(v);
                var icon = NodeIcon(v.Well, n, 96);
                S.Stretch(icon, 18, 18, 18, 18);
                v.IconKey = key;
            }
            v.Rare.text = "";
            HideUnitExtras(v);
            v.Group.text = $"<color=#46D6C8>{LineTree.GroupName(n.Group)}</color>";
            v.Name.text = n.Name;
            int lv = LineTree.Level(_s, n.Id);
            v.Tag.text = st == LineOfferState.Sold || lv >= n.MaxLevel
                ? $"{lv}/{n.MaxLevel}段"
                : $"{lv}/{n.MaxLevel}段 → <color=#FF8A3D>{lv + 1}段</color>";
            v.Sub.text = st == LineOfferState.Locked ? $"<color=#FF8F84>{LineTree.MissingRequirementsText(_s, n)}</color>" : "";
            v.Desc.text = n.EffectText?.Invoke(Math.Min(lv, n.MaxLevel - 1)) ?? "";
            var rows = LineTreeScreen.Effect(_s, n);
            var r = rows.Count > 1 ? rows[1] : rows.Count > 0 ? rows[0] : null;
            string unit = r != null && r.Unit.Length > 0 ? $"<size=50%><color=#9BB6B4> {r.Unit}</color></size>" : "";
            v.Rate.text = r == null ? ""
                : string.IsNullOrEmpty(r.After) ? r.Now + unit
                : $"<color=#9BB6B4><size=85%>{r.Now}</size> →</color> {r.After}{unit}";
        }

        /// <summary>
        /// 品物のカード (Issue #187)。効果アイテムは買うとすぐ効き、消費アイテムはアイテムの欄に入る。
        /// 見た目は仮 (スキルショップのモックに品物のカードは無い。設備・スキルのカードの形を借りた)。
        /// </summary>
        private void RefreshItemCard(ShopCardView v, LineOffer o)
        {
            bool effect = LineStore.IsEffectItem(o.Item);
            var good = LineSpecial.FindConvoyGood(o.Item);
            var def = LineItems.Find(o.Item);
            string icon = ShopItemIcon(o.Item);
            string key = "i:" + o.Item;
            if (v.IconKey != key)
            {
                ClearWell(v);
                var img = S.Image(v.Well, "Icon", MaskSprite("fr-" + icon, FrontierIcon(icon)), EffectIconColor(icon), false);
                S.Stretch(img.rectTransform, 30, 30, 30, 30);
                v.IconKey = key;
            }
            v.Rare.text = "";
            HideUnitExtras(v);
            bool exchange = o.Item == LineAbilities.ExchangeId; // キャラクターの能力 18: 酸素 → Cr (Issue #350。見た目は仮。Design のモックが無い)
            v.Group.text = exchange ? "<color=#46D6C8>キャラクターの能力</color>" : effect ? "<color=#46D6C8>効果アイテム</color>" : "<color=#46D6C8>消費アイテム</color>";
            v.Name.text = LineStore.ItemName(o.Item);
            v.Tag.text = exchange ? $"酸素 {LineAbilities.ExchangeOxygen:0} 秒と引き換え" : effect ? "買うとすぐ効く" : $"持っている {LineItems.Count(_s, o.Item)}個";
            v.Sub.text = exchange ? $"+{LineAbilities.ExchangeCredits(_s):0} Cr" : effect ? "重ねて買うと時間がのびる" : "好きなときにタップで使う";
            v.Desc.text = exchange ? "船の目標の一部を Cr に換える" : good?.Plus ?? def?.Description ?? "";
            v.Rate.text = "";
        }

        /// <summary>品物のカードのアイコン (ステータス欄の効き目・アイテムの欄と同じ絵)。</summary>
        private static string ShopItemIcon(string id) => id switch
        {
            "cv_boost" => "speed",
            "cv_sale" => "sale",
            "cv_catalyst" => "merge",
            "cv_guard" => "shield",
            _ => ItemIcon(id),
        };

        /// <summary>設備のカード以外 (スキル・品物) では、形のプレビューと「マージ可」の札を隠す。</summary>
        private static void HideUnitExtras(ShopCardView v)
        {
            if (v.ShapeBox != null) v.ShapeBox.gameObject.SetActive(false);
            if (v.MergeBadge != null) v.MergeBadge.gameObject.SetActive(false);
        }

        /// <summary>
        /// カードの形のプレビュー (小さな格子で形を描く。向き 0。Issue #287。見た目は仮: モックに無い)。
        /// 形・色が変わったときだけ作り直す (お金が変わるたびの更新で作り直さない)。
        /// </summary>
        private static void ShowShapePreview(ShopCardView v, LineShape shape, Color color)
        {
            if (v.ShapeBox == null) return;
            v.ShapeBox.gameObject.SetActive(true);
            string key = $"{(int)shape}:{(color == S.Gold ? "g" : "t")}";
            if (v.ShapeKey == key) return;
            v.ShapeKey = key;
            for (int k = v.ShapeBox.childCount - 1; k >= 0; k--)
                if (v.ShapeBox.GetChild(k).name != "Edge") Destroy(v.ShapeBox.GetChild(k).gameObject);
            var cells = LineShapes.Cells(shape, 0);
            int maxX = 0, maxY = 0;
            foreach (var cell in cells) { maxX = Mathf.Max(maxX, cell.X); maxY = Mathf.Max(maxY, cell.Y); }
            float unit = ShapeCell + ShapeGap;
            float x0 = (ShapePlate - ((maxX + 1) * unit - ShapeGap)) / 2f, y0 = (ShapePlate - ((maxY + 1) * unit - ShapeGap)) / 2f;
            foreach (var cell in cells)
            {
                var img = S.Image(v.ShapeBox, "Cell", null, color, false);
                S.Place(img.rectTransform, x0 + cell.X * unit, y0 + cell.Y * unit, ShapeCell, ShapeCell);
            }
        }

        private static void ClearWell(ShopCardView v)
        {
            for (int k = v.Well.childCount - 1; k >= 0; k--)
                if (v.Well.GetChild(k).name != "Edge") Destroy(v.Well.GetChild(k).gameObject);
        }

        // ---------------- 操作 ----------------

        private void OnShopBuy(int index)
        {
            if (!ShopOpen || index < 0 || index >= _s.Offers.Count) return;
            var o = _s.Offers[index];
            string stage = o.Stage;
            double lineBefore = LineAnalysis.Report(_s).LineProductsPerMin;
            var st = LineStore.StateOf(_s, o);
            bool codexNew = o.IsUnit && LineCodex.IsNew(_s, stage, o.Rarity);
            int placed = LineStore.TierOnBuy(_s, o); // 置く段位 (生まれつき Lv3。着陸プロトコル)
            double unitBefore = o.IsUnit ? LineScreen.UnitPerMin(_s, stage, LineUnit.Make(placed, 0)) : 0;
            var skillBefore = SkillSnapshot();
            if (LineStore.TryBuy(_s, index))
            {
                AfterGain(); // 買った設備は手持ちに入る。選んで置き場所を見せる (案内のあいだは自動で置く。LineGame.BoardPick.cs)
                Sound(Sfx.Purchase);
                bool prep = o.IsUnit && LineStore.LastBuyTier > placed; // 仕込み (開拓ツリー): 1段上で届いた
                if (prep) placed = LineStore.LastBuyTier;
                if (o.IsItem)
                {
                    string name = LineStore.ItemName(o.Item);
                    if (o.Item == LineAbilities.ExchangeId) Say($"酸素 {LineAbilities.ExchangeOxygen:0} 秒を {LineAbilities.ExchangeCredits(_s):0} Cr に換えた");
                    else Say(LineStore.IsEffectItem(o.Item) ? $"「{name}」が効き始めた (工場に戻ると時間が進む)" : $"「{name}」をアイテムの欄に入れた。好きなときにタップで使う");
                }
                else if (o.IsSkill)
                {
                    var n = LineTree.Find(_s.Layout, o.Node);
                    Say($"スキル「{n?.Name}」を {LineTree.Level(_s, o.Node)}段にした");
                    QueueSkillFx(n?.Name ?? "", LineTree.Level(_s, o.Node), skillBefore); // 閉じたら出す (LineGame.Fx.cs)
                }
                else if (o.Rarity > 0)
                {
                    Say($"{StageName(stage)}に{LineUnit.RarityName(o.Rarity)}設備 (Lv{placed}) を1台置いた");
                    ShowRareFx(stage, placed, o.Rarity, unitBefore, codexNew); // レア設備の演出 (LineGame.Codex.cs)
                }
                else Say($"{StageName(stage)}に Lv{placed} の設備を1台置いた" + (prep ? " (仕込み: 1段上で届いた)" : ""));
                if (_shopStampIndex >= 0) _shopCards[_shopStampIndex].Stamp.gameObject.SetActive(false);
                _shopStampIndex = index;
                _shopStampUntil = Time.unscaledTime + 1.2f;
                _shopCards[index].Stamp.gameObject.SetActive(true);
                Save();
                Refresh();
                RefreshShop();
                if (o.IsUnit)
                {
                    _pendingBuyFx = stage;
                    _pendingBuyLine = lineBefore;
                    _pendingBuyTier = placed;
                }
                return;
            }
            Sound(Sfx.Fail);
            Say(st == LineOfferState.NoRoom
                ? $"{StageName(stage)}の設備を置く場所がない (盤も手持ちも満杯)。同じ形の2台をマージするとマスが空く"
                : st == LineOfferState.Sold ? "そのカードはもう買った"
                : st == LineOfferState.Locked ? "そのスキルは今は買えない"
                : $"お金が足りない (あと {Num(LineStore.PriceFor(_s, o) - _s.Credits)} Cr)");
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
            if (!ShopOpen || TutorialBlocksShopClose()) return; // 案内の手順2は、案内の設備を買うまで開いたまま
            LineStore.Close(_s);
            TutorialShopClosed();
            if (_shopStampIndex >= 0) { _shopCards[_shopStampIndex].Stamp.gameObject.SetActive(false); _shopStampIndex = -1; }
            _shopPanel.SetActive(false);
            _shopPeek = false;
            if (_shopPeekBar != null) _shopPeekBar.SetActive(false);
            Sound(Sfx.Click);
            Save();
            StartShopHold(); // 設定「ショップのあとのカウントダウン」(LineGame.Prefs.cs)
            Refresh();
            // 閉じたあとで、最後に買った設備の演出を出す (ショップの裏では見えないので)
            if (_pendingBuyFx != null) { PlayBuyFx(_pendingBuyFx, _pendingBuyLine, _pendingBuyTier); _pendingBuyFx = null; }
        }

        private string _pendingBuyFx;
        private double _pendingBuyLine;
        private int _pendingBuyTier = 1;

        /// <summary>工程の空き枠・律速のカードから: 設備はショップでだけ買える (Issue #89)。</summary>
        /// <summary>空き枠のタップ: Lv1 を直接1台買う (LineShop.TryBuyDirect。Lv2 から上はショップのカードだけ)。</summary>
        private void OnBuy(string id)
        {
            ClearSelectionQuiet();
            if (ShopOpen) { Sound(Sfx.Click); Say("ショップのカードで買う"); Refresh(); return; }
            double price = LineShop.DirectPrice(_s, id);
            double lineBefore = LineAnalysis.Report(_s).LineProductsPerMin;
            if (LineShop.TryBuyDirect(_s, id))
            {
                AfterGain(); // 同上 (LineGame.BoardPick.cs)
                Sound(Sfx.Purchase);
                Say($"{StageName(id)}に Lv1 の設備を1台置いた ({Num(price)} Cr)。ショップのカードなら1/{LineShop.DirectPremium:0}の値段");
                Save();
                Refresh();
                PlayBuyFx(id, lineBefore, 1);
                return;
            }
            Sound(Sfx.Fail);
            string next = LineStore.SecondsLeft(_s) < 0 ? "" : $"。次のショップまで {Mathf.CeilToInt((float)LineStore.SecondsLeft(_s))}秒";
            Say(!LineBoardOps.CanStore(_s, LineBoardOps.NextBuyShape(_s, id))
                ? $"{StageName(id)}の設備を置く場所がない (盤も手持ちも満杯)"
                : $"Lv1 を直接買うには {Num(price)} Cr いる{next}");
            Refresh();
        }

        // ---------------- 確かめ用 ----------------

        /// <summary>
        /// shop:open / shop:buy:i / shop:reroll / shop:close / shop:in:秒 /
        /// shop:rare:i:レア度 (確かめ用: i 枚目の設備のカードをレア設備にする) / shop:skills (確かめ用: スキルのカードが出るショップを開く)。
        /// </summary>
        private void ProbeShop(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "open") { if (!ShopOpen) LineStore.Open(_s); RefreshShop(); }
            else if (a == "skills")
            {
                if (ShopOpen) LineStore.Close(_s);
                if (_s.ShopVisits < 1) _s.ShopVisits = 1; // 最初のショップ (設備だけ) は済ませた扱い
                LineStore.Open(_s);
                RefreshShop();
            }
            else if (a == "rare" && p.Length > 3 && int.TryParse(p[2], out int ri) && int.TryParse(p[3], out int rr)
                     && ri >= 0 && ri < _s.Offers.Count && _s.Offers[ri].IsUnit)
            {
                var o = _s.Offers[ri];
                o.Rarity = Mathf.Clamp(rr, 0, LineUnit.MaxRarity);
                o.Price = LineStore.PriceOf(_s, o.Stage, o.Tier, o.Rarity, LineStore.ShapeOf(_s, o)); // 形はレア度で偏る (#286) ので、レア度を決めたあとで値段を付ける (#287)
                RefreshShop();
            }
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
            sb.Append(",\"offers\":[");
            for (int i = 0; i < _s.Offers.Count; i++)
            {
                var o = _s.Offers[i];
                if (i > 0) sb.Append(',');
                sb.Append("{\"kind\":\"").Append(o.IsItem ? "item" : o.IsSkill ? "skill" : "unit").Append("\",\"node\":\"").Append(o.Node ?? "")
                  .Append("\",\"item\":\"").Append(o.Item ?? "")
                  .Append("\",\"rarity\":").Append(o.Rarity)
                  .Append(",\"shape\":\"").Append(o.IsUnit ? LineShapes.Name(LineStore.ShapeOf(_s, o)) : "")
                  .Append("\",\"merge\":").Append(LineStore.CanMergeOnBoard(_s, o) ? "true" : "false")
                  .Append(",\"stage\":\"").Append(o.Stage ?? "").Append("\",\"tier\":").Append(o.Tier)
                  .Append(",\"price\":").Append(o.Price.ToString("0.###", CultureInfo.InvariantCulture))
                  .Append(",\"state\":\"").Append(LineStore.StateOf(_s, o)).Append("\"}");
            }
            sb.Append("]}");
        }
    }
}
