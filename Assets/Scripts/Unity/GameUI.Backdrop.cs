using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 背景と素材感 (見た目だけ。ゲームの状態は読むだけで変えない):
    ///   - 惑星ごとの背景: bg_planet_{惑星番号}.png に差し替える (無ければ bg_planet.png のまま)
    ///   - マスの素材感: 空き地・鉱脈 = 岩盤、設備 = 金属床 をごく薄く重ねる (コードで作るテクスチャ)
    /// どちらも Use Icons を外すと出ない (従来の見た目に戻る)。
    /// </summary>
    public partial class GameUI
    {
        // マスの素材の濃さ (テクスチャの明暗にさらに掛ける)。下地の色が読み取れる薄さにとどめる
        internal const float RockMaterialAlpha = 0.16f;
        internal const float MetalMaterialAlpha = 0.20f;
        // 素材をマスの角丸の内側に収めるための余白 (UI 単位)
        private const float MaterialInset = 5f;
        // 岩盤の模様1枚 (128px) を何 UI 単位に広げるか。マスごとにずらして同じ模様が並ばないようにする
        private const float RockTileUnits = 128f;

        private RawImage _backdrop;
        private int _backdropPlanet;

        /// <summary>惑星が変わったら背景を差し替える (転生のとき)。同じ惑星なら何もしない。</summary>
        private void RefreshBackdrop(int planetIndex)
        {
            if (_backdrop == null || planetIndex == _backdropPlanet) return;
            _backdropPlanet = planetIndex;
            var tex = IconLibrary.Background(planetIndex);
            if (tex != null) _backdrop.texture = tex;
        }

        /// <summary>マスが金属床 (設備あり) か岩盤 (空き地・鉱脈) か。</summary>
        internal static bool CellIsMetal(GameState s, int cell) => s.Facilities.ContainsKey(cell);

        /// <summary>
        /// 岩盤の模様のずらし (0..1)。マスの位置から決まる (毎回同じ・乱数の状態を使わない)。
        /// </summary>
        internal static Vector2 RockOffset(int cell)
        {
            uint h = (uint)cell * 2654435761u;
            h ^= h >> 15;
            return new Vector2((h & 1023) / 1024f, ((h >> 10) & 1023) / 1024f);
        }

        /// <summary>マスの最背面に素材の重ねを足す (面取りや文字・アイコンより後ろ)。</summary>
        private void SetupCellMaterial(GameState s, int cell, CellView view, float cellSize)
        {
            if (!UiSkin.Textured) return;
            bool metal = CellIsMetal(s, cell);
            var go = new GameObject("Material");
            go.transform.SetParent(view.Button.transform, false);
            var raw = go.AddComponent<RawImage>();
            raw.texture = UiSkin.CellMaterial(metal);
            raw.raycastTarget = false;
            raw.color = new Color(1f, 1f, 1f, metal ? MetalMaterialAlpha : RockMaterialAlpha);
            if (metal)
            {
                // 金属床: 1マスに 2x2 の板がちょうど収まるように (継ぎ目がマスの中心で十字になる)
                raw.uvRect = new Rect(0.5f, 0.5f, 1f, 1f);
            }
            else
            {
                float span = Mathf.Max(0.1f, (cellSize - MaterialInset * 2f) / RockTileUnits);
                var o = RockOffset(cell);
                raw.uvRect = new Rect(o.x, o.y, span, span);
            }
            var le = go.AddComponent<LayoutElement>();
            le.ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(MaterialInset, MaterialInset);
            rt.offsetMax = new Vector2(-MaterialInset, -MaterialInset);
            go.transform.SetAsFirstSibling();
        }
    }
}
