using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 新核の最初の案内 (Issue #72)。光る場所を順にタップしてもらう5つの手順。初回だけ・スキップ可。
    /// 手順の番号は端末に覚えておく (セーブの形は変えない)。0 = まだ決めていない、1〜5 = その手順の途中、
    /// 6 = 終わった、-1 = スキップした (どちらも二度と出さない)。
    /// 手順1 はショップで設備を買う (Issue #89)。1 と 2 はゲームの状態で進み、3・5 は「次へ」、4 はスキルツリーを開いて閉じたら進む (画面の側)。
    /// </summary>
    public static class LineTutorial
    {
        public const int Undecided = 0, Buy = 1, Merge = 2, Bottleneck = 3, Tree = 4, Ship = 5, Done = 6, Skipped = -1;
        public const int StepCount = 5;

        /// <summary>案内を出しているか (1〜5)。</summary>
        public static bool Active(int step) => step >= Buy && step <= Ship;

        /// <summary>手順1・2で使う工程: 一番安い工程 (同じ値段なら先の工程。惑星0 では採掘)。</summary>
        public static string TargetStage(LineState s)
        {
            if (s?.Layout == null) return null;
            LineStageDef best = null;
            foreach (var def in s.Layout.Stages)
                if (best == null || def.BasePrice < best.BasePrice) best = def;
            return best?.Id;
        }

        /// <summary>始めたばかりのデータか (どの工程も Lv1 が1台だけ・何も買っていない・マージしていない)。</summary>
        public static bool IsFresh(LineState s)
        {
            if (s?.Layout == null || s.Merges > 0) return false;
            foreach (var def in s.Layout.Stages)
            {
                if (!s.Units.TryGetValue(def.Id, out var u) || u.Count != 1 || u[0] != 1) return false;
                if (s.Bought.TryGetValue(def.Id, out var b) && b > 0) return false;
            }
            return true;
        }

        /// <summary>
        /// 画面を開いたときの手順。覚えていた手順があればそこから (途中で閉じたら再開)。
        /// まだ決めていなければ、始めたばかりのデータだけ手順1から、それ以外 (既に設備を持っている) は出さない。
        /// </summary>
        public static int Initial(int saved, LineState s)
        {
            if (saved == Skipped || saved >= Done) return saved;
            if (Active(saved)) return Advance(saved, s);
            return IsFresh(s) ? Buy : Done;
        }

        /// <summary>
        /// タイトルから入ったときの手順 (Issue #75)。
        /// 「はじめから」(newGame) は、案内を終えた・スキップしたことがあっても毎回手順1から出す。
        /// 「続きから」は、そのデータで途中だった案内だけ続きから出す。まだ決めていない・終えた・スキップしたなら出さない。
        /// </summary>
        public static int OnStart(bool newGame, int saved, LineState s)
        {
            if (newGame) return IsFresh(s) ? Buy : Done;
            return Active(saved) ? Advance(saved, s) : (saved == Skipped ? Skipped : Done);
        }

        /// <summary>ゲームの状態で済んだ手順を進める (手順1: 2台そろった、手順2: マージした)。</summary>
        public static int Advance(int step, LineState s)
        {
            string stage = TargetStage(s);
            if (stage == null) return step;
            if (step == Buy && (LineShop.Count(s, stage) >= 2 || MaxTier(s, stage) >= 2)) step = Merge;
            if (step == Merge && MaxTier(s, stage) >= 2) step = Bottleneck;
            return step;
        }

        private static int MaxTier(LineState s, string stage)
        {
            int m = 0;
            if (s.Units.TryGetValue(stage, out var u)) foreach (int t in u) m = Math.Max(m, LineUnit.Tier(t));
            return m;
        }

        /// <summary>手順の1行 (短く。mergeReady はマージの確認が出ているとき)。</summary>
        public static string Text(int step, LineState s, bool mergeReady = false)
        {
            string stage = TargetStage(s);
            var def = s?.Layout?.Get(stage);
            string name = def != null ? def.Name : "工程";
            switch (step)
            {
                case Buy:
                    // 設備はショップでだけ手に入る (Issue #89)
                    if (s != null && LineStore.IsOpen(s)) return $"ショップで「{name}」のカードを買って、{name}にもう1台置く";
                    return LineStore.SecondsLeft(s) < 0 ? "最後のラウンド。ショップはもう来ない"
                        : $"設備は1分ごとのショップで買う。次のショップまで {Math.Ceiling(LineStore.SecondsLeft(s)):0}秒";
                case Merge:
                    return mergeReady ? "「マージ」を押すと、2台が1段上の1台になる"
                        : $"{name}の同じ Lv の設備を2台タップして、マージする";
                case Bottleneck: return "「律速」が流れを止めている工程。ここを強くするとライン全体が速くなる";
                case Tree: return "スキルの一覧を開いてみる。スキルはショップで買う";
                case Ship: return "船の完成度。出荷するほど上がり、100% で船が完成";
                default: return "";
            }
        }
    }
}
