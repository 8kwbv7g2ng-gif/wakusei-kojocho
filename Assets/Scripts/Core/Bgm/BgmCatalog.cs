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
        /// <summary>特殊イベントの最中だけ鳴らす (リストに出さない。闇市の 11・12。Issue #271)。</summary>
        Event,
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
        /// <summary>テンポの倍率 (1 = 元の曲)。音の高さは変えず、拍の長さだけ縮める (Issue #123 の急ぎ版)。</summary>
        public double Tempo { get; }
        /// <summary>波形を覚えておくときの名前。元の曲は Id、急ぎ版は Id + <see cref="BgmCatalog.UrgentSuffix"/>。</summary>
        public string Key => Tempo == 1 ? Id : Id + BgmCatalog.UrgentSuffix;

        public BgmTrack(string id, string name, BgmUse use, bool loop, double seconds, double previewStart, double tempo = 1)
        {
            Id = id; Name = name; Use = use; Loop = loop; Seconds = seconds; PreviewStart = previewStart; Tempo = tempo;
        }

        /// <summary>リストに出す名前「01 MERGELINE Main（プロメテウス）」。</summary>
        public string Label => Id + " " + Name;

        /// <summary>長さの表示「0:19」。</summary>
        public string LengthText => BgmCatalog.Clock(Seconds);
    }

    /// <summary>
    /// イベントの専用曲 1 つ (Issue #268 の交易UFO から)。BgmTrack と違い、波形は BgmSynth で作らず、Design が作った WAV
    /// (Resources/Sounds/〈Resource〉.bytes。16bit PCM) を読む。ループ点つき (LoopEnd &gt; LoopStart のとき、LoopEnd に来たら LoopStart へ戻る)。
    /// </summary>
    public sealed class BgmEventTrack
    {
        public string Id { get; }
        public string Name { get; }
        /// <summary>Resources/Sounds の中のファイル名 (拡張子なし)。</summary>
        public string Resource { get; }
        /// <summary>ファイルぜんたいの長さ (秒。余韻をふくむ)。</summary>
        public double Seconds { get; }
        /// <summary>ループの始まりと終わり (秒)。ループしない曲は 0・0。</summary>
        public double LoopStart { get; }
        public double LoopEnd { get; }
        /// <summary>終わりの余韻 (秒)。次の曲を重ねて始める長さ。</summary>
        public double TailSeconds { get; }

        public bool Loops => LoopEnd > LoopStart;

        public BgmEventTrack(string id, string name, string resource, double seconds, double loopStart, double loopEnd, double tailSeconds)
        {
            Id = id; Name = name; Resource = resource; Seconds = seconds; LoopStart = loopStart; LoopEnd = loopEnd; TailSeconds = tailSeconds;
        }

        public string Label => Id + " " + Name;
    }

    /// <summary>
    /// 曲の一覧 (Issue #60 の「BGM 曲の割り当て」2026-12-11 決定)。曲データは Tools/bgm-proto/make_bgm.py・make_bgm2.py の試作。
    /// 05 はタイトル専用、10 は脱出のとき1回だけ、11・12 は闇市のイベント専用 (Issue #271。急ぎ版 (1.25 倍) は掛けない)、残り8曲が設定→サウンドで選べる。曲名は番号＋名前の表記のまま。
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
        /// <summary>闇市の曲 (Issue #271)。11＝前兆＋前ぶれ (30 秒・1 回だけ)、12＝店の中 (16 秒のループ)。</summary>
        public const string BlackmarketApproachId = "13", BlackmarketShopId = "14";

        /// <summary>交易UFOの前兆の曲 (6.0 秒 + 余韻 1.2 秒。Issue #268)。</summary>
        public const string TradeUfoOmenId = "11";
        /// <summary>交易UFOが来た〜いる間の曲 (頭の 2.5 秒が「来た」、そのあと 2.5〜12.5 秒をループ。Issue #268)。</summary>
        public const string TradeUfoMainId = "12";

        private static double Bars(double bpm, int bars) => 240.0 / bpm * bars;

        /// <summary>
        /// イベントの専用曲 (設定の曲リストには出さない。<see cref="All"/> にも入れない: All は BgmSynth で作る曲だけ)。
        /// 11・12 は Tools/bgm-proto/make_bgm_tradeufo.js の wav をそのまま (ogg にすると、ループの継ぎ目に圧縮の余白が入るため)。
        /// 曲番号は既存の 01〜10 の続き。ほかのイベントの曲が増えたら、続きの番号を使う。
        /// </summary>
        public static readonly IReadOnlyList<BgmEventTrack> Events = new[]
        {
            new BgmEventTrack(TradeUfoOmenId, "交易UFO 前兆", "tradeufo_omen", 7.2, 0, 0, 1.2),
            new BgmEventTrack(TradeUfoMainId, "交易UFO 来た・いる間", "tradeufo_main", 12.5, 2.5, 12.5, 0),
        };

        public static BgmEventTrack FindEvent(string id)
        {
            foreach (var t in Events) if (t.Id == id) return t;
            return null;
        }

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
            new BgmTrack("13", "闇市 前兆（近づく）", BgmUse.Event, false, BlackmarketBeat.ApproachSeconds, 0),
            new BgmTrack("14", "闇市 店の中", BgmUse.Event, true, BlackmarketBeat.ShopSeconds, 0),
        };

        /// <summary>設定の曲リスト (選べる曲だけ、番号順)。</summary>
        public static IReadOnlyList<BgmTrack> Selectable { get; } = FilterSelectable();

        private static List<BgmTrack> FilterSelectable()
        {
            var list = new List<BgmTrack>();
            foreach (var t in All) if (t.Use == BgmUse.Selectable) list.Add(t);
            return list;
        }

        /// <summary>
        /// 酸素ラスト1分の急ぎ版のテンポ (Issue #123)。前は再生の速さを 1.25 倍にしていて音も高くなっていたので、
        /// 同じ音程のまま拍だけ詰めて作り直す。Claude Design の版が来たら差し替える。
        /// </summary>
        public const double UrgentTempo = 1.25;
        public const string UrgentSuffix = "@fast";

        /// <summary>曲の急ぎ版 (同じ曲・同じ音程で、テンポだけ <see cref="UrgentTempo"/> 倍)。</summary>
        public static BgmTrack Urgent(BgmTrack t)
            => t == null ? null : t.Use == BgmUse.Event ? t : new BgmTrack(t.Id, t.Name, t.Use, t.Loop, t.Seconds / UrgentTempo, t.PreviewStart / UrgentTempo, UrgentTempo);

        /// <summary><see cref="BgmTrack.Key"/> から曲を引く (急ぎ版も)。</summary>
        public static BgmTrack FindKey(string key)
        {
            if (key != null && key.EndsWith(UrgentSuffix, StringComparison.Ordinal))
                return Urgent(Find(key.Substring(0, key.Length - UrgentSuffix.Length)));
            return Find(key);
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
