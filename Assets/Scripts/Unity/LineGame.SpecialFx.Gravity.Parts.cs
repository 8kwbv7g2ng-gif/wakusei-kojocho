using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 重力異常: まわりの部品の浮き沈み (Issue #236。仕様 spec.md「まわりの物が浮いたり落ちたりする」)。
    /// 別の物を落とすのではなく、画面にある部品そのものを動かす。動きは Core の <see cref="GravityFx.PartMotion"/> (部品ごとに位相・高さ・遅れが違う。毎回同じ動き)。
    ///
    /// - 動かすのは: 盤の設備ブロック・ブロックどうしの橋 (層ごと 1 枚)・工程の帯の名前と台数と速さの数字と状態の札・手持ちの枠の絵・アイテムのボタンの中の絵
    /// - <b>タップの当たり判定は元の位置のまま</b>: 動かすのは見た目だけの部品 (盤のタップは盤の見えない面、手持ち・アイテム・購入はボタンの面が受ける)。
    ///   押すボタンそのもの (購入・手持ちの枠の面・アイテムの面) と、それを子に持つ工程の帯の面は動かさない (spec の「右のパネル 4」は動かさない仮実装)
    /// - 動かす値は整数 px (ドット絵のまま)。傾きだけ 0.01° 刻み。部品どうしは重なってよい
    /// - 他の処理が同じ部品の位置を書き直しても壊れないよう、書いたあとの値を覚えて、変わっていたら新しい元の位置として取り直す。
    ///   位置を書くのは LateUpdate (流れる点など、毎フレーム位置を書く処理のあと)
    /// - 動きを減らす: 部品は動かさない
    /// </summary>
    public sealed partial class LineGame
    {
        private sealed class GvMover
        {
            public RectTransform Rt;
            public GravityPart Part;
            public Vector2 Base, Written;
            public bool Applied, Tilts;
        }

        private readonly List<GvMover> _gvMovers = new List<GvMover>();
        private readonly HashSet<RectTransform> _gvTracked = new HashSet<RectTransform>();
        private GravityFxStage _gvPartStage;
        private double _gvPartT;
        private RectMask2D _gvGridMask;
        private bool _gvLandDone = true;

        /// <summary>毎フレーム (Update): 今の段階と経過秒を覚え、動かす部品を集める。</summary>
        private void GvUpdateParts(GravityFxStage stage, double t, bool reduced)
        {
            _gvPartStage = reduced ? GravityFxStage.None : stage;
            _gvPartT = t;
            if (_gvPartStage == GravityFxStage.None) return;
            GvCollectParts();
        }

        private void GvTrack(RectTransform rt, GravityPartKind kind, int index)
        {
            if (rt == null || !_gvTracked.Add(rt)) return;
            _gvMovers.Add(new GvMover { Rt = rt, Part = new GravityPart(kind, index), Tilts = kind == GravityPartKind.Block });
        }

        private void GvCollectParts()
        {
            foreach (var kv in _pieceViews) if (kv.Value != null) GvTrack(kv.Value.Rect, GravityPartKind.Block, kv.Key);
            GvTrack(_linkLayer, GravityPartKind.Bridge, 0);
            int bi = 0;
            foreach (var v in _blocks.Values)
            {
                GvTrack(v.Name != null ? v.Name.rectTransform : null, GravityPartKind.Text, bi * 4);
                GvTrack(v.Count != null ? v.Count.rectTransform : null, GravityPartKind.Text, bi * 4 + 1);
                GvTrack(v.Rate != null ? v.Rate.rectTransform : null, GravityPartKind.Text, bi * 4 + 2);
                GvTrack(v.ChipFill != null ? v.ChipFill.rectTransform : null, GravityPartKind.Text, bi * 4 + 3); // 状態の札
                bi++;
            }
            for (int i = 0; i < _handSlots.Count; i++)
            {
                var hs = _handSlots[i];
                GvTrack(hs.Edge != null ? hs.Edge.rectTransform : null, GravityPartKind.Slot, i); // 枠の面 (タップを受ける) は動かさず、縁と中身だけ
                GvTrack(hs.Content, GravityPartKind.Slot, i);
            }
            for (int i = 0; i < _itemButtons.Length; i++)
            {
                var v = _itemButtons[i];
                if (v == null || v.Button == null || !v.Button.gameObject.activeSelf) continue;
                GvTrack(v.Edge != null ? v.Edge.rectTransform : null, GravityPartKind.Item, i);
                GvTrack(v.Name != null ? v.Name.rectTransform : null, GravityPartKind.Item, i);
                GvTrack(v.Count != null ? v.Count.rectTransform : null, GravityPartKind.Item, i);
                if (v.Icon != null) GvTrack(v.Icon.rectTransform.parent as RectTransform, GravityPartKind.Item, i);
            }
        }

        /// <summary>
        /// 部品の位置を書く (全部の Update のあと)。段階がなくなったら元の位置へ戻して、集めた部品を手放す。
        /// 盤の面の切り取り (はみ出すゴーストを隠す) は、浮いた設備が切れないよう、動かしているあいだだけ外す。
        /// </summary>
        private void LateUpdate()
        {
            var stage = _gvPartStage;
            bool any = stage != GravityFxStage.None;
            if (_gvGridMask == null && _grid != null) _gvGridMask = _grid.GetComponent<RectMask2D>();
            if (_gvGridMask != null && _gvGridMask.enabled == any) _gvGridMask.enabled = !any;
            if (_gvMovers.Count == 0) return;
            for (int i = _gvMovers.Count - 1; i >= 0; i--)
            {
                var m = _gvMovers[i];
                if (m.Rt == null) { _gvMovers.RemoveAt(i); continue; }
                Vector2 cur = m.Rt.anchoredPosition;
                if (!m.Applied || cur != m.Written) m.Base = cur; // 書いたまま = 元の位置は変わっていない。違えば、ほかの処理が置き直した
                if (!any)
                {
                    if (m.Applied)
                    {
                        m.Rt.anchoredPosition = m.Base;
                        if (m.Tilts) m.Rt.localRotation = Quaternion.identity;
                    }
                    _gvTracked.Remove(m.Rt);
                    _gvMovers.RemoveAt(i);
                    continue;
                }
                GravityFx.PartMotion(m.Part, stage, _gvPartT, out int lift, out double tilt);
                m.Written = m.Base + new Vector2(0, lift);
                m.Rt.anchoredPosition = m.Written;
                if (m.Tilts) m.Rt.localRotation = Quaternion.Euler(0, 0, (float)tilt);
                m.Applied = true;
            }
        }

        /// <summary>ブロックの底から、砂ぼこりの四角 (4px) が左右へ飛ぶ (叩きつけられたとき・来たときの着地)。粒の空きがなければ出ないぶんは出さない。</summary>
        private void GvBlockPuffs(float flash)
        {
            foreach (var m in _gvMovers)
            {
                if (m.Part.Kind != GravityPartKind.Block || m.Rt == null || !TileRect(m.Rt, out var c, out var sz)) continue;
                for (int k = 0; k < GravityFxDefs.LandPuffs; k++)
                {
                    float side = k % 2 == 0 ? -1f : 1f;
                    GvSpawnBit(new Vector2(c.x + side * Random.Range(0f, sz.x * 0.5f), c.y - sz.y * 0.5f + 4f),
                        new Vector2(side * Random.Range(40f, 140f), Random.Range(30f, 90f)), -260f, new Vector2(4f, 4f), 0f, S.SlowRed, 0.5f * flash, Random.Range(0.4f, 0.7f));
                }
            }
        }
    }
}
