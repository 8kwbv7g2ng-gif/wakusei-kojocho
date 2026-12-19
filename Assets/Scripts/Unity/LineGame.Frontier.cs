using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 開拓ツリー画面 (Issue #87、Claude Design のモック Tools/design-mock-frontier-map)。チェーン画面の上に重ねる全画面のパネル。
    ///
    /// - 上の帯: 「開拓ツリー」・開拓データ・「見つけた N / 買った段 M」・絞り込み (すべて / 買える N / 買った)・名前でさがす・閉じる
    /// - 左 (地図): 真ん中の「開拓本部」から8方向に分類 (Issue #121。上 イベント / 右上 ショップ / 右 船と稼ぎ / 右下 マージ / 下 ライン / 左下 守り / 左 立ち上げ / 左上 レア)。
    ///   大ノード (各方向の奥の ◈20) は少し大きく描く。線は前提 → ノードをまっすぐ (斜めも) 結ぶ。
    ///   ドラッグで動かし、ホイール・ピンチ・右上の ＋ / － で拡大縮小、「中心」で本部へ戻る。左下に全体図 (今見ている枠つき)
    /// - ノードの見え方は5つ: 買った / 買える / 前提待ち / まだ見えない (？) / 追加予定 (点線の ＋)。下に凡例
    /// - 右 (w444): 選んだノードの詳細。段・説明・効き目 (今 → 後)・前提・この先・値段・購入後・購入
    ///
    /// 入口はヘッダーの「開拓データ」ボタン。初めて開拓データを得るまでは鍵付きの「開拓ツリー 1回挑むと解放」(押すと説明だけ出す)。
    /// Issue #183: 買えるのはゲームの外 (タイトルの「開拓ツリー」・酸素切れの「開拓ツリーを見る」。どちらもランの合間) から開いたときだけ。
    /// 遊んでいる途中にヘッダーから開いたときは見るだけ (購入ボタンは「購入はタイトルで」)。追加予定のノード (Design の案。Issue #119 で未承認) は形だけ見せ、買えない。
    /// </summary>
    public sealed partial class LineGame
    {
        private const float FrUnit = 150, FrNode = 84, FrSideW = 444, FrEdge = 24, FrTopY = 16, FrTopH = 72, FrMapY = 104;
        private const float FrZoomMin = 0.3f, FrZoomMax = 1.8f, FrZoomStep = 1.25f, FrWheelStep = 1.1f;
        private const float FrMiniW = 240, FrMiniH = 160;
        private const string FrHub = "hub";

        private GameObject _frPanel;
        private Button _frButton;
        private TextMeshProUGUI _frBtnLabel;
        private Image _frBtnIcon, _frBtnDot, _frBtnEdge;
        private string _frSel;

        // 上の帯
        private TextMeshProUGUI _frData, _frProgress;
        private readonly Button[] _frFilterButtons = new Button[3];
        private readonly Image[] _frFilterOn = new Image[3];
        private int _frFilter; // 0 すべて / 1 買える / 2 買った
        private TMP_InputField _frSearch;

        // 地図
        private RectTransform _frViewport, _frContent;
        private float _frZoom = 1f;
        private bool _frDragging, _frViewSet;
        private Vector2 _frDragLast;
        private float _frPinchLast = -1f;
        private Rect _frBounds; // 地図の広さ (単位: マス。x 右、y 下)
        private readonly Dictionary<string, FrNodeView> _frNodes = new Dictionary<string, FrNodeView>();
        private readonly List<(Image img, string from, string to)> _frLinks = new List<(Image, string, string)>();
        private RectTransform _frMini, _frMiniView;
        private readonly Dictionary<string, Image> _frMiniDots = new Dictionary<string, Image>();

        // 詳細
        private Image _frDIcon, _frDIconBox;
        private TextMeshProUGUI _frDGroup, _frDName, _frDLevel, _frDSummary, _frDEffLabel, _frDEffValue, _frDReq, _frDNext, _frDPrice, _frDAfter;
        private RectTransform _frDTicks;
        private string _frDTicksFor;
        private Button _frBuy;
        /// <summary>このパネルで開拓ツリーを買えるか (ゲームの外から開いたときだけ。Issue #183)。</summary>
        private bool _frCanBuy;

        private sealed class FrNodeView
        {
            public LineFrontierNode Node; // 本部は null
            public RectTransform Rect;
            public CanvasGroup Group;
            public Image Fill, Edge, Dash, Select, Icon, Badge, Glow;
            public TextMeshProUGUI Mark, Label;
            public readonly List<Image> Ticks = new List<Image>();
        }

        private bool FrontierOpen => _frPanel != null && _frPanel.activeSelf;

        private static Color FrGroupColor(LineFrontierGroup g) => g switch
        {
            LineFrontierGroup.Event => S.Hex(0x9CC4FF),
            LineFrontierGroup.Shop => S.Hex(0xFF8FB8),
            LineFrontierGroup.Ship => S.Hex(0xFFD36B),
            LineFrontierGroup.Merge => S.Hex(0xC9A7FF),
            LineFrontierGroup.Guard => S.Hex(0xB6E36B),
            LineFrontierGroup.Launch => S.Hex(0xFFA25A),
            LineFrontierGroup.Rare => S.Hex(0xEAF2FF),
            _ => S.Hex(0x46D6C8),
        };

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
                _frBtnLabel.text = $"<size=72%><color=#9BB6B4>開拓データ</color></size> {Num(_s.Frontier - TowerFrontierPending())}"; // 信号塔の菱形が届くまで、増えた分を表示に足さない (Issue #267)
            }
            else
            {
                _frBtnIcon.sprite = MaskSprite("fr-lock", IconLock);
                _frBtnIcon.color = S.Dim;
                _frBtnEdge.color = S.Line;
                _frBtnLabel.text = "<color=#5D7A7B>開拓ツリー <size=70%>1回挑むと解放</size></color>";
            }
            _frBtnDot.enabled = false; // 遊んでいる途中は買えないので「買える」の点は出さない (Issue #183。変更前 open && LineFrontier.AnyAffordable(_s))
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
            ShowFrontier(false); // 遊んでいる途中は見るだけ (Issue #183)
        }

        /// <summary>開拓ツリーを開く。canBuy はゲームの外 (タイトル・酸素切れのあと) から来たときだけ true。</summary>
        private void ShowFrontier(bool canBuy)
        {
            if (_frPanel == null || !LineFrontier.Unlocked(_s)) return;
            _frCanBuy = canBuy;
            if (_frSel == null || (_frSel != FrHub && LineFrontier.Find(_frSel) == null))
            {
                // 最初は買えるノードのうち一番安いもの (無ければ本部)
                double best = double.MaxValue;
                foreach (var n in LineFrontier.Nodes)
                {
                    if (!LineFrontier.CanBuy(_s, n.Id)) continue;
                    double c = LineFrontier.NextCost(_s, n);
                    if (c < best) { best = c; _frSel = n.Id; }
                }
                _frSel ??= FrHub;
            }
            if (_treePanel != null) _treePanel.SetActive(false);
            _frPanel.SetActive(true);
            _frPanel.transform.SetAsLastSibling();
            RefreshFrontier();
        }

        private void CloseFrontier()
        {
            if (_frPanel != null) _frPanel.SetActive(false);
            _frCanBuy = false; // 次にヘッダーから開いたら見るだけ
        }

        private void OnFrontierBuy(string id)
        {
            var n = LineFrontier.Find(id);
            if (n == null) return;
            if (!_frCanBuy)
            {
                Sound(Sfx.Fail);
                Say("開拓ツリーの強化は、タイトル画面の「開拓ツリー」か、酸素切れのあとに買える");
                return;
            }
            if (LineFrontier.TryBuy(_s, id))
            {
                Sound(Sfx.Purchase);
                Say($"{n.Name} を {LineFrontier.Level(_s, id)}/{n.MaxLevel}段にした。惑星をまたいで残る");
                Save();
            }
            else
            {
                Sound(Sfx.Fail);
                Say(n.Planned ? "追加予定のノード。まだ買えない"
                    : !LineFrontier.RequirementMet(_s, n) ? $"先に「{LineFrontier.Find(n.Requires)?.Name}」を買う"
                    : LineFrontier.Maxed(_s, n) ? "これ以上は上げられない"
                    : $"開拓データが足りない (あと {Num(LineFrontier.NextCost(_s, n) - _s.Frontier)})");
            }
            Refresh();
        }

        // ================= パネル =================

        private void BuildFrontierPanel()
        {
            var scrim = S.Image(_root, "FrontierDim", null, new Color(2 / 255f, 8 / 255f, 11 / 255f, 0.96f));
            scrim.raycastTarget = true;
            S.Stretch(scrim.rectTransform);
            _frPanel = scrim.gameObject;
            var t = scrim.transform;
            BuildFrontierTop(t);
            BuildFrontierMap(t);
            BuildFrontierDetail(t);
            _frPanel.SetActive(false);
        }

        private void BuildFrontierTop(Transform t)
        {
            var top = S.Panel(t, "FrontierTop", new Color(8 / 255f, 24 / 255f, 32 / 255f, 0.92f), S.Line, 12);
            var rt = top.rectTransform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(FrEdge, -(FrTopY + FrTopH));
            rt.offsetMax = new Vector2(-FrEdge, -FrTopY);
            var b = top.transform;

            var title = L(b, "Title", "開拓ツリー", 32, S.Text);
            S.Place(title.rectTransform, 22, 12, 180, 48);
            S.Fit(title, 20);
            var data = S.Image(b, "Data", S.Cut(8), S.Cell);
            S.Place(data.rectTransform, 206, 10, 250, 52);
            var dedge = S.Image(data.transform, "Edge", S.CutRing(8, 2), S.Orange);
            S.Stretch(dedge.rectTransform);
            var dic = S.Image(data.transform, "Icon", MaskSprite("fr-diamond", IconDiamond), S.Teal, false);
            S.Place(dic.rectTransform, 16, 14, 24, 24);
            _frData = L(data.transform, "Value", "", 30, S.Text);
            S.Stretch(_frData.rectTransform, 48, 2, 10, 2);
            S.Fit(_frData, 16);
            _frProgress = L(b, "Progress", "", 22, S.Sub);
            S.Place(_frProgress.rectTransform, 474, 18, 290, 36);
            S.Fit(_frProgress, 14);

            string[] names = { "すべて", "買える", "買った" };
            float x = 780;
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                var fb = S.Button(b, "FrFilter" + i, names[i], S.ButtonKind.Chip, 20, () => { Sound(Sfx.Click); _frFilter = k; RefreshFrontier(); }, _font);
                float w = i == 1 ? 150 : 120;
                S.Place((RectTransform)fb.transform, x, 12, w, 48);
                var on = S.Image(fb.transform, "On", S.CutRing(10, 2), S.Teal);
                S.Stretch(on.rectTransform);
                _frFilterButtons[i] = fb;
                _frFilterOn[i] = on;
                x += w + 8;
            }
            BuildFrontierSearch(b, x + 16);
            BuildAchievementsButton(b, x + 16 + 300 + 10, 160); // 「実績 n/28」(LineGame.Achievements.cs)

            var close = S.Button(b, "FrontierClose", "× 閉じる", S.ButtonKind.Normal, 24, () => { Sound(Sfx.Click); CloseFrontier(); }, _font);
            var clrt = (RectTransform)close.transform;
            clrt.anchorMin = clrt.anchorMax = clrt.pivot = new Vector2(1, 0.5f);
            clrt.anchoredPosition = new Vector2(-16, 0);
            clrt.sizeDelta = new Vector2(170, 52);
        }

        /// <summary>「名前でさがす」の入力欄 (TMP_InputField を部品から組む。GameUI.PlanetName.cs と同じ作り)。</summary>
        private void BuildFrontierSearch(Transform parent, float x)
        {
            var bg = S.Image(parent, "FrSearch", S.Cut(6), S.Cell);
            bg.raycastTarget = true;
            S.Place(bg.rectTransform, x, 12, 300, 48);
            var edge = S.Image(bg.transform, "Edge", S.CutRing(6, 1), S.TealDeep);
            S.Stretch(edge.rectTransform);
            var area = S.Rect(bg.transform, "TextArea");
            area.gameObject.AddComponent<RectMask2D>();
            S.Stretch(area, 14, 4, 14, 4);
            var text = L(area, "Text", "", 22, S.Text, TextAlignmentOptions.MidlineLeft);
            text.richText = false;
            S.Stretch(text.rectTransform);
            var ph = L(area, "Placeholder", "名前でさがす", 22, S.Dim, TextAlignmentOptions.MidlineLeft);
            S.Stretch(ph.rectTransform);
            _frSearch = bg.gameObject.AddComponent<TMP_InputField>();
            _frSearch.targetGraphic = bg;
            _frSearch.textViewport = area;
            _frSearch.textComponent = text;
            _frSearch.placeholder = ph;
            _frSearch.lineType = TMP_InputField.LineType.SingleLine;
            _frSearch.characterLimit = 16;
            _frSearch.richText = false;
            _frSearch.onValueChanged.AddListener(_ => { FocusSearchHit(); RefreshFrontier(); });
        }

        private void BuildFrontierMap(Transform t)
        {
            var map = S.Image(t, "FrontierMap", S.Cut(16), new Color(3 / 255f, 10 / 255f, 14 / 255f, 0.55f));
            map.raycastTarget = true; // ドラッグを拾う下地 (ノードの隙間を押しても動かせる)
            var mrt = map.rectTransform;
            mrt.anchorMin = Vector2.zero;
            mrt.anchorMax = Vector2.one;
            mrt.pivot = new Vector2(0.5f, 0.5f);
            mrt.offsetMin = new Vector2(FrEdge, FrEdge);
            mrt.offsetMax = new Vector2(-(FrEdge + FrSideW + FrEdge), -FrMapY);
            var medge = S.Image(map.transform, "Edge", S.CutRing(16, 1), S.Line);
            S.Stretch(medge.rectTransform);
            map.gameObject.AddComponent<RectMask2D>();
            _frViewport = mrt;
            var input = map.gameObject.AddComponent<FieldViewportInput>();
            input.Began = OnFrDragBegin;
            input.Moved = OnFrDrag;
            input.Ended = OnFrDragEnd;
            input.Scrolled = OnFrScroll;

            _frContent = S.Rect(map.transform, "MapContent");
            _frContent.anchorMin = _frContent.anchorMax = _frContent.pivot = new Vector2(0.5f, 0.5f);
            _frContent.sizeDelta = Vector2.zero;

            // 地図の広さ (ノードの外側に1マスの余白)
            float minX = 0, maxX = 0, minY = 0, maxY = 0;
            foreach (var n in LineFrontier.Nodes)
            {
                minX = Math.Min(minX, n.X); maxX = Math.Max(maxX, n.X);
                minY = Math.Min(minY, n.Y); maxY = Math.Max(maxY, n.Y);
            }
            _frBounds = Rect.MinMaxRect(minX - 2.6f, minY - 1.6f, maxX + 2.6f, maxY + 1.6f); // 外側に分類の名前

            // 方眼 (1マスごとの細い線)
            var gridColor = new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.05f);
            for (int gx = Mathf.FloorToInt(_frBounds.xMin) - 2; gx <= Mathf.CeilToInt(_frBounds.xMax) + 2; gx++)
                FrRect(S.Image(_frContent, "GridX", null, gridColor).rectTransform, (gx + 0.5f) * FrUnit, 0, 1, (_frBounds.height + 6) * FrUnit);
            for (int gy = Mathf.FloorToInt(_frBounds.yMin) - 2; gy <= Mathf.CeilToInt(_frBounds.yMax) + 2; gy++)
                FrRect(S.Image(_frContent, "GridY", null, gridColor).rectTransform, 0, -(gy + 0.5f) * FrUnit, (_frBounds.width + 6) * FrUnit, 1);

            // 分類の光と名前
            foreach (LineFrontierGroup g in Enum.GetValues(typeof(LineFrontierGroup)))
            {
                float gx0 = float.MaxValue, gx1 = float.MinValue, gy0 = float.MaxValue, gy1 = float.MinValue;
                foreach (var n in LineFrontier.Nodes)
                {
                    if (n.Group != g) continue;
                    gx0 = Math.Min(gx0, n.X); gx1 = Math.Max(gx1, n.X); gy0 = Math.Min(gy0, n.Y); gy1 = Math.Max(gy1, n.Y);
                }
                if (gx0 > gx1) continue;
                var c = FrGroupColor(g);
                var glow = S.Image(_frContent, "Halo-" + g, S.Glow(), new Color(c.r, c.g, c.b, 0.13f), false);
                FrRect(glow.rectTransform, (gx0 + gx1) / 2f * FrUnit, -(gy0 + gy1) / 2f * FrUnit, (gx1 - gx0 + 2.2f) * FrUnit, (gy1 - gy0 + 2f) * FrUnit);
                // 名前は本部から見てその分類の向こう側 (いちばん奥のノードの少し先)
                float dx = 0, dy = 0;
                foreach (var n in LineFrontier.Nodes) if (n.Group == g) { dx += n.X; dy += n.Y; }
                float len = Mathf.Sqrt(dx * dx + dy * dy);
                var dir = len > 0.1f ? new Vector2(dx / len, dy / len) : new Vector2(0, 1);
                float reach = 0;
                foreach (var n in LineFrontier.Nodes) if (n.Group == g) reach = Math.Max(reach, n.X * dir.x + n.Y * dir.y);
                var at = dir * (reach + 0.75f);
                var align = Mathf.Abs(dir.x) < 0.38f ? TextAlignmentOptions.Center : dir.x > 0 ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
                var name = L(_frContent, "GroupName-" + g, LineFrontier.GroupName(g), 26, new Color(c.r, c.g, c.b, 0.85f), align);
                name.characterSpacing = 12;
                FrRect(name.rectTransform, at.x * FrUnit, -at.y * FrUnit, 260, 40);
                float px = Mathf.Abs(dir.x) < 0.38f ? 0.5f : dir.x > 0 ? 0f : 1f;
                float py = Mathf.Abs(dir.y) < 0.38f ? 0.5f : dir.y > 0 ? 1f : 0f; // y は下が正 (画面の上下と逆)
                name.rectTransform.pivot = new Vector2(px, py);
            }

            // 線 (前提 → ノード。前提の無いノードは本部から)
            var linkLayer = S.Rect(_frContent, "Links");
            FrRect(linkLayer, 0, 0, 0, 0);
            foreach (var n in LineFrontier.Nodes)
            {
                var from = n.Requires != null ? LineFrontier.Find(n.Requires) : null;
                Vector2 a = from != null ? new Vector2(from.X, from.Y) : Vector2.zero, z = new Vector2(n.X, n.Y);
                string fromId = from?.Id ?? FrHub;
                _frLinks.Add((FrLink(linkLayer, a, z), fromId, n.Id)); // まっすぐ (斜めも) 1本
            }

            // 本部とノード
            BuildFrNode(null);
            foreach (var n in LineFrontier.Nodes) BuildFrNode(n);

            // 右上: ＋ / － / 中心
            var zoom = S.Rect(map.transform, "Zoom");
            zoom.anchorMin = zoom.anchorMax = zoom.pivot = new Vector2(1, 1);
            zoom.anchoredPosition = new Vector2(-20, -20);
            zoom.sizeDelta = new Vector2(64, 3 * 58);
            var zin = S.Button(zoom, "FrZoomIn", "＋", S.ButtonKind.Normal, 30, () => FrZoomAt(Vector2.zero, FrZoomStep), _font);
            S.Place((RectTransform)zin.transform, 0, 0, 64, 52);
            var zout = S.Button(zoom, "FrZoomOut", "－", S.ButtonKind.Normal, 30, () => FrZoomAt(Vector2.zero, 1f / FrZoomStep), _font);
            S.Place((RectTransform)zout.transform, 0, 58, 64, 52);
            var zc = S.Button(zoom, "FrCenter", "中心", S.ButtonKind.Normal, 18, FrCenter, _font);
            S.Place((RectTransform)zc.transform, 0, 116, 64, 52);

            BuildFrontierMini(map.transform);
            BuildFrontierLegend(map.transform);
        }

        /// <summary>地図の中に、真ん中を原点 (x 右・y 上) にして置く。</summary>
        private static void FrRect(RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static Image FrLink(RectTransform parent, Vector2 a, Vector2 b)
        {
            var l = S.Image(parent, "Link", null, S.Line);
            // 画面の座標 (y 上が正) で、a と b の中点に長さぶんの細い棒を置いて傾ける
            Vector2 pa = new Vector2(a.x, -a.y) * FrUnit, pb = new Vector2(b.x, -b.y) * FrUnit, d = pb - pa;
            FrRect(l.rectTransform, (pa.x + pb.x) / 2f, (pa.y + pb.y) / 2f, Math.Max(4, Mathf.Sqrt(d.x * d.x + d.y * d.y)), 4);
            l.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            return l;
        }

        private void BuildFrNode(LineFrontierNode n)
        {
            string id = n?.Id ?? FrHub;
            var v = new FrNodeView { Node = n };
            v.Rect = S.Rect(_frContent, "FrNode-" + id);
            float size = n == null ? FrNode * 1.15f : n.Big ? FrNode * 1.3f : FrNode; // 本部と大ノードは大きく
            FrRect(v.Rect, (n?.X ?? 0) * FrUnit, -(n?.Y ?? 0) * FrUnit, size, size);
            v.Group = v.Rect.gameObject.AddComponent<CanvasGroup>();
            v.Glow = S.Image(v.Rect, "Glow", S.Glow(), new Color(S.Orange.r, S.Orange.g, S.Orange.b, 0.45f), false);
            S.Stretch(v.Glow.rectTransform, -22, -22, -22, -22);
            v.Fill = S.Image(v.Rect, "Fill", S.Cut(10), S.Hex(0x0F2A33));
            S.Stretch(v.Fill.rectTransform);
            v.Fill.raycastTarget = true;
            var btn = v.Fill.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => { if (_frDragMoved) return; Sound(Sfx.Click); _frSel = id; RefreshFrontier(); });
            // ノードを押したままのドラッグでも地図を動かす
            var relay = v.Fill.gameObject.AddComponent<FieldViewportInput>();
            relay.Began = OnFrDragBegin;
            relay.Moved = OnFrDrag;
            relay.Ended = OnFrDragEnd;
            relay.Scrolled = OnFrScroll;
            v.Dash = S.Image(v.Rect, "Dash", S.Dashed(), S.EmptyDash);
            v.Dash.type = Image.Type.Tiled;
            S.Stretch(v.Dash.rectTransform);
            v.Edge = S.Image(v.Rect, "Edge", S.CutRing(10, 3), S.Teal);
            S.Stretch(v.Edge.rectTransform);
            v.Select = S.Image(v.Rect, "Select", S.CutRing(2, 4), Color.white);
            S.Stretch(v.Select.rectTransform, -8, -8, -8, -8);
            v.Icon = S.Image(v.Rect, "Icon", MaskSprite("fr-" + (n?.Icon ?? "diamond"), FrontierIcon(n?.Icon ?? "diamond")), S.Teal, false);
            S.Stretch(v.Icon.rectTransform, 22, 18, 22, 26);
            v.Mark = L(v.Rect, "Mark", "", 32, S.Dim, TextAlignmentOptions.Center);
            S.Stretch(v.Mark.rectTransform);
            v.Badge = S.Image(v.Rect, "Badge", null, n != null ? FrGroupColor(n.Group) : S.Teal);
            S.Place(v.Badge.rectTransform, 0, 0, 12, 12);
            if (n != null)
            {
                int ticks = Math.Min(n.MaxLevel, 10);
                float tw = (size - 16 - (ticks - 1) * 2f) / Math.Max(1, ticks);
                for (int i = 0; i < ticks && !n.Planned; i++)
                {
                    var tick = S.Image(v.Rect, "Tick" + i, null, S.WaitFill);
                    S.Place(tick.rectTransform, 8 + i * (tw + 2), size - 13, tw, 5);
                    v.Ticks.Add(tick);
                }
            }
            v.Label = L(v.Rect, "Label", n?.Name ?? "開拓本部", 18, S.Text, TextAlignmentOptions.Top);
            // 隣の節の名前と重ならないよう、幅は1マスより少し狭く。長い名前は2行に折って縮める
            v.Label.textWrappingMode = TextWrappingModes.Normal;
            v.Label.lineSpacing = -12;
            var lrt = v.Label.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0);
            lrt.pivot = new Vector2(0.5f, 1);
            lrt.anchoredPosition = new Vector2(0, -6);
            lrt.sizeDelta = new Vector2(FrUnit - 14, 46);
            S.Fit(v.Label, 12);
            var sh = v.Label.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.9f);
            sh.effectDistance = new Vector2(0, -2);
            _frNodes[id] = v;
        }

        private void BuildFrontierMini(Transform map)
        {
            var mini = S.Image(map, "FrMini", null, new Color(6 / 255f, 20 / 255f, 26 / 255f, 0.92f));
            _frMini = mini.rectTransform;
            _frMini.anchorMin = _frMini.anchorMax = _frMini.pivot = Vector2.zero;
            _frMini.anchoredPosition = new Vector2(20, 20);
            _frMini.sizeDelta = new Vector2(FrMiniW, FrMiniH);
            var edge = S.Image(mini.transform, "Edge", S.CutRing(1, 1), S.TealDeep);
            S.Stretch(edge.rectTransform);
            void Dot(string id, float x, float y)
            {
                var d = S.Image(mini.transform, "Dot-" + id, null, S.Teal);
                var p = FrMiniPoint(x, y);
                d.rectTransform.anchorMin = d.rectTransform.anchorMax = d.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                d.rectTransform.anchoredPosition = p;
                d.rectTransform.sizeDelta = new Vector2(8, 8);
                _frMiniDots[id] = d;
            }
            Dot(FrHub, 0, 0);
            foreach (var n in LineFrontier.Nodes) Dot(n.Id, n.X, n.Y);
            var view = S.Image(mini.transform, "View", S.CutRing(1, 2), S.Text);
            _frMiniView = view.rectTransform;
            _frMiniView.anchorMin = _frMiniView.anchorMax = _frMiniView.pivot = new Vector2(0.5f, 0.5f);
        }

        /// <summary>地図の点 (マス。x 右・y 下) → 全体図の中の点 (真ん中が原点、y 上)。</summary>
        private Vector2 FrMiniPoint(float x, float y)
        {
            float k = FrMiniScale();
            var c = _frBounds.center;
            return new Vector2((x - c.x) * k, -(y - c.y) * k);
        }

        private float FrMiniScale() => Math.Min((FrMiniW - 24) / _frBounds.width, (FrMiniH - 24) / _frBounds.height);

        private void BuildFrontierLegend(Transform map)
        {
            var leg = S.Image(map, "FrLegend", null, new Color(6 / 255f, 20 / 255f, 26 / 255f, 0.85f));
            var rt = leg.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(20 + FrMiniW + 20, 20);
            (string text, Color fill, Color edge, bool dash)[] items =
            {
                ("買った", S.Hex(0x11404A), S.Teal, false),
                ("買える", S.Hex(0x1E2A2A), S.Orange, false),
                ("前提待ち", S.Hex(0x0F2A33), S.Hex(0x2E5E66), false),
                ("まだ見えない", S.Hex(0x06141A), S.Hex(0x17303A), false),
                ("追加予定", new Color(0, 0, 0, 0), S.EmptyDash, true),
            };
            float x = 16;
            for (int i = 0; i < items.Length; i++)
            {
                var sq = S.Image(leg.transform, "Sq" + i, S.Cut(2), items[i].fill);
                S.Place(sq.rectTransform, x, 14, 18, 18);
                var e = S.Image(sq.transform, "E", items[i].dash ? S.Dashed() : S.CutRing(2, 2), items[i].edge);
                if (items[i].dash) e.type = Image.Type.Tiled;
                S.Stretch(e.rectTransform);
                var tx = L(leg.transform, "T" + i, items[i].text, 18, S.Sub);
                S.Place(tx.rectTransform, x + 26, 9, 160, 28);
                x += 26 + tx.preferredWidth + 20;
            }
            rt.sizeDelta = new Vector2(x, 46);
        }

        private void BuildFrontierDetail(Transform t)
        {
            var side = S.Panel(t, "FrontierDetail", new Color(9 / 255f, 26 / 255f, 34 / 255f, 0.96f), S.Line, 16);
            var srt = side.rectTransform;
            srt.anchorMin = new Vector2(1, 0);
            srt.anchorMax = new Vector2(1, 1);
            srt.pivot = new Vector2(1, 0.5f);
            srt.offsetMin = new Vector2(-(FrEdge + FrSideW), FrEdge);
            srt.offsetMax = new Vector2(-FrEdge, -FrMapY);
            var col = S.Rect(side.transform, "Col");
            S.Stretch(col, 28, 28, 28, 28);
            float w = FrSideW - 56;

            _frDGroup = L(col, "Group", "", 20, S.Sub);
            S.Place(_frDGroup.rectTransform, 0, 0, w, 28);
            _frDIconBox = S.Image(col, "IconBox", S.Cut(8), S.Well);
            S.Place(_frDIconBox.rectTransform, 0, 40, 96, 96);
            var be = S.Image(_frDIconBox.transform, "Edge", S.CutRing(8, 1), S.Line);
            S.Stretch(be.rectTransform);
            _frDIcon = S.Image(_frDIconBox.transform, "Icon", MaskSprite("fr-diamond", IconDiamond), S.Orange, false);
            S.Stretch(_frDIcon.rectTransform, 20, 20, 20, 20);
            _frDName = L(col, "Name", "", 32, S.Text);
            S.Place(_frDName.rectTransform, 112, 40, w - 112, 46);
            S.Fit(_frDName, 18);
            _frDLevel = L(col, "Level", "", 20, S.Sub);
            S.Place(_frDLevel.rectTransform, 112, 88, w - 112, 28);
            S.Fit(_frDLevel, 13);
            _frDTicks = S.Rect(col, "Ticks");
            S.Place(_frDTicks, 112, 122, w - 112, 8);

            _frDSummary = L(col, "Summary", "", 22, S.Text);
            _frDSummary.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_frDSummary.rectTransform, 0, 156, w, 64);
            S.Fit(_frDSummary, 14);

            var eh = L(col, "EffectHead", "効き目", 20, S.Teal);
            S.Place(eh.rectTransform, 0, 232, 100, 28);
            var table = S.Image(col, "EffectTable", S.Cut(6), S.Cell);
            S.Place(table.rectTransform, 0, 264, w, 60);
            var te = S.Image(table.transform, "Edge", S.CutRing(6, 1), S.Line);
            S.Stretch(te.rectTransform);
            _frDEffLabel = L(table.transform, "Label", "", 18, S.Sub);
            S.Place(_frDEffLabel.rectTransform, 14, 14, 150, 32);
            S.Fit(_frDEffLabel, 12);
            _frDEffValue = L(table.transform, "Value", "", 26, S.Text, TextAlignmentOptions.Right);
            S.Place(_frDEffValue.rectTransform, 150, 10, w - 164, 40);
            S.Fit(_frDEffValue, 14);

            var rh = L(col, "ReqHead", "前提", 20, S.Teal);
            S.Place(rh.rectTransform, 0, 340, 100, 28);
            _frDReq = L(col, "Req", "", 20, S.Text);
            _frDReq.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_frDReq.rectTransform, 0, 370, w, 56);
            S.Fit(_frDReq, 13);
            var nh = L(col, "NextHead", "この先", 20, S.Teal);
            S.Place(nh.rectTransform, 0, 434, 100, 28);
            _frDNext = L(col, "Next", "", 20, S.Text);
            _frDNext.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_frDNext.rectTransform, 0, 464, w, 56);
            S.Fit(_frDNext, 13);
            var keep = L(col, "Keep", "◆ 惑星をまたいで残る (脱出しても消えない)", 18, S.Teal);
            S.Place(keep.rectTransform, 0, 528, w, 28);
            S.Fit(keep, 12);

            var bottom = S.Rect(col, "Buy");
            bottom.anchorMin = new Vector2(0, 0);
            bottom.anchorMax = new Vector2(1, 0);
            bottom.pivot = new Vector2(0.5f, 0);
            bottom.offsetMin = Vector2.zero;
            bottom.offsetMax = new Vector2(0, 176);
            var pl = L(bottom, "PriceLabel", "値段", 22, S.Sub);
            S.Place(pl.rectTransform, 0, 0, 120, 40);
            _frDPrice = L(bottom, "Price", "", 34, S.Orange, TextAlignmentOptions.Right);
            S.Place(_frDPrice.rectTransform, 110, 0, w - 110, 40);
            S.Fit(_frDPrice, 18);
            var al = L(bottom, "AfterLabel", "購入後", 22, S.Sub);
            S.Place(al.rectTransform, 0, 48, 120, 34);
            _frDAfter = L(bottom, "After", "", 24, S.Text, TextAlignmentOptions.Right);
            S.Place(_frDAfter.rectTransform, 110, 48, w - 110, 34);
            S.Fit(_frDAfter, 13);
            _frBuy = S.Button(bottom, "FrontierBuy", "購入", S.ButtonKind.Primary, 28, () => { if (_frSel != null) OnFrontierBuy(_frSel); }, _font);
            var brt = (RectTransform)_frBuy.transform;
            brt.anchorMin = new Vector2(0, 0);
            brt.anchorMax = new Vector2(1, 0);
            brt.pivot = new Vector2(0.5f, 0);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = new Vector2(0, 72);
        }

        // ================= パン・ズーム =================

        private bool _frDragMoved;

        /// <summary>タップとみなす指のぶれ (インチ)。0.1 インチ ≒ 2.5mm、指先の接地のずれほど。</summary>
        private const float FrTapSlopInch = 0.1f;

        /// <summary>画面の点 → 地図の窓の中の点 (窓の真ん中が原点、y 上)。</summary>
        private bool FrScreenToViewport(Vector2 screen, Camera cam, out Vector2 local)
            => RectTransformUtility.ScreenPointToLocalPointInRectangle(_frViewport, screen, cam, out local);

        private void OnFrDragBegin(PointerEventData e)
        {
            _frDragMoved = false;
            _frDragging = FrScreenToViewport(e.position, e.pressEventCamera, out _frDragLast);
        }

        /// <summary>
        /// ドラッグの終わり。「動かした」の印もここで下ろす (Issue #184)。
        /// 前は次のドラッグの始まりでしか下ろさなかったので、一度地図を動かすと、そのあとのノードのタップが全部無視されていた
        /// (買ったあとに別のノードを探して地図を動かすと、どれも選べなくなった)。
        /// StandaloneInputModule は指を離したとき「クリック → ドラッグの終わり」の順に送るので、動かした直後の離しは今まで通り無視される。
        /// </summary>
        private void OnFrDragEnd(PointerEventData e)
        {
            _frDragging = false;
            _frDragMoved = false;
        }

        private void OnFrDrag(PointerEventData e)
        {
            if (!_frDragging || _frPinchLast > 0f) return;
            if (!FrScreenToViewport(e.position, e.pressEventCamera, out var p)) return;
            // 押した所から指の幅ほど動いたら「動かした」(Issue #184)。前は少しでも動けば立てていた (変更前 0.01 の2乗)。
            // iPhone ではタップでも指が数画素ぶれてドラッグが始まるので、ノードを押しても選べないことがあった
            if ((e.position - e.pressPosition).magnitude > FrTapSlop()) _frDragMoved = true;
            _frContent.anchoredPosition += p - _frDragLast;
            _frDragLast = p;
            ApplyFrTransform();
        }

        /// <summary>タップとみなす指のぶれの幅 (画面の画素)。dpi が分からない端末は EventSystem の値の2倍。</summary>
        private static float FrTapSlop()
        {
            float byDpi = Screen.dpi > 0f ? Screen.dpi * FrTapSlopInch : 0f;
            float byEs = EventSystem.current != null ? EventSystem.current.pixelDragThreshold * 2f : 20f;
            return Mathf.Max(byDpi, byEs);
        }

        private void OnFrScroll(PointerEventData e)
        {
            if (Mathf.Abs(e.scrollDelta.y) < 0.01f) return;
            if (!FrScreenToViewport(e.position, e.enterEventCamera, out var p)) p = Vector2.zero;
            FrZoomAt(p, Mathf.Pow(FrWheelStep, Mathf.Clamp(e.scrollDelta.y, -3f, 3f)));
        }

        /// <summary>窓の中の点 (真ん中が原点) を中心に factor 倍する。</summary>
        private void FrZoomAt(Vector2 local, float factor)
        {
            if (_frContent == null) return;
            float next = Mathf.Clamp(_frZoom * factor, FrZoomMin, FrZoomMax);
            if (Mathf.Approximately(next, _frZoom)) return;
            var pos = _frContent.anchoredPosition;
            _frContent.anchoredPosition = local - (local - pos) * (next / _frZoom);
            _frZoom = next;
            ApplyFrTransform();
        }

        /// <summary>本部を真ん中に、全体が入る倍率へ戻す。</summary>
        private void FrCenter()
        {
            if (_frViewport == null) return;
            var vp = _frViewport.rect.size;
            float fit = Mathf.Min(vp.x / ((_frBounds.width + 0.4f) * FrUnit), vp.y / ((_frBounds.height + 0.4f) * FrUnit));
            _frZoom = Mathf.Clamp(fit, FrZoomMin, 1.2f);
            var c = _frBounds.center;
            _frContent.anchoredPosition = new Vector2(-c.x * FrUnit, c.y * FrUnit) * _frZoom;
            ApplyFrTransform();
        }

        /// <summary>倍率を当て、地図が窓の外へ逃げないように位置を収める。全体図の枠も合わせる。</summary>
        private void ApplyFrTransform()
        {
            if (_frContent == null || _frViewport == null) return;
            _frContent.localScale = new Vector3(_frZoom, _frZoom, 1f);
            var vp = _frViewport.rect.size;
            var c = _frBounds.center;
            // 地図の端 (マス → 画素) が窓の真ん中を越えない範囲
            float halfW = _frBounds.width * FrUnit * _frZoom * 0.5f, halfH = _frBounds.height * FrUnit * _frZoom * 0.5f;
            var center = new Vector2(-c.x * FrUnit, c.y * FrUnit) * _frZoom;
            var pos = _frContent.anchoredPosition;
            pos.x = Mathf.Clamp(pos.x, center.x - halfW, center.x + halfW);
            pos.y = Mathf.Clamp(pos.y, center.y - halfH, center.y + halfH);
            _frContent.anchoredPosition = pos;

            if (_frMiniView != null)
            {
                float k = FrMiniScale();
                // 窓の真ん中に見えている地図の点 (マス)
                float mx = -pos.x / (_frZoom * FrUnit), my = pos.y / (_frZoom * FrUnit);
                _frMiniView.anchoredPosition = FrMiniPoint(mx, my);
                _frMiniView.sizeDelta = new Vector2(
                    Mathf.Min(FrMiniW, vp.x / (_frZoom * FrUnit) * k),
                    Mathf.Min(FrMiniH, vp.y / (_frZoom * FrUnit) * k));
            }
        }

        /// <summary>毎フレーム: 開拓ツリーを開いている間の2本指のピンチ。</summary>
        private void HandleFrPinch()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (!FrontierOpen || _frViewport == null || Input.touchCount < 2)
            {
                _frPinchLast = -1f;
                return;
            }
            var a = Input.GetTouch(0).position;
            var b = Input.GetTouch(1).position;
            float dist = Vector2.Distance(a, b);
            if (!FrScreenToViewport((a + b) * 0.5f, null, out var mid)) return;
            if (_frPinchLast > 0f && dist > 1f) FrZoomAt(mid, dist / _frPinchLast);
            _frPinchLast = dist;
            _frDragging = false;
#endif
        }

        /// <summary>さがした名前に当たる最初のノードを選び、そこへ地図を寄せる。</summary>
        private void FocusSearchHit()
        {
            string q = _frSearch != null ? _frSearch.text.Trim() : "";
            if (q.Length == 0) return;
            foreach (var n in LineFrontier.Nodes)
            {
                if (LineFrontier.LookOf(_s, n) == LineFrontierLook.Hidden || n.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _frSel = n.Id;
                _frContent.anchoredPosition = new Vector2(-n.X * FrUnit, n.Y * FrUnit) * _frZoom;
                ApplyFrTransform();
                return;
            }
        }

        // ================= 状態の反映 =================

        private void RefreshFrontier()
        {
            RefreshFrontierButton();
            if (!FrontierOpen || _s == null) return;
            if (!_frViewSet && _frViewport.rect.width > 1f) { _frViewSet = true; FrCenter(); }

            var (found, levels) = LineFrontier.Progress(_s);
            int canCount = 0;
            foreach (var n in LineFrontier.Nodes) if (LineFrontier.LookOf(_s, n) == LineFrontierLook.CanBuy) canCount++;
            _frData.text = $"{Num(_s.Frontier)} <size=60%><color=#9BB6B4>開拓データ</color></size>";
            _frProgress.text = $"見つけた <color=#E8F3F1>{found}</color> / 買った段 <color=#E8F3F1>{levels}</color>";
            S.SetLabel(_frFilterButtons[1], canCount > 0 ? $"買える <color=#FF8A3D>{canCount}</color>" : "買える 0");
            for (int i = 0; i < 3; i++) _frFilterOn[i].enabled = i == _frFilter;
            string q = _frSearch != null ? _frSearch.text.Trim() : "";

            foreach (var kv in _frNodes)
            {
                var v = kv.Value;
                var n = v.Node;
                bool sel = kv.Key == _frSel;
                v.Select.enabled = sel;
                if (n == null)
                {
                    // 本部 (いつも「買った」の見た目)
                    v.Fill.color = S.Hex(0x11404A);
                    v.Edge.color = S.Teal;
                    v.Dash.enabled = false;
                    v.Glow.enabled = false;
                    v.Icon.color = S.Teal;
                    v.Mark.text = "";
                    v.Group.alpha = _frFilter == 0 && q.Length == 0 ? 1f : 0.35f;
                    continue;
                }
                var look = LineFrontier.LookOf(_s, n);
                int lv = LineFrontier.Level(_s, n.Id);
                bool hidden = look == LineFrontierLook.Hidden, planned = look == LineFrontierLook.Planned;
                bool maxed = look == LineFrontierLook.Bought;
                v.Dash.enabled = planned;
                v.Edge.enabled = !planned;
                v.Icon.enabled = !hidden && !planned;
                v.Badge.enabled = !hidden && !planned;
                v.Glow.enabled = look == LineFrontierLook.CanBuy;
                v.Mark.text = hidden ? "？" : planned ? "＋" : "";
                v.Mark.color = hidden ? S.Hex(0x2E5E66) : S.Hex(0x3D6670);
                v.Label.text = hidden ? "" : planned ? $"<color=#5D7A7B>{n.Name}\n<size=75%>追加予定</size></color>" : n.Name;
                v.Label.color = look == LineFrontierLook.Waiting ? S.Dim : S.Text;
                switch (look)
                {
                    case LineFrontierLook.Bought:
                        v.Fill.color = S.Teal; v.Edge.color = S.Hex(0xBFFFF4); v.Icon.color = S.Bg; break;
                    case LineFrontierLook.CanBuy:
                        v.Fill.color = S.Hex(0x1E2A2A); v.Edge.color = S.Orange; v.Icon.color = S.Orange; break;
                    case LineFrontierLook.Poor:
                        v.Fill.color = lv > 0 ? S.Hex(0x11404A) : S.Hex(0x0F2A33);
                        v.Edge.color = lv > 0 ? S.Teal : S.Hex(0x2E5E66);
                        v.Icon.color = lv > 0 ? S.Teal : S.Sub; break;
                    case LineFrontierLook.Waiting:
                        v.Fill.color = S.Hex(0x0F2A33); v.Edge.color = S.Hex(0x2E5E66); v.Icon.color = S.Dim; break;
                    case LineFrontierLook.Hidden:
                        v.Fill.color = S.Hex(0x06141A); v.Edge.color = S.Hex(0x17303A); break;
                    default:
                        v.Fill.color = new Color(0, 0, 0, 0); break;
                }
                v.Edge.sprite = S.CutRing(10, look == LineFrontierLook.CanBuy || lv > 0 ? 3 : 2);
                for (int i = 0; i < v.Ticks.Count; i++)
                {
                    v.Ticks[i].enabled = !hidden;
                    v.Ticks[i].color = i < lv ? (maxed ? Color.white : S.Teal) : S.WaitFill;
                }
                if (v.Glow.enabled && !MotionPrefs.Reduced)
                    v.Glow.color = new Color(S.Orange.r, S.Orange.g, S.Orange.b, 0.25f + 0.2f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 2f)));

                // 絞り込みと名前さがし: 当たらないノードは薄く
                bool pass = _frFilter == 0 || (_frFilter == 1 && look == LineFrontierLook.CanBuy) || (_frFilter == 2 && lv > 0);
                if (q.Length > 0) pass &= !hidden && n.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                v.Group.alpha = pass ? (look == LineFrontierLook.Waiting ? 0.75f : 1f) : 0.2f;

                if (_frMiniDots.TryGetValue(n.Id, out var dot))
                    dot.color = hidden ? S.Hex(0x17303A) : planned ? S.EmptyDash : maxed || lv > 0 ? S.Teal
                        : look == LineFrontierLook.CanBuy ? S.Orange : S.Hex(0x2E5E66);
            }

            // 線: 前提を買ってあれば明るく
            foreach (var (img, from, to) in _frLinks)
            {
                var child = LineFrontier.Find(to);
                bool lit = child != null && LineFrontier.RequirementMet(_s, child); // 追加予定の前提は素通り
                img.color = child != null && child.Planned ? new Color(S.Line.r, S.Line.g, S.Line.b, 0.6f) : lit ? S.TealDeep : S.Line;
            }
            ApplyFrTransform();
            RefreshFrontierDetail();
        }

        private void RefreshFrontierDetail()
        {
            var n = _frSel == FrHub ? null : LineFrontier.Find(_frSel);
            for (int i = _frDTicks.childCount - 1; n == null && i >= 0; i--) Destroy(_frDTicks.GetChild(i).gameObject);
            if (n == null)
            {
                _frDTicksFor = null;
                _frDGroup.text = "本部";
                _frDName.text = "開拓本部";
                _frDLevel.text = "";
                _frDIcon.sprite = MaskSprite("fr-diamond", IconDiamond);
                _frDIcon.color = S.Teal;
                _frDSummary.text = "ここで買った強化は、どの惑星でも残る。前提のノードを買うと、その先が見えてくる";
                _frDEffLabel.text = "持っている開拓データ";
                _frDEffValue.text = Num(_s.Frontier);
                _frDReq.text = "<color=#9BB6B4>なし</color>";
                _frDNext.text = "イベント・ショップ・船と稼ぎ・マージ・ライン・守り・立ち上げ・レアの8方向";
                _frDPrice.text = "—";
                _frDAfter.text = "";
                S.SetLabel(_frBuy, "ノードを選ぶ");
                S.SetEnabled(_frBuy, false);
                return;
            }

            var look = LineFrontier.LookOf(_s, n);
            int lv = LineFrontier.Level(_s, n.Id);
            bool hidden = look == LineFrontierLook.Hidden, planned = look == LineFrontierLook.Planned;
            bool maxed = look == LineFrontierLook.Bought;
            double cost = planned ? 0 : LineFrontier.NextCost(_s, n);
            var gc = FrGroupColor(n.Group);
            _frDGroup.text = $"<color=#{ColorUtility.ToHtmlStringRGB(gc)}>{LineFrontier.GroupName(n.Group)}</color>";
            _frDName.text = hidden ? "？" : n.Name;
            _frDIcon.sprite = hidden || planned ? MaskSprite("fr-plus", IconPlus) : MaskSprite("fr-" + n.Icon, FrontierIcon(n.Icon));
            _frDIcon.color = hidden || planned ? S.Dim : maxed ? S.Teal : S.Orange;
            if (_frDTicksFor != n.Id)
            {
                _frDTicksFor = n.Id;
                for (int i = _frDTicks.childCount - 1; i >= 0; i--) Destroy(_frDTicks.GetChild(i).gameObject);
                for (int i = 0; i < n.MaxLevel && !planned && !hidden; i++)
                {
                    var tick = S.Image(_frDTicks, "Tick" + i, null, S.WaitFill);
                    S.Place(tick.rectTransform, i * 26, 0, 20, 8);
                }
            }
            for (int i = 0; i < _frDTicks.childCount; i++)
                _frDTicks.GetChild(i).GetComponent<Image>().color = i < lv ? S.Teal : S.WaitFill;

            var req = n.Requires != null ? LineFrontier.Find(n.Requires) : null;
            bool reqMet = LineFrontier.RequirementMet(_s, n);
            _frDReq.text = req == null ? "<color=#9BB6B4>なし (本部から)</color>"
                : LineFrontier.LookOf(_s, req) == LineFrontierLook.Hidden ? "<color=#5D7A7B>？ (まだ見えない)</color>"
                : $"{req.Name} 1段  " + (reqMet ? "<color=#46D6C8>OK</color>" : "<color=#FF8F84>まだ</color>");
            int hiddenKids = 0;
            var kids = new List<string>();
            foreach (var k in LineFrontier.Nodes)
            {
                if (k.Requires != n.Id) continue;
                if (LineFrontier.LookOf(_s, k) == LineFrontierLook.Hidden) hiddenKids++;
                else kids.Add(k.Planned ? $"{k.Name} <color=#5D7A7B>(追加予定)</color>" : k.Name);
            }
            _frDNext.text = hiddenKids > 0 ? $"買うと、つながる ？ が{hiddenKids}つ見えるようになる"
                : kids.Count > 0 ? "つながる先: " + string.Join("・", kids) : "<color=#9BB6B4>なし</color>";

            if (hidden)
            {
                _frDLevel.text = "";
                _frDSummary.text = "前のノードを買うと見える";
                _frDEffLabel.text = "";
                _frDEffValue.text = "";
                _frDPrice.text = "—";
                _frDAfter.text = "";
                S.SetLabel(_frBuy, "まだ見えない");
                S.SetEnabled(_frBuy, false);
                return;
            }
            _frDSummary.text = n.Summary;
            _frDEffLabel.text = n.EffectLabel;
            if (planned)
            {
                _frDLevel.text = "<color=#5D7A7B>追加予定 (まだ買えない)</color>";
                _frDEffValue.text = "<color=#5D7A7B>—</color>";
                _frDPrice.text = "<color=#5D7A7B>—</color>";
                _frDAfter.text = "";
                S.SetLabel(_frBuy, "追加予定");
                S.SetEnabled(_frBuy, false);
                return;
            }
            _frDLevel.text = maxed ? $"{lv} / {n.MaxLevel} 段  <color=#46D6C8>買い切り</color>"
                : $"{lv} / {n.MaxLevel} 段 → <color=#46D6C8>{lv + 1} 段</color>";
            _frDEffValue.text = maxed ? LineFrontier.EffectNow(_s, n)
                : $"{LineFrontier.EffectNow(_s, n)} <color=#9BB6B4>→</color> <color=#46D6C8>{LineFrontier.EffectAfter(_s, n)}</color>";
            if (maxed)
            {
                _frDPrice.text = "<color=#46D6C8>買い切り</color>";
                _frDAfter.text = "";
                S.SetLabel(_frBuy, "買い切り");
                S.SetEnabled(_frBuy, false);
            }
            else if (!reqMet)
            {
                _frDPrice.text = $"◆ {Num(cost)}";
                _frDAfter.text = "<color=#9BB6B4>前提を先に買う</color>";
                S.SetLabel(_frBuy, $"先に「{req?.Name}」");
                S.SetEnabled(_frBuy, false);
            }
            else if (_s.Frontier < cost - 1e-9)
            {
                _frDPrice.text = $"◆ {Num(cost)}";
                _frDAfter.text = $"<color=#FF8F84>あと {Num(cost - _s.Frontier)} 足りない</color>";
                S.SetLabel(_frBuy, $"開拓データが あと {Num(cost - _s.Frontier)} 足りない");
                S.SetEnabled(_frBuy, false);
            }
            else if (!_frCanBuy)
            {
                // 遊んでいる途中は見るだけ (Issue #183)。値段と買えることは見せる
                _frDPrice.text = $"◆ {Num(cost)}";
                _frDAfter.text = "<color=#9BB6B4>タイトル画面の「開拓ツリー」で買える</color>";
                S.SetLabel(_frBuy, "購入はタイトルで");
                S.SetEnabled(_frBuy, false);
            }
            else
            {
                _frDPrice.text = $"◆ {Num(cost)}";
                _frDAfter.text = $"{Num(_s.Frontier)} → {Num(_s.Frontier - cost)}";
                S.SetLabel(_frBuy, $"◆ {Num(cost)} で買う");
                S.SetEnabled(_frBuy, true);
            }
        }

        /// <summary>
        /// プローブ: frontier:open (遊んでいる途中と同じ、見るだけ) / open:shop (ゲームの外から開いたのと同じ、買える) / close / sel:&lt;id&gt; / buy:&lt;id&gt; / data:&lt;量&gt; (確かめ用に足す) / earned:&lt;量&gt; (実績の◆だけ。解放しない) /
        /// filter:0|1|2 / search:&lt;文字&gt; / zoom:&lt;倍率&gt; / center。
        /// </summary>
        private void RunFrontierProbe(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "open") ShowFrontier(p.Length > 2 && p[2] == "shop");
            else if (a == "close") CloseFrontier();
            else if (a == "sel" && p.Length > 2 && (p[2] == FrHub || LineFrontier.Find(p[2]) != null)) { _frSel = p[2]; RefreshFrontier(); }
            else if (a == "buy" && p.Length > 2) { _frSel = p[2]; OnFrontierBuy(p[2]); }
            else if (a == "data" && p.Length > 2 && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            {
                _s.Frontier = Math.Max(0, d);
                if (_s.Escapes == 0) _s.Escapes = 1; // 解放した状態を真似る
            }
            // 実績の◆だけ持っている (まだ脱出も酸素切れもしていない) 状態を真似る
            else if (a == "earned" && p.Length > 2 && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var e))
            {
                _s.Frontier = _s.FrontierEarned = Math.Max(0, e);
                _s.Escapes = 0;
                _s.Retries = 0;
            }
            else if (a == "filter" && p.Length > 2 && int.TryParse(p[2], out int f)) { _frFilter = Mathf.Clamp(f, 0, 2); RefreshFrontier(); }
            else if (a == "search" && _frSearch != null) _frSearch.text = p.Length > 2 ? Uri.UnescapeDataString(p[2]) : "";
            else if (a == "zoom" && p.Length > 2 && float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
                FrZoomAt(Vector2.zero, z / _frZoom);
            else if (a == "center") FrCenter();
            else if (a == "set" && p.Length > 3 && LineFrontier.Find(p[2]) != null && int.TryParse(p[3], out int lv))
            {
                // ノードの段を直に決める (職人の上限・レア設備の強化の写真用)。0 で外す
                if (lv <= 0) _s.FrontierTree.Remove(p[2]);
                else _s.FrontierTree[p[2]] = Math.Min(lv, LineFrontier.Find(p[2]).MaxLevel);
                Refresh();
            }
        }

        // ---- ドット絵のアイコン (X が塗り) ----

        private static string[] FrontierIcon(string name) => name switch
        {
            "credits" => IconCoin,
            "discount" => IconTag,
            "speed" => IconFast,
            "sale" => IconUp,
            "hull" => IconRocket,
            "slot" => IconPlus,
            "shop" => IconShop,
            "merge" => IconMerge,
            "rare" => IconRare,
            "shield" => IconShield,
            "event" => IconEvent,
            "box" => IconBox,
            "clock" => IconClock,
            "data" => IconData,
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

        private static readonly string[] IconShop =
        {
            "XXXXXXXXXXXXXX",
            "X.X.X.X.X.X.XX",
            "XXXXXXXXXXXXXX",
            ".XXXXXXXXXXXX.",
            ".X..........X.",
            ".X.XXX..XXX.X.",
            ".X.X.X..X.X.X.",
            ".X.XXX..X.X.X.",
            ".X......X.X.X.",
            ".X......X.X.X.",
            ".X......X.X.X.",
            "XXXXXXXXXXXXXX",
        };

        private static readonly string[] IconMerge =
        {
            "XX........XX..",
            "XXX......XXX..",
            ".XXX....XXX...",
            "..XXX..XXX....",
            "...XXXXXX.....",
            "....XXXX......",
            ".....XX.......",
            ".....XX.......",
            "...XXXXXX.....",
            "....XXXX......",
            ".....XX.......",
            "..............",
        };

        private static readonly string[] IconRare =
        {
            "......XX......",
            "......XX......",
            ".....XXXX.....",
            ".....XXXX.....",
            "XXXXXXXXXXXXXX",
            ".XXXXXXXXXXXX.",
            "...XXXXXXXX...",
            "....XXXXXX....",
            "...XXXXXXXX...",
            "...XXX..XXX...",
            "..XXX....XXX..",
            "..XX......XX..",
        };

        private static readonly string[] IconShield =
        {
            "XXXXXXXXXXXXXX",
            "X............X",
            "X.....XX.....X",
            "X.....XX.....X",
            "X...XXXXXX...X",
            "X...XXXXXX...X",
            ".X....XX....X.",
            ".X....XX....X.",
            "..X........X..",
            "...X......X...",
            "....XX..XX....",
            "......XX......",
        };

        private static readonly string[] IconEvent =
        {
            "....XXXXXX....",
            "...XX....XX...",
            "..XX..XX..XX..",
            ".XX...XX...XX.",
            ".X....XX....X.",
            ".X....XX....X.",
            ".X....XX....X.",
            ".X..........X.",
            ".XX...XX...XX.",
            "..XX..XX..XX..",
            "...XX....XX...",
            "....XXXXXX....",
        };

        private static readonly string[] IconBox =
        {
            "...XXXXXXXX...",
            "..X...XX...X..",
            ".X....XX....X.",
            "XXXXXXXXXXXXXX",
            "X.....XX.....X",
            "X.....XX.....X",
            "X....XXXX....X",
            "X............X",
            "X............X",
            "X............X",
            "X............X",
            "XXXXXXXXXXXXXX",
        };

        private static readonly string[] IconClock =
        {
            "....XXXXXX....",
            "..XX......XX..",
            ".X....XX....X.",
            ".X....XX....X.",
            "X.....XX.....X",
            "X.....XX.....X",
            "X.....XXXXX..X",
            "X............X",
            ".X..........X.",
            ".X..........X.",
            "..XX......XX..",
            "....XXXXXX....",
        };

        private static readonly string[] IconData =
        {
            "...........XX.",
            "...........XX.",
            ".......XX..XX.",
            ".......XX..XX.",
            "...XX..XX..XX.",
            "...XX..XX..XX.",
            "...XX..XX..XX.",
            "...XX..XX..XX.",
            "...XX..XX..XX.",
            "...XX..XX..XX.",
            "..............",
            "XXXXXXXXXXXXXX",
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
