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
            State = new GameState();
            PlanetSetup.InitNewGame(State);
            // TODO: セーブがあれば読み込む / オフライン進行を適用する
        }

        private void Update()
        {
            double dt = Time.deltaTime;
            TapSystem.UpdateCombo(State, dt);
            FactorySim.Tick(State, dt);
        }
    }
}
