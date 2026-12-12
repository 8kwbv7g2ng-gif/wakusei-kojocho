using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// レア設備の図鑑とレア設備の演出 (Issue #88。モック Tools/design-mock-rare)。
    ///
    /// - ヘッダーの「図鑑 7/15」で開く。設備の種類 5つ × レア度 3段階 = 15枠。脱出しても消えない
    /// - ショップでレア設備を買うと、ショップを閉じたあとに「レア設備！ 精錬炉 Lv1 速さ ×1.5 9→13.5/分 図鑑 NEW」
    /// - 開いている間は工場も酸素も止まる (ほかの画面と同じ)
    /// </summary>
    public sealed partial class LineGame
    {
        private const float CodexW = 1180, CodexH = 800;

        private GameObject _codexPanel;
        private Button _codexButton;
        private TextMeshProUGUI _codexBtnLabel, _codexCount;
        private Image _codexBtnDot;
        private readonly Image[] _codexCells = new Image[LineCodex.Total];
        private readonly Image[] _codexEdges = new Image[LineCodex.Total];
        private readonly Image[] _codexIcons = new Image[LineCodex.Total];
        private readonly TextMeshProUGUI[] _codexMarks = new TextMeshProUGUI[LineCodex.Total];
        /// <summary>まだ図鑑を開いて見ていない、新しく埋まった枠があるか (ボタンの点)。</summary>
        private bool _codexUnseen;

        private bool CodexOpen => _codexPanel != null && _codexPanel.activeSelf;

        /// <summary>ヘッダーの「図鑑 n/15」。</summary>
        private void BuildCodexButton(RectTransform right, float x, float w)
        {
            _codexButton = S.Button(right, "OpenCodex", "", S.ButtonKind.Normal, 24, OpenCodex, _font);
            var rt = (RectTransform)_codexButton.transform;
            S.Place(rt, x, 2, w, 52);
            _codexBtnLabel = L(rt, "CodexLabel", "", 24, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_codexBtnLabel.rectTransform, 8, 2, 8, 2);
            S.Fit(_codexBtnLabel, 13);
            _codexBtnLabel.raycastTarget = false;
            _codexBtnDot = S.Image(rt, "CodexDot", null, S.Gold);
            var drt = _codexBtnDot.rectTransform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(1, 1);
            drt.anchoredPosition = new Vector2(6, 6);
            drt.sizeDelta = new Vector2(14, 14);
            _codexBtnDot.raycastTarget = false;
            RefreshCodexButton();
        }

        private void RefreshCodexButton()
        {
            if (_codexBtnLabel == null || _s == null) return;
            _codexBtnLabel.text = $"<color=#FFD36B>◆</color> 図鑑 <color=#9BB6B4><size=85%>{LineCodex.Count(_s)}/{LineCodex.Total}</size></color>";
            _codexBtnDot.enabled = _codexUnseen;
        }

        private void BuildCodexPanel()
        {
            _codexPanel = Dim("Codex");
            var box = S.Panel(_codexPanel.transform, "Box", S.PanelFill, S.TealDeep, 14);
            Center(box.rectTransform, CodexW, CodexH);
            var b = box.transform;
            var title = L(b, "Title", "<color=#FFD36B>◆</color> 図鑑", 40, S.Text);
            S.Place(title.rectTransform, 32, 28, 300, 60);
            _codexCount = L(b, "Count", "", 30, S.Sub, TextAlignmentOptions.Left);
            S.Place(_codexCount.rectTransform, 220, 38, 300, 44);
            var note = L(b, "Note", "レア設備を手に入れると埋まる。脱出しても消えない", 22, S.Sub, TextAlignmentOptions.Right);
            S.Place(note.rectTransform, 480, 44, CodexW - 512, 34);
            S.Fit(note, 14);
            var hr = S.Image(b, "Line", null, S.Line);
            S.Place(hr.rectTransform, 32, 100, CodexW - 64, 2);

            // 見出しの列: レア度 (◆ レア ×1.5 / ◆◆ エピック ×2 / ◆◆◆ 伝説 ×3)
            const float rowX = 32, nameW = 220, cellW = 280, cellH = 104, gapX = 20, gapY = 12, top = 168;
            for (int r = 1; r <= LineUnit.MaxRarity; r++)
            {
                float x = rowX + nameW + (r - 1) * (cellW + gapX);
                var head = L(b, "Head" + r, $"<color=#FFD36B>{LineUnit.Diamonds(r)}</color> {LineUnit.RarityName(r)}  <color=#9BB6B4><size=80%>速さ ×{LineUnit.RareMultiplier(r):0.#}</size></color>", 24, S.Text, TextAlignmentOptions.Center);
                S.Place(head.rectTransform, x, 118, cellW, 40);
                S.Fit(head, 14);
            }
            for (int k = 0; k < LineCodex.Kinds.Count; k++)
            {
                var kind = LineCodex.Kinds[k];
                float y = top + k * (cellH + gapY);
                var name = L(b, "Kind" + k, LineScreen.MachineName(kind), 26, S.Text, TextAlignmentOptions.Left);
                S.Place(name.rectTransform, rowX, y + 30, nameW - 16, 44);
                S.Fit(name, 14);
                for (int r = 1; r <= LineUnit.MaxRarity; r++)
                {
                    int i = k * LineUnit.MaxRarity + (r - 1);
                    float x = rowX + nameW + (r - 1) * (cellW + gapX);
                    var cell = S.Image(b, $"Cell-{kind}-{r}", S.Cut(10), S.Hex(0x0A1A22));
                    S.Place(cell.rectTransform, x, y, cellW, cellH);
                    _codexCells[i] = cell;
                    var edge = S.Image(cell.transform, "Edge", S.CutRing(10, 2), S.Line);
                    S.Stretch(edge.rectTransform);
                    _codexEdges[i] = edge;
                    var icon = KindIcon(cell.transform, kind, 80);
                    S.Place(icon, 14, 12, 80, 80);
                    _codexIcons[i] = icon.GetComponent<Image>();
                    var mark = L(cell.transform, "Mark", "", 24, S.Gold, TextAlignmentOptions.Left);
                    S.Place(mark.rectTransform, 108, 14, cellW - 120, cellH - 28);
                    mark.textWrappingMode = TextWrappingModes.Normal;
                    S.Fit(mark, 13);
                    _codexMarks[i] = mark;
                }
            }

            var back = S.Button(b, "CodexClose", "閉じる", S.ButtonKind.Primary, 28, CloseCodex, _font);
            S.Place((RectTransform)back.transform, CodexW - 284, CodexH - 104, 252, 76);
            _codexPanel.SetActive(false);
        }

        private void RefreshCodex()
        {
            if (_codexPanel == null || _s == null) return;
            _codexCount.text = $"{LineCodex.Count(_s)} / {LineCodex.Total}";
            for (int k = 0; k < LineCodex.Kinds.Count; k++)
            {
                var kind = LineCodex.Kinds[k];
                for (int r = 1; r <= LineUnit.MaxRarity; r++)
                {
                    int i = k * LineUnit.MaxRarity + (r - 1);
                    bool has = LineCodex.Has(_s, kind, r);
                    _codexCells[i].color = has ? S.Hex(0x2A2410) : S.Hex(0x0A1A22);
                    _codexEdges[i].color = has ? S.Gold : S.Line;
                    if (_codexIcons[i] != null) _codexIcons[i].color = has ? Color.white : new Color(0.2f, 0.28f, 0.3f, 0.9f);
                    _codexMarks[i].text = has
                        ? $"{LineUnit.Diamonds(r)} {LineScreen.MachineName(kind)}\n<color=#9BB6B4><size=80%>速さ ×{LineUnit.RareMultiplier(r):0.#}</size></color>"
                        : "<color=#5D7A7B>？？？</color>";
                }
            }
        }

        private void OpenCodex()
        {
            if (_codexPanel == null) return;
            Sound(Sfx.Click);
            ClearSelectionQuiet();
            _codexUnseen = false;
            RefreshCodex();
            RefreshCodexButton();
            _codexPanel.SetActive(true);
            _codexPanel.transform.SetAsLastSibling();
        }

        private void CloseCodex()
        {
            if (_codexPanel == null) return;
            Sound(Sfx.Click);
            _codexPanel.SetActive(false);
        }

        /// <summary>設備の種類のアイコン (工程が工場に無い種類でも描ける)。</summary>
        private RectTransform KindIcon(Transform parent, FacilityKind kind, float size)
        {
            var sprite = IconLibrary.Facility(kind);
            if (sprite != null)
            {
                var img = S.Image(parent, "Icon", sprite, Color.white, false);
                img.preserveAspect = true;
                return img.rectTransform;
            }
            var box = S.Image(parent, "Icon", S.Cut(6), S.Well);
            var t = L(box.transform, "Glyph", LineScreen.MachineName(kind).Substring(0, 1), size * 0.5f, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(t.rectTransform);
            return box.rectTransform;
        }

        // ================= レア設備の演出 =================

        /// <summary>
        /// レア設備を買ったとき (ショップの中)。ショップを閉じてから、金の札「レア設備！」を出す。
        /// before は同じ Lv のふつうの設備1台の速さ (1分あたり)。
        /// </summary>
        private void ShowRareFx(string stage, int tier, int rarity, double before, bool codexNew)
        {
            if (codexNew) _codexUnseen = true;
            RefreshCodexButton();
            double after = before * LineUnit.RareMultiplier(rarity);
            string machine = LineScreen.MachineName(LineScreen.Machine(_s.Layout.Get(stage)));
            _fxQueue.Add(() => PlayRareFx(stage, machine, tier, rarity, before, after, codexNew));
        }

        private void PlayRareFx(string stage, string machine, int tier, int rarity, double before, double after, bool codexNew)
        {
            Sound(Sfx.Fanfare);
            var card = FxRect("RareFx", new Vector2(0, 60), new Vector2(620, 300));
            var g = card.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            var glow = S.Image(card, "Glow", S.Glow(), new Color(S.Gold.r, S.Gold.g, S.Gold.b, 0.35f));
            S.Stretch(glow.rectTransform, -60, -60, -60, -60);
            var bg = S.Image(card, "Fill", S.Cut(16), S.Hex(0x1E1A0C));
            S.Stretch(bg.rectTransform);
            var edge = S.Image(card, "Edge", S.CutRing(16, 3), S.Gold);
            S.Stretch(edge.rectTransform);
            var dia = L(card, "Diamonds", LineUnit.Diamonds(rarity), 34, S.Gold, TextAlignmentOptions.Center);
            S.Place(dia.rectTransform, 0, 16, 620, 40);
            var title = L(card, "Title", $"{LineUnit.RarityName(rarity)}設備！", 52, S.Gold, TextAlignmentOptions.Center);
            S.Place(title.rectTransform, 0, 56, 620, 66);
            var name = L(card, "Name", $"{machine} Lv{tier}   <color=#FFD36B>速さ ×{LineUnit.RareMultiplier(rarity):0.#}</color>", 30, S.Text, TextAlignmentOptions.Center);
            S.Place(name.rectTransform, 0, 128, 620, 44);
            var rate = L(card, "Rate", $"<color=#9BB6B4>{Num(before)} →</color> {Num(after)}<size=55%><color=#9BB6B4> /分</color></size>", 44, S.Teal, TextAlignmentOptions.Center);
            S.Place(rate.rectTransform, 0, 176, 620, 58);
            if (codexNew)
            {
                var chip = S.Image(card, "New", S.Cut(6), S.Gold);
                S.Place(chip.rectTransform, 220, 244, 180, 40);
                var nl = L(chip.transform, "Label", "図鑑 NEW", 24, S.Hex(0x1E1A0C), TextAlignmentOptions.Center);
                S.Stretch(nl.rectTransform);
            }
            AddFx(card, Reduced ? 2.4f : 3.0f, u =>
            {
                g.alpha = InHoldOut(u, 0.08f, 0.82f);
                float s = Reduced ? 1f : Mathf.Lerp(0.7f, 1f, EaseOut(Mathf.Clamp01(u / 0.12f)));
                card.localScale = Vector3.one * s;
                glow.color = new Color(S.Gold.r, S.Gold.g, S.Gold.b, 0.35f * (Reduced ? 1 : 0.6f + 0.4f * Mathf.Sin(u * 20f)));
            });
            // 置いた工程のタイルを金色に光らせる
            if (_blocks.TryGetValue(stage, out var v) && TileRect(v.Root, out var c, out var size))
            {
                var ring = FxRect("RareRing", c, size);
                var ri = S.Image(ring, "Ring", S.CutRing(12, 4), S.Gold);
                S.Stretch(ri.rectTransform);
                AddFx(ring, 1.6f, u => ri.color = new Color(S.Gold.r, S.Gold.g, S.Gold.b, InHoldOut(u, 0.1f, 0.5f)), 0.2f);
            }
        }
    }
}
