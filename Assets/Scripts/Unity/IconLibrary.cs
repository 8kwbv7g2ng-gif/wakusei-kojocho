using System.Collections.Generic;
using System.Text;
using UnityEngine;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// アイコン・背景画像の読み込み (Assets/Resources/ 以下)。
    ///   設備: Resources/Icons/facility_{種類}.png   (例: facility_miner)
    ///   装飾品: Resources/Icons/orn_{レア度}_{対象}.png (例: orn_rare_miner)
    ///   資源: Resources/Icons/res_{ResourceId をスネークケース}.png (例: IronOre -> res_iron_ore)
    ///   背景: Resources/Backgrounds/bg_planet_{惑星番号}.png (無ければ bg_planet.png)
    /// 見つからないものは null を返す。呼び出し側は null のとき従来の色ボックス + 文字の表示に戻す
    /// (アイコンが1枚も無くてもゲームは動く)。
    /// </summary>
    public static class IconLibrary
    {
        public const string IconFolder = "Icons/";
        public const string BackgroundPath = "Backgrounds/bg_planet";

        /// <summary>true にするとアイコン・背景を一切使わない (フォールバック表示の確認用)。</summary>
        public static bool ForceFallback;

        private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();

        public static Sprite Facility(FacilityKind kind) => LoadSprite(IconFolder + "facility_" + ToSnake(kind.ToString()));

        /// <summary>
        /// 盤の設備の「機械の絵」の部品 (Issue #343): Resources/Icons/machine_{hero|end|link|pipe}_{miner|smelter|processor|assembler}.png。
        /// hero = 本体 / end = 端の部品 / link = つなぎの部品 / pipe = 配管 (横向き。マスの中心から中心まで 1 マスぶん)。デザインのモックの絵を書き出したもの。
        /// </summary>
        public static Sprite Machine(string part, FacilityKind kind) => LoadSprite(IconFolder + "machine_" + part + "_" + ToSnake(kind.ToString()));

        public static Sprite Resource(ResourceId id) => LoadSprite(IconFolder + "res_" + ToSnake(id.ToString()));

        /// <summary>装飾品: Resources/Icons/orn_{normal|rare|epic}_{generic|miner|smelter|processor|assembler}.png</summary>
        public static Sprite Ornament(Ornament o)
            => LoadSprite(IconFolder + "orn_" + o.Rarity.ToString().ToLowerInvariant() + "_"
                          + (o.Target.HasValue ? o.Target.Value.ToString().ToLowerInvariant() : "generic"));

        /// <summary>装飾品のレア度の色 (アイコンの宝石の色と揃える。マスの角の印・一覧の文字色に使う)。</summary>
        public static Color RarityColor(OrnamentRarity r) => r switch
        {
            OrnamentRarity.Normal => new Color32(0x6f, 0xbf, 0x7f, 0xff),
            OrnamentRarity.Rare => new Color32(0x4f, 0x8f, 0xd9, 0xff),
            _ => new Color32(0xf0, 0xb4, 0x40, 0xff)
        };

        public static Texture2D Background() => LoadTexture(BackgroundPath);

        /// <summary>
        /// 惑星ごとの背景 (色違い)。bg_planet_{i} が無ければ共通の bg_planet に戻す
        /// (0 番は bg_planet そのもの。PNG を消せばその惑星だけ共通の背景になる)。
        /// </summary>
        public static Texture2D Background(int planetIndex)
        {
            // 5つ目のエリュシオンは bg_planet_4。名前の数を超えた惑星は最後の惑星 (エリュシオン) の背景を使う
            // (第9弾レビュー: 以前は最初の惑星の背景に戻り、名前と見た目が食い違っていた)
            int i = Mathf.Min(planetIndex, PlanetSetup.PlanetNames.Length - 1);
            return (i > 0 ? LoadTexture(BackgroundPath + "_" + i) : null) ?? Background();
        }

        /// <summary>Resources からスプライトを読む。取り込み設定が Sprite でも Default でも動くようにする。</summary>
        public static Sprite LoadSprite(string path)
        {
            if (ForceFallback) return null;
            if (Sprites.TryGetValue(path, out var cached)) return cached;
            var sprite = Resources.Load<Sprite>(path);
            if (sprite == null)
            {
                var tex = Resources.Load<Texture2D>(path);
                if (tex != null)
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    sprite.name = tex.name;
                }
            }
            Sprites[path] = sprite; // 見つからなかった結果 (null) もキャッシュして毎回探さない
            return sprite;
        }

        public static Texture2D LoadTexture(string path)
        {
            if (ForceFallback) return null;
            if (Textures.TryGetValue(path, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(path);
            Textures[path] = tex;
            return tex;
        }

        /// <summary>"IronOre" -> "iron_ore"</summary>
        public static string ToSnake(string pascal)
        {
            var sb = new StringBuilder(pascal.Length + 4);
            for (int i = 0; i < pascal.Length; i++)
            {
                char c = pascal[i];
                if (char.IsUpper(c))
                {
                    if (i > 0) sb.Append('_');
                    sb.Append(char.ToLowerInvariant(c));
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// 原料ごとのアクセント色 (アイコンの鉱石の色と揃える)。鉱脈マスの下地に薄く混ぜて、
        /// アイコンと色の両方で何の鉱脈か分かるようにする。原料以外は null。
        /// </summary>
        public static Color? ResourceAccent(ResourceId id)
        {
            switch (id)
            {
                case ResourceId.IronOre: return new Color32(0xb4, 0x55, 0x3a, 0xff);
                case ResourceId.CopperOre: return new Color32(0xd9, 0x78, 0x3a, 0xff);
                case ResourceId.Coal: return new Color32(0x4c, 0x4e, 0x59, 0xff);
                case ResourceId.Quartz: return new Color32(0xc9, 0xd6, 0xe2, 0xff);
                case ResourceId.CrudeOil: return new Color32(0x3a, 0x2f, 0x38, 0xff);
                case ResourceId.TitaniumOre: return new Color32(0xa9, 0xc3, 0xd6, 0xff);
                case ResourceId.UraniumOre: return new Color32(0x8f, 0xe3, 0x6a, 0xff);
                case ResourceId.IceWater: return new Color32(0x94, 0xd6, 0xee, 0xff);
                case ResourceId.Bauxite: return new Color32(0xad, 0x5f, 0x3f, 0xff);
                default: return null;
            }
        }
    }
}
