using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 最初の案内 (Issue #72。作り直しのモック Tools/design-mock-tutorial)。13 の手順 (Issue #294 でパズル配置の 4 手順を足した):
    /// 着陸プロトコル → ショップ → 置く → 回す → つなぐ → 隣接ボーナス → マージ → Cr → 施設ブースト → 酸素タイマー → 障害 → 災害 → 特殊イベント。初回だけ・スキップ可 (確認つき)。
    /// Issue #167 から: Cr の手順は「ラインと律速」、障害・災害は見せない (起きたときのトーストに任せる) ので、見せるのは 11 (LineTutorial.ShownCount)。
    /// 置く・回す・つなぐ・隣接・マージは盤の操作 (長押しかタップで選ぶ → 置きたい場所をタップ → もう一度タップで置く。Issue #342) を使う。盤・手持ち・操作の帯を光らせる。
    /// 案内の箱は下の中央 → 上の中央の決まった所に置き (「次へ」が動かない)、説明する場所に重なるときだけ横に置く。案内のあいだは実績の知らせを待たせる。
    /// まわりを暗くして説明する場所だけ明るく抜き、ティールの枠で囲む。横に案内の箱 (案内 n/11・見出し・説明・やってみること/次へ)。
    /// 暗い所も押せる (操作は止めない)。案内のあいだは酸素タイマーと工場を止め、終わったら 3 秒数えてから動き出す。
    /// 手順の決まりは Core の LineTutorial。設定の「案内をもう一度見る」で、いつでも全部「次へ」で見直せる。
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>
        /// 案内の手順を覚えておく鍵 (端末に。スロットごとに wk_core2_tutorial_s1〜3。新核のセーブの形は変えない)。
        /// スロットを分ける前 (Issue #72) の鍵 wk_core2_tutorial はスロット1のものとして読む。
        /// 作り直し (8 手順) の前の値 (1〜5 = 途中、6 = 終わった) は、終わった・スキップしたはそのまま、途中はまだ決めていない扱い。
        /// 施設ブーストを足す前 (版 2・8 手順) の値は LineTutorial.FromEightSteps、パズル配置の手順を足す前 (版 3・9 手順) の値は
        /// LineTutorial.FromNineSteps で読み替える (終えた人に新しい手順は出さない。Issue #294)。
        /// </summary>
        public const string TutorialKey = "wk_core2_tutorial";
        private const string TutorialVersionKey = "wk_core2_tutorial_v";
        private const int TutorialVersion = 4; // (変更前 3: パズル配置の手順を足した。Issue #294)
        private const int OldTutorialDone = 6;

        private static string TutorialSlotKey(int slot) => TutorialKey + "_s" + slot;

        private static int SavedTutorial(int slot)
        {
            string key = TutorialSlotKey(slot);
            int v;
            if (PlayerPrefs.HasKey(key)) v = PlayerPrefs.GetInt(key);
            else v = slot == 1 ? PlayerPrefs.GetInt(TutorialKey, LineTutorial.Undecided) : LineTutorial.Undecided;
            int ver = PlayerPrefs.GetInt(TutorialVersionKey + slot, 1);
            if (ver >= TutorialVersion) return v;
            if (ver == 3) return LineTutorial.FromNineSteps(v); // パズル配置の手順を足す前 (9 手順。10 = 終わった)
            if (ver == 2) return LineTutorial.FromEightSteps(v); // 施設ブーストを足す前 (8 手順。今の番号まで読み替える)
            // 作り直しの前の値を読み替える
            if (v == LineTutorial.Skipped) return v;
            return v >= OldTutorialDone ? LineTutorial.Done : LineTutorial.Undecided;
        }

        private static void StoreTutorial(int slot, int step)
        {
            PlayerPrefs.SetInt(TutorialSlotKey(slot), step);
            PlayerPrefs.SetInt(TutorialVersionKey + slot, TutorialVersion);
            PlayerPrefs.Save();
        }

        /// <summary>スロットのセーブを消したとき: そのスロットの案内の進み具合も消す。</summary>
        private static void ForgetTutorial(int slot) => StoreTutorial(slot, LineTutorial.Undecided);

        private int _tutStep = LineTutorial.Undecided;
        private bool _tutReplay; // 設定の「案内をもう一度見る」(全部「次へ」・覚えない)
        private bool _tutRotated; // 手順「回す」で「回す」を押したか (RotatePick が立てる。手順が変わると戻す。Issue #294)
        private float _tutCountdown; // 案内が終わってから酸素が動き出すまでの残り秒
        private RectTransform _tutLayer, _tutCoach;
        private readonly Image[] _tutDim = new Image[4];
        private readonly RectTransform[] _tutSpot = new RectTransform[2];
        private readonly Image[] _tutSpotEdge = new Image[2], _tutSpotGlow = new Image[2];
        private readonly Image[] _tutDots = new Image[LineTutorial.ShownCount]; // 見せる手順だけ (Issue #167)
        private TextMeshProUGUI _tutCount, _tutTitle, _tutBody, _tutAction, _tutNextLabel, _tutFloat, _tutDoneCount;
        private Image _tutActionBox;
        private Button _tutNext;
        private GameObject _tutAsk, _tutDone;
        private Button _mergeConfirm;
        private readonly Vector3[] _tutCorners = new Vector3[4];
        private readonly RectTransform[] _tutTargets = new RectTransform[2];
        /// <summary>枠は付けないが、案内の箱を重ねたくない所 (マージの前後の数字の帯。Issue #167)。</summary>
        private RectTransform _tutAvoid;
        /// <summary>もう 1 つ重ねたくない所 (置く・回す では、操作の帯と手持ちの欄を案内の箱で隠さない。Issue #294)。</summary>
        private RectTransform _tutAvoid2;
        /// <summary>案内の箱を重ねない所 (説明する場所と _tutAvoid。毎フレーム作り直す)。</summary>
        private readonly System.Collections.Generic.List<Rect> _tutKeepClear = new System.Collections.Generic.List<Rect>();
        private const float TutCoachW = 640, TutCoachH = 262, TutCoachWideW = 800;

        /// <summary>案内で酸素タイマーと工場を止めているか (案内の途中と、終わってから動き出すまでの 3 秒)。</summary>
        private bool TutorialHolding => LineTutorial.Active(_tutStep) || _tutCountdown > 0;

        /// <summary>案内を始める (画面を作ったあと。見本では出さない)。着陸プロトコルを選ぶ画面の上から始める。</summary>
        private void StartTutorial()
        {
            if (_demo || _s == null) return;
            // 新しいラン: 案内を終えた・スキップしたことがあれば出さない。設定の「案内をもう一度見る」(次のランで見る) を選んでいれば手順1から。
            // 「再開」は途中だった案内だけ (Issue #75)
            int saved = SavedTutorial(_slot);
            if (_newGame)
            {
                bool again = PlayerPrefs.GetInt(MotionPrefs.TutorialNextKey, 0) == 1;
                if (again) MotionPrefs.SetInt(MotionPrefs.TutorialNextKey, 0);
                SetTutorialStep(LineTutorial.OnNewRun(again, saved, _s));
            }
            else SetTutorialStep(LineTutorial.OnStart(false, saved, _s));
        }

        /// <summary>設定の「案内をもう一度見る」: 全部「次へ」で見せる手順 (LineTutorial.ShownCount) をたどる (ショップは開かない・覚えない)。</summary>
        private void ReplayTutorial()
        {
            if (_demo || _s == null || LineTutorial.Active(_tutStep)) return;
            _tutReplay = true;
            _tutCountdown = 0;
            SetTutorialStep(LineTutorial.Protocol);
        }

        private void SetTutorialStep(int step)
        {
            int prev = _tutStep;
            if (step == prev) return;
            LeaveTutorialStep(prev);
            _tutStep = step;
            _tutRotated = false;
            if (!_tutReplay) StoreTutorial(_slot, step);
            if (LineTutorial.Active(step) && _tutLayer == null) BuildTutorial();
            EnterTutorialStep(step);
            // 最後まで見たときだけ 3 秒数える (終えたデータを開いたときは数えない)
            if (step == LineTutorial.Done && LineTutorial.Active(prev)) StartTutorialCountdown();
        }

        private void EnterTutorialStep(int step)
        {
            switch (step)
            {
                case LineTutorial.Shop:
                    // 案内のためにショップを開く (この回は数えない。最初のショップはいつもどおり 1 分後)
                    if (!_tutReplay && !LineTutorial.Bought(_s)) { ClearSelectionQuiet(); LineTutorial.OpenShop(_s); }
                    break;
                case LineTutorial.Fault: LineTutorial.ShowFault(_s); Refresh(); break;
                case LineTutorial.Weather: LineTutorial.ShowWeather(_s, true); Refresh(); break;
                case LineTutorial.Skipped:
                    Say("案内をスキップした。酸素タイマーが動き出す。設定の「案内をもう一度見る」から、いつでも見られる");
                    break;
            }
            if (_tutAsk != null) _tutAsk.SetActive(false);
        }

        private void LeaveTutorialStep(int step)
        {
            switch (step)
            {
                case LineTutorial.Shop:
                    // スキップしたとき: 案内のために開いたショップを閉じる
                    if (!_tutReplay && ShopOpen) { LineStore.Close(_s); LineTutorial.ShopClosed(_s); if (_shopPanel != null) _shopPanel.SetActive(false); }
                    break;
                case LineTutorial.Fault: LineTutorial.HideFault(_s); Refresh(); break;
                case LineTutorial.Weather: LineTutorial.ShowWeather(_s, false); Refresh(); break;
            }
        }

        private void StartTutorialCountdown()
        {
            _tutCountdown = LineTutorial.StartDelay;
            if (_tutLayer == null) BuildTutorial();
            _tutDone.SetActive(true);
        }

        /// <summary>ショップの「工場へ戻る」: 案内の手順2では、案内の設備を買う (買えない) まで閉じない。</summary>
        private bool TutorialBlocksShopClose()
        {
            if (_tutStep != LineTutorial.Shop || _tutReplay || LineTutorial.CanCloseShop(_s)) return false;
            Sound(Sfx.Fail);
            Say($"案内のあいだは開いたまま。まず「{StageName(LineTutorial.TargetStage(_s))}」のカードを買ってみよう");
            return true;
        }

        /// <summary>ショップを閉じたあと (手順2): 案内のための回は数えない。</summary>
        private void TutorialShopClosed()
        {
            if (_tutStep == LineTutorial.Shop && !_tutReplay) LineTutorial.ShopClosed(_s);
        }

        // ================= 作る =================

        private void BuildTutorial()
        {
            _tutLayer = S.Rect(_root, "Tutorial");
            S.Stretch(_tutLayer);
            // まわりを暗くする 4 枚 (説明する場所だけ抜く。押すのは邪魔しない)
            for (int i = 0; i < 4; i++)
            {
                _tutDim[i] = S.Image(_tutLayer, "Dim" + i, null, new Color(2 / 255f, 8 / 255f, 12 / 255f, 0.72f));
                var rt = _tutDim[i].rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                _tutDim[i].raycastTarget = false;
            }
            // 説明する場所の枠 (2 つ目は Cr と出荷・酸素と船の完成度・天気と採掘のように並べて見せるとき)
            for (int i = 0; i < 2; i++)
            {
                var spot = S.Rect(_tutLayer, "Spot" + i);
                spot.anchorMin = spot.anchorMax = spot.pivot = new Vector2(0.5f, 0.5f);
                _tutSpotGlow[i] = S.Image(spot, "Glow", S.Glow(), new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.4f));
                S.Stretch(_tutSpotGlow[i].rectTransform, -22, -22, -22, -22);
                _tutSpotGlow[i].raycastTarget = false;
                _tutSpotEdge[i] = S.Image(spot, "Edge", S.CutRing(6, 3), S.Teal);
                S.Stretch(_tutSpotEdge[i].rectTransform);
                _tutSpotEdge[i].raycastTarget = false;
                _tutSpot[i] = spot;
            }

            // 案内の箱
            var coach = S.Image(_tutLayer, "TutorialCoach", S.Cut(12), new Color(6 / 255f, 22 / 255f, 28 / 255f, 0.98f));
            coach.raycastTarget = true; // 箱の上の操作は下へ通さない
            _tutCoach = coach.rectTransform;
            _tutCoach.anchorMin = _tutCoach.anchorMax = new Vector2(0.5f, 0.5f);
            _tutCoach.pivot = new Vector2(0, 1);
            var cedge = S.Image(_tutCoach, "Edge", S.CutRing(12, 2), S.Teal);
            S.Stretch(cedge.rectTransform);
            cedge.raycastTarget = false;
            var head = S.Rect(_tutCoach, "Head");
            head.anchorMin = new Vector2(0, 1);
            head.anchorMax = new Vector2(1, 1);
            head.pivot = new Vector2(0.5f, 1);
            head.offsetMin = new Vector2(24, -56);
            head.offsetMax = new Vector2(-24, -20);
            _tutCount = L(head, "Count", "", 18, S.Teal);
            _tutCount.textWrappingMode = TextWrappingModes.NoWrap; // 「案内 10 / 11」が折り返さないように (Issue #294)
            S.Place(_tutCount.rectTransform, 0, 4, 156, 28);
            for (int i = 0; i < _tutDots.Length; i++)
            {
                _tutDots[i] = S.Image(head, "Dot" + i, null, S.Hex(0x1E3A42));
                S.Place(_tutDots[i].rectTransform, 160 + i * 24, 15, 20, 6); // 11 個が「スキップ」の手前に収まる (変更前: 7 個を 124 から 27 おき)
                _tutDots[i].raycastTarget = false;
            }
            var skip = S.Button(head, "TutorialSkip", "スキップ >", S.ButtonKind.Chip, 18, OnTutorialSkip, _font);
            var srt = (RectTransform)skip.transform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1, 0.5f);
            srt.anchoredPosition = Vector2.zero;
            srt.sizeDelta = new Vector2(136, 36);

            _tutTitle = L(_tutCoach, "Title", "", 30, S.Text);
            TopRow(_tutTitle.rectTransform, 64, 40);
            S.Fit(_tutTitle, 18);
            _tutBody = L(_tutCoach, "Body", "", 21, S.Text);
            _tutBody.textWrappingMode = TextWrappingModes.Normal;
            TopRow(_tutBody.rectTransform, 108, 66);
            S.Fit(_tutBody, 14);

            // やってみること (オレンジで点滅) か「次へ」
            _tutActionBox = S.Image(_tutCoach, "Action", S.Cut(4), S.OrangeFill);
            TopRow(_tutActionBox.rectTransform, 186, 52);
            _tutActionBox.raycastTarget = false;
            var aedge = S.Image(_tutActionBox.transform, "Edge", S.CutRing(4, 2), S.Orange);
            S.Stretch(aedge.rectTransform);
            aedge.raycastTarget = false;
            _tutAction = L(_tutActionBox.transform, "Text", "", 21, S.Orange);
            S.Stretch(_tutAction.rectTransform, 16, 2, 16, 2);
            S.Fit(_tutAction, 14);
            _tutNext = S.Button(_tutCoach, "TutorialNext", "次へ", S.ButtonKind.Primary, 22, OnTutorialNext, _font);
            var nrt = (RectTransform)_tutNext.transform;
            nrt.anchorMin = nrt.anchorMax = nrt.pivot = new Vector2(1, 1);
            nrt.anchoredPosition = new Vector2(-24, -186);
            nrt.sizeDelta = new Vector2(200, 56);
            _tutNextLabel = _tutNext.transform.Find("Label").GetComponent<TextMeshProUGUI>();

            // 最後の手順 (特殊イベント): 「特殊イベントが発生するかも？」(画面の中ほどに浮かべる)
            _tutFloat = L(_tutLayer, "SpecialMaybe", "特殊イベントが発生するかも？", 34, S.Gold, TextAlignmentOptions.Center);
            var frt = _tutFloat.rectTransform;
            frt.anchorMin = frt.anchorMax = frt.pivot = new Vector2(0.5f, 0.5f);
            frt.sizeDelta = new Vector2(900, 60);
            _tutFloat.raycastTarget = false;

            BuildTutorialAsk();
            BuildTutorialDone();
        }

        /// <summary>箱の上から y の位置に、左右 24 の余白で高さ h の行を置く。</summary>
        private static void TopRow(RectTransform rt, float y, float h)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(24, -(y + h));
            rt.offsetMax = new Vector2(-24, -y);
        }

        /// <summary>「案内をスキップしますか？」の確認。</summary>
        private void BuildTutorialAsk()
        {
            var scrim = S.Image(_tutLayer, "TutorialAsk", null, S.Scrim);
            scrim.raycastTarget = true;
            S.Stretch(scrim.rectTransform, -2000, -2000, -2000, -2000);
            _tutAsk = scrim.gameObject;
            var dlg = S.Image(scrim.transform, "Dialog", S.Cut(14), S.Hex(0x0A1C24));
            dlg.raycastTarget = true;
            var drt = dlg.rectTransform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 0.5f);
            drt.sizeDelta = new Vector2(720, 330);
            var edge = S.Image(dlg.transform, "Edge", S.CutRing(14, 2), S.Teal);
            S.Stretch(edge.rectTransform);
            edge.raycastTarget = false;
            var q = L(dlg.transform, "Question", "案内をスキップしますか？", 34, S.Text, TextAlignmentOptions.Center);
            TopRow(q.rectTransform, 36, 48);
            var n1 = L(dlg.transform, "Note1", "設定の「案内をもう一度見る」から、いつでも見られる。", 21, S.Sub, TextAlignmentOptions.Center);
            TopRow(n1.rectTransform, 104, 30);
            S.Fit(n1, 14);
            var n2 = L(dlg.transform, "Note2", "スキップすると酸素タイマーが動き出す。", 21, S.Orange, TextAlignmentOptions.Center);
            TopRow(n2.rectTransform, 140, 30);
            S.Fit(n2, 14);
            var stay = S.Button(dlg.transform, "TutorialStay", "案内を続ける", S.ButtonKind.Normal, 24, OnTutorialStay, _font);
            var a = (RectTransform)stay.transform;
            a.anchorMin = a.anchorMax = a.pivot = new Vector2(0.5f, 0);
            a.anchoredPosition = new Vector2(-150, 36);
            a.sizeDelta = new Vector2(260, 64);
            var yes = S.Button(dlg.transform, "TutorialSkipYes", "スキップ", S.ButtonKind.Primary, 24, OnTutorialSkipYes, _font);
            var b = (RectTransform)yes.transform;
            b.anchorMin = b.anchorMax = b.pivot = new Vector2(0.5f, 0);
            b.anchoredPosition = new Vector2(150, 36);
            b.sizeDelta = new Vector2(260, 64);
            _tutAsk.SetActive(false);
        }

        /// <summary>「案内おわり」と 3 秒の数え。押すのは邪魔しない。</summary>
        private void BuildTutorialDone()
        {
            var card = S.Image(_tutLayer, "TutorialDone", S.Cut(14), new Color(6 / 255f, 22 / 255f, 28 / 255f, 0.96f));
            var rt = card.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(760, 320);
            var edge = S.Image(card.transform, "Edge", S.CutRing(14, 2), S.Teal);
            S.Stretch(edge.rectTransform);
            var en = L(card.transform, "Eyebrow", "TUTORIAL COMPLETE", 16, S.Teal, TextAlignmentOptions.Center);
            en.characterSpacing = 30;
            TopRow(en.rectTransform, 30, 24);
            var t = L(card.transform, "Title", "案内おわり", 44, S.Text, TextAlignmentOptions.Center);
            TopRow(t.rectTransform, 60, 56);
            var s = L(card.transform, "Sub", "酸素タイマーが動き出す。船を完成させて脱出しよう", 21, S.Text, TextAlignmentOptions.Center);
            TopRow(s.rectTransform, 124, 30);
            S.Fit(s, 14);
            _tutDoneCount = L(card.transform, "Count", "3", 90, S.Teal, TextAlignmentOptions.Center);
            TopRow(_tutDoneCount.rectTransform, 170, 110);
            foreach (var g in card.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            _tutDone = card.gameObject;
            _tutDone.SetActive(false);
        }

        // ================= 押したとき =================

        private void OnTutorialNext()
        {
            if (!LineTutorial.Active(_tutStep)) return;
            // やってみることがある手順は、それをしたら進む (「次へ」は出していない)
            if (LineTutorial.Text(_tutStep, _s, _tutReplay, _preview != null).Action != null) return;
            Sound(Sfx.Click);
            if (_tutStep < LineTutorial.Special) { SetTutorialStep(LineTutorial.NextStep(_tutStep)); return; } // 障害・災害は飛ばす (Issue #167)
            if (_tutReplay) EndTutorialReplay();
            else SetTutorialStep(LineTutorial.Done);
        }

        private void OnTutorialSkip()
        {
            if (!LineTutorial.Active(_tutStep)) return;
            Sound(Sfx.Click);
            if (_tutReplay) { EndTutorialReplay(); return; }
            if (_tutAsk != null) _tutAsk.SetActive(true);
        }

        private void OnTutorialStay()
        {
            Sound(Sfx.Click);
            if (_tutAsk != null) _tutAsk.SetActive(false);
        }

        private void OnTutorialSkipYes()
        {
            Sound(Sfx.Click);
            SkipTutorialNow();
        }

        private void SkipTutorialNow()
        {
            if (!LineTutorial.Active(_tutStep)) return;
            if (_tutReplay) { EndTutorialReplay(); return; }
            SetTutorialStep(LineTutorial.Skipped);
        }

        /// <summary>見直しを終える: 覚えていた値 (終わった・スキップした) に戻し、3 秒数えて動き出す。</summary>
        private void EndTutorialReplay()
        {
            LeaveTutorialStep(_tutStep);
            int saved = SavedTutorial(_slot);
            _tutStep = LineTutorial.Active(saved) || saved == LineTutorial.Undecided ? LineTutorial.Done : saved;
            _tutReplay = false;
            if (_tutAsk != null) _tutAsk.SetActive(false);
            StartTutorialCountdown();
        }

        // ================= 毎フレーム =================

        /// <summary>毎フレーム: 済んだ手順を進め、暗転・枠・案内の箱を合わせる。終わったあとの 3 秒を数える。</summary>
        private void UpdateTutorial()
        {
            if (_s == null || _tutLayer == null) return;
            if (_tutCountdown > 0)
            {
                _tutCountdown -= Time.unscaledDeltaTime;
                if (_tutCountdown <= 0) { _tutCountdown = 0; Say("酸素タイマーが動き出した。船を完成させて脱出しよう"); }
                _tutDoneCount.text = Mathf.CeilToInt(Mathf.Max(0.01f, _tutCountdown)).ToString();
            }
            bool active = LineTutorial.Active(_tutStep);
            if (active && !_tutReplay)
            {
                int next = LineTutorial.Advance(_tutStep, _s, _tutRotated);
                if (next != _tutStep) { SetTutorialStep(next); active = LineTutorial.Active(_tutStep); }
            }

            // ほかの画面が上に開いている間は隠す (手順1のプロトコル・手順2のショップは除く)
            bool overlay = SettingsOpen || FrontierOpen || CodexOpen || UfoTradeOpen || SpecialOpen || BoostOpen
                           || (_fbPickPanel != null && _fbPickPanel.activeSelf)
                           || EscapeOpen || (_completePanel != null && _completePanel.activeSelf) || (_treePanel != null && _treePanel.activeSelf)
                           || (ShopOpen && _tutStep != LineTutorial.Shop) || (ProtocolOpen && _tutStep != LineTutorial.Protocol);
            bool show = active && !overlay;
            bool layerOn = show || (_tutCountdown > 0 && !overlay);
            if (_tutLayer.gameObject.activeSelf != layerOn) _tutLayer.gameObject.SetActive(layerOn);
            if (!layerOn) return;
            _tutLayer.SetAsLastSibling();
            _tutDone.SetActive(_tutCountdown > 0 && !active);
            foreach (var d in _tutDim) d.gameObject.SetActive(show);
            _tutCoach.gameObject.SetActive(show);
            _tutFloat.gameObject.SetActive(show && _tutStep == LineTutorial.Special);
            if (!show) { foreach (var sp in _tutSpot) sp.gameObject.SetActive(false); return; }

            bool mergeReady = _preview != null;
            var text = LineTutorial.Text(_tutStep, _s, _tutReplay, mergeReady);
            int shown = LineTutorial.DisplayIndex(_tutStep);
            _tutCount.text = $"案内 {shown} / {LineTutorial.ShownCount}";
            for (int i = 0; i < _tutDots.Length; i++)
                _tutDots[i].color = i + 1 < shown ? S.Hex(0x2E7E78) : i + 1 == shown ? S.Teal : S.Hex(0x1E3A42);
            _tutTitle.text = text.Title;
            _tutBody.text = text.Body;
            bool act = text.Action != null;
            _tutActionBox.gameObject.SetActive(act);
            _tutNext.gameObject.SetActive(!act);
            if (act)
            {
                _tutAction.text = "→ やってみよう：" + text.Action;
                float pulse = MotionPrefs.Reduced ? 0.6f : 0.5f + 0.5f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 2.6f));
                _tutActionBox.color = new Color(S.Orange.r, S.Orange.g, S.Orange.b, 0.04f + 0.14f * pulse);
            }
            else
            {
                string label = LineTutorial.NextLabel(_tutStep, _tutReplay);
                _tutNextLabel.text = label;
                ((RectTransform)_tutNext.transform).sizeDelta = new Vector2(label.Length > 4 ? 340 : 200, 56);
            }

            // 説明する場所 (画面の部品の置き場 _root の中の座標に直す)
            int n = TutorialTargets(mergeReady);
            var root = (RectTransform)_root;
            Rect full = root.rect;
            Rect hole = default, union = default;
            bool any = false, holed = false;
            _tutKeepClear.Clear();
            for (int i = 0; i < 2; i++)
            {
                var target = i < n ? _tutTargets[i] : null;
                bool on = target != null && target.gameObject.activeInHierarchy;
                _tutSpot[i].gameObject.SetActive(on);
                if (!on) continue;
                target.GetWorldCorners(_tutCorners);
                Vector2 a = root.InverseTransformPoint(_tutCorners[0]);
                Vector2 b = root.InverseTransformPoint(_tutCorners[2]);
                var r = Rect.MinMaxRect(Mathf.Min(a.x, b.x) - 8, Mathf.Min(a.y, b.y) - 8, Mathf.Max(a.x, b.x) + 8, Mathf.Max(a.y, b.y) + 8);
                _tutSpot[i].anchoredPosition = r.center - full.center;
                _tutSpot[i].sizeDelta = r.size;
                _tutSpot[i].SetAsLastSibling();
                float pulse = i > 0 || MotionPrefs.Reduced ? 0.7f : 0.5f + 0.5f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 2.2f));
                _tutSpotGlow[i].color = new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.45f * pulse);
                if (!holed) { hole = r; holed = true; }
                _tutKeepClear.Add(r);
                union = any ? Rect.MinMaxRect(Mathf.Min(union.xMin, r.xMin), Mathf.Min(union.yMin, r.yMin), Mathf.Max(union.xMax, r.xMax), Mathf.Max(union.yMax, r.yMax)) : r;
                any = true;
            }
            for (int k = 0; k < 2; k++)
            {
                var avoid = k == 0 ? _tutAvoid : _tutAvoid2;
                if (avoid == null || !avoid.gameObject.activeInHierarchy) continue;
                avoid.GetWorldCorners(_tutCorners);
                Vector2 a = root.InverseTransformPoint(_tutCorners[0]);
                Vector2 b = root.InverseTransformPoint(_tutCorners[2]);
                var r = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                _tutKeepClear.Add(r);
                union = any ? Rect.MinMaxRect(Mathf.Min(union.xMin, r.xMin), Mathf.Min(union.yMin, r.yMin), Mathf.Max(union.xMax, r.xMax), Mathf.Max(union.yMax, r.yMax)) : r;
                any = true;
            }
            _tutCoach.SetAsLastSibling();
            PlaceTutorialDim(full, holed ? hole : (Rect?)null);
            PlaceTutorialCoach(full, any ? union : (Rect?)null, _tutStep == LineTutorial.Protocol ? TutCoachWideW : TutCoachW);
            if (_tutStep == LineTutorial.Special)
            {
                float rise = MotionPrefs.Reduced ? 0 : Mathf.Repeat(Time.unscaledTime, 2.4f) * 14f;
                _tutFloat.rectTransform.anchoredPosition = new Vector2(0, 200 + rise);
            }
            _tutAsk.transform.SetAsLastSibling();
        }

        /// <summary>穴 (説明する場所) のまわりを 4 枚で暗くする。穴が無ければ全体を暗くする。</summary>
        private void PlaceTutorialDim(Rect full, Rect? hole)
        {
            // 隠れない範囲の外 (ノッチの横など) まで暗くする
            var f = Rect.MinMaxRect(full.xMin - 2000, full.yMin - 2000, full.xMax + 2000, full.yMax + 2000);
            if (hole == null)
            {
                SetDim(0, f);
                for (int i = 1; i < 4; i++) SetDim(i, new Rect(0, 0, 0, 0));
                return;
            }
            var h = hole.Value;
            SetDim(0, Rect.MinMaxRect(f.xMin, h.yMax, f.xMax, f.yMax));
            SetDim(1, Rect.MinMaxRect(f.xMin, f.yMin, f.xMax, h.yMin));
            SetDim(2, Rect.MinMaxRect(f.xMin, h.yMin, h.xMin, h.yMax));
            SetDim(3, Rect.MinMaxRect(h.xMax, h.yMin, f.xMax, h.yMax));

            void SetDim(int i, Rect r)
            {
                var rt = _tutDim[i].rectTransform;
                rt.anchoredPosition = r.center - full.center;
                rt.sizeDelta = new Vector2(Mathf.Max(0, r.width), Mathf.Max(0, r.height));
            }
        }

        /// <summary>
        /// 案内の箱を置く。「次へ」の位置が手順ごとに動かないよう、まず画面の下の中央、次に上の中央の決まった所に置き、
        /// 説明する場所に重なるときだけ、説明する場所の右・左・下・上の順に収まる所へ置く (Issue #167)。
        /// </summary>
        private void PlaceTutorialCoach(Rect full, Rect? target, float w)
        {
            const float gap = 28, margin = 16;
            float h = TutCoachH;
            var inner = Rect.MinMaxRect(full.xMin + margin, full.yMin + margin, full.xMax - margin, full.yMax - margin);
            Vector2 pos; // 箱の左上
            var bottom = new Rect(full.center.x - w / 2, inner.yMin, w, h);
            var top = new Rect(full.center.x - w / 2, inner.yMax - h, w, h);
            if (target == null || Clear(bottom)) pos = new Vector2(bottom.xMin, bottom.yMax);
            else if (Clear(top)) pos = new Vector2(top.xMin, top.yMax);
            else
            {
                var t = target.Value;
                float topY = Mathf.Clamp(t.yMax, inner.yMin + h, inner.yMax);
                float midX = Mathf.Clamp(t.center.x - w / 2, inner.xMin, inner.xMax - w);
                if (t.xMax + gap + w <= inner.xMax) pos = new Vector2(t.xMax + gap, topY);
                else if (t.xMin - gap - w >= inner.xMin) pos = new Vector2(t.xMin - gap - w, topY);
                else if (t.yMin - gap - h >= inner.yMin) pos = new Vector2(midX, t.yMin - gap);
                else if (t.yMax + gap + h <= inner.yMax) pos = new Vector2(midX, t.yMax + gap + h);
                else pos = new Vector2(midX, inner.yMin + h); // 収まらなければ下の端 (説明する場所に重なる)
            }
            _tutCoach.sizeDelta = new Vector2(w, h);
            _tutCoach.anchoredPosition = pos - full.center;

            bool Clear(Rect box)
            {
                foreach (var r in _tutKeepClear) if (box.Overlaps(r)) return false;
                return true;
            }
        }

        /// <summary>今の手順で説明する場所 (最大 2 つ。1 つ目のまわりを暗くし、2 つ目は枠だけ)。数を返す。</summary>
        private int TutorialTargets(bool mergeReady)
        {
            _tutTargets[0] = _tutTargets[1] = null;
            _tutAvoid = _tutAvoid2 = null;
            string stage = LineTutorial.TargetStage(_s);
            switch (_tutStep)
            {
                case LineTutorial.Protocol:
                    _tutTargets[0] = ProtocolOpen ? _protoRow : _protoStripRt;
                    return 1;
                case LineTutorial.Shop:
                    if (!ShopOpen || _tutReplay) { _tutTargets[0] = _hdrShopBox != null ? _hdrShopBox.rectTransform : null; return 1; }
                    if (!LineTutorial.CanCloseShop(_s)) _tutTargets[0] = ShopCardOf(LineTutorial.TargetOffer(_s));
                    if (_tutTargets[0] == null && _shopBack != null) _tutTargets[0] = (RectTransform)_shopBack.transform;
                    return 1;
                case LineTutorial.Place:
                    // 置く (Issue #294): まず手持ちのカード。選んだら盤 (ゴーストと置ける場所) と「置く」ボタン。操作の帯と手持ちは案内の箱で隠さない
                    _tutAvoid = _actionRt;
                    _tutAvoid2 = _handPanel;
                    if (_tutReplay) { _tutTargets[0] = BoardTarget; _tutTargets[1] = _handPanel; return 2; }
                    if (_pickKind == PickKind.None) { _tutTargets[0] = _handPanel; return 1; }
                    _tutTargets[0] = BoardTarget;
                    _tutTargets[1] = _actPlace != null && _actPlace.gameObject.activeInHierarchy ? (RectTransform)_actPlace.transform : null;
                    return 2;
                case LineTutorial.Rotate:
                    // 回す (Issue #294): まず置いた設備を選ぶ。選んだら操作の帯の「回す」ボタン
                    _tutAvoid = _actionRt;
                    if (!_tutReplay && _pickKind != PickKind.None && _actRotate != null && _actRotate.gameObject.activeInHierarchy)
                    {
                        _tutTargets[0] = (RectTransform)_actRotate.transform;
                        return 1;
                    }
                    _tutTargets[0] = _tutReplay ? BoardTarget : TargetPieceRect(stage) ?? BoardTarget;
                    return 1;
                case LineTutorial.Connect:
                case LineTutorial.Adjacency:
                    // つなぐ・隣接ボーナス (Issue #294): 盤全体 (つながりの印・隣接ボーナスの数字が盤の上に出る)。操作の帯は隠さない
                    _tutAvoid = _actionRt;
                    _tutTargets[0] = BoardTarget;
                    return 1;
                case LineTutorial.Credits:
                    // ラインと律速 (Issue #167): 律速の工程 (オレンジ枠) と Cr
                    _tutTargets[0] = BlockRoot(LineAnalysis.Bottleneck(_s)) ?? BlockRoot(_s.Layout.Stages[_s.Layout.Stages.Count - 1].Id);
                    _tutTargets[1] = _hdrCredits != null ? (RectTransform)_hdrCredits.transform.parent : null;
                    return 2;
                case LineTutorial.Merge:
                    // 同じ形の 2 台は盤の上にある (Issue #294。変更前は右の列の工程の帯を光らせていた)
                    _tutTargets[0] = mergeReady && _mergeConfirm != null ? (RectTransform)_mergeConfirm.transform : BoardTarget;
                    _tutAvoid2 = _actionRt;
                    // マージの確認が出ていれば、前後の数字の帯 (枠は付けない) にも案内の箱を重ねない (Issue #167)
                    _tutAvoid = mergeReady && _mergePanel != null ? (RectTransform)_mergePanel.transform : null;
                    return 1;
                case LineTutorial.Boost:
                    // 施設ブースト: 案内の工程 (右上に稲妻の札) と、下の帯の札
                    _tutTargets[0] = BlockRoot(stage);
                    _tutTargets[1] = _fbChip != null ? _fbChip.rectTransform : null;
                    return 2;
                case LineTutorial.Oxygen:
                    _tutTargets[0] = _oxBox;
                    _tutTargets[1] = _complArea;
                    return 2;
                case LineTutorial.Fault:
                    _tutTargets[0] = BlockRoot(LineTutorial.SampleFaultStage(_s));
                    return 1;
                case LineTutorial.Weather:
                    _tutTargets[0] = _wxChipEdge != null ? (RectTransform)_wxChipEdge.transform.parent : null;
                    string hit = stage;
                    foreach (var def in _s.Layout.Stages) if (LineEvents.WeatherHits(_s, def.Id)) { hit = def.Id; break; }
                    _tutTargets[1] = BlockRoot(hit);
                    return 2;
                default: return 0;
            }
        }

        /// <summary>盤で光らせる所: マスの並び (盤の領域は余白を含むので、マスにぴったりの枠にする)。</summary>
        private RectTransform BoardTarget => _grid != null ? _grid : _boardArea;

        /// <summary>案内の工程 (採掘) の一番新しい設備 (盤の上の絵)。無ければ null。「回す」で最初に選んでもらう設備。</summary>
        private RectTransform TargetPieceRect(string stage)
        {
            if (_s == null || !LineBoardOps.TryKindOf(_s, stage, out var kind)) return null;
            LinePiece best = null;
            foreach (var p in _s.Board.Pieces)
                if (p.Equipment.Kind == kind && (best == null || p.Id > best.Id)) best = p;
            return best != null && _pieceViews.TryGetValue(best.Id, out var tv) ? tv.Rect : null;
        }

        private RectTransform BlockRoot(string stage) => stage != null && _blocks.TryGetValue(stage, out var v) ? v.Root : null;

        private RectTransform ShopCardOf(LineOffer o)
        {
            if (o == null) return null;
            int i = _s.Offers.IndexOf(o);
            return i >= 0 && i < _shopCards.Length && _shopCards[i] != null ? _shopCards[i].Root.rectTransform : null;
        }
    }
}
