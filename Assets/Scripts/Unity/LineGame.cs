using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 新核 (惑星ごとの工場) の画面。URL に ?core=2 のときだけ GameBootstrap が付ける (LineEntry)。
    /// 画面の組み立ては工程チェーン画面 (LineGame.Chain.cs、Issue #52 のモック) にある。ここは起動・保存・操作・
    /// スキルツリー (仮。Issue #53 で作り直す)・完成の表示・確かめ用のプローブ。
    ///
    /// - 設備は1分ごとに来るショップで買い (LineGame.Shop.cs。Issue #89)、同じ工程・同じ Lv の2台をタップしてマージする (確認のパネルで「マージ」)
    /// - 船が完成したら完成の表示
    /// - 保存は旧核と別のファイル (persistentDataPath/core2_slot1.json)。15秒ごと・操作のたび・裏に回ったとき。
    ///   閉じていた・裏に回っていた間は進めない (留守の進みは無し。Issue #91)
    /// - 確かめ用 (URL に touchprobe=1): 旧核のプローブと同じ窓口 (window.__wkProbe / __wkProbeCmd) で状態と画面の部品を出す
    /// </summary>
    public sealed partial class LineGame : MonoBehaviour
    {
        /// <summary>新核のセーブのスロットの数 (旧核と同じ3つ。Issue #75)。ファイルは core2_slot1〜3.json。</summary>
        public const int SlotCount = 3;
        /// <summary>最後に遊んだスロットを覚えておく鍵 (タイトルの「続きから」で入るスロット)。</summary>
        public const string LastSlotKey = "wk_core2_last_slot";
        private const float AutoSaveSeconds = 15f;
        private const float RefreshSeconds = 0.2f;

        private static readonly Color BgColor = new Color(0.02f, 0.05f, 0.09f);
        private static readonly Color CardColor = new Color(0.031f, 0.086f, 0.141f);
        private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.72f);

        private LineState _s;
        private bool _demo;
        private TMP_FontAsset _font;
        private GameAudio _audio;
        private float _saveTimer = AutoSaveSeconds;
        private float _savedAt = -1; // 最後に保存した時刻 (設定のデータ「最後の保存 N 秒前」)
        private float _refreshTimer;
        private int _slot = 1;      // 遊んでいるスロット (1〜3)
        private bool _newGame;      // タイトルの「はじめから」で入った (案内を手順1から出す。Issue #75)
        private bool _completeShown;
        private string _message = "";
        private float _messageUntil;

        private Transform _root;          // 画面の部品を載せる場所 (ノッチなどで隠れない範囲。Issue #71)
        private Transform _canvasRoot;    // 画面全体 (背景はここ)
        private RectTransform _safe;
        private float _safeCheckAt;
        private GameObject _treePanel, _completePanel;
        private TextMeshProUGUI _completeText;

        /// <summary>GameBootstrap から: 縦切りの画面を付ける。</summary>
        public static LineGame Attach(GameObject host) => Attach(host, 1, false);

        /// <summary>
        /// タイトルから: slot のスロットで新しい工場の画面を付ける (Issue #75)。newGame (タイトルの「発進」「新しく発進」) なら
        /// いまのランを終わりにして惑星0 から始める。開拓ツリー・実績・記録は残す (<see cref="LineRun.Abandon"/>。設定の見直し)。
        /// </summary>
        public static LineGame Attach(GameObject host, int slot, bool newGame)
        {
            slot = ValidSlot(slot) ? slot : 1;
            PlayerPrefs.SetInt(LastSlotKey, slot);
            PlayerPrefs.Save();
            var g = host.AddComponent<LineGame>(); // Start は次のフレーム。ここで決めた値を使う
            g._slot = slot;
            g._newGame = newGame;
            return g;
        }

        public static bool ValidSlot(int slot) => slot >= 1 && slot <= SlotCount;

        /// <summary>最後に遊んだスロット (覚えていなければ 0)。</summary>
        public static int LastSlot()
        {
            int s = PlayerPrefs.GetInt(LastSlotKey, 0);
            return ValidSlot(s) ? s : 0;
        }

        // ================= 起動・保存 =================

        private void Start()
        {
            _demo = LineEntry.Demo;
            _s = _demo ? LineDemo.MidGame(LineEntry.DemoPlanet) : Load(_slot);
            // 新しいラン: タイトルの「発進」「新しく発進」・やめたランのデータで入った (残ったクレジットの分だけ開拓ポイントを足す。Issue #169)
            if (!_demo && _s != null && (_newGame || _s.RunOver))
            {
                if (HasSave(_slot)) _s = LineRun.Abandon(_s, UnityEngine.Random.Range(1, int.MaxValue));
                _newGame = true;
            }
            _font = GameUI.LoadRuntimeFont();
            _ = MotionPrefs.Numbers; // 設定の「数値の表記」を読み込む (最初の表示から効かせる)
            // スマホのページのずれを戻す見張り (旧核の画面と同じもの。ホーム画面から開いたときの置き直しも含む)
            GameUI.InitViewportWatch(false);
            _audio = GameAudio.Attach(gameObject);
            // 設定で選んだ曲 (Issue #60)。脱出の曲 (Issue #76) が鳴っている間 (着陸した直後) は、終わるまでそのまま
            if (_audio != null && _audio.Scene != GameAudio.BgmScene.Escape) _audio.SetScene(GameAudio.BgmScene.Game);
            BuildChainScreen();
            WidenTapTargets(); // 小さいボタンの押せる範囲を広げる (Issue #195。LineGame.Tap.cs)
            Refresh();
            if (!_demo) Save();
            // 最初の案内 (初回だけ。Issue #72。LineGame.Tutorial.cs)。着陸プロトコルを選ぶ画面の上から始める
            StartTutorial();
        }

        private static long NowUnix() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        private static SafeJsonFile SlotFile(int slot) => new SafeJsonFile(Application.persistentDataPath, "core2_slot" + slot);

        /// <summary>そのスロットに新核のセーブがあるか (Issue #75)。</summary>
        public static bool HasSave(int slot)
        {
            if (!ValidSlot(slot)) return false;
            try { return SlotFile(slot).AnyExists; }
            catch (Exception) { return false; }
        }

        /// <summary>どれかのスロットに新核のセーブがあるか (タイトルの「続きから」を押せるか)。</summary>
        public static bool HasSave()
        {
            for (int i = 1; i <= SlotCount; i++) if (HasSave(i)) return true;
            return false;
        }

        /// <summary>そのスロットの新核のセーブを消す (タイトルの「はじめから」「消す」・設定の削除)。案内の進み具合も消す。</summary>
        public static bool DeleteSave(int slot)
        {
            if (!ValidSlot(slot)) return false;
            ForgetTutorial(slot);
            try { return SlotFile(slot).DeleteAll(); }
            catch (Exception e) { Debug.LogWarning("新核のセーブを消せなかった: " + e.Message); return false; }
        }

        /// <summary>スロットのセーブを覗く (タイトルの一覧・設定のセーブデータ。何も変えない)。無い・読めなければ null。</summary>
        public static LineState PeekSlot(int slot)
        {
            try
            {
                var f = SlotFile(slot);
                if (!ValidSlot(slot) || !f.AnyExists) return null;
                return f.Peek(ParseSave, out LineState s) ? s : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"新核のスロット{slot}を読めなかった: " + e.Message);
                return null;
            }
        }

        private static LineState Load(int slot)
        {
            try
            {
                SlotFile(slot).Read(ParseSave, out LineState s);
                if (s != null) return s;
            }
            catch (Exception e)
            {
                Debug.LogWarning("新核のセーブを読めなかった。最初から始める: " + e.Message);
            }
            var n = LineState.NewGame();
            LineProtocols.StartRun(n, UnityEngine.Random.Range(1, int.MaxValue)); // 惑星0 の着陸プロトコル (Issue #132)
            return n;
        }

        private static LineState ParseSave(string json)
        {
            var d = JsonUtility.FromJson<LineSaveData>(json);
            if (d == null) throw new FormatException("空のセーブ");
            if (d.version > LineSave.CurrentVersion)
                Debug.LogWarning($"新核のセーブの版 {d.version} はこのアプリ ({LineSave.CurrentVersion}) より新しい。分かる項目だけ読み込む");
            return LineSave.FromData(d);
        }

        private bool Save()
        {
            if (_demo || _s == null) return true;
            try
            {
                SlotFile(_slot).Write(JsonUtility.ToJson(LineSave.ToData(_s, NowUnix()))); // 時刻はセーブ一覧の表示に使う
                // WebGL ではファイルはメモリ上にあり、PlayerPrefs.Save() が IndexedDB への書き出しの引き金になる (SaveSystem と同じ)。
                // 呼ばないと、買った直後に開き直したとき直前の保存が消える (Issue #77 のプローブで見つけた)
                PlayerPrefs.Save();
                _savedAt = Time.unscaledTime;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("新核のセーブを書けなかった: " + e.Message);
                return false;
            }
        }

        /// <summary>隠れない範囲に画面の部品を合わせる (0.5秒ごとに見直す。変わっていなければ何もしない)。</summary>
        private void ApplySafeArea()
        {
            _safeCheckAt = Time.unscaledTime + 0.5f;
            if (_safe == null) return;
            SafeArea.Anchors(out var min, out var max);
            if (_safe.anchorMin == min && _safe.anchorMax == max) return;
            _safe.anchorMin = min;
            _safe.anchorMax = max;
            _safe.offsetMin = _safe.offsetMax = Vector2.zero;
        }

        private void OnApplicationPause(bool paused) { if (paused) Save(); }
        private void OnApplicationFocus(bool focused) { if (!focused) Save(); }

        // ================= 毎フレーム =================

        private void Update()
        {
            if (_safe != null && Time.unscaledTime >= _safeCheckAt) ApplySafeArea(); // 回転・バーの出入りで変わる
            UpdateProbe();
            UpdateEscapeShow(); // 脱出の演出 (工場を止めている間も。LineGame.Escape.cs)
            UpdateStarmap(); // 脱出のあとの星図 (同じく。LineGame.Starmap.cs)
            if (_s == null) return;
            // 裏に回っていた間 (ブラウザが止めたフレーム) は進めない (留守の進みは無し。Issue #91)
            // 酸素切れ (Issue #80) の間と、ショップ (Issue #84 / #89)・交易UFO (Issue #81)・着陸プロトコル (Issue #132) を
            // 開いている間は工場を止める
            bool playing = false;
            float dt = Mathf.Min(Time.deltaTime, 0.5f);
            int speed = GameSpeed; // 倍速 (LineGame.Speed.cs): ゲームの時間をまとめて speed 倍で進める
            if (!LineOxygen.Out(_s) && !ShopOpen && !ShopHolding && !DangerConfirmOpen && !UfoTradeOpen && !ProtocolOpen && !SpecialStopsFactory // 特殊イベントの店・ミニゲームも止める (信号の解読は止めない)
                && !BoostOpen && !BoostPickOpen // 施設ブーストのミニゲームと、その前の確かめも (LineGame.Boost.cs。Issue #168)
                && !TutorialHolding) // 最初の案内のあいだも (LineGame.Tutorial.cs)
            {
                for (int i = 0; i < speed; i++) LineSim.Tick(_s, dt); // 1回の幅は変えない (置き場の計算の刻みが粗くならないように)
                playing = true;
            }
            float gdt = dt * speed; // ゲームの時間
            UpdateRank(gdt, playing); // プロトコルの時間の効き目・速さの段位・フルライン (LineGame.Rank.cs)
            UpdateOxygen(gdt, playing); // LineGame.Oxygen.cs
            UpdateUfo(playing); // 交易UFO が来る・去る (LineGame.Ufo.cs)
            UpdateEvents(gdt, playing); // 天気・障害・ミニゲーム (LineGame.Events.cs)
            UpdateSpecial(gdt, playing); // 特殊イベント (Issue #94〜#117。LineGame.Special.cs)
            UpdateShop(gdt, playing); // 次のショップまでの時間 (LineGame.Shop.cs)
            UpdateBoost(Mathf.Min(Time.unscaledDeltaTime, 0.1f)); // 施設ブーストのミニゲームと札 (LineGame.Boost.cs)

            _saveTimer -= Time.unscaledDeltaTime;
            if (_saveTimer <= 0) { _saveTimer = AutoSaveSeconds; Save(); }

            _refreshTimer -= Time.unscaledDeltaTime;
            if (_refreshTimer <= 0) { _refreshTimer = RefreshSeconds; Refresh(); }
            AnimateChain();
            AnimateFx(); // マージ・購入・スキルの演出 (LineGame.Fx.cs)
            HandleFrPinch(); // 開拓ツリーのピンチ (LineGame.Frontier.cs)
            UpdateSettings(); // 文字の大きさ (LineGame.Settings.cs)
            UpdateShopHold(); // ショップのあとのカウントダウン (LineGame.Prefs.cs)
            UpdateTutorial(); // 最初の案内の帯と光る枠 (LineGame.Tutorial.cs)
        }

        // ================= 操作 =================

        private void OnMerge(string id)
        {
            int tier = LineShop.TryMerge(_s, id);
            if (tier > 0)
            {
                AfterGain(); // マージでマスが空いたら、手持ちを選んで置き場所を見せる (LineGame.BoardPick.cs)
                Sound(Sfx.Boost);
                Haptics.Buzz(); // 設定「振動」
                Say($"{StageName(id)}: 2台をマージして段位{tier}にした (速さ x{LineTree.MergeMultiplier(_s):0.##})");
                Save();
            }
            else
            {
                Sound(Sfx.Fail);
                Say($"{StageName(id)}にはマージできる組が無い (同じ段位が2台要る)");
            }
            Refresh();
        }

        private string StageName(string id) => _s.Layout.Get(id)?.Name ?? id;

        private void OnTreeBuy(string id)
        {
            var n = LineTree.Find(_s.Layout, id);
            var before = SkillSnapshot();
            if (LineTree.TryBuy(_s, id))
            {
                Sound(Sfx.Purchase);
                Say($"スキル「{n.Name}」を {LineTree.Level(_s, id)}段にした");
                Save();
                QueueSkillFx(n.Name, LineTree.Level(_s, id), before); // ツリーを閉じたら出す (LineGame.Fx.cs)
            }
            else
            {
                Sound(Sfx.Fail);
                var st = LineTree.StateOf(_s, n);
                Say(st == LineTreeNodeState.Locked ? LineTree.MissingRequirementsText(_s, n)
                    : st == LineTreeNodeState.Maxed ? "これ以上は上げられない"
                    : $"お金が足りない (あと {Num(LineTree.NextCost(_s, n) - _s.Credits)} Cr)");
            }
            Refresh();
        }

        private void Say(string text)
        {
            _message = text;
            _messageUntil = Time.unscaledTime + 6f;
        }

        private void Sound(Sfx id) { if (_audio != null) _audio.Play(id); }

        /// <summary>警告の音 (酸素ラスト1分・障害・天気・悪い特殊イベント)。設定「警告音」の音量で鳴らす。</summary>
        private void Alarm(Sfx id) { if (_audio != null) _audio.PlayAlarm(id); }

        // ================= 表示の更新 =================

        private void Refresh()
        {
            if (_s == null || _root == null) return;
            RefreshChain();
            if (_treePanel.activeSelf) RefreshTree();
            RefreshFrontier();
            if (_shopPanel != null && _shopPanel.activeSelf) RefreshShop(); // LineGame.Shop.cs
            RefreshItems(); // アイテムの欄 (LineGame.Ufo.cs)
            RefreshCodexButton(); // 図鑑 n/15 (LineGame.Codex.cs)
            if (UfoTradeOpen) RefreshUfo();
            if (_spShopPanel != null && _spShopPanel.activeSelf) RefreshSpecialShop(); // 特殊イベントの店 (LineGame.Special.cs)
            if (CodexOpen) RefreshCodex();
            RefreshRank(); // 速さの段位・フルライン (LineGame.Rank.cs)
            RefreshProtocolPick(); // 着陸プロトコルを選ぶ (LineGame.Protocol.cs)
            RefreshProtocolStrip();
            RefreshSpeed(); // 倍速のボタン (LineGame.Speed.cs)
            RefreshAutoMerge(); // 自動マージのボタン (LineGame.AutoMerge.cs)
            ShowPendingAchievements(); // 脱出で達成した実績 (着陸後の最初の更新で。LineGame.Achievements.cs)
            if (!_demo) CheckAchievements(); // 新しく達成した実績を知らせて保存 (見本では出さない)
            if (AchievementsOpen) RefreshAchievements();
            if (_s.ShipComplete && !_completeShown)
            {
                // 完成の知らせと脱出の確かめを 1 つにする (Issue #171。以前は「船が完成した！」→「脱出しますか？」と 2 回続いた)。
                // 確かめの箱に、遊んだ時間・マージの回数・もらえる開拓データ・引き継ぐもの を並べ、「続けて遊ぶ」で閉じられる
                _completeShown = true;
                OpenEscapeConfirm(true);
                Sound(Sfx.Fanfare);
            }
        }

        private void BuildCompletePanel()
        {
            _completePanel = Panel(_root, "CompleteDim", DimColor).gameObject;
            Fill((RectTransform)_completePanel.transform, 0, 0, 1, 1);
            var panel = Panel(_completePanel.transform, "CompletePanel", CardColor);
            Anchor(panel.rectTransform, 0.25f, 0.25f, 0.75f, 0.75f, Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(panel.gameObject, CardColor, 0.97f);
            _completeText = Text(panel.transform, "", 30, TextAlignmentOptions.Center);
            Anchor(_completeText.rectTransform, 0, 0.3f, 1, 1, new Vector2(24, 0), new Vector2(-24, -24));
            _completeText.textWrappingMode = TextWrappingModes.Normal;
            _completeText.enableAutoSizing = true; _completeText.fontSizeMin = ConsoleSkin.FitFloor; /* 変更前 16 */ _completeText.fontSizeMax = ConsoleSkin.PixelSize(30);
            var keep = MakeButton(panel.transform, "続けて遊ぶ", () => _completePanel.SetActive(false), 24);
            Anchor((RectTransform)keep.transform, 0.08f, 0.08f, 0.46f, 0.08f, Vector2.zero, new Vector2(0, 64));
            UiSkin.SetTone(keep, UiSkin.Tone.Teal);
            var escape = MakeButton(panel.transform, "脱出する", () => { Sound(Sfx.Click); OpenEscapeConfirm(); }, 24); // Issue #76
            Anchor((RectTransform)escape.transform, 0.54f, 0.08f, 0.92f, 0.08f, Vector2.zero, new Vector2(0, 64));
            UiSkin.SetTone(escape, UiSkin.Tone.Orange);
            _completePanel.SetActive(false);
        }

        // ================= 部品 =================

        private Image Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            return img;
        }

        private TextMeshProUGUI Text(Transform parent, string text, float size, TextAlignmentOptions align)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.text = text;
            tmp.fontSize = ConsoleSkin.PixelSize(ConsoleSkin.Readable(size)); // Issue #196
            tmp.color = UiSkin.Text;
            tmp.alignment = align;
            tmp.richText = true;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }

        private Button MakeButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick, float fontSize)
        {
            var go = new GameObject("Button", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            var tmp = Text(go.transform, label, fontSize, TextAlignmentOptions.Center);
            Fill(tmp.rectTransform, 0, 0, 1, 1);
            tmp.rectTransform.offsetMin = new Vector2(6, 2);
            tmp.rectTransform.offsetMax = new Vector2(-6, -2);
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = Mathf.Max(ConsoleSkin.FitFloor, fontSize - 8); // (変更前 12)
            tmp.fontSizeMax = ConsoleSkin.PixelSize(fontSize);
            UiSkin.StyleButton(btn);
            btn.onClick.AddListener(onClick);
            return btn;
        }

        private static void Fill(RectTransform rt, float x0, float y0, float x1, float y1)
            => Anchor(rt, x0, y0, x1, y1, Vector2.zero, Vector2.zero);

        private static void Anchor(RectTransform rt, float x0, float y0, float x1, float y1, Vector2 offMin, Vector2 offMax)
        {
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = offMin;
            rt.offsetMax = offMax;
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
#if ENABLE_LEGACY_INPUT_MANAGER
            go.AddComponent<StandaloneInputModule>();
#endif
        }

        // ================= 確かめ用 (URL に touchprobe=1 のときだけ) =================

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void WakuseiProbePublish(string json);
        [DllImport("__Internal")] private static extern string WakuseiProbeTakeCommand();
#endif
        private bool? _probeOn;
        private bool _probeFull;
        private int _probeSeq;
        private readonly Vector3[] _corners = new Vector3[4];
        private readonly List<RaycastResult> _hits = new List<RaycastResult>();

        private bool ProbeOn => _probeOn ??= LineEntry.HasParam(Application.absoluteURL, "touchprobe", "1");

        private void UpdateProbe()
        {
            if (!ProbeOn) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            string cmd = WakuseiProbeTakeCommand();
            if (!string.IsNullOrEmpty(cmd))
                foreach (var c in cmd.Split(';'))
                {
                    try { RunProbeCommand(c.Trim()); }
                    catch (Exception e) { Debug.LogWarning("probe: " + c + ": " + e.Message); }
                }
            WakuseiProbePublish(ProbeJson(_probeFull));
            _probeFull = false;
#endif
        }

        internal void RunProbeCommand(string c)
        {
            if (c.Length == 0) return;
            var p = c.Split(':');
            // 脱出 (Issue #76): escape:open / escape:go / escape:skip (演出を飛ばす) / escape:land。工場を止めている間も受ける
            if (p[0] == "escape")
            {
                string a = p.Length > 1 ? p[1] : "";
                if (a == "open") OpenEscapeConfirm();
                else if (a == "go") StartEscape();
                else if (a == "skip" && _escapeShowAt >= 0f) ShowIntro();
                // escape:at:秒 … 演出をその秒で止める (画面写真用。escape:at:-1 で再開)
                else if (a == "at" && p.Length > 2 && float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var at))
                    _escapeFreeze = at;
                else if (a == "land" && _escapeIntro != null && _escapeIntro.activeSelf) Land();
                return;
            }
            // 星図 (Issue #182): starmap:q:N[:fb:X] / at:秒 / tap / close。脱出の流れの途中 (工場を止めている間) も受ける
            if (p[0] == "starmap")
            {
                ProbeStarmap(p);
                return;
            }
            if (_s == null) return;
            switch (p[0])
            {
                case "publish": _probeFull = true; break;
                case "disk": _probeDisk = ProbeDisk(); break;
                case "tree": if (p.Length > 1 && p[1] == "open") ShowTree(); else _treePanel.SetActive(false); break;
                case "rich": _s.Credits = Math.Max(_s.Credits, 1e5); break;
                case "complete": _s.Earned = Math.Max(_s.Earned, _s.ShipNeed); break;
                // 強制発射 (Issue #192): 船を完成させて酸素を 0 にする (見本でも発射する)
                case "forcelaunch": _forcedProbe = true; _s.Earned = Math.Max(_s.Earned, _s.ShipNeed); _s.OxygenLeft = 0; break;
                // 開拓ツリー (Issue #77): frontier:open / close / sel:<id> / buy:<id> / data:<量>
                case "frontier": RunFrontierProbe(p); break;
                case "ach": ProbeAchievements(p); break; // ach:open / close / check / grant:id / escape:id..
                case "closecomplete": _completePanel.SetActive(false); if (_escapeConfirm != null) _escapeConfirm.SetActive(false); break; // 完成の知らせは脱出の確かめ (Issue #171)
                case "board": ProbeBoard(p); break; // board:auto / board:place:手持ち番号:x:y:向き / board:move:番号:x:y / board:rotate:番号 / board:remove:番号 (LineGame.Board.cs)
                case "shop": ProbeShop(p); break; // shop:open / shop:buy:i / shop:reroll / shop:close (LineGame.Shop.cs)
                case "ufo": ProbeUfo(p); break; // ufo:arrive / later / open / buy:id / close (LineGame.Ufo.cs)
                case "item": ProbeItem(p); break; // item:use:id / item:add:id:n
                case "weather": ProbeWeather(p); break; // weather:bad (LineGame.Events.cs)
                case "fault": ProbeFault(p); break; // fault:start:工程:種類 / left:秒 / end
                case "fb": ProbeBoost(p); break; // 施設ブースト fb:pick:工程[:番号] / go[:ミニゲーム] / start / at:秒 / win / lose / reset (LineGame.Boost.cs)
                case "sp": ProbeSpecial(p); break; // 特殊イベント sp:start:id / accept / later / game:ok|ng / buy:id / held / use:id / close (LineGame.Special.cs)
                case "codex": ProbeCodex(p); break; // codex:open / close / add:種類:レア度 (LineGame.Codex.cs)
                case "buy": if (p.Length > 1) LineShop.TryBuy(_s, p[1]); break;
                case "merge": if (p.Length > 1) LineShop.TryMerge(_s, p[1]); break;
                // Lv30 化: upgrade:<工程>[:Lv] … Lv5 から先の強化 (Lv を省くと強化できる一番高い Lv) /
                // units:<工程>:<Lv>,<Lv>,… … その工程の設備を置き換える (写真用)
                case "upgrade":
                    if (p.Length > 1)
                    {
                        int ut = p.Length > 2 && int.TryParse(p[2], out var ut0) ? ut0 : LineShop.HighestUpgradableTier(_s, p[1]);
                        LineShop.TryUpgrade(_s, p[1], ut);
                    }
                    break;
                case "units":
                    if (p.Length > 2 && _s.Units.ContainsKey(p[1]))
                    {
                        var list = new List<int>();
                        foreach (var x in p[2].Split(',')) if (int.TryParse(x, out var v) && v > 0) list.Add(Math.Min(v, LineDefs.MaxTier));
                        if (list.Count > 0) { LineUnit.SortDesc(list); _s.Units[p[1]] = list; _s.BestTier = Math.Max(_s.BestTier, list[0]); LineBoardOps.Reconcile(_s); }
                    }
                    break;
                case "clearsel": ClearSelectionQuiet(); break;
                // 倍速: speed:on (×2) / speed:off (×1) / speed:x:N (×N) / speed:tap (ボタンと同じ道) / speed:unlock (前の版の名残。何もしない)
                case "speed":
                    if (p.Length > 1)
                    {
                        _speedProbe = true;
                        if (p[1] == "tap") ToggleSpeed();
                        else if (p[1] == "x" && p.Length > 2 && int.TryParse(p[2], out int sx)) SetSpeed(sx, false);
                        else if (p[1] == "on") SetSpeed(LineSpeed.Fast, false);
                        else if (p[1] == "off") SetSpeed(1, false);
                    }
                    break;
                // 酸素 (Issue #80): oxygen:<残り秒> / oxygen:retry
                case "oxygen":
                    if (p.Length > 1 && p[1] == "retry") GameOverToTitle();
                    else if (p.Length > 1)
                    {
                        _s.OxygenLeft = Math.Max(0, double.Parse(p[1], CultureInfo.InvariantCulture));
                        _s.WeatherSeen = LineEvents.SpanIndex(_s); // 飛ばした分の天気・障害は知らせない (LineGame.Events.cs)
                        if (_s.FaultNextAt > _s.OxygenLeft) _s.FaultNextAt = -1;
                    }
                    break;
                // 画面の操作と同じ道で (演出つき。Issue #85): ui:buy:<工程> / ui:merge:<工程> / sides:on|off
                case "ui":
                    if (p.Length > 2 && p[1] == "buy") OnBuy(p[2]);
                    // ui:tap:<工程>:<番号> … 盤の設備を選ぶ (番号は工程の設備の並びの位置) / ui:upgrade:<工程> … 強化 (演出つき)
                    else if (p.Length > 3 && p[1] == "tap" && int.TryParse(p[3], out var ti)) SelectPiece(LineFacilityBoost.PieceIdAt(_s, p[2], ti));
                    else if (p.Length > 2 && p[1] == "upgrade")
                    {
                        _preview = LineScreen.PreviewUpgrade(_s, p[2], LineShop.HighestUpgradableTier(_s, p[2]));
                        ConfirmMerge();
                    }
                    else if (p.Length > 2 && p[1] == "merge")
                    {
                        _preview = LineScreen.PreviewMerge(_s, p[2], LineScreen.SuggestMergeTier(_s, p[2]));
                        ConfirmMerge();
                    }
                    break;
                case "sides": SetSidesCollapsed(p.Length > 1 && p[1] == "on"); break;
                // 設定 (Issue #60): settings:open / settings:close / settings:cat:sound|system|video / settings:preview:<曲> /
                // settings:choose:<曲> / settings:numbers:man|comma / settings:motion:std|low / settings:confirm:title / settings:cancel
                case "settings": RunSettingsProbe(p); break;
                case "danger": RunDangerProbe(p); break;
                case "opening": OpeningMovie.RunProbe(p); break; // opening:at:秒 / resume / tap / skip / end (OpeningMovie.cs)
                // 着陸プロトコル (Issue #132): protocol:deal / pick:i / add:<id> / list / close / clear
                case "protocol": ProbeProtocol(p); break;
                // 速さの段位・フルライン (Issue #129): rank:set:<段位の番号> / full:on / full:calm:<秒>
                case "rank": ProbeRank(p); break;
                case "full": ProbeFull(p); break;
                case "tut": // 案内 (Issue #72): tut:next / tut:skip (確認なしで) / tut:ask (確認を出す) / tut:stay / tut:yes / tut:replay
                    if (p.Length > 1 && p[1] == "next") OnTutorialNext();
                    else if (p.Length > 1 && p[1] == "skip") SkipTutorialNow();
                    else if (p.Length > 1 && p[1] == "ask") OnTutorialSkip();
                    else if (p.Length > 1 && p[1] == "stay") OnTutorialStay();
                    else if (p.Length > 1 && p[1] == "yes") OnTutorialSkipYes();
                    else if (p.Length > 1 && p[1] == "replay") ReplayTutorial();
                    break;
            }
            Refresh();
        }

        /// <summary>
        /// 旧核のプローブと同じ形: 軽い状態 (毎フレーム) と、publish のあとは画面の部品 (ボタン・文字の位置・はみ出し)。
        /// "cells" は旧核の窓口に合わせた印 (空。これがあると確かめる側が「重い中身」として取っておく)。
        /// </summary>
        private string _probeDisk;

        /// <summary>プローブ用: いまディスク (WebGL ではメモリ上のファイル) にある保存の中身 (開拓データ・開拓ツリーの段)。</summary>
        private string ProbeDisk()
        {
            try
            {
                if (!SlotFile(_slot).Peek(ParseSave, out LineState d) || d == null) return "{\"none\":true}";
                return "{\"frontier\":" + F(d.Frontier) + ",\"la_credits\":" + LineFrontier.Level(d, LineFrontier.Credits) + "}";
            }
            catch (Exception e) { return "{\"error\":\"" + e.GetType().Name + "\"}"; }
        }

        internal string ProbeJson(bool full)
        {
            var sb = new StringBuilder(256);
            sb.Append("{\"seq\":").Append(++_probeSeq).Append(",\"frame\":").Append(Time.frameCount);
            sb.Append(",\"core2\":true,\"demo\":").Append(_demo ? "true" : "false");
            sb.Append(",\"credits\":").Append(F(_s != null ? _s.Credits : 0));
            sb.Append(",\"shipped\":").Append(F(_s != null ? _s.Shipped : 0));
            sb.Append(",\"earned\":").Append(F(_s != null ? _s.Earned : 0));
            sb.Append(",\"merges\":").Append(_s != null ? _s.Merges : 0);
            sb.Append(",\"bottleneck\":\"").Append(_s != null ? LineAnalysis.Bottleneck(_s) : "").Append('"');
            // 酸素 (Issue #80): 残り秒・止まっているか・酸素切れの結果が出ているか・やり直した回数
            if (_s != null)
                sb.Append(",\"oxygen\":{\"left\":").Append(_s.OxygenLeft.ToString("0.##", CultureInfo.InvariantCulture))
                  .Append(",\"paused\":").Append(OxygenPaused ? "true" : "false")
                  .Append(",\"result\":").Append(_oxResult != null && _oxResult.activeSelf ? "true" : "false")
                  .Append(",\"retries\":").Append(_s.Retries).Append('}');
            // 倍速 (LineGame.Speed.cs): いまの倍率・解放されたか・ボタンが出ているか
            if (_s != null)
                sb.Append(",\"speed\":{\"x\":").Append(GameSpeed)
                  .Append(",\"unlocked\":").Append(LineSpeed.Unlocked(_s) ? "true" : "false")
                  .Append(",\"button\":").Append(_speedBtn != null && _speedBtn.gameObject.activeInHierarchy ? "true" : "false")
                  .Append(",\"rail\":").Append(_speedRailBtn != null && _speedRailBtn.gameObject.activeInHierarchy ? "true" : "false").Append('}');
            sb.Append(",\"tree\":").Append(_treePanel != null && _treePanel.activeSelf ? "true" : "false");
            sb.Append(",\"treeSel\":\"").Append(_treeSel ?? "").Append('"');
            sb.Append(",\"treeLv\":{");
            bool firstLv = true;
            if (_s != null)
                foreach (var n in LineTree.Nodes(_s))
                {
                    if (!firstLv) sb.Append(',');
                    firstLv = false;
                    sb.Append('"').Append(n.Id).Append("\":").Append(LineTree.Level(_s, n.Id));
                }
            sb.Append('}');
            sb.Append(",\"complete\":").Append(_completePanel != null && _completePanel.activeSelf ? "true" : "false");
            AppendShopJson(sb); // LineGame.Shop.cs
            AppendUfoJson(sb); // 交易UFO・アイテム・図鑑 (LineGame.Ufo.cs)
            AppendEventsJson(sb); // 天気・障害・ミニゲーム (LineGame.Events.cs)
            if (_s != null) { AppendRankProbe(sb); AppendProtocolProbe(sb); AppendAchievementsProbe(sb); AppendSpecialProbe(sb); AppendBoostProbe(sb); } // 段位・フルライン・着陸プロトコル (Issue #129 / #132)
            sb.Append(",\"settings\":").Append(SettingsOpen ? "true" : "false");
            sb.Append(",\"settingsCat\":\"").Append(_settings != null ? _settings.Category.ToString() : "").Append('"');
            sb.Append(",\"confirm\":").Append(_settings != null && _settings.ConfirmOpen ? "true" : "false");
            sb.Append(",\"danger\":").Append(DangerConfirmOpen ? "true" : "false");
            sb.Append(",\"opening\":").Append(OpeningMovie.ProbeJson());
            if (_settings != null) sb.Append(",\"set\":").Append(_settings.ProbeJson());
            sb.Append(",\"bgm\":\"").Append(_audio != null ? _audio.SelectedBgm : "").Append('"');
            sb.Append(",\"bgmPlaying\":\"").Append(_audio != null ? _audio.PlayingBgm ?? "" : "").Append('"');
            sb.Append(",\"bgmUrgent\":").Append(_audio != null && _audio.PlayingUrgent ? "true" : "false");
            sb.Append(",\"bgmPreview\":\"").Append(_audio != null ? _audio.PreviewBgm ?? "" : "").Append('"');
            sb.Append(",\"bgmPreviewSec\":").Append(F(_audio != null ? _audio.PreviewElapsed : 0));
            sb.Append(",\"numbers\":\"").Append(LineNumbers.Current.ToString()).Append('"');
            sb.Append(",\"motion\":\"").Append(MotionPrefs.Motion.ToString()).Append('"');
            sb.Append(",\"merging\":").Append(_preview != null ? "true" : "false");
            sb.Append(",\"upgrading\":").Append(_preview != null && _preview.Upgrade ? "true" : "false");
            sb.Append(",\"tut\":").Append(_tutStep);
            sb.Append(",\"slot\":").Append(_slot);
            sb.Append(",\"planet\":").Append(_s != null ? _s.Planet : _escaped != null ? _escaped.Planet : -1);
            sb.Append(",\"frontier\":").Append(F(_s != null ? _s.Frontier : _escaped != null ? _escaped.Frontier : 0));
            sb.Append(",\"escapes\":").Append(_s != null ? _s.Escapes : _escaped != null ? _escaped.Escapes : 0);
            sb.Append(",\"escape\":\"").Append(_escapeConfirm != null && _escapeConfirm.activeSelf ? "confirm"
                : _escapeShow != null && _escapeShow.activeSelf ? "show" : StarmapOpen ? "starmap" : _escapeIntro != null && _escapeIntro.activeSelf ? "intro" : "").Append('"');
            sb.Append(",\"frontierOpen\":").Append(FrontierOpen ? "true" : "false");
            sb.Append(",\"frontierCanBuy\":").Append(FrontierOpen && _frCanBuy ? "true" : "false"); // Issue #183: 遊んでいる途中は見るだけ
            sb.Append(",\"frontierUnlocked\":").Append(_s != null && LineFrontier.Unlocked(_s) ? "true" : "false");
            sb.Append(",\"frontierDot\":").Append(_frBtnDot != null && _frBtnDot.enabled ? "true" : "false");
            sb.Append(",\"frontierSel\":\"").Append(_frSel ?? "").Append('"');
            sb.Append(",\"shipNeed\":").Append(F(_s != null ? _s.ShipNeed : 0));
            sb.Append(",\"frontierLv\":{");
            bool firstFr = true;
            foreach (var fn in LineFrontier.Nodes)
            {
                if (_s == null || LineFrontier.Level(_s, fn.Id) <= 0) continue; // 買った段だけ (127 ノードあるので)
                if (!firstFr) sb.Append(',');
                firstFr = false;
                sb.Append('"').Append(fn.Id).Append("\":").Append(_s != null ? LineFrontier.Level(_s, fn.Id) : 0);
            }
            sb.Append('}');
            if (_probeDisk != null) sb.Append(",\"disk\":").Append(_probeDisk);
            sb.Append(",\"canEscape\":").Append(_s != null && LineEscape.CanEscape(_s) ? "true" : "false");
            sb.Append(",\"tutRing\":").Append(_tutSpot[0] != null && _tutSpot[0].gameObject.activeInHierarchy ? "true" : "false");
            sb.Append(",\"tutCoach\":").Append(_tutCoach != null && _tutCoach.gameObject.activeInHierarchy ? "true" : "false");
            sb.Append(",\"tutAsk\":").Append(_tutAsk != null && _tutAsk.activeInHierarchy ? "true" : "false");
            sb.Append(",\"tutCountdown\":").Append(_tutCountdown > 0 ? "true" : "false");
            sb.Append(",\"banner\":\"").Append(_chainBannerTitle.Replace("\"", "")).Append('"');
            sb.Append(",\"shopHold\":{\"left\":").Append(F(_shopHold)).Append(",\"go\":").Append(_shopGo > 0 ? "true" : "false")
              .Append(",\"text\":\"").Append(_shopHoldCount != null && _shopHoldLayer.gameObject.activeSelf ? _shopHoldCount.text : "").Append("\",\"sounds\":\"")
              .Append(_audio != null ? string.Join(",", _audio.CountdownLog) : "").Append("\"}");
            sb.Append(",\"tutReplay\":").Append(_tutReplay ? "true" : "false");
            sb.Append(",\"selected\":").Append(_sel.Count);
            // 盤 (Issue #290): 広さ・マスの大きさ (基準の座標と、画面のピクセル。タップできる大きさを確かめる)・設備の数・手持ち・選んでいる設備
            if (_s != null)
            {
                float scale = _canvasRoot != null && _canvasRoot.GetComponent<Canvas>() != null ? _canvasRoot.GetComponent<Canvas>().scaleFactor : 1f;
                int firstPiece = _s.Board.Pieces.Count > 0 ? _s.Board.Pieces[0].Id : 0;
                sb.Append(",\"board\":{\"cols\":").Append(_viewCols).Append(",\"rows\":").Append(_viewRows)
                  .Append(",\"cell\":").Append(F(_cell)).Append(",\"cellScreen\":").Append(F(_cell * scale))
                  .Append(",\"pieces\":").Append(_s.Board.Pieces.Count).Append(",\"hand\":").Append(_s.Hand.Count)
                  .Append(",\"firstPiece\":").Append(firstPiece)
                  .Append(",\"machine\":").Append(MachineProbeJson())
                  .Append(",\"pick\":\"").Append(_pickKind).Append("\"}");
            }
            sb.Append(",\"units\":{");
            bool first = true;
            if (_s != null)
                foreach (var def in _s.Layout.Stages)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(def.Id).Append("\":[").Append(string.Join(",", LineShop.Tiers(_s, def.Id))).Append(']');
                }
            sb.Append('}');
            if (full && _root != null)
            {
                sb.Append(",\"screen\":[").Append(Screen.width).Append(',').Append(Screen.height).Append("],\"cells\":[]");
                sb.Append(",\"buttons\":[");
                first = true;
                foreach (var b in _root.GetComponentsInChildren<Button>(false))
                {
                    var rt = (RectTransform)b.transform;
                    rt.GetWorldCorners(_corners);
                    var c = (_corners[0] + _corners[2]) * 0.5f;
                    if (!first) sb.Append(',');
                    first = false;
                    var label = b.GetComponentInChildren<TextMeshProUGUI>();
                    sb.Append("{\"n\":"); Str(sb, label != null && label.text.Length > 0 ? label.text : b.gameObject.name);
                    sb.Append(",\"id\":"); Str(sb, b.gameObject.name);
                    sb.Append(",\"stage\":"); Str(sb, StageOf(b.transform));
                    sb.Append(",\"r\":"); RectJson(sb, rt);
                    sb.Append(",\"hit\":"); Str(sb, HitName(c, b.gameObject));
                    sb.Append('}');
                }
                sb.Append("],\"texts\":[");
                first = true;
                foreach (var t in _root.GetComponentsInChildren<TextMeshProUGUI>(false))
                {
                    if (string.IsNullOrEmpty(t.text) || t.color.a < 0.05f) continue;
                    var rt = t.rectTransform;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"t\":"); Str(sb, t.text.Length > 40 ? t.text.Substring(0, 40) : t.text);
                    sb.Append(",\"r\":"); RectJson(sb, rt);
                    sb.Append(",\"px\":").Append(F(t.fontSize * rt.lossyScale.y));
                    bool canShrink = t.enableAutoSizing && t.fontSize > t.fontSizeMin + 0.01f;
                    bool over = t.isTextOverflowing
                                || (!canShrink && t.textWrappingMode == TextWrappingModes.NoWrap && t.preferredWidth > rt.rect.width + 2f)
                                || (!canShrink && t.preferredHeight > rt.rect.height + 2f);
                    sb.Append(",\"over\":").Append(over ? "true" : "false");
                    sb.Append('}');
                }
                sb.Append(']');
            }
            sb.Append('}');
            return sb.ToString();
        }

        private static string StageOf(Transform t)
        {
            for (var x = t; x != null; x = x.parent)
                if (x.name.StartsWith("Stage-", StringComparison.Ordinal)) return x.name.Substring(6);
            return "";
        }

        private string HitName(Vector2 screen, GameObject self)
        {
            var es = EventSystem.current;
            if (es == null) return "none";
            _hits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = screen }, _hits);
            if (_hits.Count == 0) return "none";
            var top = _hits[0].gameObject;
            if (top == self || top.transform.IsChildOf(self.transform)) return "self";
            return (top.transform.parent != null ? top.transform.parent.name + "/" : "") + top.name;
        }

        private void RectJson(StringBuilder sb, RectTransform rt)
        {
            rt.GetWorldCorners(_corners);
            sb.Append('[').Append(F(_corners[0].x)).Append(',').Append(F(_corners[0].y)).Append(',')
              .Append(F(_corners[2].x)).Append(',').Append(F(_corners[2].y)).Append(']');
        }

        private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        private static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char ch in s)
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch < 0x20) sb.Append(' ');
                else sb.Append(ch);
            }
            sb.Append('"');
        }
    }
}
