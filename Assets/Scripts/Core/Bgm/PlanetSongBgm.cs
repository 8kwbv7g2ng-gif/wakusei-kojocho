namespace WakuseiKojocho.Core.Bgm
{
    /// <summary>
    /// 惑星の歌の専用 BGM 2 曲 (Issue #264・#358。作り方は Tools/bgm-proto/make_bgm_planetsong.py、時刻はモック Tools/design-mock-event-fx と同じ)。
    /// 設定の曲リストには出さないイベント専用の曲なので、BgmCatalog (合成する曲の一覧) には入れず、ここに分けた。
    /// 波形は Resources/Sounds の WAV (.bytes。ogg の納品物を 16bit PCM にしたもの) を読む。WebGL でも読み込みを待たずに鳴らせる。
    /// </summary>
    public static class PlanetSongBgm
    {
        /// <summary>前兆の曲 (6.0 秒 + 余韻 1.2 秒。ループなし)。</summary>
        public const string Omen = "planetsong_omen";
        /// <summary>来た〜効いている間の曲 (16.0 秒。頭の 3.2 秒が「来た」、そこから 12.8 秒がループ)。</summary>
        public const string Main = "planetsong_main";

        public const double OmenSeconds = 6.0, OmenTailSeconds = 1.2;
        /// <summary>本編の曲の「来た」1 小節 (1 回だけ) = ループの始まり。</summary>
        public const double LoopStart = 3.2;
        /// <summary>ループの終わり = 曲の終わり (16.0 秒に来たら 3.2 秒へ戻る)。</summary>
        public const double LoopEnd = 16.0;
        /// <summary>ショップが開いて歌が終わるときの消え方 (秒)。</summary>
        public const double EndFadeSeconds = 1.5;
        /// <summary>前兆をやめた (ショップを開いた・脱出など) ときの消え方 (秒)。</summary>
        public const double CutFadeSeconds = 0.3;
        /// <summary>曲が鳴っている間、ふだんの BGM に掛ける大きさ (0〜1。モックは歌だけを鳴らしたので、重なって濁らないよう下げる。仮)。</summary>
        public const double MainBgmDuck = 0.25;
        /// <summary>歌の曲の大きさ (BGM の音量に掛ける。曲の最大音量 0.46 / 0.78 をそろえる)。</summary>
        public const double OmenLevel = 1.0, MainLevel = 0.75;

        /// <summary>本編の曲の「いま何秒目か」を、経過 (来てからの秒数) から決める。16.0 秒に来たら 3.2 秒へ戻る。</summary>
        public static double MainPosition(double elapsed)
        {
            if (elapsed < 0) return 0;
            if (elapsed < LoopEnd) return elapsed;
            return LoopStart + (elapsed - LoopStart) % (LoopEnd - LoopStart);
        }
    }
}
