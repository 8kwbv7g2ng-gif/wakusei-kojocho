using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 最初の案内 (Issue #72)。光る場所を順にタップしてもらう: 買う → マージ → 律速 → スキルツリー → 船の完成度。
    /// 初回だけ (始めたばかりのデータ)・スキップ可。途中で閉じたら次はその手順から。手順の決まりは Core の LineTutorial。
    /// 見た目は航法コンソール: 角を切った帯に「案内 n/5」と1行、押す場所だけオレンジの枠で光らせる。
    /// 光っている場所以外も押せる (案内で操作を止めない)。
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>
        /// 案内の手順を覚えておく鍵 (端末に。スロットごとに wk_core2_tutorial_s1〜3。新核のセーブの形は変えない)。
        /// スロットを分ける前 (Issue #72) の鍵 wk_core2_tutorial はスロット1のものとして読む。
        /// </summary>
        public const string TutorialKey = "wk_core2_tutorial";

        private static string TutorialSlotKey(int slot) => TutorialKey + "_s" + slot;

        private static int SavedTutorial(int slot)
        {
            string key = TutorialSlotKey(slot);
            if (PlayerPrefs.HasKey(key)) return PlayerPrefs.GetInt(key);
            return slot == 1 ? PlayerPrefs.GetInt(TutorialKey, LineTutorial.Undecided) : LineTutorial.Undecided;
        }

        /// <summary>スロットのセーブを消したとき: そのスロットの案内の進み具合も消す。</summary>
        private static void ForgetTutorial(int slot)
        {
            PlayerPrefs.SetInt(TutorialSlotKey(slot), LineTutorial.Undecided);
            PlayerPrefs.Save();
        }

        private int _tutStep = LineTutorial.Undecided;
        private RectTransform _tutBar, _tutRing;
        private TextMeshProUGUI _tutCount, _tutText;
        private Button _tutNext;
        private Image _tutRingEdge, _tutRingGlow;
        private bool _tutTreeOpened;
        private Button _treeButton, _mergeConfirm;
        private readonly Vector3[] _tutCorners = new Vector3[4];
        private const float TutTreeRight = 520; // スキルツリーの右の列の幅 + 余白

        /// <summary>案内を始める (画面を作ったあと。見本では出さない)。</summary>
        private void StartTutorial()
        {
            if (_demo || _s == null) return;
            // 「はじめから」は毎回手順1から、「続きから」は途中だった案内だけ (Issue #75)
            SetTutorialStep(LineTutorial.OnStart(_newGame, SavedTutorial(_slot), _s));
        }

        private void SetTutorialStep(int step)
        {
            if (step == _tutStep) return;
            _tutStep = step;
            _tutTreeOpened = false;
            PlayerPrefs.SetInt(TutorialSlotKey(_slot), step);
            PlayerPrefs.Save();
            bool on = LineTutorial.Active(step);
            if (on && _tutBar == null) BuildTutorial();
            if (_tutBar != null) _tutBar.gameObject.SetActive(on);
            if (_tutRing != null) _tutRing.gameObject.SetActive(on);
            if (step == LineTutorial.Done) Say("案内はここまで。律速を見つけて、マージと買い足しで流れを太くしていこう");
        }

        private void BuildTutorial()
        {
            // 押す場所の枠 (押す場所だけオレンジ。下の操作は邪魔しない)
            _tutRing = S.Rect(_root, "TutorialRing");
            _tutRing.anchorMin = _tutRing.anchorMax = _tutRing.pivot = new Vector2(0.5f, 0.5f);
            _tutRingGlow = S.Image(_tutRing, "Glow", S.Glow(), new Color(1f, 0.54f, 0.24f, 0.45f));
            S.Stretch(_tutRingGlow.rectTransform, -26, -26, -26, -26);
            _tutRingGlow.raycastTarget = false;
            _tutRingEdge = S.Image(_tutRing, "Edge", S.CutRing(10, 3), S.Orange);
            S.Stretch(_tutRingEdge.rectTransform);
            _tutRingEdge.raycastTarget = false;

            // 案内の帯 (下のひとことの上)
            _tutBar = S.Rect(_root, "TutorialBar");
            _tutBar.anchorMin = new Vector2(0, 0);
            _tutBar.anchorMax = new Vector2(1, 0);
            _tutBar.pivot = new Vector2(0.5f, 0);
            var p = S.Panel(_tutBar, "Panel", S.PanelFill, S.Teal, 10);
            S.Stretch(p.rectTransform);
            var tag = S.Image(_tutBar, "Tag", S.Cut(4), S.TealFill);
            S.Place(tag.rectTransform, 14, 12, 112, 40);
            _tutCount = L(tag.transform, "Count", "", 21, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_tutCount.rectTransform);
            _tutText = L(_tutBar, "Text", "", 25, S.Text);
            _tutText.rectTransform.anchorMin = new Vector2(0, 0);
            _tutText.rectTransform.anchorMax = new Vector2(1, 1);
            _tutText.rectTransform.offsetMin = new Vector2(140, 6);
            _tutText.rectTransform.offsetMax = new Vector2(-330, -6);
            S.Fit(_tutText, 15);
            _tutNext = S.Button(_tutBar, "TutorialNext", "次へ", S.ButtonKind.Primary, 24, OnTutorialNext, _font);
            var nrt = (RectTransform)_tutNext.transform;
            nrt.anchorMin = nrt.anchorMax = nrt.pivot = new Vector2(1, 0.5f);
            nrt.anchoredPosition = new Vector2(-176, 0);
            nrt.sizeDelta = new Vector2(140, 48);
            var skip = S.Button(_tutBar, "TutorialSkip", "スキップ", S.ButtonKind.Chip, 20, OnTutorialSkip, _font);
            var srt = (RectTransform)skip.transform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1, 0.5f);
            srt.anchoredPosition = new Vector2(-14, 0);
            srt.sizeDelta = new Vector2(150, 44);
        }

        private void OnTutorialNext()
        {
            Sound(Sfx.Click);
            if (_tutStep == LineTutorial.Bottleneck) SetTutorialStep(LineTutorial.Tree);
            else if (_tutStep == LineTutorial.Ship) SetTutorialStep(LineTutorial.Done);
        }

        private void OnTutorialSkip()
        {
            Sound(Sfx.Click);
            SetTutorialStep(LineTutorial.Skipped);
        }

        /// <summary>毎フレーム: 済んだ手順を進め、帯の文と光る枠を合わせる。</summary>
        private void UpdateTutorial()
        {
            if (!LineTutorial.Active(_tutStep) || _s == null || _tutBar == null) return;
            int next = LineTutorial.Advance(_tutStep, _s);
            if (_tutStep == LineTutorial.Tree && _treePanel != null)
            {
                if (_treePanel.activeSelf) _tutTreeOpened = true;
                else if (_tutTreeOpened) next = LineTutorial.Ship;
            }
            if (next != _tutStep) { SetTutorialStep(next); if (!LineTutorial.Active(next)) return; }

            bool mergeReady = _preview != null;
            _tutCount.text = $"案内 {_tutStep}/{LineTutorial.StepCount}";
            _tutText.text = LineTutorial.Text(_tutStep, _s, mergeReady);
            _tutNext.gameObject.SetActive(_tutStep == LineTutorial.Bottleneck || _tutStep == LineTutorial.Ship);

            // 帯の高さ: マージの確認が出ている間はその上へ
            float bottom = SideX + (_mergePanel != null && _mergePanel.activeSelf ? MergeH : BottomH) + 8;
            // スキルツリーを開いている間は、右の列 (説明と「購入」) に重ならないよう短くする
            bool treeOpen = _treePanel != null && _treePanel.activeSelf;
            _tutBar.offsetMin = new Vector2(ChainL, bottom);
            _tutBar.offsetMax = new Vector2(treeOpen ? -TutTreeRight : -ChainR, bottom + 64);
            _tutBar.SetAsLastSibling();

            var target = TutorialTarget(mergeReady);
            bool overlay = (_settingsPanel != null && _settingsPanel.activeSelf) || (ShopOpen && _tutStep != LineTutorial.Buy) || FrontierOpen
                           || (_completePanel != null && _completePanel.activeSelf) || CodexOpen || UfoTradeOpen
                           || (_treePanel != null && _treePanel.activeSelf && _tutStep != LineTutorial.Tree);
            bool show = target != null && target.gameObject.activeInHierarchy && !overlay;
            _tutRing.gameObject.SetActive(show);
            _tutBar.gameObject.SetActive(!overlay || (_treePanel != null && _treePanel.activeSelf));
            if (!show) return;
            // 枠を目標に重ねる (画面の部品の置き場 _root の中の座標に直す)
            target.GetWorldCorners(_tutCorners);
            var root = (RectTransform)_root;
            Vector2 a = root.InverseTransformPoint(_tutCorners[0]);
            Vector2 b = root.InverseTransformPoint(_tutCorners[2]);
            var center = (a + b) * 0.5f - root.rect.center;
            _tutRing.anchoredPosition = center;
            _tutRing.sizeDelta = new Vector2(Mathf.Abs(b.x - a.x) + 16, Mathf.Abs(b.y - a.y) + 16);
            _tutRing.SetAsLastSibling();
            float pulse = MotionPrefs.Reduced ? 0.75f : 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f));
            _tutRingGlow.color = new Color(1f, 0.54f, 0.24f, 0.5f * pulse);
            _tutRingEdge.color = new Color(S.Orange.r, S.Orange.g, S.Orange.b, 0.6f + 0.4f * pulse);
        }

        /// <summary>今の手順で光らせる場所。</summary>
        private RectTransform TutorialTarget(bool mergeReady)
        {
            string stage = LineTutorial.TargetStage(_s);
            _blocks.TryGetValue(stage ?? "", out var v);
            switch (_tutStep)
            {
                case LineTutorial.Buy:
                    // 設備はショップで買う (Issue #89): 開いていればその工程のカード、閉じていればヘッダーの「ショップ 0:30」
                    if (ShopOpen)
                    {
                        for (int i = 0; i < _s.Offers.Count && i < _shopCards.Length; i++)
                            if (_s.Offers[i].Stage == stage && !_s.Offers[i].Sold) return (RectTransform)_shopCards[i].Buy.transform;
                        return null;
                    }
                    return _hdrShopBox != null ? _hdrShopBox.rectTransform : null;
                case LineTutorial.Merge:
                    if (mergeReady && _mergeConfirm != null) return (RectTransform)_mergeConfirm.transform;
                    return v?.Root;
                case LineTutorial.Bottleneck:
                    if (_tagRow != null && _tagRow.gameObject.activeInHierarchy) return _tagRow;
                    return _bnChip != null ? _bnChip.rectTransform : null;
                case LineTutorial.Tree:
                    if (_treePanel != null && _treePanel.activeSelf)
                    {
                        foreach (var btn in _treePanel.GetComponentsInChildren<Button>(false))
                            if (btn.gameObject.name == "TreeClose") return (RectTransform)btn.transform;
                        return null;
                    }
                    return _treeButton != null ? (RectTransform)_treeButton.transform : null;
                case LineTutorial.Ship:
                    return _complValue != null ? _complValue.rectTransform : null;
                default: return null;
            }
        }
    }
}
