using UnityEngine;
using WakuseiKojocho.Core.Line;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// キャラクターの絵を Id と種類から引く (Issue #330)。画面に出す・動かすのは表示部品 (#327) の仕事で、ここは絵を返すだけ。
    /// 絵が欠けていてもゲームを止めないため、null は返さない: 指定の種類 → 待機 → 仮の四角、の順に代わりを出す。
    /// 置き場と名前の決まり (案・未決定) は Core の LineCharacterArt。
    /// </summary>
    public static class CharacterArt
    {
        /// <summary>仮の四角の 1 辺と枠の太さ (px)。広げて出すので小さくてよい。</summary>
        private const int PlaceholderSize = 16;
        private const int PlaceholderEdge = 1;

        private static Sprite s_placeholder;

        public static Sprite Get(string id, LineCharacterPose pose)
        {
            foreach (var path in LineCharacterArt.Candidates(id, pose))
            {
                // 読んだ結果 (無かったことも) は IconLibrary が覚えるので、毎フレーム呼んでも探し直さない
                var sprite = IconLibrary.LoadSprite(path);
                if (sprite == null) continue;
                sprite.texture.filterMode = FilterMode.Point; // ほかのドット絵 (UiIcons・タイトル) と同じく、にじませない
                return sprite;
            }
            return Placeholder();
        }

        /// <summary>仮の絵か (仮のときだけ名前の文字を添える、などに使う)。</summary>
        public static bool IsPlaceholder(Sprite s) => s != null && s == s_placeholder;

        /// <summary>仮の四角 (情報の色 = ティールの枠)。本物の絵と見間違えないよう、キャラらしい形にはしない。</summary>
        private static Sprite Placeholder()
        {
            if (s_placeholder != null) return s_placeholder;
            const int n = PlaceholderSize;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                bool edge = Mathf.Min(x, y, n - 1 - x, n - 1 - y) < PlaceholderEdge;
                px[y * n + x] = edge ? UiSkin.Teal : UiSkin.PanelFill;
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, name = "CharacterPlaceholder" };
            tex.SetPixels(px);
            tex.Apply(false, true);
            s_placeholder = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            s_placeholder.name = tex.name;
            return s_placeholder;
        }
    }
}
