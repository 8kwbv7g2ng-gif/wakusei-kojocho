using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>案内の 1 手順の文 (見出し・説明・やってみること)。Action が null なら「次へ」で進む。</summary>
    public readonly struct LineTutorialText
    {
        public readonly string Title, Body, Action;
        public LineTutorialText(string title, string body, string action) { Title = title; Body = body; Action = action; }
    }

    /// <summary>
    /// 新核の最初の案内 (Issue #72。作り直しのモック Tools/design-mock-tutorial)。13 の手順 (Issue #294 でパズル配置の 4 手順を足した):
    /// 着陸プロトコル → ショップ → 置く → 回す → つなぐ → 隣接ボーナス → マージ → Cr → 施設ブースト → 酸素タイマー → 障害 → 災害 (悪い天気) → 特殊イベント。初回だけ・スキップ可。
    /// 案内のあいだは酸素タイマーを止める (画面の側)。終わったら 3 秒数えてから動き出す。
    /// 手順の番号は端末に覚えておく (セーブの形は変えない)。0 = まだ決めていない、1〜13 = その手順の途中、
    /// 14 = 終わった、-1 = スキップした (どちらも二度と出さない)。手順を足すたびに、覚えた番号は FromEightSteps / FromNineSteps で読み替える。
    /// 1・2・3・4・7 はゲームの状態で進み (プロトコルを選んだ・ショップで買って閉じた・盤に置いた・回した・マージした)、
    /// 5・6 は条件が済むと「次へ」が出て (つながっている・同じ工程が接している)、ほかは「次へ」。
    /// Issue #167: 手順8 は「ラインと律速」(つながりと、オレンジ枠の律速を直すと全体が速くなること)。
    /// 障害 (11)・災害 (12) は起きたときにトーストで説明が出るので見せない (番号は端末に覚えた値のために残し、Shown で飛ばす)。
    /// 見せる手順は 11 (ShownCount)。「案内 n / 11」の n は DisplayIndex。
    /// 順番は仮 (決めるのはユーザー。PR #294 の相談 1)。案は「マージ → 隣接ボーナス」だったが、マージで 2 台が 1 台になると
    /// 隣接を試す相手がいなくなるので「隣接ボーナス → マージ」にしてある。
    /// </summary>
    public static class LineTutorial
    {
        public const int Undecided = 0, Protocol = 1, Shop = 2, Place = 3, Rotate = 4, Connect = 5, Adjacency = 6, Merge = 7,
            Credits = 8, Boost = 9, Oxygen = 10, Fault = 11, Weather = 12, Special = 13,
            Done = 14, Skipped = -1;
        public const int StepCount = 13;
        /// <summary>見せる手順の数 (障害・災害を除く。Issue #167・#294)。</summary>
        public const int ShownCount = 11;

        /// <summary>この手順を見せるか (障害・災害は起きたときの説明に任せる。Issue #167)。</summary>
        public static bool Shown(int step) => Active(step) && step != Fault && step != Weather;

        /// <summary>「次へ」で進む先 (見せない手順を飛ばす)。最後の手順の次は Done。</summary>
        public static int NextStep(int step)
        {
            int n = step + 1;
            while (n <= Special && !Shown(n)) n++;
            return n > Special ? Done : n;
        }

        /// <summary>「案内 n / 11」の n (1 から)。見せない手順は直前の手順の番号。</summary>
        public static int DisplayIndex(int step)
        {
            int k = 0;
            for (int i = Protocol; i <= Math.Min(step, Special); i++) if (Shown(i)) k++;
            return Math.Max(1, k);
        }

        // ================= 保存した番号の読み替え (端末のデータを壊さない) =================

        // 手順を足す前の番号 (読み替えの元)。今の番号とは別なので定数は使わず、ここに写しておく
        private const int NineMerge = 4, NineDone = 10, EightDoneFrom = 9;

        /// <summary>
        /// パズル配置の 4 手順を足す前 (9 手順: 1 = プロトコル、2 = ショップ、3 = Cr、4 = マージ、5 = 施設ブースト、6 = 酸素、7 = 障害、8 = 災害、
        /// 9 = 特殊イベント、10 = 終わった) に覚えた番号を、今の番号にする (Issue #294)。
        /// 終えた (10 以上)・スキップした (-1)・まだ決めていない (0) はそのまま (終えた人に新しい手順は出さない)。
        /// 途中だった 1・2 は同じ手順。3 (Cr)・4 (マージ) は、どちらも「置く」から (買った設備を置いていなければ置くところから。置き終えていれば
        /// 状態で先へ進む)。5〜9 は 4 つ後ろへ。
        /// </summary>
        public static int FromNineSteps(int v)
        {
            if (v == Skipped || v <= Shop) return v;
            if (v >= NineDone) return Done;
            if (v <= NineMerge) return Place;
            return v + 4;
        }

        /// <summary>
        /// 施設ブーストを足す前 (8 手順: 5 = 酸素 … 8 = 特殊イベント、9 = 終わった) に覚えた番号を、今の番号にする。
        /// 終えた・スキップしたはそのまま (施設ブーストの手順は見せない)。途中だった 5〜8 は 1 つ後ろ (9 手順の番号) にしてから FromNineSteps で読み替える。
        /// (変更前は 9 手順の番号を返していた。手順を足したので、今の番号まで一度で読み替える)
        /// </summary>
        public static int FromEightSteps(int v)
        {
            if (v == Skipped || v <= NineMerge) return FromNineSteps(v);
            if (v >= EightDoneFrom) return Done;
            return FromNineSteps(v + 1);
        }

        /// <summary>案内が終わってから酸素が動き出すまでの秒数。</summary>
        public const float StartDelay = 3f;
        /// <summary>見本の障害に出す残り秒数 (案内のあいだは酸素が止まっているので減らない)。</summary>
        public const double SampleFaultSeconds = 8;
        /// <summary>見本の悪い天気の残り秒数 (表示だけ)。</summary>
        public const double SampleWeatherSeconds = 10;
        public const LineWeather SampleWeather = LineWeather.Sandstorm;

        /// <summary>案内を出しているか (1〜13)。</summary>
        public static bool Active(int step) => step >= Protocol && step <= Special;

        /// <summary>手順2〜7で使う工程: 一番安い工程 (同じ値段なら先の工程。惑星0 では採掘)。</summary>
        public static string TargetStage(LineState s)
        {
            if (s?.Layout == null) return null;
            LineStageDef best = null;
            foreach (var def in s.Layout.Stages)
                if (best == null || def.BasePrice < best.BasePrice) best = def;
            return best?.Id;
        }

        /// <summary>
        /// 始めたばかりのデータか (Issue #294: 盤の初期配置に合わせた)。LineState.NewGame の始め方そのもの:
        /// どの工程も Lv1 が1台だけで、盤にはその4台 (工程ごとに1台の Lv1。レアでない) だけが置いてあり、全工程が前の工程につながっていて、
        /// 手持ちは空・何も買っていない・マージしていない。
        /// なぜ盤も見るか: 設備を持ち運んだり置き直したりしたデータに「はじめから」の案内を出さないため (台数だけでは置き方が分からない)。
        /// </summary>
        public static bool IsFresh(LineState s)
        {
            if (s?.Layout == null || s.Merges > 0 || s.Hand.Count > 0) return false;
            foreach (var def in s.Layout.Stages)
            {
                if (!s.Units.TryGetValue(def.Id, out var u) || u.Count != 1 || u[0] != 1) return false;
                if (s.Bought.TryGetValue(def.Id, out var b) && b > 0) return false;
            }
            if (s.Board.Pieces.Count != s.Layout.Stages.Count) return false; // 盤にあるのは工程ごとの1台だけ
            foreach (var def in s.Layout.Stages)
            {
                int n = 0;
                foreach (var p in s.Board.Pieces)
                {
                    if (p.Equipment.Kind != def.Kind) continue;
                    if (p.Equipment.Unit != 1) return false;
                    n++;
                }
                if (n != 1) return false;
            }
            return LineAdjacency.FirstBreak(s) == null; // 始めはつながっている (つなぐの手順で見せる)
        }

        /// <summary>
        /// 画面を開いたときの手順。覚えていた手順があればそこから (途中で閉じたら再開)。
        /// まだ決めていなければ、始めたばかりのデータだけ手順1から、それ以外 (既に設備を持っている) は出さない。
        /// </summary>
        public static int Initial(int saved, LineState s)
        {
            if (saved == Skipped || saved >= Done) return saved;
            if (Active(saved)) return Advance(saved, s);
            return IsFresh(s) ? First(s) : Done;
        }

        /// <summary>
        /// タイトルから入ったときの手順 (Issue #75)。
        /// 「はじめから」(newGame) は、案内を終えた・スキップしたことがあっても始めたばかりのデータなら手順1から出す。
        /// 「続きから」は、そのデータで途中だった案内だけ続きから出す。まだ決めていない・終えた・スキップしたなら出さない。
        /// </summary>
        public static int OnStart(bool newGame, int saved, LineState s)
        {
            if (newGame) return IsFresh(s) ? First(s) : Done;
            return Active(saved) ? Advance(saved, s) : (saved == Skipped ? Skipped : Done);
        }

        /// <summary>
        /// 新しいラン (タイトルの「発進」「新しく発進」・ランをやめたあと) を始めたときの手順。
        /// 案内を終えた・スキップしたことがあれば出さない。設定の「案内をもう一度見る」(次のランで見る) を選んでいれば again で、手順1から出す。
        /// </summary>
        public static int OnNewRun(bool again, int saved, LineState s)
        {
            bool finished = saved == Skipped || saved >= Done;
            if (finished && !again) return saved;
            return IsFresh(s) ? First(s) : Done;
        }

        /// <summary>最初の手順 (着陸プロトコルを選び終えていればショップから)。</summary>
        private static int First(LineState s) => Advance(Protocol, s);

        /// <summary>手順2で買う設備がそろったか (目標の工程に2台、またはもうマージした)。</summary>
        public static bool Bought(LineState s)
        {
            string stage = TargetStage(s);
            return stage != null && (LineShop.Count(s, stage) + LineBoardOps.HandCount(s, stage) >= 2 || MaxTier(s, stage) >= 2); // 買った台は手持ちにある (#280。置くのは次の手順)
        }

        /// <summary>手順2で開いているショップの、目標の工程のカード (無ければ null)。</summary>
        public static LineOffer TargetOffer(LineState s)
        {
            string stage = TargetStage(s);
            if (s == null || stage == null) return null;
            foreach (var o in s.Offers) if (o.IsUnit && !o.Sold && o.Stage == stage) return o;
            return null;
        }

        /// <summary>手順2のショップを閉じてよいか (目標の設備を買った・カードが無い・買えない: 詰まらせない)。</summary>
        public static bool CanCloseShop(LineState s)
        {
            if (Bought(s)) return true;
            var o = TargetOffer(s);
            return o == null || LineStore.StateOf(s, o) != LineOfferState.CanBuy;
        }

        // ================= 置く (手順3) =================

        /// <summary>手順3: 買った設備を盤に置き終えたか (目標の工程の手持ちが空で、盤に2台ある。またはもうマージした)。</summary>
        public static bool Placed(LineState s)
        {
            string stage = TargetStage(s);
            if (stage == null) return false;
            return MaxTier(s, stage) >= 2 || (LineBoardOps.HandCount(s, stage) == 0 && LineBoardOps.PlacedCount(s, stage) >= 2);
        }

        /// <summary>手順3: 置ける設備がある (目標の工程の手持ちがあり、その形を置く場所が盤にある)。無ければ「次へ」で進める (詰まらせない)。</summary>
        public static bool CanPlace(LineState s)
        {
            string stage = TargetStage(s);
            if (s == null || stage == null || !LineBoardOps.TryKindOf(s, stage, out var kind)) return false;
            foreach (var eq in s.Hand)
                if (eq.Kind == kind && LineBoardOps.CanPlaceAnywhere(s, eq.Shape)) return true;
            return false;
        }

        // ================= 回す (手順4) =================

        /// <summary>手順4: 回せる設備がある (目標の工程の設備に、向きが2つ以上ある形のものが盤にある)。無ければ「次へ」で進める。</summary>
        public static bool CanRotate(LineState s)
        {
            if (s == null || !LineBoardOps.TryKindOf(s, TargetStage(s), out var kind)) return false;
            foreach (var p in s.Board.Pieces)
                if (p.Equipment.Kind == kind && LineBoard.DistinctRotations(p.Equipment.Shape).Length > 1) return true;
            return false;
        }

        // ================= つなぐ (手順5) =================

        /// <summary>手順5: 全部の工程が前の工程につながっているか (切れている工程があれば、その工程の Id を FirstBreak で見る)。</summary>
        public static bool IsConnected(LineState s) => s != null && LineAdjacency.FirstBreak(s) == null;

        // ================= 隣接ボーナス (手順6) =================

        /// <summary>手順6: 目標の工程の設備が盤に2台以上あるか (無ければ接しようがないので「次へ」で進める)。</summary>
        public static bool CanTouch(LineState s) => TargetPieces(s).Count >= 2;

        /// <summary>手順6: 目標の工程の設備のどれか2台が辺で接しているか (つながっているかは問わない。教えたいのは「接する」こと)。</summary>
        public static bool HasTouchingPair(LineState s)
        {
            var list = TargetPieces(s);
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                    if (LineAdjacency.Touches(list[i], list[j])) return true;
            return false;
        }

        private static List<LinePiece> TargetPieces(LineState s)
        {
            var list = new List<LinePiece>();
            if (s == null || !LineBoardOps.TryKindOf(s, TargetStage(s), out var kind)) return list;
            foreach (var p in s.Board.Pieces) if (p.Equipment.Kind == kind) list.Add(p);
            return list;
        }

        // ================= マージ (手順7) =================

        /// <summary>
        /// 手順7: 目標の工程に、同じ形・同じ種類の設備が盤に2台あるか (Issue #294。変更前は同じ値の台があるかだけ見ていた。
        /// マージは同じ形どうしだけなので、形が違うと押せずに詰まるため、本当にマージできる組で見る)。無ければ「次へ」で進める。
        /// </summary>
        public static bool CanMerge(LineState s)
        {
            string stage = TargetStage(s);
            return stage != null && LineShop.CanMerge(s, stage);
        }

        /// <summary>ゲームの状態で済んだ手順を進める (プロトコルを選んだ・買ってショップを閉じた・置いた・回した・マージした)。rotated は手順4で「回す」を押したか (画面が覚える)。</summary>
        public static int Advance(int step, LineState s, bool rotated = false)
        {
            if (s == null) return step;
            if (step == Protocol && !LineProtocols.IsPicking(s)) step = Shop;
            if (step == Shop && Bought(s) && !LineStore.IsOpen(s)) step = Place;
            if (step == Place && Placed(s)) step = Rotate;
            if (step == Rotate && rotated) step = Connect;
            if (step == Merge && MaxTier(s, TargetStage(s)) >= 2) step = Credits;
            if (step == Fault || step == Weather) step = Special; // 見せなくなった手順の途中で閉じていた (Issue #167)
            return step;
        }

        private static int MaxTier(LineState s, string stage)
        {
            int m = 0;
            if (stage != null && s.Units.TryGetValue(stage, out var u)) foreach (int t in u) m = Math.Max(m, LineUnit.Tier(t));
            return m;
        }

        // ================= ショップ (手順2) =================

        /// <summary>
        /// 手順2のショップを開く (案内のための 1 回。閉じたあと、最初のショップはいつもどおり 1 分後に来る)。
        /// 目標の工程の設備が盤にあれば、このショップのあいだだけ買う形をその形にそろえる (後でマージできるように。仮)。
        /// </summary>
        public static void OpenShop(LineState s)
        {
            if (s == null || LineStore.IsOpen(s)) return;
            foreach (var p in TargetPieces(s)) { s.TutorialShape = p.Equipment.Shape; break; }
            LineStore.Open(s);
        }

        /// <summary>手順2のショップを閉じたとき: 案内のための回は数えない (酸素がまだ減っていなければ)。形のそろえも解く。</summary>
        public static void ShopClosed(LineState s)
        {
            if (s == null) return;
            s.TutorialShape = null;
            if (s.OxygenLeft > LineStore.FirstShopLeft(s) + 1e-6) s.ShopVisits = 0;
        }

        // ================= 見本の障害・悪い天気 (手順11・12) =================

        /// <summary>見本の障害を出す工程 (2つ目の工程。惑星0 では精錬)。</summary>
        public static string SampleFaultStage(LineState s)
        {
            if (s?.Layout == null || s.Layout.Stages.Count == 0) return null;
            return s.Layout.Stages[Math.Min(1, s.Layout.Stages.Count - 1)].Id;
        }

        /// <summary>見本の障害を出す (ほかの障害が起きていなければ)。次の障害の予定は変えない。</summary>
        public static void ShowFault(LineState s)
        {
            string stage = SampleFaultStage(s);
            if (s == null || stage == null || LineEvents.HasFault(s)) return;
            LineEvents.StartFault(s, stage, LineFaultKind.Overheat);
            s.FaultLeft = SampleFaultSeconds;
        }

        /// <summary>見本の障害を消す (自然に直ったときと違い、次の障害の予定も回数も元のまま)。</summary>
        public static void HideFault(LineState s)
        {
            if (s == null || !LineEvents.HasFault(s) || s.FaultStage != SampleFaultStage(s)) return;
            s.FaultStage = null;
            s.FaultKind = LineFaultKind.None;
            s.FaultLeft = 0;
            s.FaultCount = Math.Max(0, s.FaultCount - 1);
        }

        /// <summary>見本の悪い天気 (砂嵐) を出す・消す。セーブしない (読み直したら晴れ)。</summary>
        public static void ShowWeather(LineState s, bool on)
        {
            if (s != null) s.WeatherSample = on ? SampleWeather : LineWeather.Clear;
        }

        // ================= 文 =================

        /// <summary>手順5の「A → B → C → D」(工場の表の工程の並び)。</summary>
        public static string ChainText(LineState s)
        {
            var names = new List<string>();
            if (s?.Layout != null) foreach (var def in s.Layout.Stages) names.Add(def.Name);
            return string.Join(" → ", names);
        }

        /// <summary>
        /// 手順の文 (モックどおり。1手順に見出し・2行までの説明・やってみること)。
        /// replay は設定の「案内をもう一度見る」(全部「次へ」で進む)。mergeReady はマージの確認が出ているとき。
        /// 手順5・6は、条件が済むまで「やってみること」を出し、済むと「次へ」に変わる。
        /// </summary>
        public static LineTutorialText Text(int step, LineState s, bool replay = false, bool mergeReady = false)
        {
            string stage = TargetStage(s);
            string name = s?.Layout?.Get(stage)?.Name ?? "工程";
            const string merge = "同じ形・同じ種類の設備を 2 台選ぶと、1 台になって 1 段上がる。";
            switch (step)
            {
                case Protocol:
                    return new LineTutorialText("着陸プロトコル", "惑星に着くたび、強いアップグレードを 1 つ選べる。ランが終わるまで効く。",
                        replay ? null : "1 つ選んでみよう");
                case Shop:
                    if (replay) return new LineTutorialText("ショップ", "設備やスキルはショップで買う。ショップは 1 分ごとに開く。上の「スキルショップ」が次までの時間。Lv1 は空き枠を押すと割高で直接買える。", null);
                    if (Bought(s)) return new LineTutorialText("ショップ", "ほかのカードも買える。買い終わったらショップを閉じよう。", "ショップを閉じると次へ");
                    if (CanCloseShop(s)) return new LineTutorialText("ショップ", "設備やスキルはショップで買う。ショップは 1 分ごとに開く。Lv1 は空き枠を押すと割高で直接買える。", "ショップを閉じると次へ");
                    return new LineTutorialText("ショップ", "設備やスキルはショップで買う。ショップは 1 分ごとに開く（いまは案内のために開いている）。",
                        $"「{name}」のカードを買ってみよう");
                case Place:
                    // 操作は Issue #342 の決まり: 長押し (かタップ) で選ぶ → 置きたい場所をタップ → もう一度タップで置く
                    return new LineTutorialText("置く", "カードを長押し（かタップ）で選ぶと、ゴーストと置ける場所が出る。場所をタップ、もう一度タップで置く。",
                        replay || Placed(s) || !CanPlace(s) ? null : "手持ちの設備を盤に置いてみよう");
                case Rotate:
                    return new LineTutorialText("回す", "設備を選んで「回す」ボタンで向きを変える（PC は R キー）。置く前にも回せる。",
                        replay || !CanRotate(s) ? null : "設備を選んで「回す」を押してみよう");
                case Connect:
                {
                    string broken = replay || s == null ? null : LineAdjacency.FirstBreak(s);
                    return new LineTutorialText("つなぐ", $"{ChainText(s)} の順に、前の工程の設備と辺で接していないと動かない。斜めは不可。",
                        broken == null ? null : $"切れている「{s.Layout.Get(broken)?.Name ?? broken}」を前の工程につなごう");
                }
                case Adjacency:
                    return new LineTutorialText("隣接ボーナス",
                        $"同じ工程の設備が接すると、接した 1 台ごとに +{LineDefs.AdjacencyBonusPerNeighbor * 100:0}%（最大 +{LineDefs.AdjacencyBonusMax * 100:0}%）速くなる。つながっている設備だけ効く。",
                        replay || !CanTouch(s) || HasTouchingPair(s) ? null : $"「{name}」の設備を 2 台、くっつけてみよう");
                case Credits:
                    // Issue #167: いちばん大事な「ラインのつながり」と「律速」をここで見せる (Cr の説明もいっしょに)
                    return new LineTutorialText("ラインと律速", "原料は左から右へ流れ、出荷すると Cr がたまる。オレンジ枠の「律速」(いちばん遅い工程) を速くすると全体が速くなる。", null);
                case Merge:
                    if (replay || !CanMerge(s)) return new LineTutorialText("マージ", merge, null);
                    return new LineTutorialText("マージ", merge, mergeReady ? "「マージ」を押してみよう" : $"同じ形の{name}の 2 台をタップしてみよう");
                case Boost:
                    return new LineTutorialText("施設ブースト",
                        $"1 分のラウンドで 1 回、設備の右上の稲妻からミニゲームに挑戦。クリアで選んだ設備 1 台が {LineFacilityBoost.Seconds:0} 秒間 ×{LineFacilityBoost.Multiplier:0} 速。",
                        null);
                case Oxygen:
                    return new LineTutorialText("酸素タイマー", "酸素がなくなる前に、船を完成させて脱出する。船は出荷するほどできていく。", null);
                case Fault:
                    return new LineTutorialText("障害", "ときどき設備に障害が起きて、その工程が遅くなる。しばらくすると自然に直る。", null);
                case Weather:
                    return new LineTutorialText("災害（悪い天気）", "砂嵐などの悪い天気が来ると、決まった工程が遅くなる。数分で晴れる。", null);
                case Special:
                    return new LineTutorialText("障害・天気・特殊イベント", "障害や悪い天気、特殊イベントは、起きたときにその場で説明が出る。よいことも悪いことも起きる。", null);
                default:
                    return new LineTutorialText("", "", null);
            }
        }

        /// <summary>「次へ」の文字 (最後の手順は「はじめる」)。</summary>
        public static string NextLabel(int step, bool replay) => step == Special ? (replay ? "おわる" : "はじめる（酸素が動き出す）") : "次へ";
    }
}
