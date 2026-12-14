using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// タイトルのボタンの並びと「開拓ツリー」のボタン (Issue #122。モック: Tools/design-mock-title/index.html の #first・#unlock・#normal)。
    /// GameUI の続き (partial)。
    ///
    /// 並び: セーブあり = 「再開」(大) ・開拓ツリー・新しく発進 / セーブなし = 「発進」(大) ・開拓ツリー。
    /// 開拓ツリーは ?core=2 (新核) だけ。続けるスロットで1回遊び終える (脱出・酸素切れ) までは鍵付きで押せない。
    /// 解放された最初の1回は NEW と知らせを出す (見たかどうかは PlayerPrefs。セーブには入れない)。
    /// 押すと続けるスロットを再開して、開拓ツリーを開く。
    /// </summary>
    public sealed partial class GameUI
    {
        private const string TreeSeenPref = "wk_title_tree_seen";

        private RectTransform _treeBtn;
        private Button _treeButton;
        private Image _treeIcon, _treeDot, _treeGlow;
        private TitlePlate _treePlate; // 鉄板のボタン (GameUI.TitleArt.cs)
        private TextMeshProUGUI _treeLabel, _treePts;
        private GameObject _treeLock, _treeTip, _treeNew, _treeToast, _treeTape;
        private TextMeshProUGUI _treeToastPts;
        private bool _treeShown, _treeUnlocked, _treeIsNew;
        // 鍵付きの説明は出しっぱなしにしない (ロケットに重なるため)。PC はボタンに乗せている間、スマホは押してから数秒だけ出す
        private bool _treeTipAllowed, _treeTipHover;
        private float _treeTipUntil;
        private const float TreeTipSeconds = 3f;
        private int _treeSlot;

        private static readonly Color TreeText = ConsoleSkin.Hex(0x7FE8FF);
        private static readonly Color TreeFillOn = ConsoleSkin.Hex(0x0F3A44);
        private static readonly Color TreeEdgeLock = ConsoleSkin.Hex(0x24343A);

        /// <summary>続けるスロットのデータで、開拓ツリーが解放されているか (1回遊び終えた = 脱出か酸素切れのやり直しがあった)。</summary>
        internal static bool TreeUnlocked(LineState s)
            => LineFrontier.Unlocked(s); // ゲームの中 (LineGame.ShowFrontier) と同じ決まり。実績の◆だけでは解放しない (押してもツリーが開かなかった)

        private void BuildTitleTreeButton(RectTransform row)
        {
            _treeGlow = ConsoleSkin.Image(row, "TreeGlow", ConsoleSkin.Glow(), new Color(0.5f, 0.91f, 1f, 0f), sliced: false);
            _treeGlow.raycastTarget = false;

            // 鉄板のボタン (Issue #163)。鍵付きの間は暗く、立入禁止のテープを貼る
            _treePlate = MakeTitlePlate(row, "TitleTree", "Title/btn_steel", TreeW, PlateH, TreeFillOn, OnTitleTreePressed);
            _treeBtn = _treePlate.Root;
            _treeButton = _treePlate.Button;
            var relay = _treeBtn.gameObject.AddComponent<TitleTreeTipRelay>(); // 鍵付きで押せない間も、乗せる・押すは受け取れる
            relay.Entered = () => _treeTipHover = true;
            relay.Exited = () => _treeTipHover = false;
            relay.Pressed = () => { if (_treeTipAllowed) _treeTipUntil = Time.unscaledTime + TreeTipSeconds; };
            var body = _treePlate.Body;

            // 立入禁止のテープ (文字の後ろに置いて、文字は読めるように)
            var tapeRt = ConsoleSkin.Rect(body, "Tape");
            ConsoleSkin.Stretch(tapeRt);
            var tape = tapeRt.gameObject.AddComponent<RawImage>();
            tape.raycastTarget = false;
            var tapeTex = Resources.Load<Texture2D>("Title/btn_tape");
            if (tapeTex != null)
            {
                tapeTex.filterMode = FilterMode.Point;
                tapeTex.wrapMode = TextureWrapMode.Clamp;
                tape.texture = tapeTex;
            }
            else tape.color = new Color(1f, 0.77f, 0.16f, 0.2f);
            _treeTape = tapeRt.gameObject;

            // 木の形のアイコン (四角と線で。左の注意の帯の右)
            var icon = ConsoleSkin.Rect(body, "Icon");
            ConsoleSkin.Place(icon, 50f, (PlateH - 30f) / 2f, 30f, 30f);
            _treeIcon = ConsoleSkin.Image(icon, "Stem", null, TreeText);
            ConsoleSkin.Place(_treeIcon.rectTransform, 14f, 12f, 2.5f, 14f);
            foreach (var (x, y) in new[] { (12f, 2f), (4f, 6f), (20f, 6f) })
            {
                var leaf = ConsoleSkin.Image(icon, "Leaf", null, TreeText);
                ConsoleSkin.Place(leaf.rectTransform, x, y, 6f, 6f);
            }
            for (int k = 0; k < 2; k++)
            {
                var arm = ConsoleSkin.Image(icon, "Arm" + k, null, TreeText);
                var art = arm.rectTransform;
                ConsoleSkin.Place(art, k == 0 ? 9f : 16f, 9f, 2.5f, 9f);
                art.localRotation = Quaternion.Euler(0f, 0f, k == 0 ? 48f : -48f);
            }
            var root = ConsoleSkin.Image(icon, "Root", ConsoleSkin.CutRing(1, 2), TreeText);
            ConsoleSkin.Place(root.rectTransform, 12f, 22f, 6f, 6f);

            _treeLabel = ConsoleSkin.Label(body, "Label", "開拓ツリー", 36, ConsoleSkin.Hex(0xE8FBF8), TextAlignmentOptions.Left, fontAsset);
            _treeLabel.fontStyle = FontStyles.Bold;
            ConsoleSkin.Place(_treeLabel.rectTransform, PlateTextX, 0f, PlateLabelW, PlateH);
            ConsoleSkin.Fit(_treeLabel, 24);
            var lsh = _treeLabel.gameObject.AddComponent<Shadow>(); // テープの上でも読めるように
            lsh.effectColor = new Color(0f, 0f, 0f, 0.85f);
            lsh.effectDistance = new Vector2(2f, -2f);
            _treePts = ConsoleSkin.Label(body, "Pts", "", 24, TreeText, TextAlignmentOptions.Right, fontAsset);
            ConsoleSkin.Place(_treePts.rectTransform, PlateTextX + PlateLabelW, 0f, TreeW - PlateTextX - PlateLabelW - 28f, PlateH);
            ConsoleSkin.Fit(_treePts, 13);
            var psh = _treePts.gameObject.AddComponent<Shadow>();
            psh.effectColor = new Color(0f, 0f, 0f, 0.85f);
            psh.effectDistance = new Vector2(2f, -2f);

            // 使える開拓データがあるときの点 (右上で脈打つ)
            _treeDot = ConsoleSkin.Image(body, "Dot", ConsoleSkin.Disc(), TreeText, sliced: false);
            ConsoleSkin.Place(_treeDot.rectTransform, TreeW - 26f, 12f, 14f, 14f);

            // 鍵 (右上に少しはみ出す)
            var lockBox = ConsoleSkin.Image(body, "Lock", ConsoleSkin.Cut(6), TreeEdgeLock);
            ConsoleSkin.Place(lockBox.rectTransform, TreeW - 28f, -14f, 40f, 40f);
            var shackle = ConsoleSkin.Image(lockBox.transform, "Shackle", ConsoleSkin.CutRing(3, 3), ConsoleSkin.Hex(0x8AA0A6));
            ConsoleSkin.Place(shackle.rectTransform, 13f, 7f, 14f, 14f);
            var lbody = ConsoleSkin.Image(lockBox.transform, "Body", ConsoleSkin.Cut(2), ConsoleSkin.Hex(0x8AA0A6));
            ConsoleSkin.Place(lbody.rectTransform, 10f, 16f, 20f, 16f);
            var hole = ConsoleSkin.Image(lbody.transform, "Hole", null, TreeEdgeLock);
            ConsoleSkin.Place(hole.rectTransform, 8.5f, 5f, 3f, 6f);
            _treeLock = lockBox.gameObject;

            // NEW (左上)
            var nb = ConsoleSkin.Image(body, "New", ConsoleSkin.Cut(4), TreeText);
            ConsoleSkin.Place(nb.rectTransform, -10f, -14f, 56f, 26f);
            var nt = ConsoleSkin.Label(nb.transform, "Text", "NEW", 16, ConsoleSkin.Hex(0x04211A), TextAlignmentOptions.Center, fontAsset);
            ConsoleSkin.Stretch(nt.rectTransform);
            _treeNew = nb.gameObject;

            // 鍵付きのときの説明 (ボタンの右。乗せた・押したときだけ)
            var tip = ConsoleSkin.Panel(_treeBtn, "Tip", new Color(6 / 255f, 18 / 255f, 24 / 255f, 0.97f), ConsoleSkin.Hex(0x2E5E66), 10);
            tip.raycastTarget = false;
            var trt = tip.rectTransform;
            trt.anchorMin = trt.anchorMax = new Vector2(1f, 0.5f);
            trt.pivot = new Vector2(0f, 0.5f);
            trt.anchoredPosition = new Vector2(16f, 0f);
            trt.sizeDelta = new Vector2(380f, 108f);
            var tt = ConsoleSkin.Label(tip.transform, "Title", "開拓ツリー（まだ使えない）", 20, ConsoleSkin.Hex(0xE8FBF8), TextAlignmentOptions.TopLeft, fontAsset);
            ConsoleSkin.Place(tt.rectTransform, 16f, 12f, 348f, 26f);
            var tb = ConsoleSkin.Label(tip.transform, "Body",
                "1 回遊び終える（脱出でも酸素切れでも）と解放。集めた <color=#7FE8FF>◆ 開拓データ</color> で、ずっと残る強化を買える",
                16, ConsoleSkin.Sub, TextAlignmentOptions.TopLeft, fontAsset);
            tb.textWrappingMode = TextWrappingModes.Normal;
            ConsoleSkin.Place(tb.rectTransform, 16f, 42f, 348f, 58f);
            ConsoleSkin.Fit(tb, 12);
            _treeTip = tip.gameObject;

            // 解放の知らせ (メニューの下。位置は LayoutTitleRow)
            var toast = ConsoleSkin.Panel(_titleStage, "TreeToast", new Color(6 / 255f, 18 / 255f, 24 / 255f, 0.96f), TreeText, 10);
            toast.raycastTarget = false;
            var ort = toast.rectTransform;
            ort.anchorMin = ort.anchorMax = new Vector2(0f, 1f);
            ort.pivot = new Vector2(0f, 1f);
            ort.anchoredPosition = new Vector2(MenuX, -(MenuY + LaunchH + PlateH + 2f * SmallH + 4f * TitleGap));
            ort.sizeDelta = new Vector2(TreeW, 96f);
            var th = ConsoleSkin.Label(toast.transform, "Head", "開拓ツリーが解放された", 26, ConsoleSkin.Hex(0xE8FBF8), TextAlignmentOptions.TopLeft, fontAsset);
            ConsoleSkin.Place(th.rectTransform, 24f, 14f, 340f, 34f);
            ConsoleSkin.Fit(th, 18);
            var tsub = ConsoleSkin.Label(toast.transform, "Sub", "集めた開拓データで、ずっと残る強化を買える", 18, ConsoleSkin.Sub, TextAlignmentOptions.TopLeft, fontAsset);
            ConsoleSkin.Place(tsub.rectTransform, 24f, 54f, 360f, 24f);
            ConsoleSkin.Fit(tsub, 13);
            var tcap = ConsoleSkin.Label(toast.transform, "Cap", "いま使える", 16, ConsoleSkin.Sub, TextAlignmentOptions.TopRight, fontAsset);
            ConsoleSkin.Place(tcap.rectTransform, TreeW - 180f, 14f, 156f, 20f);
            _treeToastPts = ConsoleSkin.Label(toast.transform, "Pts", "", 40, TreeText, TextAlignmentOptions.TopRight, fontAsset);
            ConsoleSkin.Place(_treeToastPts.rectTransform, TreeW - 200f, 36f, 176f, 46f);
            ConsoleSkin.Fit(_treeToastPts, 24);
            _treeToast = toast.gameObject;
            _treeToast.SetActive(false);

            AddReveal(_treeBtn, 1.9f, 0.5f, 12f);
        }

        /// <summary>
        /// ボタンを縦に並べ直す (セーブの有無・開拓ツリーを出すか)。
        /// データなし: 発進 → 開拓ツリー → 設定 → 実績。データあり: 新しく発進 → 再開 → 開拓ツリー → 設定 → 実績。
        /// </summary>
        private void LayoutTitleRow(bool any, bool tree)
        {
            if (_titleRow == null) return;
            var items = new List<(RectTransform rt, float h)>();
            if (_titleNewButton != null) { _titleNewButton.gameObject.SetActive(any); if (any) items.Add(((RectTransform)_titleNewButton.transform, PlateH)); }
            if (_continueButton != null) items.Add(((RectTransform)_continueButton.transform, LaunchH));
            if (_treeBtn != null) { _treeBtn.gameObject.SetActive(tree); if (tree) items.Add((_treeBtn, PlateH)); }
            if (_titleSettingsButton != null) items.Add(((RectTransform)_titleSettingsButton.transform, SmallH));
            if (_titleAchButton != null) items.Add(((RectTransform)_titleAchButton.transform, SmallH));
            float y = 0f;
            foreach (var it in items)
            {
                ConsoleSkin.Place(it.rt, 0f, y, LaunchW, it.h);
                // reveal は anchoredPosition を動かすので、元の位置を覚え直す
                foreach (var r in _titleReveals) if (r.Rt == it.rt) r.Base = it.rt.anchoredPosition;
                y += it.h + TitleGap;
            }
            if (_continueGlow != null && _continueButton != null)
            {
                float cy = -((RectTransform)_continueButton.transform).anchoredPosition.y;
                ConsoleSkin.Place(_continueGlow.rectTransform, -40f, cy - 40f, LaunchW + 80f, LaunchH + 80f);
                foreach (var r in _titleReveals) if (r.Rt == _continueGlow.rectTransform) r.Base = _continueGlow.rectTransform.anchoredPosition;
            }
            if (_treeGlow != null && _treeBtn != null)
            {
                ConsoleSkin.Place(_treeGlow.rectTransform, -50f, -_treeBtn.anchoredPosition.y - 50f, TreeW + 100f, PlateH + 100f);
                _treeGlow.gameObject.SetActive(tree);
            }
            if (_treeToast != null) // 解放の知らせはメニューのすぐ下
                ((RectTransform)_treeToast.transform).anchoredPosition = new Vector2(MenuX + _titleLeftInset, -(MenuY + y + 6f));
        }

        /// <summary>開拓ツリーのボタンの中身 (RefreshTitleButtons から)。</summary>
        private void RefreshTitleTree(int continueSlot)
        {
            _treeShown = LineEntry.Requested && _treeBtn != null;
            _treeSlot = 0;
            _treeUnlocked = false;
            double pts = 0;
            if (_treeShown && continueSlot > 0)
            {
                var ls = LineGame.PeekSlot(continueSlot);
                if (TreeUnlocked(ls)) { _treeUnlocked = true; _treeSlot = continueSlot; pts = Math.Max(0, ls.Frontier); }
            }
            _treeIsNew = _treeUnlocked && PlayerPrefs.GetInt(TreeSeenPref, 0) == 0;
            if (_treeBtn == null) return;
            if (_treeTape != null) _treeTape.SetActive(!_treeUnlocked); // 鍵付きの間は立入禁止のテープ (板の暗さは押せるかどうかで TitlePlateHover が決める)
            _treeLabel.color = _treeUnlocked ? ConsoleSkin.Hex(0xE8FBF8) : ConsoleSkin.Hex(0x9AAEB2);
            foreach (var g in _treeIcon.transform.parent.GetComponentsInChildren<Image>()) g.color = _treeUnlocked ? TreeText : ConsoleSkin.Hex(0x4A5E64);
            string n = Math.Floor(pts).ToString("0");
            _treePts.text = _treeUnlocked ? $"◆ {n} <color=#9BB6B4>使える</color>" : "<color=#9AAEB2>1 回遊ぶと解放</color>";
            _treeLock.SetActive(!_treeUnlocked);
            _treeTipAllowed = _treeShown && !_treeUnlocked;
            if (!_treeTipAllowed) { _treeTipHover = false; _treeTipUntil = 0f; }
            _treeTip.SetActive(false); // 出すかどうかは毎フレーム (AnimateTitleButtons)
            _treeNew.SetActive(_treeIsNew);
            _treeDot.gameObject.SetActive(_treeUnlocked && !_treeIsNew && pts >= 1);
            _treeButton.interactable = _treeUnlocked;
            if (_treeToast != null)
            {
                _treeToast.SetActive(_treeShown && _treeIsNew);
                _treeToastPts.text = "◆ " + n;
            }
        }

        /// <summary>
        /// 確かめ用 (title:tree:N): 開拓ツリーを解放したときの見た目 (NEW・知らせ・◆ N) を出す。表示だけで、押しても何もしない。
        /// title:tree:seen は NEW を消したふだんの見た目、title:tree:off は今のデータどおりに戻す。
        /// </summary>
        private void ProbeTitleTree(string arg)
        {
            if (_treeBtn == null) return;
            if (arg == "off") { RefreshTitle(); return; }
            bool seen = arg == "seen";
            double.TryParse(seen ? "12" : arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double pts);
            RefreshTitleTree(0);
            _treeShown = true;
            _treeUnlocked = true;
            _treeIsNew = !seen;
            _treeSlot = 0;
            if (_treeTape != null) _treeTape.SetActive(false);
            _treeButton.interactable = true; // 見た目だけ (押しても _treeSlot が 0 なので何もしない)
            _treeLabel.color = ConsoleSkin.Hex(0xE8FBF8);
            foreach (var g in _treeIcon.transform.parent.GetComponentsInChildren<Image>()) g.color = TreeText;
            string n = Math.Floor(pts).ToString("0");
            _treePts.text = $"◆ {n} <color=#9BB6B4>使える</color>";
            _treeLock.SetActive(false);
            _treeTipAllowed = false;
            _treeTip.SetActive(false);
            _treeNew.SetActive(_treeIsNew);
            _treeDot.gameObject.SetActive(!_treeIsNew && pts >= 1);
            _treeToast.SetActive(_treeIsNew);
            _treeToastPts.text = "◆ " + n;
            LayoutTitleRow(_titleHasSave, true);
        }

        /// <summary>「開拓ツリー」: 続けるスロットを再開して、開拓ツリーを開く。</summary>
        private void OnTitleTreePressed()
        {
            if (!_treeUnlocked || _treeSlot <= 0) return;
            PlayerPrefs.SetInt(TreeSeenPref, 1);
            PlayerPrefs.Save();
            LineGame.OpenFrontierOnStart();
            StartSlot(_treeSlot, newGame: false);
        }

        /// <summary>毎フレーム: 「>>>」が順に点く・光の帯・点の脈・解放の光 (演出 OFF・控えめなら止める)。</summary>
        private void AnimateTitleButtons(float now, bool fx)
        {
            if (_treeTip != null)
            {
                bool tipOn = _treeTipAllowed && (_treeTipHover || now < _treeTipUntil);
                if (_treeTip.activeSelf != tipOn) _treeTip.SetActive(tipOn);
            }
            for (int i = 0; i < _launchChevrons.Count; i++)
            {
                float p = fx ? Mathf.Repeat(now - i * 0.2f, 1.2f) / 1.2f : 0.5f;
                float a = p > 0.3f && p <= 0.7f ? 1f : 0.25f;
                foreach (var g in _launchChevrons[i].GetComponentsInChildren<Image>()) g.color = new Color(LaunchInk.r, LaunchInk.g, LaunchInk.b, a);
            }
            if (_launchSweep != null)
            {
                float p = fx ? Mathf.Repeat(now, 3.2f) / 3.2f : 0f;
                float k = Mathf.Clamp01((p - 0.6f) / 0.3f);
                var rt = _launchSweep.rectTransform;
                rt.anchoredPosition = new Vector2(Mathf.Lerp(-140f, LaunchW + 20f, k), rt.anchoredPosition.y);
                _launchSweep.color = new Color(1f, 1f, 1f, k > 0f && k < 1f ? 0.45f : 0f);
            }
            if (_treeDot != null && _treeDot.gameObject.activeSelf)
            {
                float k = fx ? 0.5f - 0.5f * Mathf.Cos(now / 1.4f * Mathf.PI * 2f) : 0f;
                _treeDot.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 0.7f, k);
                _treeDot.color = new Color(TreeText.r, TreeText.g, TreeText.b, Mathf.Lerp(1f, 0.6f, k));
            }
            if (_treeGlow != null)
            {
                float a = 0f;
                if (_treeIsNew && _treeShown)
                {
                    float p = fx ? Mathf.Repeat(now, 1.6f) / 1.6f : 1f;
                    a = p < 0.3f ? p / 0.3f * 0.9f : Mathf.Lerp(0.9f, 0.3f, (p - 0.3f) / 0.7f);
                }
                _treeGlow.color = new Color(0.5f, 0.91f, 1f, a);
            }
        }
    }

    /// <summary>タイトルの開拓ツリーのボタンに乗せた・外した・押したを GameUI へ渡すだけ (鍵付きの説明を出すため)。</summary>
    internal sealed class TitleTreeTipRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler
    {
        public Action Entered, Exited, Pressed;

        public void OnPointerEnter(PointerEventData eventData) => Entered?.Invoke();
        public void OnPointerExit(PointerEventData eventData) => Exited?.Invoke();
        public void OnPointerDown(PointerEventData eventData) => Pressed?.Invoke();
    }
}
