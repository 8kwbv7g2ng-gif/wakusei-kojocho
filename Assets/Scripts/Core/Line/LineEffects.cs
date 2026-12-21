using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>ステータスの「効いている効果」の1行 (時間で切れる効果1つ)。</summary>
    public sealed class LineEffectRow
    {
        /// <summary>行を見分けるキー (同じ効果なら同じ)。</summary>
        public string Key;
        public string Name;
        /// <summary>中身の短い説明 (「全工程の速さ +30%」など)。</summary>
        public string Detail;
        /// <summary>アイコンの右下に出す短い数字 (「+30」「×2」など。無ければ "")。</summary>
        public string Badge;
        /// <summary>アイコンの種類 (開拓ツリーのアイコン名: speed・sale・merge・shield・box・event・clock・rocket)。</summary>
        public string Icon;
        /// <summary>残りの秒数。</summary>
        public double Left;
        /// <summary>はじめの秒数の目安 (棒の長さに使う。分からなければ 0)。</summary>
        public double Total;
        /// <summary>困る効果 (赤で出す)。</summary>
        public bool Bad;
        /// <summary>残りの秒数の代わりに出す文字 (「惑星中」など。null なら Left を秒読みで出す)。Issue #271。</summary>
        public string LeftText;
        /// <summary>時間で切れない効果 (惑星の歌: 次のスキルショップが開くまで。Issue #358)。時間も棒も出さない。</summary>
        public bool Timeless;
    }

    /// <summary>
    /// いま効いている時間つきの効果の一覧 (ステータスの「効いている効果」)。見せるためだけで、状態は変えない。
    /// 並びは、困る効果が先、そのあと残りの短い順。
    /// </summary>
    public static class LineEffects
    {
        public static List<LineEffectRow> Active(LineState s)
        {
            var rows = new List<LineEffectRow>();
            if (s == null) return rows;

            // ---- 持ち時間のある品・効果 (s.Boosts) ----
            if (s.Boosts.Count > 0)
            {
                var keys = new List<string>(s.Boosts.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (var k in keys)
                {
                    double left = s.Boosts[k];
                    if (left <= 0) continue;
                    AddBoost(s, rows, k, left);
                }
            }

            // ---- 特殊イベント (効いている間) ----
            var d = LineSpecial.Find(s.SpecialId);
            if (d != null && s.SpecialPhase == LineSpecialPhase.Active && s.SpecialLeft > 0 && LineSpecial.ActiveOf(s, d) > 0)
            {
                var row = SpecialRow(s, d);
                if (row != null) rows.Add(row);
            }

            // ---- 闇市の困りもの・逆手 (この惑星のあいだ。時間では切れない。Issue #271) ----
            var black = BlackmarketRow(s);
            if (black != null) rows.Add(black);
            // ---- 惑星の歌 (時間を持たない。次のスキルショップが開くまで効いている) ----
            if (s.SongNext)
                rows.Add(new LineEffectRow
                {
                    Key = "song", Name = "惑星の歌", Icon = "event", Timeless = true,
                    Detail = LineSpecial.SongMinRarity(s) >= 2 ? "次のショップが全部エピック以上" : "次のショップが全部レア",
                });

            // ---- フルライン・着陸プロトコル ----
            if (LineRank.FullActive(s))
            {
                double b = LineRank.BonusOf(s);
                rows.Add(R("full", "フルライン", $"全工程の速さ +{b * 100:0}%", $"+{b * 100:0}", "speed", s.FullLeft, LineRank.BonusSeconds, false));
            }
            double start = LineProtocols.StartBoostLeft(s);
            if (start > 0)
                rows.Add(R("start", "始動ブースト", $"全工程の速さ ×{LineProtocols.StartBoostMultiplier:0.#}", $"×{LineProtocols.StartBoostMultiplier:0.#}", "rocket", start, start + s.PlaySeconds, false));
            if (s.TailwindLeft > 0)
                rows.Add(R("tailwind", "段位の追い風", $"全工程の速さ ×{LineProtocols.TailwindMultiplier:0.#}", $"×{LineProtocols.TailwindMultiplier:0.#}", "speed", s.TailwindLeft, LineProtocols.TailwindSeconds(s), false));

            if (LineFacilityBoost.Active(s))
                rows.Add(R("facboost", "設備ブースト", $"{StageName(s, s.BoostStage)}の設備 1 台の速さ ×{LineFacilityBoost.Multiplier:0}", $"×{LineFacilityBoost.Multiplier:0}", "speed",
                    s.BoostLeft, LineFacilityBoost.Seconds, false));

            // ---- 天気・障害 (困る効果) ----
            var w = LineEvents.Weather(s);
            if (w != LineWeather.Clear)
                rows.Add(R("weather", LineEvents.WeatherName(w), LineEvents.WeatherEffect(w), "", "event", LineEvents.WeatherSecondsLeft(s), 0, true));
            if (LineEvents.HasFault(s))
            {
                string stage = StageName(s, s.FaultStage);
                rows.Add(R("fault", "障害：" + LineEvents.FaultName(s.FaultKind), $"{stage}の速さ −{(1 - LineEvents.FaultSlow) * 100:0}%", "", "event",
                    s.FaultLeft, Math.Max(s.FaultLeft, LineFrontier.RepairSeconds(s)), true));
            }

            // 困る効果が先、そのあと残りの短い順 (同じならキーの順。並びが毎フレーム入れ替わらないように)
            rows.Sort((a, b) =>
            {
                if (a.Bad != b.Bad) return a.Bad ? -1 : 1;
                int c = a.Left.CompareTo(b.Left);
                return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
            });
            return rows;
        }

        private static void AddBoost(LineState s, List<LineEffectRow> rows, string k, double left)
        {
            if (k.StartsWith("chain:", StringComparison.Ordinal))
            {
                string stage = k.Substring(6);
                double m = LineFrontier.ChainMultiplier(s, stage);
                if (m > 1.0) rows.Add(R(k, "連鎖の勢い", $"{StageName(s, stage)}の速さ +{(m - 1) * 100:0}%", $"+{(m - 1) * 100:0}", "merge", left, LineFrontier.ChainSeconds, false));
                return;
            }
            if (k.StartsWith("bm_fix:", StringComparison.Ordinal))
            {
                string stage = k.Substring(7);
                rows.Add(R(k, "修理の熱", $"{StageName(s, stage)}の速さ ×2", "×2", "speed", left, 10, false));
                return;
            }
            switch (k)
            {
                case LineItems.LineBoost: rows.Add(R(k, "ライン ×2", "全工程の速さ ×2", "×2", "speed", left, LineItems.BoostSeconds, false)); break;
                case LineItems.SaleBoost: rows.Add(R(k, "売値 ×2", "出荷の売値 ×2", "×2", "sale", left, LineItems.BoostSeconds, false)); break;
                case "chest": rows.Add(R(k, "宝箱の追い風", $"全工程の速さ +{(LineSpecial.ChestSpeed - 1) * 100:0}%", $"+{(LineSpecial.ChestSpeed - 1) * 100:0}", "box", left, 60, false)); break;
                case "cv_boost": rows.Add(R(k, "全工程ブースト", "全工程の速さ +30%", "+30", "speed", left, 60, false)); break;
                case "cv_sale": rows.Add(R(k, "高値の契約", "出荷の売値 ×1.5", "×1.5", "sale", left, 60, false)); break;
                case "cv_catalyst": rows.Add(R(k, "合成の触媒", "マージ倍率 +1", "+1", "merge", left, 45, false)); break;
                case "cv_guard": rows.Add(R(k, "障害よけ", "障害が起きない", "", "shield", left, 180, false)); break;
                case "sh_oil":
                    if (left > 20) rows.Add(R(k, "暴走オイル", "全工程の速さ ×2 (そのあと停止)", "×2", "speed", left - 20, 60, false));
                    else rows.Add(R(k, "暴走オイルの反動", "全工程 停止", "", "event", left, 20, true));
                    break;
                case "sh_coin": rows.Add(R(k, "あやしい金貨", "障害が起きやすい", "", "event", left, 60, true)); break;
                case "sf_smuggle":
                    if (left > 30) rows.Add(R(k, "密輸ブースター", "全工程の速さ +60% (そのあと −30%)", "+60", "speed", left - 30, 60, false));
                    else rows.Add(R(k, "密輸の反動", "全工程の速さ −30%", "−30", "event", left, 30, true));
                    break;
                case "sf_contract": rows.Add(R(k, "裏取引の契約", "売値 ×2・酸素の減り ×1.5", "×2", "sale", left, 45, false)); break;
                case "sf_catalyst": rows.Add(R(k, "改造触媒", "マージ倍率 +2・障害が起きやすい", "+2", "merge", left, 45, false)); break;
                case "sf_fuel": rows.Add(R(k, "盗品の燃料", "酸素が減らない・全工程 停止", "", "clock", left, 20, false)); break;
            }
        }

        /// <summary>
        /// 闇市の品を持っているときの 1 行 (Issue #271 の決定 2)。逆手がなければ赤の「闇市の困りもの／惑星中」、
        /// 同じ困りごとが 2 つ・3 つそろえば青緑の「逆手 I／II」。品・値段・効き目は変えず、見せるだけ。
        /// </summary>
        private static LineEffectRow BlackmarketRow(LineState s)
        {
            if (s.Black.Count == 0) return null;
            int level = LineSpecial.ReversalLevel(s);
            string where = s.BlackStage == null ? "律速の工程" : StageName(s, s.BlackStage);
            var row = new LineEffectRow { Key = "bm", Icon = "event", Left = PlanetLeft, Total = PlanetLeft, LeftText = "惑星中" };
            if (level == 0)
            {
                row.Name = "闇市の困りもの";
                row.Detail = $"{where}に置いた品 ×{s.Black.Count}";
                row.Badge = $"×{s.Black.Count}";
                row.Bad = true;
                return row;
            }
            // いちばん多くそろった困りごとの逆手の説明を出す
            string bestTag = null;
            int best = 0;
            foreach (var id in s.Black)
                foreach (var g in LineSpecial.BlackGoods)
                    if (g.Id == id && LineSpecial.TagCount(s, g.Tag) > best) { best = LineSpecial.TagCount(s, g.Tag); bestTag = g.Tag; }
            row.Name = level >= 2 ? "逆手 II" : "逆手 I";
            row.Detail = $"「{bestTag}」{LineSpecial.ReversalText(bestTag, level >= 2 ? 3 : 2)}";
            row.Badge = level >= 2 ? "II" : "I";
            return row;
        }

        /// <summary>「この惑星のあいだ」の行の棒の長さ (秒。時間では切れないので棒はいつも満タン)。</summary>
        private const double PlanetLeft = 86400;

        private static LineEffectRow SpecialRow(LineState s, LineSpecialDef d)
        {
            double left = s.SpecialLeft, total = Math.Max(left, LineSpecial.ActiveOf(s, d));
            string key = "sp:" + d.Id;
            switch (d.Id)
            {
                case "meteor":
                {
                    double b = LineSpecial.MeteorMergeBonus * LineSpecial.Amp(s);
                    return R(key, d.Name, $"マージ倍率 +{b:0}", $"+{b:0}", "merge", left, total, false);
                }
                case "comet":
                {
                    double p = (LineSpecial.CometSpeedOf(s) - 1) * 100;
                    return R(key, d.Name, $"全工程の速さ +{p:0}%", $"+{p:0}", "speed", left, total, false);
                }
                case "eclipse":
                {
                    double m = LineSpecial.EclipseSaleOf(s);
                    return R(key, d.Name, $"出荷の売値 ×{m:0.##}", $"×{m:0.##}", "sale", left, total, false);
                }
                case "whale": return R(key, d.Name, "光の泡をタップで Cr", "", "credits", left, total, false);
                case "tower": return R(key, d.Name, "出荷で塔にエネルギーがたまる", "", "data", left, total, false);
                case "gravity":
                {
                    double p = (1 - LineSpecial.GravitySpeedOf(s)) * 100;
                    return R(key, d.Name, $"全工程の速さ −{p:0}%", $"−{p:0}", "event", left, total, true);
                }
                case "blackout": return R(key, d.Name, "全工程 停止", "", "event", left, total, true);
                case "quake": return R(key, d.Name, "設備が故障しやすい", "", "event", left, total, true);
                case "freeze": return R(key, d.Name, "マージできない", "", "event", left, total, true);
                case "debris": return R(key, d.Name, "盤のマスがゴミで使えなくなる", "", "event", left, total, true);
                default: return R(key, d.Name, d.Summary, "", "event", left, total, !d.Plus);
            }
        }

        private static string StageName(LineState s, string stage) => s.Layout?.Get(stage)?.Name ?? stage;

        private static LineEffectRow R(string key, string name, string detail, string badge, string icon, double left, double total, bool bad)
            => new LineEffectRow { Key = key, Name = name, Detail = detail, Badge = badge, Icon = icon, Left = Math.Max(0, left), Total = Math.Max(0, total), Bad = bad };
    }
}
