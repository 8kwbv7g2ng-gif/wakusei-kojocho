using UnityEngine;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// Unity 側の入口 (雛形)。Core の純粋ロジックを駆動するだけに保ち、
    /// 画面や演出はこのクラスから先に足していく。
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        public GameState State { get; private set; }

        private void Awake()
        {
            if (SaveSystem.TryLoad(out var loaded))
            {
                State = loaded;
                // オフライン進行 (上限8時間・効率50%)
                double away = SaveSystem.SecondsSinceLastSave();
                if (away > 60) OfflineProgress.Apply(State, away);
            }
            else
            {
                State = new GameState();
                PlanetSetup.InitNewGame(State);
            }
        }

        private void Update()
        {
            double dt = Time.deltaTime;
            TapSystem.UpdateCombo(State, dt);
            FactorySim.Tick(State, dt);
        }
    }
}
