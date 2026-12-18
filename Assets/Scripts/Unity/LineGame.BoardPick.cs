using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 置く・動かす・回す・マージする操作と、手持ちの欄 (Issue #290)。ルール (置けるか・マージできるか・売値) はすべて Core にあり、ここは入力を渡すだけ。
    /// 操作の入り方は **仮** (Issue の「未定（案つき）」の案のとおり。決まったら docs/shared-decisions.md が先):
    /// - 手持ちのカード / 盤の設備を**タップか長押し**で選ぶ → 置きたい場所をタップ (ゴーストが動く) → もう一度同じ場所をタップか「置く」ボタンで置く。
    ///   長押し (Issue #342。0.4 秒・仮) は、選んでいる最中でも「その設備を選ぶ」だけにする (タップなら起きるマージの開始・置く場所の指定にならない)。
    ///   タップ・長押し・右クリックの振り分けは Core の LineBoardPress、指の判定は LinePressGesture (どちらもテストあり)
    ///   PC はマウスに合わせてゴーストが動き、クリックで置く。ゴーストは指の下ではなくタップした場所に出す (指を離すと隠れないため。指からのずらしは入れていない)
    /// - 選びをやめる: 選んでいる設備 (カード) をもう一度**タップ** / 「やめる」ボタン / PC は **Esc**。長押しの途中のキャンセルは、指をずらす・盤やカードの外へ出す・ほかの指を触れる・Esc
    /// - 回す: 「回す」ボタン・R キー (Shift で逆回り)・ホイール・右クリック (何も選んでいないときの右クリックは、設備・カードを選ぶ)。回してもゴーストの中心のマスは動かない
    /// - 盤の設備を選んでいるときに、マージできる別の設備 (同じ工程・同じ形。「＋」の印) をタップすると、その2台のマージの確認が出る
    /// - 盤の設備を選んでいるあいだは「動かす」「手持ちへ」「売る」。Lv5 以上は「強化」(同じ工程の設備を素材にする。確認が出る)
    /// </summary>
    public sealed partial class LineGame
    {
        private enum PickKind { None, Hand, Piece }

        private PickKind _pickKind;
        // 手持ちの番号 (Hand) / 盤の設備の番号 (Piece)
        private int _pickId;
        private int _pickRot, _ghostX, _ghostY;
        // 「売る」を1回押した (もう1回で売る)。0 = 押していない
        private int _sellArm;
        // マージの確認が出ているとき、低いほうの設備の Lv (確認パネルの2つ目の絵)
        private int _mergeLoTier;

        private RectTransform _actionRt;
        private TextMeshProUGUI _actInfo;
        private Button _actPlace, _actRotate, _actUpgrade, _actStock, _actSell, _actCancel;

        private sealed class HandSlot
        {
            public Image Edge;
            public RectTransform Content;
            public string Sig = "";
        }

        private readonly List<HandSlot> _handSlots = new List<HandSlot>();
        private TextMeshProUGUI _handTitle, _handHint;
        /// <summary>手持ちの欄 (最初の案内の「置く」で光らせる。Issue #294)。</summary>
        private RectTransform _handPanel;

        // ================= 作る =================

        /// <summary>手持ちの欄 (右の列の下)。買った設備の置き待ち。カードをタップすると、盤に置く操作が始まる。</summary>
        private void BuildHand(RectTransform col)
        {
            var p = S.Panel(col, "Hand", ColFill, S.Line, 12);
            var rt = p.rectTransform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.offsetMin = new Vector2(0, 6);
            rt.offsetMax = new Vector2(0, HandH - 6);
            _handPanel = rt;
            _handTitle = L(p.transform, "Title", "手持ち", 26, S.Text);
            S.Place(_handTitle.rectTransform, 16, 8, 220, 34);
            S.Fit(_handTitle, 13);
            _handHint = L(p.transform, "Hint", "", 20, S.Sub, TextAlignmentOptions.Right);
            S.Place(_handHint.rectTransform, 236, 10, BandW - 252, 30);
            S.Fit(_handHint, 12);

            float w = (BandW - 32 - 2 * 10) / LineDefs.HandCap, h = HandH - 12 - 52;
            for (int i = 0; i < LineDefs.HandCap; i++)
            {
                var slot = new HandSlot();
                var bg = S.Image(p.transform, "Slot" + i, S.Cut(8), S.Cell);
                bg.raycastTarget = true;
                S.Place(bg.rectTransform, 16 + i * (w + 10), 52, w, h);
                // タップ・長押し・右クリックを分けて受ける (Issue #342。Button の onClick は使わない: 長押しのあとの「離す」でタップにならないようにするため)
                int idx = i;
                var relay = bg.gameObject.AddComponent<PressRelay>();
                relay.Began = _ => _s != null && idx < _s.Hand.Count; // 空き枠は長押しにならない
                relay.Tapped = _ => OnHandPress(idx, LinePressKind.Tap);
                relay.LongPressed = _ => { EndHandRing(idx); Haptics.Buzz(); OnHandPress(idx, LinePressKind.LongPress); };
                relay.RightClicked = _ => OnHandPress(idx, LinePressKind.RightClick);
                relay.Holding = pr => HandRing(idx, pr);
                relay.HoldEnded = () => EndHandRing(idx);
                slot.Edge = S.Image(bg.transform, "Edge", S.CutRing(8, 2), S.Line);
                S.Stretch(slot.Edge.rectTransform);
                slot.Content = S.Rect(bg.transform, "Content");
                S.Stretch(slot.Content);
                _handSlots.Add(slot);
            }
        }

        /// <summary>操作の帯 (設備を選んでいるあいだ、下のひとことの代わりに出る)。</summary>
        private void BuildActionBar()
        {
            var rt = ChainBottom("ActionBar", ActionH, SideX);
            _actionRt = rt;
            var p = S.Panel(rt, "Panel", RailFill, S.Teal, 10);
            S.Stretch(p.rectTransform);
            _actInfo = L(rt, "Info", "", 24, S.Text);
            _actInfo.rectTransform.anchorMin = Vector2.zero;
            _actInfo.rectTransform.anchorMax = Vector2.one;
            _actInfo.rectTransform.offsetMin = new Vector2(20, 8);
            _actInfo.rectTransform.offsetMax = new Vector2(-600, -8); // 右はボタン (RefreshAction が並べ直す)
            _actInfo.textWrappingMode = TextWrappingModes.Normal;
            S.Fit(_actInfo, 15);
            _actPlace = ActionButton(rt, "ActPlace", "置く", S.ButtonKind.Primary, 28, ConfirmPick);
            _actRotate = ActionButton(rt, "ActRotate", "回す", S.ButtonKind.Normal, 26, () => RotatePick(1));
            _actUpgrade = ActionButton(rt, "ActUpgrade", "強化", S.ButtonKind.Normal, 26, StartUpgrade);
            _actStock = ActionButton(rt, "ActStock", "手持ちへ", S.ButtonKind.Chip, 24, StockPick);
            _actSell = ActionButton(rt, "ActSell", "売る", S.ButtonKind.Chip, 24, SellPick);
            _actCancel = ActionButton(rt, "ActCancel", "やめる", S.ButtonKind.Chip, 24, ClearSelection);
            _actionRt.gameObject.SetActive(false);
        }

        private Button ActionButton(RectTransform parent, string name, string label, S.ButtonKind kind, float size, UnityEngine.Events.UnityAction onClick)
        {
            var b = S.Button(parent, name, label, kind, size, onClick, _font);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0.5f);
            return b;
        }

        // ================= 選ぶ =================

        /// <summary>手持ちの i 番目を選ぶ: ゴーストを「おすすめの場所」(前の工程に接する場所を先に。LineAdjacency.FirstPlacementFor) に出す。</summary>
        private void PickHand(int i)
        {
            if (_s == null || i < 0 || i >= _s.Hand.Count) return;
            ClearSelectionQuiet();
            var eq = _s.Hand[i];
            _pickKind = PickKind.Hand;
            _pickId = i;
            _pickRot = 0;
            _ghostX = _ghostY = 0;
            if (LineAdjacency.FirstPlacementFor(_s, eq.Shape, eq.Kind, out var at))
            {
                _ghostX = at.X; _ghostY = at.Y; _pickRot = at.Rotation;
            }
            Sound(Sfx.Click);
            Say($"Lv{eq.Tier} の{StageName(StageOfKind(eq.Kind))} ({LineShapes.Name(eq.Shape)}) を置く場所をタップ。ティールの所に置ける");
            Refresh();
        }

        /// <summary>盤の設備を選ぶ (動かす・回す・手持ちへ・売る・強化。マージの相手を選ぶ)。ゴーストは今の位置から始まる。</summary>
        private void SelectPiece(int id)
        {
            var p = _s.Board.Find(id);
            if (p == null) return;
            ClearSelectionQuiet();
            _selStage = StageOfKind(p.Equipment.Kind);
            _sel.Add(id);
            _pickKind = PickKind.Piece;
            _pickId = id;
            _pickRot = p.Rotation;
            _ghostX = p.X;
            _ghostY = p.Y;
            Sound(Sfx.Click);
            Say(PieceSummary(p));
            Refresh();
        }

        /// <summary>手持ちの i 番目のカードを押した (タップ・長押し・右クリック。どうするかは Core の LineBoardPress.OnHandCard)。</summary>
        private void OnHandPress(int i, LinePressKind kind)
        {
            if (_s == null) return;
            if (i >= _s.Hand.Count)
            {
                if (kind != LinePressKind.Tap) return; // 空き枠は長押しにならない。右クリックも何もしない
                Sound(Sfx.Click);
                Say("手持ちは空き。ショップで買った設備や、盤から外した設備がここに入る");
                Refresh();
                return;
            }
            bool picked = _pickKind == PickKind.Hand && _pickId == i;
            switch (LineBoardPress.OnHandCard(kind, PickKindCore(), picked))
            {
                case LineBoardPressAction.Select: PickHand(i); break;
                case LineBoardPressAction.ClearSelection: ClearSelection(); break;
                case LineBoardPressAction.Rotate: RotatePick(1); break;
            }
        }

        /// <summary>Core の選びの種類 (LinePickKind)。Unity 側の PickKind と同じ意味。</summary>
        private LinePickKind PickKindCore() => _pickKind == PickKind.Hand ? LinePickKind.Hand : _pickKind == PickKind.Piece ? LinePickKind.Piece : LinePickKind.None;

        /// <summary>手持ちのカードを押している途中の枠: 選んだときと同じティールの太い枠へ、長押しが決まるまでに染めていく (仮)。</summary>
        private void HandRing(int i, float progress)
        {
            if (i < 0 || i >= _handSlots.Count) return;
            var slot = _handSlots[i];
            if (progress <= 0f) return; // 押してすぐ (タップの長さ) は変えない
            var from = _s != null && i < _s.Hand.Count ? S.TealDeep : S.Line;
            slot.Edge.color = MotionPrefs.Reduced ? S.Teal : Color.Lerp(from, S.Teal, progress);
            slot.Edge.sprite = S.CutRing(8, 4);
        }

        /// <summary>押している途中の枠を、今の状態 (選んでいれば選択中の枠) に戻す。</summary>
        private void EndHandRing(int i)
        {
            if (_s != null && _handSlots.Count > 0) RefreshHand();
        }

        /// <summary>選んでいる設備の形と種類 (手持ち・盤のどちらでも)。</summary>
        private bool TryPickShape(out LineShape shape, out LineKind kind)
        {
            shape = default;
            kind = default;
            if (_s == null) return false;
            if (_pickKind == PickKind.Hand && _pickId >= 0 && _pickId < _s.Hand.Count)
            {
                var e = _s.Hand[_pickId];
                shape = e.Shape; kind = e.Kind;
                return true;
            }
            if (_pickKind == PickKind.Piece)
            {
                var p = _s.Board.Find(_pickId);
                if (p == null) return false;
                shape = p.Equipment.Shape; kind = p.Equipment.Kind;
                return true;
            }
            return false;
        }

        private void ClearSelectionQuiet()
        {
            _selStage = null;
            _sel.Clear();
            _preview = null;
            _mergeA = _mergeB = _mergeLoTier = 0;
            _pickKind = PickKind.None;
            _pickId = 0;
            _sellArm = 0;
        }

        private void ClearSelection()
        {
            ClearSelectionQuiet();
            Refresh();
        }

        // ================= 盤のタップ =================

        /// <summary>
        /// 盤を押した (画面の座標)。タップ・右クリックは離した位置のマス、長押しは押し始めのマス (OnBoardLongPressed)。
        /// 何をするかは Core の LineBoardPress.OnBoard で決める (Issue #342)。右クリックは盤の外でも「回す」だけは効く (今までどおり)。
        /// </summary>
        private void OnBoardPress(Vector2 screen, LinePressKind kind)
        {
            if (_s == null) return;
            if (!ScreenToCell(screen, out int cx, out int cy)) { cx = cy = -1; }
            PressCell(cx, cy, kind);
        }

        /// <summary>マス (cx, cy) を押した (cx &lt; 0 = 盤の外)。画面の座標を使わないので、確かめ用の命令 (board:tapcell など) からも呼べる。</summary>
        private void PressCell(int cx, int cy, LinePressKind kind)
        {
            if (_s == null) return;
            if (cx < 0 && kind != LinePressKind.RightClick) return;
            var piece = cx >= 0 ? _s.Board.PieceAt(cx, cy) : null;
            bool onPicked = piece != null && _pickKind == PickKind.Piece && piece.Id == _pickId;
            bool canMerge = piece != null && _pickKind == PickKind.Piece && !onPicked
                            && LineBoardOps.TryResolveMergePair(_s, _pickId, piece.Id, out _, out _, out _);
            switch (LineBoardPress.OnBoard(kind, PickKindCore(), piece != null, onPicked, canMerge))
            {
                case LineBoardPressAction.Select:
                    SelectPiece(piece.Id); // 何も選んでいない / マージできない別の設備 = そちらを選ぶ。長押しは相手がマージできても選ぶだけ
                    break;
                case LineBoardPressAction.ClearSelection:
                    ClearSelection(); // 選んでいる設備をもう一度タップ = 選び直し (解除)
                    break;
                case LineBoardPressAction.StartMerge:
                    StartMerge(_pickId, piece.Id);
                    break;
                case LineBoardPressAction.Rotate:
                    RotatePick(1); // 右クリック = 回す (PC)
                    break;
                case LineBoardPressAction.MoveGhost:
                    MoveOrConfirmGhost(cx, cy);
                    break;
                case LineBoardPressAction.Hint:
                    Sound(Sfx.Click);
                    Say(_s.Hand.Count > 0 ? "手持ちのカードをタップか長押しで選ぶと、置く場所が見える" : "設備をタップか長押しで選ぶ (動かす・回す・マージ)");
                    Refresh();
                    break;
                // KeepSelection (選んでいる設備の長押し)・None: 何もしない。選びもゴーストの位置も今のまま
            }
        }

        /// <summary>置く場所の指定: タップしたマスがゴーストの中心になる。同じ場所をもう一度タップで置く。</summary>
        private void MoveOrConfirmGhost(int cx, int cy)
        {
            if (!TryPickShape(out var shape, out _)) return;
            var o = CenterOffset(shape, _pickRot);
            int ax = cx - o.dx, ay = cy - o.dy;
            bool same = ax == _ghostX && ay == _ghostY;
            if (same)
            {
                ConfirmPick();
                return;
            }
            _ghostX = ax;
            _ghostY = ay;
            _sellArm = 0;
            Sound(Sfx.Click);
            Refresh();
        }

        /// <summary>形の中心のマス (形の左上を (0,0) としたときの位置)。ゴーストの「持つ場所」と、回しても動かない点に使う。</summary>
        private static (int dx, int dy) CenterOffset(LineShape shape, int rot)
        {
            var cells = LineShapes.Cells(shape, rot);
            float cx = 0, cy = 0;
            foreach (var c in cells) { cx += c.X; cy += c.Y; }
            cx /= cells.Count;
            cy /= cells.Count;
            int bx = 0, by = 0;
            float best = float.MaxValue;
            foreach (var c in cells)
            {
                float d = (c.X - cx) * (c.X - cx) + (c.Y - cy) * (c.Y - cy);
                if (d < best - 1e-4f) { best = d; bx = c.X; by = c.Y; }
            }
            return (bx, by);
        }

        /// <summary>マウスに合わせてゴーストを動かす (PC。画面全体を作り直さず、ゴーストと帯だけ更新する)。</summary>
        private void MoveGhostToCell(int cx, int cy)
        {
            if (!TryPickShape(out var shape, out _)) return;
            var o = CenterOffset(shape, _pickRot);
            int ax = cx - o.dx, ay = cy - o.dy;
            if (ax == _ghostX && ay == _ghostY) return;
            _ghostX = ax;
            _ghostY = ay;
            _sellArm = 0;
            RefreshPickView();
        }

        /// <summary>ゴーストと操作の帯だけを今の状態にする (マウスを動かすたびに呼ぶので軽くする)。</summary>
        private void RefreshPickView()
        {
            RefreshGhost();
            if (_actionRt != null && _actionRt.gameObject.activeSelf) RefreshAction();
        }

        // ================= 回す・置く・外す・売る =================

        private void RotatePick(int steps)
        {
            if (!TryPickShape(out var shape, out _)) return;
            var o = CenterOffset(shape, _pickRot);
            int cx = _ghostX + o.dx, cy = _ghostY + o.dy;
            _pickRot = ((_pickRot + steps) % 4 + 4) % 4;
            if (_tutStep == LineTutorial.Rotate) _tutRotated = true; // 最初の案内の「回す」: 押したら次へ (Issue #294)
            var n = CenterOffset(shape, _pickRot);
            _ghostX = cx - n.dx;
            _ghostY = cy - n.dy;
            _sellArm = 0;
            Sound(Sfx.Click);
            RefreshPickView();
        }

        /// <summary>ゴーストの位置に置く (手持ちから置く / 盤の設備を動かす)。置けなければ理由を言う。</summary>
        private void ConfirmPick()
        {
            if (!TryPickShape(out var shape, out var kind)) return;
            bool ok;
            string done;
            if (_pickKind == PickKind.Hand)
            {
                var eq = _s.Hand[_pickId];
                ok = LineBoardOps.TryPlaceFromHand(_s, _pickId, _ghostX, _ghostY, _pickRot);
                done = $"Lv{eq.Tier} の{StageName(StageOfKind(kind))}を置いた";
            }
            else
            {
                var p = _s.Board.Find(_pickId);
                if (p.X == _ghostX && p.Y == _ghostY && LineShapes.CanonicalRotation(shape, _pickRot) == p.Rotation) { ClearSelection(); return; } // 動かしていない
                ok = LineBoardOps.TryReposition(_s, _pickId, _ghostX, _ghostY, _pickRot);
                done = "動かした";
            }
            if (!ok)
            {
                Sound(Sfx.Fail);
                Say("そこには置けない (ほかの設備と重なる・使えないマス・盤の外)");
                Refresh();
                return;
            }
            ClearSelectionQuiet();
            Sound(Sfx.Place);
            Say(done + HintAfterPlace());
            Save();
            Refresh();
        }

        /// <summary>置いたあとのひとこと: つながっていない工程があれば教える (置き直すきっかけ)。</summary>
        private string HintAfterPlace()
        {
            string broken = LineAdjacency.FirstBreak(_s);
            return broken == null ? "" : $"。ただし「{StageName(broken)}」が前の工程につながっていない";
        }

        /// <summary>盤の設備を手持ちへ戻す (ストック。売らない)。</summary>
        private void StockPick()
        {
            if (_pickKind != PickKind.Piece) return;
            if (!LineBoardOps.TryRemove(_s, _pickId))
            {
                Sound(Sfx.Fail);
                Say($"手持ちが満杯 ({LineDefs.HandCap} 個)。手持ちを先に置くか売る");
                Refresh();
                return;
            }
            ClearSelectionQuiet();
            Sound(Sfx.Remove);
            Say($"手持ちに戻した (手持ち {_s.Hand.Count}/{LineDefs.HandCap})。その台の分だけ工程が遅くなる");
            Save();
            Refresh();
        }

        /// <summary>売る (1回目は確認、2回目で売る。元には戻せない)。盤の設備も手持ちの設備も。</summary>
        private void SellPick()
        {
            if (_pickKind == PickKind.None) return;
            int key = (int)_pickKind * 100000 + _pickId + 1;
            LineEquipment eq;
            if (_pickKind == PickKind.Piece)
            {
                var p = _s.Board.Find(_pickId);
                if (p == null) return;
                eq = p.Equipment;
            }
            else eq = _s.Hand[_pickId];
            double value = LineBoardOps.SellValue(_s, eq);
            if (_sellArm != key)
            {
                _sellArm = key;
                Sound(Sfx.Click);
                Say($"もう一度「売る」で {Num(value)} Cr にする (元には戻せない)");
                Refresh();
                return;
            }
            bool ok = _pickKind == PickKind.Piece ? LineBoardOps.TrySell(_s, _pickId) : LineBoardOps.TrySellHand(_s, _pickId);
            ClearSelectionQuiet();
            if (ok)
            {
                Sound(Sfx.Purchase);
                Say($"売った (+{Num(value)} Cr)");
                Save();
            }
            else Sound(Sfx.Fail);
            Refresh();
        }

        // ================= マージ・強化 =================

        /// <summary>盤の2台 (同じ工程・同じ形) のマージの確認を出す。結果の見込みは Core (LineScreen.PreviewMergePieces)。</summary>
        private void StartMerge(int a, int b)
        {
            var pv = LineScreen.PreviewMergePieces(_s, a, b);
            var pa = _s.Board.Find(a);
            var pb = _s.Board.Find(b);
            if (pv == null || pa == null || pb == null) { Sound(Sfx.Fail); Refresh(); return; }
            ClearSelectionQuiet();
            _selStage = pv.Stage;
            _sel.Add(a);
            _sel.Add(b);
            _mergeA = a;
            _mergeB = b;
            _mergeLoTier = Math.Min(pa.Equipment.Tier, pb.Equipment.Tier);
            _preview = pv;
            Sound(Sfx.Click);
            Say($"{StageName(pv.Stage)}: Lv{pa.Equipment.Tier} と Lv{pb.Equipment.Tier} をマージすると Lv{pv.ToTier}");
            Refresh();
        }

        /// <summary>Lv5 以上の1台の強化の確認を出す (同じ工程のほかの設備を素材にする)。できない理由は言う。</summary>
        private void StartUpgrade()
        {
            if (_pickKind != PickKind.Piece) return;
            var p = _s.Board.Find(_pickId);
            if (p == null) return;
            string stage = StageOfKind(p.Equipment.Kind);
            int tier = p.Equipment.Tier;
            string machine = LineScreen.MachineName(LineScreen.Machine(_s.Layout.Get(stage)));
            if (tier < LineDefs.MergeMaxTier)
            {
                Say($"強化は Lv{LineDefs.MergeMaxTier} から。Lv{LineDefs.MergeMaxTier} 未満は、同じ形の2台をタップでマージ");
                Refresh();
                return;
            }
            if (tier >= LineDefs.MaxTier)
            {
                Say($"Lv{LineDefs.MaxTier} の{machine}は、これ以上強化できない (最高 Lv)");
                Refresh();
                return;
            }
            int cap = LineFrontier.TierCap(_s);
            if (tier >= cap)
            {
                Say($"いまの最高 Lv は Lv{cap}。開拓ツリーの「職人の上限」で上げられる");
                Refresh();
                return;
            }
            if (LineUnit.Rarity(p.Equipment.Unit) > 0 && !LineFrontier.CanUpgradeRare(_s))
            {
                Say("レア設備の強化は、開拓ツリーの「レア設備の強化」を取ると開く");
                Refresh();
                return;
            }
            if (!LineShop.CanUpgrade(_s, stage, tier))
            {
                int have = LineShop.Count(_s, stage) - 1;
                int cost = LineShop.UpgradeCost(tier);
                Say(LineSpecial.MergeBlocked(_s) ? "凍結中は強化もできない"
                    : $"Lv{tier} → Lv{tier + 1} の強化には、同じ工程のほかの設備が {cost} 台要る (素材として消える。あと {Mathf.Max(1, cost - have)} 台)");
                Refresh();
                return;
            }
            var pv = LineScreen.PreviewUpgrade(_s, stage, tier);
            if (pv == null) { Sound(Sfx.Fail); Refresh(); return; }
            ClearSelectionQuiet();
            _selStage = stage;
            _sel.Add(p.Id);
            _preview = pv;
            Sound(Sfx.Click);
            Say($"Lv{tier} の{machine}を強化: {LineScreen.MaterialsText(pv.Materials)} を素材にして Lv{tier + 1} へ");
            Refresh();
        }

        /// <summary>盤が変わったあと (自動マージ・イベントなど)、マージ・強化の見込みを取り直す。取り直せなければ確認を閉じる。</summary>
        private void RefreshPreview()
        {
            if (_mergeA != 0) _preview = LineScreen.PreviewMergePieces(_s, _mergeA, _mergeB);
            else if (_selStage != null && _sel.Count == 1)
            {
                var p = _s.Board.Find(_sel[0]);
                _preview = p != null ? LineScreen.PreviewUpgrade(_s, _selStage, p.Equipment.Tier) : null;
            }
            else _preview = null;
            if (_preview == null) ClearSelectionQuiet();
        }

        private void ConfirmMerge()
        {
            if (_preview == null) return;
            var pv = _preview;
            string stage = pv.Stage;
            int from = pv.FromTier;
            int a = _mergeA, b = _mergeB;
            ClearSelectionQuiet();
            string bnBefore = LineAnalysis.Bottleneck(_s);
            string mats = pv.Upgrade ? LineScreen.MaterialsText(pv.Materials) : null;
            // 2台を選んでいない確認 (確かめ用の ui:merge など) は、工程の一番よい組をマージする
            int tier = pv.Upgrade ? LineShop.TryUpgrade(_s, stage, from) : a != 0 ? LineShop.TryMergePieces(_s, a, b) : LineShop.TryMerge(_s, stage, from);
            if (tier > 0)
            {
                AfterGain(); // 強化で素材が消えて空いた分 (LineGame.BoardPick.cs)
                if (_audio != null) _audio.PlayMerge(Mathf.Min(tier, LineDefs.MergeMaxTier));
                Say(pv.Upgrade ? $"{StageName(stage)}: {mats} を素材にして Lv{tier} に強化した" : $"{StageName(stage)}: 2台をマージして Lv{tier} にした");
                Save();
            }
            else Sound(Sfx.Fail);
            Refresh();
            if (tier > 0) PlayMergeFx(stage, tier, pv, bnBefore); // LineGame.Fx.cs
        }

        /// <summary>
        /// 買った・マージで空いたあと。ふだんは、手持ちの一番新しい設備を選んで、ゴーストで置く場所を見せる (置くのは遊ぶ人)。
        /// 案内 (最初の遊び方。Issue #294): 「置く」の手順までは自動で置かず・選びもしない (置く操作を教えるのは「置く」の手順。
        /// 手持ちのカードを選ぶところから遊ぶ人にしてもらう)。それより後の手順は、残りの手順が詰まらないよう今までどおり手持ちを自動で置く。
        /// </summary>
        private void AfterGain()
        {
            if (_s == null) return;
            if (LineTutorial.Active(_tutStep))
            {
                if (_tutStep > LineTutorial.Place) PlaceHandForNow();
                return;
            }
            if (_s.Hand.Count > 0 && _pickKind == PickKind.None && _preview == null)
            {
                var eq = _s.Hand[_s.Hand.Count - 1];
                _pickKind = PickKind.Hand;
                _pickId = _s.Hand.Count - 1;
                _pickRot = 0;
                _ghostX = _ghostY = 0;
                if (LineAdjacency.FirstPlacementFor(_s, eq.Shape, eq.Kind, out var at))
                {
                    _ghostX = at.X; _ghostY = at.Y; _pickRot = at.Rotation;
                }
            }
        }

        /// <summary>同じ種類・同じ形 (Lv5 未満) が2台そろっている組の数。工程の帯の「マージできる」。</summary>
        private int MergePairCount(LineKind kind)
        {
            var count = new Dictionary<LineShape, int>();
            foreach (var p in _s.Board.Pieces)
            {
                if (p.Equipment.Kind != kind || p.Equipment.Tier >= LineDefs.MergeMaxTier) continue;
                count[p.Equipment.Shape] = (count.TryGetValue(p.Equipment.Shape, out int n) ? n : 0) + 1;
            }
            int pairs = 0;
            foreach (var n in count.Values) pairs += n / 2;
            return pairs;
        }

        // ================= 表示の更新 =================

        private string PieceSummary(LinePiece p)
        {
            var eq = p.Equipment;
            string stage = StageOfKind(eq.Kind);
            double perMin = LineScreen.UnitPerMin(_s, stage, eq.Unit);
            int nb = LineAdjacency.NeighborCount(_s, p.Id);
            string bonus = nb > 0 ? $"  隣接 <color=#46D6C8>+{Mathf.RoundToInt((float)LineAdjacency.Bonus(nb) * 100f)}%</color>" : "";
            return $"Lv{eq.Tier}{LineUnit.Diamonds(eq.Rarity)} {StageName(stage)} ({LineShapes.Name(eq.Shape)})  {Num(perMin)}/分{bonus}";
        }

        /// <summary>設備がつながっていない理由 (前の工程・後ろの工程のどちらに接していないか)。つながっていれば null。</summary>
        private string DisconnectReason(LinePiece p)
        {
            if (LineAdjacency.IsActive(_s, p)) return null;
            int at = LineAdjacency.StageIndex(_s.Layout, p.Equipment.Kind);
            if (at < 0) return null;
            if (at > 0 && !TouchesKind(p, LineKinds.All[at - 1])) return "前の工程につながっていない";
            if (at < LineKinds.All.Length - 1 && !TouchesKind(p, LineKinds.All[at + 1])) return "後ろの工程につながっていない";
            return "採掘から組立までの鎖が、どこかで切れている";
        }

        private bool TouchesKind(LinePiece p, LineKind kind)
        {
            foreach (var q in _s.Board.Pieces)
                if (q.Equipment.Kind == kind && LineAdjacency.Touches(p, q)) return true;
            return false;
        }

        private void RefreshHand()
        {
            if (_handSlots.Count == 0) return;
            int n = _s.Hand.Count;
            _handTitle.text = $"手持ち  <size=75%><color=#9BB6B4>{n}/{LineDefs.HandCap}</color></size>";
            _handHint.text = n == 0 ? "置き待ちの設備が入る" : _pickKind == PickKind.Hand ? "盤をタップして置く場所を選ぶ" : "カードをタップか長押し";
            for (int i = 0; i < _handSlots.Count; i++)
            {
                var slot = _handSlots[i];
                bool have = i < n;
                bool picked = _pickKind == PickKind.Hand && _pickId == i;
                string sig = have ? $"{_s.Hand[i].Kind}|{_s.Hand[i].Shape}|{_s.Hand[i].Tier}|{_s.Hand[i].Rarity}|{picked}" : "empty";
                slot.Edge.color = picked ? S.Teal : have ? S.TealDeep : S.Line;
                slot.Edge.sprite = picked ? S.CutRing(8, 4) : S.CutRing(8, 2);
                if (sig == slot.Sig) continue;
                slot.Sig = sig;
                for (int k = slot.Content.childCount - 1; k >= 0; k--) Destroy(slot.Content.GetChild(k).gameObject);
                if (!have)
                {
                    var empty = L(slot.Content, "Empty", "空き", 24, S.Dim, TextAlignmentOptions.Center);
                    S.Stretch(empty.rectTransform);
                    continue;
                }
                var eq = _s.Hand[i];
                var look = S.Level(eq.Tier);
                const float c = 20;
                var cells = LineShapes.Cells(eq.Shape, 0);
                int bw = 0, bh = 0;
                foreach (var cell in cells) { bw = Mathf.Max(bw, cell.X + 1); bh = Mathf.Max(bh, cell.Y + 1); }
                float w = ((RectTransform)slot.Content.parent).rect.width;
                if (w < 10) w = (BandW - 32 - 20) / (float)LineDefs.HandCap;
                float ox = (w - bw * c) / 2f, oy = 10 + (4 * c - bh * c) / 2f;
                foreach (var cell in cells)
                {
                    var img = S.Image(slot.Content, "C", null, Color.Lerp(look.FillTop, look.Frame, 0.7f));
                    S.Place(img.rectTransform, ox + cell.X * c + 1, oy + cell.Y * c + 1, c - 2, c - 2);
                }
                string label = $"Lv{eq.Tier}{LineUnit.Diamonds(eq.Rarity)} {StageName(StageOfKind(eq.Kind))}";
                var t = L(slot.Content, "Name", label, 22, picked ? S.Teal : eq.Rarity > 0 ? S.Gold : S.Text, TextAlignmentOptions.Center);
                t.rectTransform.anchorMin = new Vector2(0, 0);
                t.rectTransform.anchorMax = new Vector2(1, 0);
                t.rectTransform.pivot = new Vector2(0.5f, 0);
                t.rectTransform.offsetMin = new Vector2(4, 6);
                t.rectTransform.offsetMax = new Vector2(-4, 36);
                S.Fit(t, 12);
            }
        }

        /// <summary>操作の帯: ひとこと (置ける / 置けない・つながり) と、今できるボタンを右から並べる。</summary>
        private void RefreshAction()
        {
            if (!TryPickShape(out var shape, out var kind)) return;
            bool piece = _pickKind == PickKind.Piece;
            var p = piece ? _s.Board.Find(_pickId) : null;
            int ignore = piece ? _pickId : 0;
            bool canPlace = _s.Board.CanPlace(shape, _ghostX, _ghostY, _pickRot, ignore);
            bool moved = !piece || p == null || p.X != _ghostX || p.Y != _ghostY || p.Rotation != LineShapes.CanonicalRotation(shape, _pickRot);

            string info;
            if (piece && p != null)
            {
                info = PieceSummary(p);
                string why = DisconnectReason(p);
                if (why != null) info += $"\n<color=#FF8F84>！ {why}</color>";
                else if (moved) info += canPlace ? "\n<color=#46D6C8>ここへ動かせる</color>" : "\n<color=#FF8F84>ここには置けない</color>";
            }
            else
            {
                var eq = _s.Hand[_pickId];
                string name = $"手持ち: Lv{eq.Tier}{LineUnit.Diamonds(eq.Rarity)} {StageName(StageOfKind(kind))} ({LineShapes.Name(shape)})";
                info = canPlace ? $"{name}\n<color=#46D6C8>ここに置ける</color>  回すと向きが変わる" : $"{name}\n<color=#FF8F84>ここには置けない</color> (重なる・使えないマス・盤の外)";
            }
            _actInfo.text = info;

            S.SetLabel(_actPlace, piece ? "動かす" : "置く");
            S.SetEnabled(_actPlace, canPlace && moved);
            int sellKey = (int)_pickKind * 100000 + _pickId + 1;
            S.SetLabel(_actSell, _sellArm == sellKey ? "本当に売る" : "売る");
            bool upgrade = piece && p != null && p.Equipment.Tier >= LineDefs.MergeMaxTier;

            // 右から並べる (出ないボタンは詰める)。ボタンは主要 / 通常 / 小の3段階の高さ
            float x = 12;
            x = PlaceAction(_actPlace, true, 190, 72, x);
            x = PlaceAction(_actRotate, true, 150, 64, x);
            x = PlaceAction(_actUpgrade, upgrade, 150, 64, x);
            x = PlaceAction(_actStock, piece, 190, 52, x);
            x = PlaceAction(_actSell, true, _sellArm == sellKey ? 190 : 130, 52, x);
            x = PlaceAction(_actCancel, true, 150, 52, x);
            _actInfo.rectTransform.offsetMax = new Vector2(-(x + 8), -8);
        }

        private static float PlaceAction(Button b, bool show, float w, float h, float right)
        {
            if (b.gameObject.activeSelf != show) b.gameObject.SetActive(show);
            if (!show) return right;
            var rt = (RectTransform)b.transform;
            rt.anchoredPosition = new Vector2(-right, 0);
            rt.sizeDelta = new Vector2(w, h);
            return right + w + 10;
        }
    }
}
