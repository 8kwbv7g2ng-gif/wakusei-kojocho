using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 盤まわりの小さな部品 (Issue #296。デザインのモック Tools/design-mock-puzzle-board の「1. 工場画面」)。
    /// - 使えないマス (ゴミ): 灰色の斜線とがれき。赤は使わない (警告ではなく地形なので)
    /// - 出荷パネル: 盤の外にある常設の縦長の枠。盤のマスは使わない。「組立から自動で出る」。ライン停止中は暗くなって 0 になる
    /// 判定は Core (LineAnalysis.Report の ShippedPerMin) のままで、ここは描くだけ。色は ConsoleSkin のものだけ。
    /// </summary>
    public sealed partial class LineGame
    {
        // 出荷パネルの幅と、盤との間のすき間
        private const float ShipW = 144, ShipGap = 12;
        // 斜線のすき間の下限 (px) と太さ、がれきの色の濃さ
        private const float RubbleStepMin = 12, RubbleStripe = 3, RubbleStripeAlpha = 0.35f;
        // 出荷パネルの流れる点の数と、1 周する秒数 (速さは出荷の有無だけで決める。数字に連動させない)
        private const int ShipDotCount = 3;
        private const float ShipDotPeriod = 1.6f;

        // 出荷パネルの部品
        private RectTransform _shipRt;
        private Image _shipEdge, _shipPort;
        private TextMeshProUGUI _shipRate, _shipUnit, _shipTag;
        private readonly Image[] _shipDots = new Image[ShipDotCount];
        private bool _shipRunning;

        // ================= 使えないマス =================

        /// <summary>使えないマスの絵: 斜線の地 + がれき 3 つ。枠 (マスの大きさ) からはみ出る斜線は RectMask2D で切る。</summary>
        private RectTransform BuildRubbleMark(RectTransform parent, float cellSize)
        {
            var box = S.Rect(parent, "Rubble");
            box.gameObject.AddComponent<RectMask2D>();
            float side = cellSize - 4;
            // 斜線は 45 度に回した細い帯を、マスの対角の長さぶん等間隔に並べる
            float step = Mathf.Max(RubbleStepMin, Mathf.Round(side * 0.2f));
            float len = side * 1.5f;
            for (float t = -side * 0.5f; t < side * 1.5f; t += step)
            {
                var bar = S.Image(box, "Hatch", null, Alpha(S.Dim, RubbleStripeAlpha), false);
                bar.raycastTarget = false;
                var rt = bar.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(len, RubbleStripe);
                rt.anchoredPosition = new Vector2(t, -side * 0.5f);
                rt.localRotation = Quaternion.Euler(0, 0, 45);
            }
            // がれき: (左, 上, 幅, 高さ, 回転) をマスの割合で。大きさの違う 3 つを少し傾けて置く
            float[,] blocks = { { 0.16f, 0.52f, 0.34f, 0.24f, -8f }, { 0.50f, 0.34f, 0.26f, 0.30f, 12f }, { 0.52f, 0.66f, 0.22f, 0.18f, -4f } };
            for (int i = 0; i < 3; i++)
            {
                var b = S.Image(box, "Chunk" + i, S.Cut(2), i == 1 ? S.Dim : Alpha(S.Dim, 0.7f));
                b.raycastTarget = false;
                S.Place(b.rectTransform, blocks[i, 0] * side, blocks[i, 1] * side, blocks[i, 2] * side, blocks[i, 3] * side);
                b.rectTransform.localRotation = Quaternion.Euler(0, 0, blocks[i, 4]);
            }
            return box;
        }

        // ================= 出荷パネル =================

        /// <summary>盤の右 (工程の帯の左) に出荷パネルを置く。</summary>
        private void BuildShipPanel(Transform parent)
        {
            var edge = S.Image(parent, "Ship", S.Cut(12), S.Dim);
            edge.raycastTarget = false;
            _shipEdge = edge;
            _shipRt = edge.rectTransform;
            _shipRt.anchorMin = new Vector2(1, 0);
            _shipRt.anchorMax = new Vector2(1, 1);
            _shipRt.pivot = new Vector2(1, 0.5f);
            _shipRt.offsetMin = new Vector2(-(BandW + 20 + ShipW), BoardReserve);
            _shipRt.offsetMax = new Vector2(-(BandW + 20), 0);
            var fill = S.Image(_shipRt, "Fill", S.Cut(12), S.Cell);
            fill.raycastTarget = false;
            S.Stretch(fill.rectTransform, 2, 2, 2, 2);

            var title = L(_shipRt, "Title", "出荷", 36, S.Teal, TextAlignmentOptions.Center, false);
            S.Place(title.rectTransform, 0, 12, ShipW, 48);
            var tag = S.Image(_shipRt, "Tag", S.Cut(6), S.WaitFill);
            tag.raycastTarget = false;
            S.Place(tag.rectTransform, 24, 68, ShipW - 48, 36);
            _shipTag = L(tag.transform, "TagText", "常設", 24, S.Dim, TextAlignmentOptions.Center, false);
            S.Stretch(_shipTag.rectTransform);

            // 出荷ポート: 四角い口。点がここへ落ちていく
            _shipPort = S.Image(_shipRt, "Port", S.Cut(8), S.WaitFill);
            _shipPort.raycastTarget = false;
            S.Place(_shipPort.rectTransform, (ShipW - 72) / 2, 140, 72, 72);
            for (int i = 0; i < ShipDotCount; i++)
            {
                var d = S.Image(_shipRt, "Dot" + i, S.Cut(2), S.Teal);
                d.raycastTarget = false;
                S.Place(d.rectTransform, (ShipW - 12) / 2, 116, 12, 12);
                _shipDots[i] = d;
            }

            _shipRate = L(_shipRt, "Rate", "0", 36, S.Dim, TextAlignmentOptions.Center, false);
            S.Place(_shipRate.rectTransform, 0, 228, ShipW, 48);
            _shipUnit = L(_shipRt, "Unit", "/分", 24, S.Dim, TextAlignmentOptions.Center, false);
            S.Place(_shipUnit.rectTransform, 0, 276, ShipW, 36);
            var note = L(_shipRt, "Note", "組立から\n自動で出る", 24, S.Dim, TextAlignmentOptions.Center, false);
            S.Place(note.rectTransform, 0, 328, ShipW, 72);
        }

        /// <summary>出荷の速さ (出荷品/分) を出す。止まっているとき (0 以下) は暗くして 0 にする。</summary>
        private void RefreshShipPanel(double perMin)
        {
            if (_shipRt == null) return;
            _shipRunning = perMin > 0;
            var c = _shipRunning ? S.Teal : S.Dim;
            _shipEdge.color = _shipRunning ? S.Teal : S.Dim;
            _shipRate.text = _shipRunning ? Num(perMin) : "0";
            _shipRate.color = c;
            _shipUnit.color = c;
            _shipPort.color = _shipRunning ? S.TealFill : S.WaitFill;
            foreach (var d in _shipDots) d.color = _shipRunning ? S.Teal : Alpha(S.Dim, 0);
        }

        /// <summary>出荷パネルの点: 動いているとき、上から口へ落ちる。動きを減らす設定のときは動かさず、口の上に置く。</summary>
        private void AnimateShipPanel(float time)
        {
            if (_shipRt == null || !_shipRunning) return;
            for (int i = 0; i < ShipDotCount; i++)
            {
                float k = MotionPrefs.Reduced ? 0.5f : (time / ShipDotPeriod + i / (float)ShipDotCount) % 1f;
                // 口 (y=140) の手前まで落ちて消える
                float y = Mathf.Lerp(116f, 160f, k);
                _shipDots[i].rectTransform.anchoredPosition = new Vector2((ShipW - 12) / 2, -y);
                _shipDots[i].color = Alpha(S.Teal, MotionPrefs.Reduced ? 1f : 1f - k * k);
            }
        }
    }
}
