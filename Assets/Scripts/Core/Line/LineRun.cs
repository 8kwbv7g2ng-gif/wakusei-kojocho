using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>設定の「記録」(ランが終わっても残るもの)。</summary>
    public readonly struct LineRecords
    {
        /// <summary>いま持っている開拓ポイント (◈)。</summary>
        public readonly double Points;
        /// <summary>開拓ツリーで買った段 / 全部の段 (追加予定のノードは数えない)。</summary>
        public readonly int TreeLevels, TreeTotal;
        /// <summary>達成した実績 / 全部の実績。</summary>
        public readonly int Achievements, AchievementTotal;
        /// <summary>いちばん遠くまで行った惑星。</summary>
        public readonly int Farthest;

        public LineRecords(double points, int treeLevels, int treeTotal, int achievements, int achievementTotal, int farthest)
        {
            Points = points; TreeLevels = treeLevels; TreeTotal = treeTotal;
            Achievements = achievements; AchievementTotal = achievementTotal; Farthest = farthest;
        }
    }

    /// <summary>
    /// ラン (惑星0 から始めて、酸素切れのやり直しと脱出をくり返す1回の挑戦) の区切り。設定の見直し
    /// (モック Tools/design-mock-settings・design-mock-settings-title・design-mock-title の「新しく発進」)。
    ///
    /// - 「いまのランをやめる」(設定のデータ) と「消して新しく発進」(タイトル) は、どちらもいまのランを終わりにして惑星0 から始め直す。
    ///   酸素切れ・脱出のような内訳は無いが、持ち越せずに消えるクレジットだけは開拓ポイントにする (<see cref="CreditPoints"/>。Issue #169)。
    /// - ランが終わっても残るもの: 開拓ポイント・開拓ツリー・実績・図鑑・通算の記録 (マージ回数・遊んだ時間・出荷)・脱出とやり直しの回数・
    ///   いちばん遠くまで行った惑星。
    /// - 残らないもの: 工場・クレジット・惑星のスキルツリー・着陸プロトコル・アイテム・特殊イベントの持ち越し。
    /// </summary>
    public static class LineRun
    {
        /// <summary>読み込みで受け付ける「いちばん遠く」の上限 (壊れた値の歯止め)。</summary>
        public const int MaxPlanetRecord = 999;

        // ---- ランの終わりのクレジット → 開拓ポイント (Issue #169) ----
        // 脱出ではクレジットは次の惑星へ全部持っていくので、消えるのはランを終えるときだけ。そこで残った分を ◈ にする。
        // 1周目は 2,000 Cr で ◈1 (周回の倍率で目標が増える分、必要な Cr も増やす)。多くても ◈3 (脱出1回ぶんくらい) まで。
        // 始めのお金 (着陸資金込みで多くて 700 Cr ほど) では ◈0 なので、発進してすぐやめるのをくり返しても増えない。
        public const double CreditsPerPoint = 2000;
        public const double MaxCreditPoints = 3;

        /// <summary>ランを終えたときに、残ったクレジットからもらえる開拓ポイント (整数。0〜<see cref="MaxCreditPoints"/>)。</summary>
        public static double CreditPoints(LineState s)
        {
            if (s == null || !(s.Credits > 0)) return 0;
            double per = CreditsPerPoint * LineFrontier.LapMultiplier(s.Planet);
            return Math.Min(MaxCreditPoints, Math.Floor(s.Credits / per + 1e-9));
        }

        /// <summary>確認の画面に出す一言 (「残りの 3,200 Cr は 開拓ポイント ◆1 になります。」)。</summary>
        public static string CreditNote(LineState s)
        {
            if (s == null) return "開拓ポイントはもらえません。";
            double p = CreditPoints(s);
            return p > 0
                ? $"残りの {Math.Floor(s.Credits):#,0} Cr は 開拓ポイント ◆{p:0} になります。"
                : $"残りの Cr は {CreditsPerPoint * LineFrontier.LapMultiplier(s.Planet):#,0} Cr ごとに ◆1 になります (いまは ◆0)。";
        }

        /// <summary>いちばん遠くまで行った惑星 (記録といまの惑星の大きい方)。</summary>
        public static int Farthest(LineState s) => s == null ? 0 : Math.Max(Math.Max(0, s.BestPlanet), Math.Max(0, s.Planet));

        /// <summary>
        /// いまのランを終わりにして、惑星0 の新しいランを作る (開拓ポイントは残ったクレジットの分 <see cref="CreditPoints"/> だけ足す)。元の状態は変えない。
        /// seed は着陸プロトコルの引き (ランごとに変える)。
        /// </summary>
        public static LineState Abandon(LineState s, int seed)
        {
            var n = LineState.NewGame();
            if (s != null)
            {
                // ラン中なら残ったクレジットを開拓ポイントに (やめた印のあとで呼ばれても、ここで1回だけ)
                double cp = CreditPoints(s);
                n.Frontier = s.Frontier + cp;
                n.FrontierEarned = s.FrontierEarned + cp;
                foreach (var kv in s.FrontierTree) n.FrontierTree[kv.Key] = kv.Value;
                n.Achievements.UnionWith(s.Achievements);
                n.Codex.UnionWith(s.Codex);
                n.Escapes = s.Escapes;
                n.Retries = s.Retries;
                n.AutoMergeOff = s.AutoMergeOff;
                n.PastMerges = s.PastMerges + s.Merges;
                n.PastPlaySeconds = s.PastPlaySeconds + s.PlaySeconds;
                n.PastShipped = s.PastShipped + s.Shipped;
                n.BestPlanet = Farthest(s);
            }
            n.Credits = LineFrontier.StartCredits(n); // 開拓ツリー「着陸資金」込みの始めのお金
            LineUfo.Plan(n);
            LineEvents.Plan(n);
            LineProtocols.StartRun(n, seed);
            LineProtocols.Land(n);
            LineFrontier.Arrive(n); // 船の下準備・出だしの勢い (開拓ツリー)
            return n;
        }

        /// <summary>設定の「記録」。</summary>
        public static LineRecords Records(LineState s)
        {
            int treeTotal = 0;
            foreach (var node in LineFrontier.Nodes) if (!node.Planned) treeTotal += node.MaxLevel;
            if (s == null) return new LineRecords(0, 0, treeTotal, 0, LineAchievements.All.Count, 0);
            int got = 0;
            foreach (var a in LineAchievements.All) if (s.Achievements.Contains(a.Id)) got++;
            return new LineRecords(s.Frontier, LineFrontier.LevelsBought(s), treeTotal, got, LineAchievements.All.Count, Farthest(s));
        }
    }
}
