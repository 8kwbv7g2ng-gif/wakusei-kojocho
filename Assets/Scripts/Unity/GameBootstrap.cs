using System;
using UnityEngine;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// Unity 側の入口。Core の純粋ロジックを駆動する。
    /// オフライン進行は「起動時」だけでなく「アプリ復帰時」にも適用する
    /// (スマホでアプリを切り替えた間の放置分が消えないように)。
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        public GameState State { get; private set; }

        /// <summary>不在中レポート (5分以上の不在で発生)。UI が読んだら null に戻す。</summary>
        public OfflineProgress.Report PendingReport { get; set; }

        private DateTimeOffset _lastSeenUtc;

        private static readonly System.Random DropRng = new System.Random();

        private void Awake()
        {
            if (SaveSystem.TryLoad(out var loaded))
            {
                State = loaded;
                ApplyOffline(SaveSystem.SecondsSinceLastSave());
            }
            else
            {
                State = new GameState();
                PlanetSetup.InitNewGame(State);
            }
            _lastSeenUtc = DateTimeOffset.UtcNow;
        }

        /// <summary>
        /// 「セーブを消して最初から」: セーブ (本体・一時ファイル・.bak) を消し、新規ゲームとしてすぐ最初から始める。
        /// タイトルには戻さず、アプリの再起動も要らない。消した直後に新規ゲームを保存するので、
        /// この後の自動保存やアプリの中断で前のゲームが書き戻されることはない。
        /// </summary>
        public void ResetToNewGame()
        {
            SaveSystem.DeleteAll();
            State = new GameState();
            PlanetSetup.InitNewGame(State);
            PendingReport = null;
            _lastSeenUtc = DateTimeOffset.UtcNow;
            SaveSystem.Save(State);
        }

        private void Update()
        {
            double dt = Time.deltaTime;
            TapSystem.UpdateCombo(State, dt);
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
                SaveSystem.Save(State);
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
        }

        private void ApplyOfflineSinceLastSeen()
        {
            double away = (DateTimeOffset.UtcNow - _lastSeenUtc).TotalSeconds;
            _lastSeenUtc = DateTimeOffset.UtcNow;
            if (ApplyOffline(away)) SaveSystem.Save(State);
        }

        /// <summary>
        /// 不在ぶんを進める (起動時と復帰時の共通部分)。10秒以下の不在は何もしない。進めたら true。
        /// 5分以上ならレポートを出し、それより短ければ不在中の出荷で見つけた装飾品だけバナーで知らせる。
        /// </summary>
        private bool ApplyOffline(double away)
        {
            if (away <= 10) return false;
            var report = OfflineProgress.Apply(State, away);
            if (report.SecondsApplied >= 300) PendingReport = report;
            else State.PendingShipDrops.AddRange(report.ShipOrnaments);
            return true;
        }
    }
}
