using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>発電機のパネルの数値 (Issue #237・#250。モック Tools/design-mock-blackout の GAME・buildUI。数値は仮)。</summary>
    internal static class BlackoutGenDefs
    {
        // ---- 置き場所 (右の列。工程の帯と手持ちをふさぐ。決めてほしいこと 3) ----
        public const float PanelW = 520f, PanelH = 712f, PanelTop = 244f;
        // ---- ダイヤル (パネルの左上から) ----
        public const float CenterX = 260f, CenterY = 336f, Radius = 140f;
        /// <summary>ハンドルの当たり: 円の外側にこれだけ広く取る (親指で隠れても、少しずれても回せる)。</summary>
        public const float HitMargin = 56f, HitW = 480f;
        /// <summary>ハンドルが回る円の中心に近すぎる (これより内側の) 指の動きは数えない (角度が不安定になる)。</summary>
        public const float MinRadius = 56f;
        public const float KnobSize = 64f, ArmWidth = 14f, HubSize = 48f;
        public const int Ticks = 36;
        public const float TickRadiusPlus = 22f, TickW = 8f, TickH = 20f;
        // ---- 周の印・充電の棒 ----
        public const int PipsMax = 8;
        public const float PipSize = 28f, PipGap = 8f, PipsTop = 546f;
        public const float BarX = 24f, BarY = 632f, BarW = 472f, BarH = 24f;
        // ---- 手ざわり ----
        /// <summary>この角度 (30°) 回すごとに「カチッ」。</summary>
        public const float ClickAngle = Mathf.PI / 6f;
        /// <summary>増える割合の表示をなめらかにする寄せ方 (モックの 0.12)。</summary>
        public const float RateSmooth = 0.12f;
        public const float PulseScale = 1.08f, PulsePerSecond = 2f;
    }

    /// <summary>
    /// 停電のミニゲーム「発電機のクランク」(Issue #250。#237 に統合)。ハンドルを円をえがくようになぞって回すと電気がたまる。
    ///
    /// - 画面は入力と表示だけ。角度から周数への換算・向きの決め方・飛んだ動きの無視・止めたときの逃げ・満タン判定は Core
    ///   (<see cref="BlackoutCrank"/>・LineSpecial.BlackoutTurn / BlackoutLeak)
    /// - 1 本指 (マウスも同じ)。最初に触った指だけを見て、ほかの指は無視する
    /// - 入場の 1.3 秒 (ブツッ) のあいだはパネルは見えるが反応しない
    /// - 1 周ごとに「ピッピ」と <see cref="Haptics.Buzz"/>、30° ごとに「カチッ」、回している間は速さで高さが変わる唸り
    /// - 色: 赤は警告だけ (縁・停電中の表示・逃げている)、ティールは情報・充電、オレンジは押すもの (ハンドルだけ)。金は使わない
    /// </summary>
    public sealed partial class LineGame
    {
        private RectTransform _boGen, _boHub, _boArm, _boKnob;
        private Image _boKnobBody;
        private readonly Image[] _boTicks = new Image[BlackoutGenDefs.Ticks];
        private readonly Image[] _boPipBg = new Image[BlackoutGenDefs.PipsMax];
        private readonly Image[] _boPipFill = new Image[BlackoutGenDefs.PipsMax];
        private readonly TextMeshProUGUI[] _boChev = new TextMeshProUGUI[3];
        private Image _boBarFill;
        private TextMeshProUGUI _boPct, _boTime, _boLaps, _boState;

        private readonly BlackoutCrank _boCrank = new BlackoutCrank();
        private int _boPointer = int.MinValue;
        private float _boLastMoveAt, _boClickAcc, _boHandAngle, _boRate, _boPrevCharge;
        private int _boLapIdx, _boPipsShown = -1;
        private bool _boGenVisible, _boLive;

        // ================= 作る =================

        private void BuildBlackoutGen()
        {
            var panel = S.Panel(_root, "BlackoutGen", S.Bg, S.SlowRed, 12);
            _boGen = panel.rectTransform;
            _boGen.anchorMin = _boGen.anchorMax = _boGen.pivot = new Vector2(1, 1);
            _boGen.sizeDelta = new Vector2(BlackoutGenDefs.PanelW, BlackoutGenDefs.PanelH);
            var edge = S.Image(_boGen, "Edge3", S.CutRing(12, 3), S.SlowRed);
            S.Stretch(edge.rectTransform);
            var t = _boGen;

            var head = L(t, "Head", "▲ 停電中", 24, S.SlowRed);
            S.Place(head.rectTransform, 24, 16, 260, 28);
            var title = L(t, "Title", "予備の発電機", 36, S.Text);
            S.Place(title.rectTransform, 24, 48, 330, 44);
            S.Fit(title, 24);
            _boPct = L(t, "Pct", "0%", 60, S.Teal, TextAlignmentOptions.Right);
            S.Place(_boPct.rectTransform, 300, 12, 196, 70);
            _boTime = L(t, "Time", "", 24, S.Sub, TextAlignmentOptions.Right);
            S.Place(_boTime.rectTransform, 300, 80, 196, 28);
            var help = L(t, "Help", "ハンドルを回して、電気をためる", 24, S.Sub);
            S.Place(help.rectTransform, 24, 104, 452, 30);
            S.Fit(help, 18);

            // ---- ダイヤル: 中心から置く (左上から (260, 336))。ここがハンドル盤の当たりにもなる ----
            float r = BlackoutGenDefs.Radius;
            var hub = S.Image(t, "Dial", null, new Color(0, 0, 0, 0), false);
            _boHub = hub.rectTransform;
            _boHub.anchorMin = _boHub.anchorMax = new Vector2(0, 1);
            _boHub.pivot = new Vector2(0.5f, 0.5f);
            _boHub.anchoredPosition = new Vector2(BlackoutGenDefs.CenterX, -BlackoutGenDefs.CenterY);
            _boHub.sizeDelta = new Vector2(BlackoutGenDefs.HitW, 2 * r + 2 * BlackoutGenDefs.HitMargin);
            hub.raycastTarget = true; // タップを受けるのはこの盤だけ
            var relay = hub.gameObject.AddComponent<BlackoutCrankRelay>();
            relay.Down = OnBoDown;
            relay.Drag = OnBoDrag;
            relay.Up = OnBoUp;

            var well = S.Image(_boHub, "Well", S.Disc(), S.Well, false);
            BoCenter(well.rectTransform, 0, 0, 2 * r + 72, 2 * r + 72);
            var wellRing = S.Image(_boHub, "WellRing", S.Circle(256, 3), S.Line, false);
            BoCenter(wellRing.rectTransform, 0, 0, 2 * r + 72, 2 * r + 72);
            var orbit = S.Image(_boHub, "Orbit", S.Circle(256, 3, 36), S.Line, false);
            BoCenter(orbit.rectTransform, 0, 0, 2 * r, 2 * r);
            // 外周の目盛り 36 本: 今の 1 周の進み (ティール)
            for (int i = 0; i < BlackoutGenDefs.Ticks; i++)
            {
                float a = i / (float)BlackoutGenDefs.Ticks * Mathf.PI * 2f;
                var tick = S.Image(_boHub, "Tick", null, S.EmptyDash, false);
                BoCenter(tick.rectTransform, Mathf.Sin(a) * (r + BlackoutGenDefs.TickRadiusPlus), Mathf.Cos(a) * (r + BlackoutGenDefs.TickRadiusPlus), BlackoutGenDefs.TickW, BlackoutGenDefs.TickH);
                tick.rectTransform.localRotation = Quaternion.Euler(0, 0, -i * 10f);
                _boTicks[i] = tick;
            }
            // 進む向きの印 (≫)
            for (int k = 0; k < _boChev.Length; k++)
            {
                _boChev[k] = L(_boHub, "Chev" + k, "≫", 24, S.Dim, TextAlignmentOptions.Center);
                BoCenter(_boChev[k].rectTransform, 0, 0, 24, 24);
                _boChev[k].raycastTarget = false;
            }
            // 腕 (中心からハンドルへ) と軸
            var arm = S.Image(_boHub, "Arm", null, S.MachineIron, false);
            _boArm = arm.rectTransform;
            _boArm.anchorMin = _boArm.anchorMax = new Vector2(0.5f, 0.5f);
            _boArm.pivot = new Vector2(0.5f, 0f); // 軸を中心に回す
            _boArm.anchoredPosition = Vector2.zero;
            _boArm.sizeDelta = new Vector2(BlackoutGenDefs.ArmWidth, r);
            var axle = S.Image(_boHub, "Axle", S.Disc(), S.MachineIron, false);
            BoCenter(axle.rectTransform, 0, 0, BlackoutGenDefs.HubSize, BlackoutGenDefs.HubSize);
            var axleDot = S.Image(axle.transform, "Dot", S.Disc(), S.MachineInk, false);
            BoCenter(axleDot.rectTransform, 0, 0, 24, 24);
            // ハンドル (オレンジ = 押すもの。ここだけ)
            _boKnobBody = S.Image(_boHub, "Knob", S.Cut(12), S.Orange);
            _boKnob = _boKnobBody.rectTransform;
            BoCenter(_boKnob, 0, r, BlackoutGenDefs.KnobSize, BlackoutGenDefs.KnobSize);
            var knobEdge = S.Image(_boKnob, "Edge", S.CutRing(12, 3), S.MachineInk);
            S.Stretch(knobEdge.rectTransform);
            var knobDot = S.Image(_boKnob, "Dot", null, S.MachineInk, false);
            BoCenter(knobDot.rectTransform, 0, 0, 24, 24);

            // ---- 周の印 (目標 n 周。満たした周はティール、今の周は下から満ちる) と充電の棒 ----
            for (int i = 0; i < BlackoutGenDefs.PipsMax; i++)
            {
                var bg = S.Image(t, "Pip", S.Cut(4), S.Well);
                bg.gameObject.SetActive(false);
                var fill = S.Image(bg.transform, "Fill", null, S.Teal, false);
                var frt = fill.rectTransform;
                frt.anchorMin = new Vector2(0, 0);
                frt.anchorMax = new Vector2(1, 0);
                frt.pivot = new Vector2(0.5f, 0);
                frt.offsetMin = frt.offsetMax = Vector2.zero;
                frt.sizeDelta = new Vector2(0, 0);
                _boPipBg[i] = bg;
                _boPipFill[i] = fill;
            }
            var chargeLabel = L(t, "ChargeLabel", "電気", 24, S.Sub);
            S.Place(chargeLabel.rectTransform, 24, 596, 100, 30);
            _boLaps = L(t, "Laps", "", 24, S.Sub, TextAlignmentOptions.Right);
            S.Place(_boLaps.rectTransform, 124, 596, 372, 30);
            S.Fit(_boLaps, 18);
            var track = S.Image(t, "BarTrack", S.Cut(4), S.WaitFill);
            S.Place(track.rectTransform, BlackoutGenDefs.BarX, BlackoutGenDefs.BarY, BlackoutGenDefs.BarW, BlackoutGenDefs.BarH);
            _boBarFill = S.Image(track.transform, "Fill", S.Cut(4), S.Teal);
            var brt = _boBarFill.rectTransform;
            brt.anchorMin = new Vector2(0, 0);
            brt.anchorMax = new Vector2(0, 1);
            brt.pivot = new Vector2(0, 0.5f);
            brt.offsetMin = brt.offsetMax = Vector2.zero;
            brt.sizeDelta = new Vector2(0, 0);
            _boState = L(t, "State", "", 24, S.Text);
            S.Place(_boState.rectTransform, 24, 666, 472, 32);
            S.Fit(_boState, 18);

            _boGen.gameObject.SetActive(false);
        }

        /// <summary>中心 (0, 0) から (x, y: 上が正) に w×h で置く。</summary>
        private static void BoCenter(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        // ================= 入力 =================

        /// <summary>指の位置 (画面) → ダイヤルの中心から見た角度 (真上が 0・時計回りが正) と距離。</summary>
        private bool BoDial(PointerEventData e, out float angle, out float radius)
        {
            angle = radius = 0f;
            if (_boHub == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(_boHub, e.position, e.pressEventCamera, out var lp)) return false;
            angle = Mathf.Atan2(lp.x, lp.y);
            radius = lp.magnitude;
            return true;
        }

        private void OnBoDown(PointerEventData e)
        {
            if (!_boLive || _boPointer != int.MinValue || !BoDial(e, out float ang, out _)) return; // 1 本指だけ
            _boPointer = e.pointerId;
            _boCrank.Begin(ang);
            _boLastMoveAt = Time.unscaledTime;
            _boClickAcc = 0f;
            _boHandAngle = ang;
            if (_audio != null) _audio.SetBlackoutHum(0f);
        }

        private void OnBoDrag(PointerEventData e)
        {
            if (!_boLive || e.pointerId != _boPointer || !BoDial(e, out float ang, out float r)) return;
            if (r < BlackoutGenDefs.MinRadius) return; // 中心に近すぎる動きは数えない
            float now = Time.unscaledTime;
            double counted = _boCrank.Move(ang, now - _boLastMoveAt);
            _boLastMoveAt = now;
            _boHandAngle = ang;
            if (Math.Abs(counted) > 1e-9)
            {
                bool done = LineSpecial.BlackoutTurn(_s, counted); // 周数への換算・逆回し・満タンは Core
                BoLapSound();
                _boClickAcc += Mathf.Abs((float)counted);
                for (int n = 0; _boClickAcc >= BlackoutGenDefs.ClickAngle && n < 2; n++)
                {
                    _boClickAcc -= BlackoutGenDefs.ClickAngle;
                    if (_audio != null) _audio.PlayBlackoutClick((float)_boCrank.Speed);
                }
                if (done) Save();
            }
            if (_audio != null) _audio.SetBlackoutHum((float)_boCrank.Speed);
        }

        private void OnBoUp(PointerEventData e)
        {
            if (e.pointerId != _boPointer) return;
            _boPointer = int.MinValue;
            _boCrank.End();
            if (_audio != null) _audio.StopBlackoutHum();
        }

        /// <summary>1 周ふえたら「ピッピ」と震える (減ったときは鳴らさない)。</summary>
        private void BoLapSound()
        {
            int li = LineSpecial.BlackoutLapIndex(_s);
            if (li > _boLapIdx) { Sound(Sfx.BoLap); Haptics.Buzz(); }
            _boLapIdx = li;
        }

        // ================= 毎フレーム =================

        /// <summary>UpdateBlackoutFx から。show = 効いている (札を閉じたあと)。real = 実時間、gameDt = ゲームの時間 (止まっている間は 0)。</summary>
        private void UpdateBlackoutGen(bool show, float real, float gameDt)
        {
            if (_boGen == null)
            {
                if (_root == null) return;
                BuildBlackoutGen();
            }
            if (!show)
            {
                if (_boGenVisible)
                {
                    _boGenVisible = false;
                    _boGen.gameObject.SetActive(false);
                    _boLive = false;
                    _boPointer = int.MinValue;
                    _boCrank.End();
                    if (_audio != null) _audio.StopBlackoutHum();
                }
                return;
            }
            var def = LineSpecial.Find("blackout");
            float t = Mathf.Max(0f, (float)(LineSpecial.ActiveOf(_s, def) - _s.SpecialLeft));
            bool live = t >= BlackoutFxDefs.Entrance; // ブツッのあいだは見えるが反応しない
            if (!_boGenVisible)
            {
                _boGenVisible = true;
                _boGen.gameObject.SetActive(true);
                _boGen.SetAsLastSibling();
                if (_boTone2 != null) _boTone2.transform.SetAsLastSibling();
                _boCrank.End();
                _boPointer = int.MinValue;
                _boLapIdx = LineSpecial.BlackoutLapIndex(_s);
                _boPrevCharge = (float)_s.SpecialScore;
                _boRate = 0f;
                _boPipsShown = -1;
                _boHandAngle = (float)(_s.SpecialScore * LineSpecial.BlackoutLapsOf(_s) % 1.0) * Mathf.PI * 2f;
            }
            if (live && !_boLive) { _boLive = true; Say("発電機のハンドルをなぞって回す。止めると電気が逃げる"); }
            else if (!live) _boLive = false;
            LayoutBoGen();

            _boCrank.Tick(real);
            if (_boLive && gameDt > 0f)
            {
                LineSpecial.BlackoutLeak(_s, gameDt, _boCrank.Speed); // 手を止める (回す速さが 0.8 ラジアン/秒より遅い) と毎秒 3% 逃げる
                if (_boPointer != int.MinValue && _audio != null) _audio.SetBlackoutHum((float)_boCrank.Speed);
            }
            if (_boPointer == int.MinValue && _audio != null) _audio.StopBlackoutHum();
            if (!LineSpecial.IsActive(_s, "blackout")) return; // 満タンで復旧した
            RefreshBoGen(real, def);
        }

        /// <summary>右の列に置く (畳んだ帯なら幅が変わる)。画面が低いときは、上の右を基点に縮める (内容がはみ出さないように)。</summary>
        private void LayoutBoGen()
        {
            _boGen.anchoredPosition = new Vector2(-ChainR, -BlackoutGenDefs.PanelTop);
            float rootH = _root is RectTransform rootRt ? rootRt.rect.height : 1080f;
            float avail = rootH - BlackoutGenDefs.PanelTop - BlockBottom;
            float k = avail > 1f ? Mathf.Min(1f, avail / BlackoutGenDefs.PanelH) : 1f;
            _boGen.localScale = new Vector3(k, k, 1f);
        }

        /// <summary>パネルの表示を、いまの電気に合わせる (モックの gameView)。</summary>
        private void RefreshBoGen(float real, LineSpecialDef def)
        {
            float laps = (float)LineSpecial.BlackoutLapsOf(_s);
            float c = Mathf.Clamp01((float)_s.SpecialScore);
            bool reduced = MotionPrefs.Reduced;
            _boRate = Mathf.Lerp(_boRate, (c - _boPrevCharge) / Mathf.Max(real, 0.001f), BlackoutGenDefs.RateSmooth);
            _boPrevCharge = c;

            _boPct.text = Mathf.RoundToInt(c * 100f) + "%";
            _boTime.text = $"のこり {ShopClock(Math.Max(0, _s.SpecialLeft))}";
            _boBarFill.rectTransform.sizeDelta = new Vector2(BlackoutGenDefs.BarW * c, 0);
            string total = Mathf.Abs(laps - Mathf.Round(laps)) < 0.001f ? $"{laps:0}" : $"{laps:0.0}";
            _boLaps.text = c >= 1f ? "満タン" : $"あと {Mathf.Max(0f, (1f - c) * laps):0.0} 周（全 {total} 周）";

            // 外周の目盛り: 今の 1 周の進み
            float lp = c >= 1f ? 1f : (c * laps) % 1f;
            int on = Mathf.FloorToInt(lp * BlackoutGenDefs.Ticks + 1e-6f);
            for (int i = 0; i < _boTicks.Length; i++) _boTicks[i].color = i < on ? S.Teal : S.EmptyDash;

            // 周の印
            int n = Mathf.Min(BlackoutGenDefs.PipsMax, Mathf.CeilToInt(laps - 1e-6f));
            if (n != _boPipsShown)
            {
                _boPipsShown = n;
                float w = BlackoutGenDefs.PipSize, gap = BlackoutGenDefs.PipGap;
                float x0 = (BlackoutGenDefs.PanelW - (n * (w + gap) - gap)) / 2f;
                for (int i = 0; i < _boPipBg.Length; i++)
                {
                    bool use = i < n;
                    _boPipBg[i].gameObject.SetActive(use);
                    if (use) S.Place(_boPipBg[i].rectTransform, x0 + i * (w + gap), BlackoutGenDefs.PipsTop, w, w);
                }
            }
            float done = c * laps;
            for (int i = 0; i < n; i++) _boPipFill[i].rectTransform.sizeDelta = new Vector2(0, Mathf.Round(BlackoutGenDefs.PipSize * Mathf.Clamp01(done - i)));

            // ハンドルと腕 (真上が 0・時計回り)。指で回している間は指の角度
            float a = _boHandAngle;
            float r = BlackoutGenDefs.Radius;
            bool dragging = _boPointer != int.MinValue;
            float pulse = !dragging && c < 1f && !reduced ? (Mathf.FloorToInt(Time.unscaledTime * BlackoutGenDefs.PulsePerSecond) % 2 == 1 ? BlackoutGenDefs.PulseScale : 1f) : 1f;
            _boKnob.anchoredPosition = new Vector2(Mathf.Sin(a) * r, Mathf.Cos(a) * r);
            _boKnob.localScale = new Vector3(pulse, pulse, 1f);
            _boArm.localRotation = Quaternion.Euler(0, 0, -a * Mathf.Rad2Deg);
            int dir = _boCrank.Direction != 0 ? _boCrank.Direction : 1;
            for (int k = 0; k < _boChev.Length; k++)
            {
                float aa = a + dir * (0.62f + 0.34f * k);
                _boChev[k].rectTransform.anchoredPosition = new Vector2(Mathf.Sin(aa) * r, Mathf.Cos(aa) * r);
                _boChev[k].rectTransform.localRotation = Quaternion.Euler(0, 0, -(aa * Mathf.Rad2Deg) + (dir < 0 ? 180f : 0f));
                float alpha = c >= 1f ? 0f : dragging ? 0.28f : 0.85f - k * 0.22f;
                _boChev[k].color = Alpha(S.Dim, alpha);
            }

            // 状態の文
            bool idle = _boCrank.Idle;
            string text;
            Color col;
            if (c >= 1f) { text = "電気がたまった！"; col = S.Teal; }
            else if (idle && c > 0f) { text = $"電気が逃げている　−{Mathf.RoundToInt((float)LineSpecial.BlackoutLeakPerSecond * 100f)}%/秒"; col = S.SlowRed; }
            else if (idle) { text = "ハンドルをなぞって回す"; col = S.Orange; }
            else { text = $"発電中　+{Mathf.Max(0, Mathf.RoundToInt(_boRate * 100f))}%/秒"; col = S.Teal; }
            if (_boState.text != text) _boState.text = text;
            _boState.color = col;
        }
    }

    /// <summary>発電機のハンドル盤の指の動き (押した・動いた・離した。位置は eventData に入っている)。</summary>
    internal sealed class BlackoutCrankRelay : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public Action<PointerEventData> Down, Drag, Up;

        public void OnPointerDown(PointerEventData eventData) => Down?.Invoke(eventData);
        public void OnDrag(PointerEventData eventData) => Drag?.Invoke(eventData);
        public void OnPointerUp(PointerEventData eventData) => Up?.Invoke(eventData);
    }
}
