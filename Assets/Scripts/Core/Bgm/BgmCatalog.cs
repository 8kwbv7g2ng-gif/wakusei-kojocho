using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Bgm
{
    /// <summary>どこで鳴らす曲か。</summary>
    public enum BgmUse
    {
        /// <summary>設定→サウンドの曲リストで選べる曲。</summary>
        Selectable,
        /// <summary>タイトル画面だけで鳴らす (リストに出さない)。</summary>
        Title,
        /// <summary>脱出の演出で1回だけ鳴らす (リストに出さない)。</summary>
        Escape,
    }

    /// <summary>1曲の情報 (曲名・長さ・試聴の開始位置・ループするか)。波形は BgmSynth が作る。</summary>
    public sealed class BgmTrack
    {
        public string Id { get; }
        public string Name { get; }
        public BgmUse Use { get; }
        public bool Loop { get; }
        /// <summary>曲の長さ (秒)。1周の長さ。</summary>
        public double Seconds { get; }
        /// <summary>試聴を始める位置 (秒)。</summary>
        public double PreviewStart { get; }

        public BgmTrack(string id, string name, BgmUse use, bool loop, double seconds, double previewStart)
        {
            Id = id; Name = name; Use = use; Loop = loop; Seconds = seconds; PreviewStart = previewStart;
        }

        /// <summary>リストに出す名前「01 MERGELINE Main（プロメテウス）」。</summary>
        public string Label => Id + " " + Name;

        /// <summary>長さの表示「0:19」。</summary>
        public string LengthText => BgmCatalog.Clock(Seconds);
    }

    /// <summary>
    /// 曲の一覧 (Issue #60 の「BGM 曲の割り当て」2026-12-11 決定)。曲データは Tools/bgm-proto/make_bgm.py・make_bgm2.py の試作。
    /// 05 はタイトル専用、10 は脱出のとき1回だけ、残り8曲が設定→サウンドで選べる。曲名は番号＋名前の表記のまま。
    /// 長さは試作のテンポと小節数から (bar = 240 / bpm 秒)。
    /// 試聴の開始位置は、譜面で旋律が入ってくる所 (07 は2周目から主旋律が乗る)。ほかの曲は頭から同じ形を繰り返すので頭から。
    /// </summary>
    public static class BgmCatalog
    {
        /// <summary>試聴の長さ (秒)。</summary>
        public const double PreviewSeconds = 30;
        /// <summary>初めて遊ぶときの曲。</summary>
        public const string DefaultId = "01";
        public const string TitleId = "05";
        public const string EscapeId = "10";

        private static double Bars(double bpm, int bars) => 240.0 / bpm * bars;

        public static readonly IReadOnlyList<BgmTrack> All = new[]
        {
            new BgmTrack("01", "MERGELINE Main（プロメテウス）", BgmUse.Selectable, true, Bars(100, 8), 0),
            new BgmTrack("02", "グレイシア", BgmUse.Selectable, true, Bars(72, 8), 0),
            new BgmTrack("03", "ヴォルカン", BgmUse.Selectable, true, Bars(112, 8), 0),
            new BgmTrack("04", "テンペスト・FEVER", BgmUse.Selectable, true, Bars(128, 8), 0),
            new BgmTrack("05", "Title Epic", BgmUse.Title, true, Bars(84, 12), 0),
            new BgmTrack("06", "Night Factory Chill", BgmUse.Selectable, true, Bars(76, 12), 0),
            new BgmTrack("07", "Chiptune 8bit", BgmUse.Selectable, true, Bars(144, 20), Bars(144, 4)),
            new BgmTrack("08", "Jazz Workshop", BgmUse.Selectable, true, Bars(100, 16), 0),
            new BgmTrack("09", "Space Ambient", BgmUse.Selectable, true, Bars(56, 8), 0),
            new BgmTrack("10", "Escape Clear", BgmUse.Escape, false, Bars(132, 20), 0),
        };

        /// <summary>設定の曲リスト (選べる曲だけ、番号順)。</summary>
        public static IReadOnlyList<BgmTrack> Selectable { get; } = FilterSelectable();

        private static List<BgmTrack> FilterSelectable()
        {
            var list = new List<BgmTrack>();
            foreach (var t in All) if (t.Use == BgmUse.Selectable) list.Add(t);
            return list;
        }

        public static BgmTrack Find(string id)
        {
            foreach (var t in All) if (t.Id == id) return t;
            return null;
        }

        /// <summary>保存されていた曲の id を確かめる (選べない曲・知らない曲なら既定の曲)。</summary>
        public static string SanitizeSelection(string id)
        {
            var t = Find(id);
            return t != null && t.Use == BgmUse.Selectable ? t.Id : DefaultId;
        }

        /// <summary>秒 → 「0:12」。</summary>
        public static string Clock(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            int s = (int)Math.Floor(seconds);
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
