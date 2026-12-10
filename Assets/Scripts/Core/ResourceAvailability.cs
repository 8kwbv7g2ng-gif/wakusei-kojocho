using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// 資源リストに出す資源の判定 (第4弾)。「いま手に入るもの」だけを出す:
    /// - 原料: 解放済みの鉱石 (OreUnlock.IsUnlocked)
    /// - 素材・部品・製品: いま作れるもの。作れる = この惑星でレシピが使える (惑星専用部品はその惑星だけ) かつ
    ///   作る設備を置ける (組立機は部品 500 個で解放) かつ、材料もすべて「手に入るもの」(さかのぼって確かめる)。
    ///   材料がいま在庫にあるかは問わない
    /// 新しく鉱石を解放したり組立機が解放されたりすると、次の判定からリストに現れる。
    /// </summary>
    public static class ResourceAvailability
    {
        public static bool IsObtainable(GameState s, ResourceId id) => IsObtainable(s, id, 0);

        private static bool IsObtainable(GameState s, ResourceId id, int depth)
        {
            if (s == null || depth > 16) return false; // レシピに循環は無いが念のため
            var def = ResourceCatalog.All[id];
            if (def.Tier == ResourceTier.Raw) return OreUnlock.IsUnlocked(s, id);
            if (!PlanetSetup.IsRecipeAvailable(s.PlanetIndex, id)) return false;
            if (!FactorySim.CanPlace(s, def.MadeBy)) return false;
            foreach (var input in def.Recipe)
                if (!IsObtainable(s, input.Key, depth + 1)) return false;
            return true;
        }

        /// <summary>
        /// 資源リストに出すか。手に入るもの (<see cref="IsObtainable"/>) に加え、手元に在庫があるものも出す
        /// (受け取った物・以前の版から持ち越した物を見失わないように)。
        /// </summary>
        public static bool ShowInList(GameState s, ResourceId id) => IsObtainable(s, id) || (s != null && s.Get(id) > 0);

        /// <summary>リストに出す資源 (カタログの並び順)。</summary>
        public static List<ResourceId> ListFor(GameState s)
        {
            var list = new List<ResourceId>();
            foreach (var kv in ResourceCatalog.All)
                if (ShowInList(s, kv.Key)) list.Add(kv.Key);
            return list;
        }
    }
}
