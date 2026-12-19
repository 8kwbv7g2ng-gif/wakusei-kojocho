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
    /// 特殊イベントの専用 BGM 1つ分 (Issue #267。古代の信号塔から)。設定の曲リストには出ない (<see cref="BgmCatalog.All"/> とは別)。
    /// 波形は Design の Tools/bgm-proto の曲を WAV (.bytes) にして Resources/Sounds に置いたもの (ブラックホールの音と同じ道)。
    /// </summary>
    public sealed class EventBgmTrack
    {
        /// <summary>Resources/Sounds のファイル名 (拡張子なし)。</summary>
        public string Cue { get; }
        /// <summary>曲番号 (仮。決めるのはマックス。Issue #267 の「決めてほしいこと」5)。</summary>
        public string Number { get; }
        public string Name { get; }
        /// <summary>1周の長さ (秒)。ループ曲は <see cref="LoopEnd"/> と同じ。</summary>
        public double Seconds { get; }
        /// <summary>ループの開始と終わり (秒)。ループしない曲は 0 と 0。頭から LoopStart までが入場、そこから LoopEnd までを繰り返す。</summary>
        public double LoopStart { get; }
        public double LoopEnd { get; }
        /// <summary>音の大きさ (0〜1。BGM の音量に掛ける。モックの仮の値)。</summary>
        public float Level { get; }
        /// <summary>true なら本編の BGM に重ねて鳴らす (BGM を止めない)。</summary>
        public bool Overlay { get; }
        public bool Loops => LoopEnd > LoopStart;

        public EventBgmTrack(string cue, string number, string name, double seconds, double loopStart, double loopEnd, float level, bool overlay)
        {
            Cue = cue; Number = number; Name = name; Seconds = seconds; LoopStart = loopStart; LoopEnd = loopEnd; Level = level; Overlay = overlay;
        }

        public string Label => Number + " " + Name;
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

        // ---- 特殊イベントの専用 BGM (Issue #267。番号・重なったときの優先は仮。決めるのはマックス) ----
        public const string TowerOmen = "tower_omen", TowerMain = "tower_main", TowerSend = "tower_send";

        /// <summary>
        /// 特殊イベントの専用 BGM。設定の曲リストには出さず、<see cref="All"/> とも別 (All の曲は BgmSynth が作るが、これは作ってある波形を読む)。
        /// 曲番号の 11〜13 は仮 (モック (Tools/design-mock-event-fx) の曲名に合わせた)。
        /// 前兆は 6.0 秒＋余韻 1.2 秒。本体は 20.0 秒で、頭 4.0 秒が入場、4.0〜20.0 秒をループ。送った音は 2.4 秒で BGM に重ねる。
        /// </summary>
        public static readonly IReadOnlyList<EventBgmTrack> Events = new[]
        {
            new EventBgmTrack(TowerOmen, "11", "古代の信号塔（前兆）", 7.2, 0, 0, 0.9f, false),
            new EventBgmTrack(TowerMain, "12", "古代の信号塔", 20.0, 4.0, 20.0, 0.9f, false),
            new EventBgmTrack(TowerSend, "13", "信号を送った音", 2.4, 0, 0, 0.9f, true),
        };

        public static EventBgmTrack FindEvent(string cue)
        {
            foreach (var t in Events) if (t.Cue == cue) return t;
            return null;
        }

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
            => t == null ? null : new BgmTrack(t.Id, t.Name, t.Use, t.Loop, t.Seconds / UrgentTempo, t.PreviewStart / UrgentTempo, UrgentTempo);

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
