using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 線・輪・円・四角を 1 枚のメッシュにまとめて描く UI 部品 (Issue #253。ブラックホールの降着円盤・星・ひび・衝撃波など)。
    /// いまのキャンバスは Screen Space Overlay で Particle System / LineRenderer が描けないので、粒や線はこれで描く。
    /// 座標は「左上が原点・下向きが +y」の px。RectTransform の pivot は (0,1) にして使う。毎フレーム Begin → 描く → End。
    /// </summary>
    internal sealed class VectorGraphic : MaskableGraphic
    {
        private struct Seg { public Vector2 A, B; public float W; public Color32 C; }
        private struct Fan { public Vector2 C; public float R; public Color32 Col; public int N; }
        private struct Box { public Vector2 P, S; public Color32 C; }
        private struct QuadItem { public Vector2 A, B, C, D; public Color32 Ca, Cb, Cc, Cd; }

        private readonly List<Seg> _lines = new List<Seg>(1024);
        private readonly List<Fan> _fans = new List<Fan>(16);
        private readonly List<Box> _boxes = new List<Box>(16);
        private readonly List<QuadItem> _quads = new List<QuadItem>(16);

        public override Texture mainTexture => Texture2D.whiteTexture;

        public void Begin()
        {
            _lines.Clear();
            _fans.Clear();
            _boxes.Clear();
            _quads.Clear();
        }

        public void End() => SetVerticesDirty();

        public void Line(Vector2 a, Vector2 b, float w, Color c)
        {
            if (c.a <= 0.003f || w <= 0f) return;
            _lines.Add(new Seg { A = a, B = b, W = w, C = c });
        }

        /// <summary>輪 (または弧。a0〜a1 はラジアン)。</summary>
        public void Ring(Vector2 c, float r, float w, Color col, int segs = 48, float a0 = 0f, float a1 = Mathf.PI * 2f)
        {
            if (col.a <= 0.003f || r <= 0.5f) return;
            Vector2 prev = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r;
            for (int i = 1; i <= segs; i++)
            {
                float a = Mathf.Lerp(a0, a1, (float)i / segs);
                Vector2 p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                _lines.Add(new Seg { A = prev, B = p, W = w, C = col });
                prev = p;
            }
        }

        /// <summary>点線の輪 (dash 個の短い弧)。</summary>
        public void DashedRing(Vector2 c, float r, float w, Color col, int dashes = 60)
        {
            float step = Mathf.PI * 2f / dashes;
            for (int i = 0; i < dashes; i++) Ring(c, r, w, col, 2, i * step, i * step + step * 0.45f);
        }

        public void Disc(Vector2 c, float r, Color col, int segs = 40)
        {
            if (col.a <= 0.003f || r <= 0.5f) return;
            _fans.Add(new Fan { C = c, R = r, Col = col, N = segs });
        }

        public void Rect(float x, float y, float w, float h, Color col)
        {
            if (col.a <= 0.003f || w <= 0f || h <= 0f) return;
            _boxes.Add(new Box { P = new Vector2(x, y), S = new Vector2(w, h), C = col });
        }

        /// <summary>
        /// 四角形 (a→b→c→d の順につなぐ。頂点ごとに色を変えられる = 上下で薄くなる光の柱など。Issue #268)。
        /// 台形・菱形・斜めの帯もこれで描く (丸は使わない方針なので、直線だけの形)。
        /// </summary>
        public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd)
        {
            if (ca.a <= 0.003f && cb.a <= 0.003f && cc.a <= 0.003f && cd.a <= 0.003f) return;
            _quads.Add(new QuadItem { A = a, B = b, C = c, D = d, Ca = ca, Cb = cb, Cc = cc, Cd = cd });
        }

        public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col) => Quad(a, b, c, d, col, col, col, col);

        /// <summary>a から b へ向かって色が変わる太さ w の帯 (金の筋が尾を引いて消える、など)。</summary>
        public void Ribbon(Vector2 a, Vector2 b, float w, Color ca, Color cb)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f || w <= 0f) return;
            Vector2 n = new Vector2(-d.y, d.x) / len * (w * 0.5f);
            Quad(a - n, a + n, b + n, b - n, ca, ca, cb, cb);
        }

        /// <summary>菱形 (中心 c、半径 r)。</summary>
        public void Diamond(Vector2 c, float r, Color col)
        {
            if (r <= 0.3f) return;
            Quad(new Vector2(c.x, c.y - r), new Vector2(c.x + r, c.y), new Vector2(c.x, c.y + r), new Vector2(c.x - r, c.y), col);
        }

        /// <summary>四隅の角ブラケット (x・y は左上、arm は腕の長さ、th は太さ)。</summary>
        public void Bracket(float x, float y, float w, float h, float arm, float th, Color col)
        {
            if (col.a <= 0.003f) return;
            arm = Mathf.Min(arm, Mathf.Min(w, h) * 0.5f);
            Rect(x, y, arm, th, col); Rect(x, y, th, arm, col);
            Rect(x + w - arm, y, arm, th, col); Rect(x + w - th, y, th, arm, col);
            Rect(x, y + h - th, arm, th, col); Rect(x, y + h - arm, th, arm, col);
            Rect(x + w - arm, y + h - th, arm, th, col); Rect(x + w - th, y + h - arm, th, arm, col);
        }

        private static Vector2 L(Vector2 p) => new Vector2(p.x, -p.y);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            int v = 0;
            foreach (var s in _lines)
            {
                Vector2 d = s.B - s.A;
                float len = d.magnitude;
                if (len < 0.01f) continue;
                Vector2 n = new Vector2(-d.y, d.x) / len * (s.W * 0.5f);
                vh.AddVert(L(s.A - n), s.C, Vector2.zero);
                vh.AddVert(L(s.A + n), s.C, Vector2.zero);
                vh.AddVert(L(s.B + n), s.C, Vector2.zero);
                vh.AddVert(L(s.B - n), s.C, Vector2.zero);
                vh.AddTriangle(v, v + 1, v + 2);
                vh.AddTriangle(v, v + 2, v + 3);
                v += 4;
            }
            foreach (var b in _boxes)
            {
                vh.AddVert(L(b.P), b.C, Vector2.zero);
                vh.AddVert(L(b.P + new Vector2(b.S.x, 0)), b.C, Vector2.zero);
                vh.AddVert(L(b.P + b.S), b.C, Vector2.zero);
                vh.AddVert(L(b.P + new Vector2(0, b.S.y)), b.C, Vector2.zero);
                vh.AddTriangle(v, v + 1, v + 2);
                vh.AddTriangle(v, v + 2, v + 3);
                v += 4;
            }
            foreach (var q in _quads)
            {
                vh.AddVert(L(q.A), q.Ca, Vector2.zero);
                vh.AddVert(L(q.B), q.Cb, Vector2.zero);
                vh.AddVert(L(q.C), q.Cc, Vector2.zero);
                vh.AddVert(L(q.D), q.Cd, Vector2.zero);
                vh.AddTriangle(v, v + 1, v + 2);
                vh.AddTriangle(v, v + 2, v + 3);
                v += 4;
            }
            foreach (var f in _fans)
            {
                vh.AddVert(L(f.C), f.Col, Vector2.zero);
                for (int i = 0; i <= f.N; i++)
                {
                    float a = (float)i / f.N * Mathf.PI * 2f;
                    vh.AddVert(L(f.C + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * f.R), f.Col, Vector2.zero);
                }
                for (int i = 1; i <= f.N; i++) vh.AddTriangle(v, v + i, v + i + 1);
                v += f.N + 2;
            }
        }
    }
}
