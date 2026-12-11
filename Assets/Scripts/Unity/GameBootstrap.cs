using System;
using System.Collections.Generic;
using UnityEngine;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// Unity 側の入口。Core の純粋ロジックを駆動する。
    ///
    /// 画面の流れ: 起動 → タイトル (State = null) →「はじめから」「続きから」でスロットを選ぶ (BeginSlot) → 本編
    /// →「タイトルに戻る」(ReturnToTitle。戻る前に必ず保存する) → タイトル。GameUI はこの状態に合わせて画面を切り替える。
    /// GameState を読む・作るのはスロットを選んだ時点 (以前は Awake で1本だけのセーブを即ロードしていた)。
    /// プロフィール (実績と生涯統計。全スロット共通) は起動時に読み、ここで持つ。
    ///
    /// オフライン進行は「スロットを始めたとき」だけでなく「アプリ復帰時」にも適用する
    /// (スマホでアプリを切り替えた間の放置分が消えないように)。
    /// 復帰は OnApplicationPause / OnApplicationFocus に頼らず、フレームの間が空いたことでも見つける
    /// (WebGL のスマホのブラウザでは、裏から戻ったときにこの2つが来ないことがある)。
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        /// <summary>遊んでいるデータ。タイトル画面では null。</summary>
        public GameState State { get; private set; }

        /// <summary>遊んでいるスロット (1〜3)。タイトル画面では 0。</summary>
        public int CurrentSlot { get; private set; }

        /// <summary>スロットを始めるたびに1増える (画面が「別のデータに切り替わった」ことに気づくため)。</summary>
        public int Session { get; private set; }

        /// <summary>タイトル画面か。</summary>
        public bool InTitle => State == null;

        /// <summary>全スロット共通のプロフィール (実績と生涯統計)。</summary>
        public Profile Profile { get; private set; } = new Profile();

        /// <summary>
        /// スロットを始めたときにセーブをどう読んだか (「はじめから」なら NoSave)。
        /// 読めずに最初から始めた・1世代前から再開したことを、本編の吹き出しで一度だけ知らせる (GameUI)。
        /// </summary>
        public SaveLoadOutcome SlotLoadOutcome { get; private set; } = SaveLoadOutcome.NoSave;

        /// <summary>起動時に、各スロットのセーブから数え直して解放した実績の数 (タイトル画面で一言だけ知らせる)。</summary>
        public int UnlockedAtStartup { get; private set; }

        /// <summary>この起動で、スロット化する前のセーブ (save.json) をスロット1へ引き継いだか (タイトル画面で一言だけ知らせる)。</summary>
        public bool MigratedLegacy { get; private set; }

        /// <summary>不在中レポート (5分以上の不在で発生)。UI が読んだら null に戻す。</summary>
        public OfflineProgress.Report PendingReport { get; set; }

        private DateTimeOffset _lastSeenUtc;

        /// <summary>
        /// 前のフレームからこれより長く空いていたら、裏に回っていた (画面が消えていた・タブが隠れていた) とみなして
        /// 不在ぶんを進める。ApplyOffline が進める最短の不在 (10秒) と同じ。
        /// </summary>
        internal const double ResumeGapSeconds = 10;

        private static readonly System.Random DropRng = new System.Random();

        private void Awake()
        {
            // 新核 (?core=2) はタイトルから始め、「はじめから」「続きから」で新核の画面へ入る (Issue #68。EnterLineGame)。
            // 確かめ用の見本 (core2demo=1) だけは、タイトルを通らずに新核の画面を出す (プローブの撮影用)
            if (LineEntry.Requested && LineEntry.Demo)
            {
                LineGame.Attach(gameObject);
                enabled = false;
                return;
            }
            StartTitleSide();
        }

        /// <summary>旧核とタイトルの側を始める (起動時。新核の画面から「タイトルへ戻る」ときも)。</summary>
        private void StartTitleSide()
        {
            // スロット化する前の save.json をスロット1へ (一度だけ)。調査用の写しだけを移したときは知らせない
            MigratedLegacy = SaveSystem.MigrateLegacySave() && SaveSystem.HasData(1);
            Profile = ProfileStore.Load();
            UnlockedAtStartup = TallyAllSlots();
            ShowTitle();
        }

        /// <summary>
        /// 新核 (?core=2) のタイトルでスロットを選んで「はじめから」「続きから」(Issue #68・#75)。
        /// newGame ならそのスロットの新核のセーブを消してから始める。
        /// 新核は旧核のスロットとは別のファイル (core2_slot1〜3) に保存する。旧核のセーブ・プロフィールには触らない。
        /// </summary>
        public void EnterLineGame(int slot, bool newGame)
        {
            if (!LineEntry.Requested || !enabled || !LineGame.ValidSlot(slot)) return;
            if (State != null) SaveNow();
            ShowTitle();
            enabled = false;
            LineGame.Attach(gameObject, slot, newGame);
        }

        /// <summary>
        /// 新核の画面 (?core=2) の設定から「タイトルへ戻る」(Issue #60)。新核の画面は自分で保存して片付けてから呼ぶ。
        /// ここでタイトルの側を始め直し、止めてあった GameUI (タイトル画面) を動かす。?core=2 のタイトルからは、また新核へ入る。
        /// </summary>
        public void ResumeFromLineGame()
        {
            if (enabled) return;
            StartTitleSide();
            _lastSeenUtc = DateTimeOffset.UtcNow;
            enabled = true;
#if UNITY_2023_1_OR_NEWER
            var ui = FindFirstObjectByType<GameUI>();
#else
            var ui = FindObjectOfType<GameUI>();
#endif
            if (ui != null) ui.ResumeAfterLineGame(this);
        }

        /// <summary>
        /// 起動時: 各スロットのセーブを覗いて生涯統計と実績に反映する (タイトル画面の実績一覧を最新にする)。
        /// 実績の仕組みより前のセーブや、旧セーブから移したスロットの進行もここで数えられる。解放した数を返す。
        /// </summary>
        private int TallyAllSlots()
        {
            int unlocked = 0;
            bool any = false;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            for (int slot = 1; slot <= SaveSystem.SlotCount; slot++)
            {
                if (!SaveSystem.TryPeek(slot, out var s)) continue;
                any = true;
                unlocked += Achievements.Check(Profile, slot, s, now).Count;
            }
            if (any) ProfileStore.Save(Profile);
            return unlocked;
        }

        /// <summary>タイトル画面の状態にする (遊んでいたデータは手放す。保存は ReturnToTitle が先にする)。</summary>
        public void ShowTitle()
        {
            State = null;
            CurrentSlot = 0;
            PendingReport = null;
        }

        /// <summary>
        /// スロットを始める。newGame (はじめから) ならそのスロットのファイルを消して新規ゲームを作り、すぐ保存する。
        /// そうでなければ (続きから) 読み込んでオフライン進行を当てる (不在中レポートは従来どおり)。
        /// 読めなかったら新規ゲームで始め、SlotLoadOutcome で知らせる (第10弾レビューの知らせをスロット単位で)。
        /// 範囲外のスロットなら何もせず false。
        /// </summary>
        public bool BeginSlot(int slot, bool newGame)
        {
            if (!SaveSystem.IsValidSlot(slot)) return false;
            if (State != null) SaveNow(); // 本編から直接切り替えた場合も、前のデータを保存してから
            PendingReport = null;
            GameState s = null;
            bool loaded = false;
            if (newGame)
            {
                SaveSystem.DeleteSlot(slot);
                SlotLoadOutcome = SaveLoadOutcome.NoSave;
            }
            else
            {
                loaded = SaveSystem.TryLoad(slot, out s);
                SlotLoadOutcome = SaveSystem.LastLoadOutcome;
            }
            if (!loaded)
            {
                s = new GameState();
                PlanetSetup.InitNewGame(s);
                // このスロットの通算は 0 から数え直す (前のデータで数えた生涯統計と実績はそのまま残る)
                LifetimeTally.ForgetSlot(Profile, slot);
            }
            State = s;
            CurrentSlot = slot;
            Session++;
            Profile.LastSlot = slot;
            _lastSeenUtc = DateTimeOffset.UtcNow;
            // 前回保存からの不在ぶん (タイトルにいた時間も含む)。保存の時刻はこのスロットのもの
            if (loaded) ApplyOffline(SaveSystem.SecondsSinceLastSave(slot));
            // すぐ保存する: 「はじめから」はこの時点でスロットが新しいデータになり、「続きから」は当てた不在ぶんを
            // 二重に当てない (保存の前に落ちると、次も古い時刻から数えてしまう)
            SaveNow();
            return true;
        }

        /// <summary>
        /// タイトルに戻る。戻る前に必ず保存する。保存できなかったら戻らずに false (進行を失わないように。GameUI が知らせる)。
        /// </summary>
        public bool ReturnToTitle()
        {
            if (State != null && !SaveNow()) return false;
            ShowTitle();
            return true;
        }

        /// <summary>
        /// スロットを消す (タイトル画面の「消す」)。遊んでいる最中のスロットは消さない。
        /// 生涯統計と実績は残り、このスロットの集計の基準だけを忘れる。全部消せたら true。
        /// </summary>
        public bool DeleteSlot(int slot)
        {
            if (!SaveSystem.IsValidSlot(slot) || (State != null && slot == CurrentSlot)) return false;
            bool ok = SaveSystem.DeleteSlot(slot);
            LifetimeTally.ForgetSlot(Profile, slot);
            if (Profile.LastSlot == slot) Profile.LastSlot = 0;
            ProfileStore.Save(Profile);
            return ok;
        }

        /// <summary>
        /// 遊んでいるスロットとプロフィールを保存する (自動保存・中断・タイトルに戻る前)。スロットを先に書く
        /// (プロフィールの集計の基準がスロットのファイルより先に進まないように)。スロットを保存できたら true。
        /// タイトル画面では何もせず true。
        /// </summary>
        public bool SaveNow()
        {
            if (State == null) return true;
            bool saved = SaveSystem.Save(CurrentSlot, State);
            LifetimeTally.Sync(Profile, CurrentSlot, State);
            ProfileStore.Save(Profile);
            return saved;
        }

        /// <summary>
        /// 生涯統計を進め、新しく解放された実績を返す (本編で定期的に呼ぶ。知らせは GameUI)。
        /// 解放があればすぐ保存する (SaveNow: スロット → プロフィールの順。プロフィールだけ先に書くと、集計の基準が
        /// スロットのファイルより先に進み、落ちたときに同じ分を数え直してしまう)。タイトル画面では空。
        /// </summary>
        public List<Achievement> PollAchievements()
        {
            if (State == null) return new List<Achievement>();
            var unlocked = Achievements.Check(Profile, CurrentSlot, State, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (unlocked.Count > 0) SaveNow();
            return unlocked;
        }

        private void Update()
        {
            // タイトル画面では工場は動かさない (スロットを始めたときに、前回保存からの時間をオフライン進行でまとめて進める)
            if (State == null) return;
            // 裏から戻った最初のフレーム: 復帰の通知 (OnApplicationFocus / Pause) が来なくても不在ぶんを進める。
            // 以前は毎フレーム _lastSeenUtc を上書きするだけだったので、通知が来ないと放置していた間の生産が丸ごと消えていた
            // (WebGL のスマホのブラウザ。ブラウザは隠れたタブのフレームを止め、戻っても Time.deltaTime は 1/3 秒ほどに切り詰められる)。
            // 通知が先に来ていれば、そちらが _lastSeenUtc を今にしているので、ここでは何もしない (二重には進めない)
            if (IsResumeGap((DateTimeOffset.UtcNow - _lastSeenUtc).TotalSeconds)) ApplyOfflineSinceLastSeen();
            double dt = Time.deltaTime;
            // ごほうびゲージはアプリが前面にある間だけ溜まる (PC で裏に回して動かし続けている間は溜めない)
            if (Application.isFocused) PlayBoost.AddPlayTime(State, dt);
            FactorySim.Tick(State, dt, dropRng: DropRng); // 自動出荷の装飾品の抽選込み
            _lastSeenUtc = DateTimeOffset.UtcNow;
        }

        private void OnApplicationPause(bool paused)
        {
            if (State == null) return;
            if (paused)
            {
                SaveNow();
            }
            else
            {
                ApplyOfflineSinceLastSeen();
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (State == null) return;
            if (focused) ApplyOfflineSinceLastSeen();
            // 前面から外れたら保存する。WebGL ではタブの切り替え・ほかのアプリへの切り替えで来ることがあり、
            // OnApplicationPause は来ない。そのまま閉じられても、最後の自動保存 (15秒ごと) より新しい状態が残る
            else SaveNow();
        }

        /// <summary>前のフレームからの経過秒が「裏に回っていた」とみなす長さか。</summary>
        internal static bool IsResumeGap(double secondsSinceLastFrame) => secondsSinceLastFrame > ResumeGapSeconds;

        private void ApplyOfflineSinceLastSeen()
        {
            double away = (DateTimeOffset.UtcNow - _lastSeenUtc).TotalSeconds;
            _lastSeenUtc = DateTimeOffset.UtcNow;
            if (ApplyOffline(away)) SaveNow();
        }

        /// <summary>
        /// 不在ぶんを進める (スロット開始時と復帰時の共通部分)。10秒以下の不在は何もしない。進めたら true。
        /// 5分以上ならレポートを出し、それより短ければ不在中の出荷で見つけた装飾品だけバナーで知らせる。
        /// </summary>
        private bool ApplyOffline(double away)
        {
            if (State == null || away <= 10) return false;
            var report = OfflineProgress.Apply(State, away);
            if (report.SecondsApplied >= 300) PendingReport = report;
            else State.PendingShipDrops.AddRange(report.ShipOrnaments);
            return true;
        }
    }
}
