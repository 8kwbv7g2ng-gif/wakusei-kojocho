namespace WakuseiKojocho.Core.Bgm
{
    /// <summary>
    /// 商船団の専用 BGM 3 曲 (Issue #266。作り方は Tools/bgm-proto/make_bgm_convoy.py、時刻はモック Tools/design-mock-event-fx と同じ)。
    /// 惑星の歌と同じく、設定の曲リスト (BgmCatalog = 合成する曲の一覧) には入れないイベント専用の曲。
    /// 波形は Resources/Sounds の WAV (.bytes。ogg の納品物を 16bit PCM にしたもの) を読む。
    /// </summary>
    public static class ConvoyBgm
    {
        /// <summary>前兆の曲 (6.0 秒 + 余韻 1.2 秒。ループなし)。</summary>
        public const string Omen = "convoy_omen";
        /// <summary>来た〜通りかかる間の曲 (18.0 秒。頭の 2.0 秒が「来た」、そこから 16.0 秒 (8 小節) がループ)。</summary>
        public const string Main = "convoy_main";
        /// <summary>取引成立の 1 回きりの曲 (1.5 秒)。</summary>
        public const string Deal = "convoy_deal";

        public const double OmenSeconds = 6.0, OmenTailSeconds = 1.2;
        /// <summary>ループの始まり = 来た 2.0 秒の終わり。終わり = 曲の終わり (18.0 秒に来たら 2.0 秒へ戻る)。</summary>
        public const double LoopStart = 2.0, LoopEnd = 18.0;
        public const double DealSeconds = 1.5;
        /// <summary>取引成立のとき本編が小さくなる秒数。買わずに去る・出発のときも同じ (仕様: 3 秒)。</summary>
        public const double DealMainFadeSeconds = 3.0;
        /// <summary>前兆をやめた (店を開いた・脱出など) ときの消え方 (秒)。</summary>
        public const double CutFadeSeconds = 0.3;
        /// <summary>曲が鳴っている間、ふだんの BGM に掛ける大きさ (惑星の歌と同じ。仮)。</summary>
        public const double MainBgmDuck = 0.25;
        /// <summary>曲の大きさ (BGM の音量に掛ける。曲の最大音量 0.46 / 0.78 / 0.70 をそろえる。仮)。</summary>
        public const double OmenLevel = 1.0, MainLevel = 0.75, DealLevel = 0.85;
    }
}
