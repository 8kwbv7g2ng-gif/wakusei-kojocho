using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Bgm
{
    /// <summary>
    /// 闇市の演出の時刻 (Issue #271。Tools/design-mock-blackmarket-fx/spec.md の「音」)。
    /// 曲 11 (BgmSynth) と画面の演出 (LineGame.SpecialFx.Blackmarket.cs) が同じ数字を使うための定義。
    /// 時刻は前兆の頭からの秒。前兆 0〜6 秒、前ぶれ (札が出ている間) 6〜30 秒。6.0 秒が「来た」の瞬間。
    /// </summary>
    public static class BlackmarketBeat
    {
        /// <summary>前兆の長さ (秒)。<c>LineSpecial.BlackmarketOmen</c> と同じ (テストで確かめる)。</summary>
        public const double Omen = 6.0;
        /// <summary>前ぶれの長さ (秒)。<c>LineSpecialDef.Notice</c> と同じ。</summary>
        public const double Notice = 24.0;
        /// <summary>曲 11 の長さ (前兆 + 前ぶれ)。</summary>
        public const double ApproachSeconds = Omen + Notice;
        /// <summary>曲 12 (店の中) の長さ。</summary>
        public const double ShopSeconds = 16.0;

        /// <summary>前兆の照明のちらつきの時刻。画面の暗転と音の「ジッ・パチッ」が同じ時刻に出る。どれも 1 秒に 3 回以下。</summary>
        public static readonly double[] Flicker = { 0.9, 1.05, 2.6, 3.9, 4.0, 4.9, 5.3 };

        /// <summary>心音 (ドクン・ドクッ) の始まりの秒。</summary>
        public const double HeartStart = 3.0;
        /// <summary>心音の最初の間隔 (秒)。1 拍ごとに <see cref="HeartSlope"/> ずつ短くなり、<see cref="HeartMin"/> を下回らない。</summary>
        public const double HeartInterval0 = 1.5, HeartSlope = 0.028, HeartMin = 0.74;
        /// <summary>ドクンからドクッまでの間 (秒)。</summary>
        public const double HeartSecond = 0.27;
        /// <summary>店の中の心音の間隔 (秒。カードを読むあいだ急かさないよう一定)。</summary>
        public const double ShopHeartInterval = 1.6;

        /// <summary>次の心音までの間隔: max(0.74, 1.5 − 0.028 × (今の時刻 − 3.0))。</summary>
        public static double Interval(double t) => Math.Max(HeartMin, HeartInterval0 - HeartSlope * (t - HeartStart));

        /// <summary>心音 (ドクンの頭) の時刻。end より前のもの。</summary>
        public static List<double> HeartTimes(double end)
        {
            var list = new List<double>();
            for (double t = HeartStart; t < end; t += Interval(t)) list.Add(t);
            return list;
        }

        /// <summary>直近の心音からの秒 (まだ鳴っていなければ 99)。画面の覆いの脈打ちが同じ式で動く。</summary>
        public static double HeartSince(double tau)
        {
            double t = HeartStart, last = -1;
            while (t <= tau) { last = t; t += Interval(t); }
            return last < 0 ? 99 : tau - last;
        }

        /// <summary>画面の覆いの脈打ちの強さ 0〜1.6 (ドクンで立ち、0.27 秒後のドクッで小さく立つ)。</summary>
        public static double Pulse(double tau)
        {
            double s = HeartSince(tau);
            return Math.Exp(-s * 8) + (s > HeartSecond ? 0.6 * Math.Exp(-(s - HeartSecond) * 10) : 0);
        }

        /// <summary>
        /// 前兆の頭からの秒 → 近さ (0 遠い〜1 目の前)。前兆の 6 秒で 0.30、前ぶれの 18 秒で 0.85、残り 6 秒 (目の前) で 1。
        /// </summary>
        public static double Approach(double tau)
        {
            if (tau < Omen) return 0.30 * Math.Max(0, tau) / Omen;
            if (tau < Omen + 18) return 0.30 + 0.55 * (tau - Omen) / 18;
            return Math.Min(1.0, 0.85 + 0.15 * (tau - Omen - 18) / 6);
        }
    }
}
