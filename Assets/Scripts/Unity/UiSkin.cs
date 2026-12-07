using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 画面の質感 (角丸・ごく薄い影・1px の境界・選択枠・押下枠) をまとめたもの。
    /// 角丸などのスプライトは起動時にコードで生成する (外部画像に頼らない / Editor 作業が要らない)。
    /// 質感はマットなフラット塗り: グラデーションや光沢は使わない。
    /// </summary>
    public static class UiSkin
    {
        // 選択中 (パレットの選択・選択中のマス・自動売却ON・現在のレシピ) を示す枠。
        // 色だけでなく枠でも分かるようにする (ティールにもオレンジにも乗るクリーム色)
        public static readonly Color SelectFrameColor = new Color(0.98f, 0.92f, 0.78f, 1f);
        // 押している間だけ出る枠
        public static readonly Color PressFrameColor = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.28f);

        private const string SelectFrameName = "SelectFrame";

        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        // ---------------- スプライト生成 ----------------

        /// <summary>角丸の塗り (9スライス)。白なので Image.color で色を付ける。</summary>
        public static Sprite Rounded(int radius) => PanelSprite(radius, 1f, 1f, 1f);

        /// <summary>
        /// パネル用の角丸: 中は fillGray (少し暗い) と fillAlpha (背景が少し透ける)、
        /// 外周1pxは白・不透明。Image.color を掛けると「中より少し明るい1pxの境界」になる。
        /// </summary>
        public static Sprite PanelSprite(int radius, float fillGray, float fillAlpha, float borderGray)
        {
            string key = $"panel:{radius}:{fillGray:0.00}:{fillAlpha:0.00}:{borderGray:0.00}";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            int size = radius * 2 + 4;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedRectDistance(x + 0.5f, y + 0.5f, size, radius);
                float inside = Mathf.Clamp01(0.5f - d);           // 形の内側 (縁はアンチエイリアス)
                float border = Mathf.Clamp01(d + 1.5f);           // 外周から1pxの帯
                float gray = Mathf.Lerp(fillGray, borderGray, border);
                float alpha = Mathf.Lerp(fillAlpha, 1f, border) * inside;
                byte g = (byte)Mathf.RoundToInt(gray * 255f);
                px[y * size + x] = new Color32(g, g, g, (byte)Mathf.RoundToInt(alpha * 255f));
            }
            var sprite = MakeSprite(px, size, radius + 1);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>角丸の枠だけ (9スライス)。選択枠・押下枠に使う。</summary>
        public static Sprite Ring(int radius, int thickness)
        {
            string key = $"ring:{radius}:{thickness}";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            int size = radius * 2 + 4;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedRectDistance(x + 0.5f, y + 0.5f, size, radius);
                float a = Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + thickness + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
            var sprite = MakeSprite(px, size, radius + 1);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>塗りつぶしの円 (レシピアイコンの下敷き)。</summary>
        public static Sprite Circle() => Rounded(16);

        private static float RoundedRectDistance(float x, float y, int size, int radius)
        {
            // 角丸四角形 (外周 = 画像の端から 1px 内側) までの符号付き距離。負なら内側
            float half = size / 2f - 1f;
            float c = size / 2f;
            float qx = Mathf.Abs(x - c) - (half - radius);
            float qy = Mathf.Abs(y - c) - (half - radius);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        private static Sprite MakeSprite(Color32[] px, int size, int border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "UiSkinGenerated"
            };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        // ---------------- 適用 ----------------

        /// <summary>Image を角丸 (9スライス) にする。</summary>
        public static void Round(Image img, int radius)
        {
            if (img == null) return;
            img.sprite = Rounded(radius);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
        }

        /// <summary>
        /// パネルの質感: 角丸 + 少し明るい1pxの境界 + ごく薄い影。
        /// fillAlpha を 1 未満にすると背面の惑星の背景がうっすら透ける。
        /// (境界はスプライトに焼き込むので、子オブジェクトを増やさない = 子の並び順に依存する既存コードを壊さない)
        /// </summary>
        public static void StylePanel(GameObject go, Color color, float fillAlpha, int radius = 14)
        {
            var img = go.GetComponent<Image>();
            if (img == null) return;
            // 暗いパネル: 中を少し暗く・境界を白に → 境界が中より少し明るい1px になる。
            // 明るいパネル (チュートリアルの吹き出しなど): 中は白のまま・境界を少し暗くする
            // (明るい色を 0.88 で割ると 1 を超えて頭打ちになり、境界が見えなくなるため)
            bool light = Mathf.Max(color.r, Mathf.Max(color.g, color.b)) > 0.85f;
            float fillGray = light ? 1f : 0.88f;
            float borderGray = light ? 0.80f : 1f;
            img.sprite = PanelSprite(radius, fillGray, fillAlpha, borderGray);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
            // スプライトの中の灰色を打ち消して、中の色が指定色になるようにする
            img.color = new Color(Mathf.Clamp01(color.r / fillGray), Mathf.Clamp01(color.g / fillGray),
                Mathf.Clamp01(color.b / fillGray), color.a);
            AddShadow(go, new Vector2(0, -4));
        }

        /// <summary>ごく薄い落ち影 (UI 標準の Shadow を薄く使う)。</summary>
        public static void AddShadow(GameObject go, Vector2 distance)
        {
            if (go.GetComponent<Shadow>() != null) return;
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = ShadowColor;
            sh.effectDistance = distance;
        }

        /// <summary>ボタンの質感: 角丸 + 小さな影 + 押下中の枠 (色の変化に加えて枠と縮みで分かる)。</summary>
        public static void StyleButton(Button btn, int radius = 10)
        {
            var img = btn.targetGraphic as Image;
            Round(img, radius);
            AddShadow(btn.gameObject, new Vector2(0, -2));
            var press = btn.gameObject.AddComponent<PressFeedback>();
            press.Frame = AddFrame(btn.gameObject, "PressFrame", PressFrameColor, radius, 2);
            press.Target = btn;
        }

        /// <summary>
        /// 枠を子に足す (親いっぱいに広げ、レイアウトの計算からは外す)。最初は非表示。
        /// ボタンの中にだけ使う (パネルの子の並び順を変えないため)。
        /// </summary>
        public static Image AddFrame(GameObject parent, string name, Color color, int radius, int thickness)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var img = go.AddComponent<Image>();
            img.sprite = Ring(radius, thickness);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
            img.color = color;
            img.raycastTarget = false;
            var le = go.AddComponent<LayoutElement>();
            le.ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            go.SetActive(false);
            return img;
        }

        /// <summary>選択状態の枠を出す / 消す (無ければ作る)。</summary>
        public static void SetSelected(Component target, bool selected, int radius = 10)
            => SetFrame(target, SelectFrameName, SelectFrameColor, selected, radius, 3);

        /// <summary>
        /// 名前つきの枠を出す / 消す (無ければ作る)。inset で内側へ寄せると、ほかの枠と重ねても両方見える。
        /// </summary>
        public static void SetFrame(Component target, string name, Color color, bool on, int radius = 10,
            int thickness = 3, float inset = 0f)
        {
            if (target == null) return;
            var t = target.transform.Find(name);
            if (t == null)
            {
                if (!on) return;
                var frame = AddFrame(target.gameObject, name, color, radius, thickness);
                var rt = (RectTransform)frame.transform;
                rt.offsetMin = new Vector2(inset, inset);
                rt.offsetMax = new Vector2(-inset, -inset);
                t = frame.transform;
            }
            if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
            if (on) t.SetAsLastSibling(); // 後から足したアイコンより手前に出す
        }
    }

    /// <summary>
    /// 押している間だけ枠を出し、少し縮める (色の変化に頼らない押下表示)。
    /// Button と同じ GameObject に付ける。押下イベントは Button と両方に届く。
    /// </summary>
    public sealed class PressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Image Frame;
        public Button Target;
        private static readonly Vector3 PressedScale = new Vector3(0.96f, 0.96f, 1f);

        public void OnPointerDown(PointerEventData eventData)
        {
            // ボタンが反応するのは左クリック (タッチ) だけなので、押下の枠も左だけ (右クリックで枠が出ないように)
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (Target != null && !Target.IsInteractable()) return;
            Show(true);
        }

        public void OnPointerUp(PointerEventData eventData) => Show(false);
        public void OnPointerExit(PointerEventData eventData) => Show(false);
        private void OnDisable() => Show(false);

        private void Show(bool pressed)
        {
            if (Frame != null)
            {
                if (pressed) Frame.transform.SetAsLastSibling();
                Frame.gameObject.SetActive(pressed);
            }
            transform.localScale = pressed ? PressedScale : Vector3.one;
        }
    }
}
