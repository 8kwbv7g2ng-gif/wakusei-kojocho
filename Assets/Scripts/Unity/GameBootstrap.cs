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

        private DateTimeOffset _lastSeenUtc;

        private void Awake()
        {
            if (SaveSystem.TryLoad(out var loaded))
            {
                State = loaded;
                double away = SaveSystem.SecondsSinceLastSave();
                if (away > 10) OfflineProgress.Apply(State, away);
            }
            else
            {
                State = new GameState();
                PlanetSetup.InitNewGame(State);
            }
            _lastSeenUtc = DateTimeOffset.UtcNow;
        }

        private void Update()
        {
            double dt = Time.deltaTime;
            TapSystem.UpdateCombo(State, dt);
            FactorySim.Tick(State, dt);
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
            if (away > 10)
            {
                OfflineProgress.Apply(State, away);
                SaveSystem.Save(State);
            }
        }
    }
}
