using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 商船団の専用演出の「ルールと時間」(Issue #266。仕様 Tools/design-mock-event-fx/spec.md の「商船団」、時刻はモックの CV_* と同じ)。
    /// 見た目 (px・色・揺れの大きさ) は Unity 側の ConvoyFxDefs。ここは UnityEngine を使わず、船の位置・拍・旋律・品物が効く列だけを持つ
    /// (画面を作り直しても、残り時間から同じ位置が出るように)。
    /// 時計: 前兆は SpecialLeft (6→0)、来てからの経過 E は「選ぶ窓 (Notice)」の 30 秒 − SpecialLeft。E = 0 は「来た」ポップアップを閉じた瞬間。
    /// </summary>
    public static class ConvoyShow
    {
        // ---- 曲と同じ時刻 (Tools/bgm-proto/make_bgm_convoy.py。BPM 120) ----
        public const double Beat = 0.5, Bar = 2.0;
        /// <summary>本編の曲の頭 (来た 2 秒。1 回だけ) = ループの始まり。</summary>
        public const double Intro = 2.0;
        /// <summary>ループの長さ (8 小節 = 16 秒)。本編の曲は 18.0 秒で、2.0 秒へ戻る。</summary>
        public const double LoopSeconds = 16.0, Length = 18.0;

        // ---- 流れ ----
        /// <summary>前兆の秒数 (LineSpecial.ConvoyOmenSeconds)。</summary>
        public const double OmenSeconds = LineSpecial.ConvoyOmenSeconds;
        /// <summary>札の秒数 = 船団が画面を渡りきる時間 (選ぶ窓。LineSpecialDef.Notice)。</summary>
        public const double PassSeconds = 30;
        /// <summary>選ばないまま 27 秒になったら出発する (札は 30 秒で閉じる)。</summary>
        public const double DepartAt = 27;
        /// <summary>札が出る (0.35 秒で現れる) 時刻。</summary>
        public const double BannerAt = 1.4, BannerFade = 0.35;
        /// <summary>買ってから出発までの秒数。出発して全隻が左の外へ出るまでの秒数 (約)。</summary>
        public const double DealToDepart = 1.0, DepartSeconds = 3.5;

        // ---- 前兆の時刻 (時刻, 強さ) ----
        public static readonly double[] OmenHornTimes = { 0.3, 3.3 };
        public static readonly double[] OmenHornPower = { 0.35, 0.55 };
        /// <summary>航路の灯がともる時刻 (BGM のベルと同じ)。10 個。</summary>
        public static readonly double[] OmenBeacons = { 0.6, 1.5, 2.3, 3.0, 3.6, 4.1, 4.55, 4.95, 5.3, 5.6 };
        /// <summary>来たときの汽笛 2 回。</summary>
        public static readonly double[] ArriveHorns = { 0.0, 0.75 };

        /// <summary>旋律の音の頭 (拍。0〜31.5 の 38 音)。画面ではこの時刻にコンテナ船から荷の粒が昇る。make_bgm_convoy.py の MELODY_BEATS と同じ表 (テストで照合)。</summary>
        public static readonly double[] MelodyBeats =
        {
            0, 1, 1.5, 2, 3, 4, 5.5, 6, 7, 8, 9, 9.5, 10, 11.5, 12, 12.5, 13, 14.5, 15, 16, 17, 17.5, 18, 19, 20, 21.5, 22, 23, 24, 25, 25.5, 26, 27.5, 28, 29, 29.5, 30, 31.5,
        };

        private static double Cl(double u) => u < 0 ? 0 : u > 1 ? 1 : u;
        private static double EaseOut(double u) { u = Cl(u); return 1 - (1 - u) * (1 - u) * (1 - u); }

        /// <summary>
        /// 先頭の船が右の陰から進んだ距離 (px。画面は 1920x1080 の基準)。入るときは速く (最初の 3 秒)、そのあと秒速 85 でゆっくり。
        /// leaveAt (出発の経過秒) を過ぎたら 210·t² で加速して左へ抜ける。leaveAt が負なら出発しない。
        /// </summary>
        public static double Distance(double elapsed, double leaveAt)
        {
            if (elapsed < 0) elapsed = 0;
            double d = 520 * EaseOut(elapsed / 3.0) + 85 * elapsed;
            if (leaveAt >= 0 && elapsed > leaveAt) d += 210 * (elapsed - leaveAt) * (elapsed - leaveAt);
            return d;
        }

        /// <summary>商船団の選ぶ窓にいるとき、来てからの経過秒 (E)。それ以外は -1。残り時間 (SpecialLeft) から出すので、読み直しても同じ。</summary>
        public static double Elapsed(LineState s)
        {
            if (s == null || s.SpecialId != "convoy" || s.SpecialPhase != LineSpecialPhase.Notice) return -1;
            return Math.Max(0, Math.Min(PassSeconds, PassSeconds - s.SpecialLeft));
        }

        /// <summary>前兆の最中の経過秒 (G。0〜6)。それ以外は -1。</summary>
        public static double OmenElapsed(LineState s)
        {
            if (s == null || s.SpecialId != "convoy" || s.SpecialPhase != LineSpecialPhase.Omen) return -1;
            return Math.Max(0, Math.Min(OmenSeconds, OmenSeconds - s.SpecialLeft));
        }

        /// <summary>
        /// 出発の経過秒。店を出たとき (経過 elapsed。買ったなら bought) に決まる: 買ったら 1 秒後、買わずに出る・「あとで」は今すぐ。
        /// どちらも 27 秒より後にはならない (選ばないまま 27 秒で出発が始まっているため)。
        /// </summary>
        public static double LeaveAtOnDismiss(double elapsed, bool bought)
            => Math.Min(DepartAt, elapsed + (bought ? DealToDepart : 0));

        /// <summary>
        /// 本編の曲のいま何秒目か。0〜18 秒は頭から、18 秒に来たら 2.0 秒へ戻る (ループは 2.0〜18.0)。
        /// </summary>
        public static double MainPosition(double elapsed)
        {
            if (elapsed < 0) return 0;
            if (elapsed < Length) return elapsed;
            return Intro + (elapsed - Intro) % LoopSeconds;
        }

        /// <summary>来てからの経過秒 elapsed が、本編の何拍目か (頭の 2 秒より前は -1)。</summary>
        public static int BeatIndex(double elapsed) => elapsed < Intro ? -1 : (int)Math.Floor((elapsed - Intro) / Beat);

        /// <summary>荷の粒が昇る時刻 (経過秒)。ループ it 周目の i 番目の音。</summary>
        public static double MelodyTime(int loop, int index) => Intro + loop * LoopSeconds + MelodyBeats[index] * Beat;

        // ---- 品物の絵 (Boosts の cv_* が残っている間) ----
        /// <summary>品物ごとの絵の種類。</summary>
        public enum ItemFx { None = 0, Speed, Sale, Merge, Shield }

        public static ItemFx ItemFxOf(string boostId)
        {
            switch (boostId)
            {
                case "cv_boost": return ItemFx.Speed;
                case "cv_sale": return ItemFx.Sale;
                case "cv_catalyst": return ItemFx.Merge;
                case "cv_guard": return ItemFx.Shield;
                default: return ItemFx.None;
            }
        }

        /// <summary>この品が効く工程 (前から stageIndex 番目 / stageCount 個)。ブースト = 全部、売値 = 出荷 (最後)、触媒 = 出荷以外 (採掘〜組立)、障害よけ = 列ではなく工程の枠ぜんたい (false)。</summary>
        public static bool AffectsStage(string boostId, int stageIndex, int stageCount)
        {
            if (stageIndex < 0 || stageIndex >= stageCount) return false;
            switch (ItemFxOf(boostId))
            {
                case ItemFx.Speed: return true;
                case ItemFx.Sale: return stageIndex == stageCount - 1;
                case ItemFx.Merge: return stageIndex < stageCount - 1;
                default: return false;
            }
        }

        /// <summary>いま絵を出す品 (残りがある cv_*)。効く時間の長い順。</summary>
        public static System.Collections.Generic.List<string> ActiveItems(LineState s)
        {
            var list = new System.Collections.Generic.List<string>();
            if (s == null) return list;
            foreach (var g in LineSpecial.ConvoyGoods)
                if (s.Boosts.TryGetValue(g.Id, out var left) && left > 0) list.Add(g.Id);
            return list;
        }
    }
}
