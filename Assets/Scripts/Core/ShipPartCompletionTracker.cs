using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// 船部品が必要数に届いた「瞬間」を見つける (UI のバナー用)。
    /// Poll を定期的に呼ぶと、前回から新しく届いた部品を返す。
    /// 最初の Poll・惑星が変わった直後・GameState が差し替わった直後 (ロード) は、
    /// すでに届いている部品を「届いた瞬間」として扱わない (起動のたびにバナーが出ないように)。
    /// </summary>
    public sealed class ShipPartCompletionTracker
    {
        private GameState _state;
        private int _planet = -1;
        private readonly HashSet<ResourceId> _done = new HashSet<ResourceId>();

        public List<ResourceId> Poll(GameState s)
        {
            var newly = new List<ResourceId>();
            if (s == null) return newly;
            bool init = !ReferenceEquals(_state, s) || _planet != s.PlanetIndex;
            if (init)
            {
                _state = s;
                _planet = s.PlanetIndex;
                _done.Clear();
            }
            foreach (var part in FactorySim.ShipRequirementBreakdown(s))
            {
                if (!part.Done) continue;
                if (_done.Add(part.Part) && !init) newly.Add(part.Part);
            }
            return newly;
        }
    }
}
