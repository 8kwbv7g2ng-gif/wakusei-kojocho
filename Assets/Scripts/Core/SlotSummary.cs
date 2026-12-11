using System;
using System.Collections.Generic;
using System.Globalization;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// タイトル画面のスロット一覧の1行分 (セーブを覗いた結果)。作るのは Unity 側 (SaveSystem.TryPeek)、文面はここ。
    /// </summary>
    public sealed class SlotSummary
    {
        /// <summary>スロット番号 (1 始まり)。</summary>
        public readonly int Slot;
        /// <summary>ファイルがある (読めるかどうかは問わない)。</summary>
        public readonly bool HasData;
        /// <summary>中身を読めた。</summary>
        public readonly bool Readable;
        /// <summary>いる惑星 (0 始まりの惑星番号)。</summary>
        public readonly int Planet;
        /// <summary>船の完成度 (0..1)。</summary>
        public readonly double Development;
        /// <summary>このデータで得た開拓データの累計 (FrontierTree.DataEarned)。</summary>
        public readonly double FrontierEarned;
        /// <summary>最後に保存した時刻 (Unix 秒。分からなければ 0)。</summary>
        public readonly long LastSavedUnix;
        /// <summary>いる惑星の名前 (プレイヤーが付けた名前があればそれ。版8)。</summary>
        public readonly string PlanetName;

        private SlotSummary(int slot, bool hasData, bool readable, int planet, double development,
            double frontierEarned, long lastSavedUnix, string planetName = null)
        {
            PlanetName = string.IsNullOrEmpty(planetName) ? PlanetSetup.DisplayName(Math.Max(0, planet)) : planetName;
            Slot = slot;
            HasData = hasData;
            Readable = readable;
            Planet = planet;
            Development = development;
            FrontierEarned = frontierEarned;
            LastSavedUnix = lastSavedUnix;
        }

        /// <summary>空きスロット。</summary>
        public static SlotSummary Empty(int slot) => new SlotSummary(slot, false, false, 0, 0, 0, 0);

        /// <summary>ファイルはあるが読めないスロット。</summary>
        public static SlotSummary Unreadable(int slot, long lastSavedUnix)
            => new SlotSummary(slot, true, false, 0, 0, 0, lastSavedUnix);

        /// <summary>読めたスロット (s が null なら読めないスロット扱い)。</summary>
        public static SlotSummary Of(int slot, GameState s, long lastSavedUnix)
            => s == null
                ? Unreadable(slot, lastSavedUnix)
                : new SlotSummary(slot, true, true, s.PlanetIndex, FactorySim.DevelopmentRate(s),
                    FrontierTree.DataEarned(s), lastSavedUnix, PlanetSetup.DisplayName(s, Math.Max(0, s.PlanetIndex)));

        /// <summary>新しい工場 (?core=2) の読めたスロット (Issue #75。s が null なら読めないスロット扱い)。開拓データはまだ無い。</summary>
        public static SlotSummary OfLine(int slot, Line.LineState s, long lastSavedUnix)
            => s == null
                ? Unreadable(slot, lastSavedUnix)
                : new SlotSummary(slot, true, true, s.Planet, s.Completion, 0, lastSavedUnix);

        /// <summary>確認の文面に入れる短い概要: 「惑星2 ヴォルカン・船の完成度 45%」(空き・読めないときはそう言う)。</summary>
        public string Brief()
        {
            if (!HasData) return "空きデータ";
            if (!Readable) return "読めないデータ";
            return $"{PlanetLabel(Planet, PlanetName)}・船の完成度 {Percent(Development)}";
        }

        /// <summary>
        /// 1行目: 「スロット1　惑星2 ヴォルカン　船の完成度 45%」。
        /// 空きは「スロット1　― 空きデータ ―」、読めないときは「スロット1　読めないデータ」。
        /// </summary>
        public string Headline()
        {
            if (!HasData) return $"スロット{Slot}　― 空きデータ ―";
            if (!Readable) return $"スロット{Slot}　読めないデータ";
            return $"スロット{Slot}　{PlanetLabel(Planet, PlanetName)}　船の完成度 {Percent(Development)}";
        }

        /// <summary>
        /// 2行目: 「最終プレイ 2026/12/09 14:30　開拓データ 累計 1234」。分からない項目・まだ無い項目は省く (何も無ければ空)。
        /// 時刻は utcOffset の時差で出す (Unity 側は端末の時差を渡す)。
        /// </summary>
        public string Details(TimeSpan utcOffset)
        {
            if (!HasData) return "";
            var parts = new List<string>();
            string date = DateText.Format(LastSavedUnix, utcOffset);
            if (date.Length > 0) parts.Add($"最終プレイ {date}");
            if (Readable && FrontierEarned >= 1) parts.Add($"開拓データ 累計 {NumFormat.Jp(FrontierEarned)}");
            return string.Join("　", parts);
        }

        /// <summary>「惑星2 ヴォルカン」(番号は 0 始まり。実績の条件文と同じ数え方)。</summary>
        public static string PlanetLabel(int planet) => PlanetLabel(planet, null);

        /// <summary>「惑星2 わが家」(name が空なら既定の名前)。</summary>
        public static string PlanetLabel(int planet, string name)
            => $"惑星{Math.Max(0, planet)} {(string.IsNullOrEmpty(name) ? PlanetSetup.DisplayName(Math.Max(0, planet)) : name)}";

        /// <summary>完成度の表示 (右カラムと同じく整数の %。0〜100 に収める)。</summary>
        public static string Percent(double rate)
            => (Math.Max(0, Math.Min(1, double.IsNaN(rate) ? 0 : rate)) * 100).ToString("F0", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>日時の表示 (スロットの最終プレイ・実績の解放日)。</summary>
    public static class DateText
    {
        /// <summary>Unix 秒を「2026/12/09 14:30」に (utcOffset の時差で)。0 以下 (分からない) なら空。</summary>
        public static string Format(long unixSeconds, TimeSpan utcOffset)
        {
            if (unixSeconds <= 0) return "";
            try
            {
                return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToOffset(utcOffset)
                    .ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);
            }
            catch (ArgumentOutOfRangeException)
            {
                return ""; // 壊れた値 (遠すぎる未来など) は出さない
            }
        }
    }
}
