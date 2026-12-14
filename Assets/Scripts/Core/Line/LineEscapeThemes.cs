using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 脱出 (惑星クリア) の打ち上げ演出の「差し替えパート」の Id 一覧 (Issue #182。提案 Tools/design-mock-escape-themes/spec.md)。
    /// 共通パート (船・煙・カウントダウン・ブースター分離・ワープ) は全惑星で同じで、背景・空・パーティクル・締めの効果音だけを Id で差し替える。
    /// Core は Id を持つだけ。色・粒・音の中身は Unity 側が Id で引く (Core に表示の知識を入れない)。
    /// どの惑星にどのテーマを割り当てるかは仮 (決めるのはユーザー)。変えるときは LineLayouts の escapeThemeId を直す。
    /// </summary>
    public static class LineEscapeThemes
    {
        /// <summary>今までと同じ演出 (差し替えなし)。Id が空・未知のときもこれになる。</summary>
        public const string Default = "default";
        /// <summary>プロメテウス: 夜明けの灯 (光の粒)。</summary>
        public const string Dawn = "dawn";
        /// <summary>グレイシア: オーロラ (氷の粒)。</summary>
        public const string Aurora = "aurora";
        /// <summary>ヴォルカン: 噴火 (火の粉と灰)。</summary>
        public const string Eruption = "eruption";
        /// <summary>テンペスト: 嵐 (雨と稲妻)。</summary>
        public const string Storm = "storm";
        /// <summary>エリュシオン: 光の花吹雪。</summary>
        public const string Blossom = "blossom";

        /// <summary>Unity 側が中身を持っているテーマの一覧 (Default を含む)。</summary>
        public static readonly IReadOnlyList<string> All = new[] { Default, Dawn, Aurora, Eruption, Storm, Blossom };

        /// <summary>知っている Id ならそのまま、空・未知なら Default (新しい Id を足し忘れても演出が壊れないように)。</summary>
        public static string Normalize(string id)
        {
            if (string.IsNullOrEmpty(id)) return Default;
            foreach (var known in All)
                if (string.Equals(known, id, StringComparison.Ordinal)) return known;
            return Default;
        }

        /// <summary>惑星番号の脱出演出テーマ (工場と同じ番号で引く。惑星5 = 2周目のプロメテウス)。</summary>
        public static string ForPlanet(int planet) => LineLayouts.ForPlanet(planet).EscapeThemeId;
    }
}
