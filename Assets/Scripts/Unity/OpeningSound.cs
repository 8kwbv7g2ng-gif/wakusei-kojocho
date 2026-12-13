using System;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// オープニングの音 (モック Tools/design-mock-opening の CUES を 30 秒の1本の波形にしたもの)。音声ファイルは使わない。
    /// 警報のピッ・ポー、落ちる風切り音、不時着のドン、起動音、和音、キック、カウントダウンのピッと発進の音。
    /// 純粋な関数: 同じ rate なら同じ波形になる (雑音も種を決めてある)。
    /// </summary>
    public static class OpeningSound
    {
        /// <summary>サンプリング周波数 (30 秒を1本で持つので、効果音より下げて軽くする)。</summary>
        public const int Rate = 22050;

        private static readonly double[] Am = { 220, 261.6, 329.6 }, Fm = { 174.6, 220, 261.6 }, Cm = { 196, 261.6, 329.6 }, Gm = { 196, 246.9, 293.7 };

        public static float[] Render(int rate = Rate)
        {
            var b = new float[(int)(Core.OpeningScript.Length * rate)];
            int seed = 1;
            // 0 警報: 2 音の矩形波を 3 回
            for (int i = 0; i < 3; i++) { Tone(b, rate, i, 660, .35, .12, true); Tone(b, rate, i + .4, 520, .35, .12, true); }
            // 3 落ちる風切り音 / 5.6 不時着 (ドン + 崩れる音)
            Noise(b, rate, 3, 2.6, .35, 400, 3000, seed++);
            Kick(b, rate, 5.6, 1);
            Noise(b, rate, 5.6, 1.4, .6, 1800, 120, seed++);
            // 7 目覚め: 起動のピピピピ・酸素のポーン・和音
            for (int i = 0; i < 4; i++) Tone(b, rate, 7.3 + i * .35, 880 + i * 110, .08, .12, true);
            Tone(b, rate, 8.8, 1320, .25, .12, false);
            Pad(b, rate, 7, Am, 2, .05);
            Pad(b, rate, 9, Fm, 2, .05);
            // 10 調査: 走査の音・見つけたチャイム
            Noise(b, rate, 10, 2.4, .12, 6000, 800, seed++);
            Tone(b, rate, 11.6, 1046, .4, .12, false, tri: true);
            Tone(b, rate, 11.68, 1568, .4, .08, false, tri: true);
            Pad(b, rate, 11, Cm, 2, .06);
            // 13 工場を建てる: 和音とキック、置く音、マージ
            var ch1 = new[] { Am, Fm, Cm, Gm, Am, Fm };
            for (int k = 0; k < 6; k++) Pad(b, rate, 13 + k, ch1[k], 1, .06);
            for (int i = 0; i < 12; i++) Kick(b, rate, 13 + i * .5, .5);
            foreach (var t in new[] { 0, .5, 1, 1.5, 2 }) { Noise(b, rate, 13.5 + t, .15, .5, 3000, 600, seed++); Tone(b, rate, 13.5 + t, 110, .15, .2, true); }
            Noise(b, rate, 16.2, .6, .15, 500, 5000, seed++);
            Tone(b, rate, 17.5, 1568, .5, .15, false, tri: true);
            Tone(b, rate, 17.55, 2093, .5, .1, false, tri: true);
            // 19 船を作る: 速いキックとハイハット
            var ch2 = new[] { Am, Fm, Cm, Gm, Am, Gm };
            for (int k = 0; k < 6; k++) Pad(b, rate, 19 + k, ch2[k], 1, .07);
            for (int i = 0; i < 24; i++) Kick(b, rate, 19 + i * .25, .45);
            for (int j = 0; j < 12; j++) Tone(b, rate, 19 + j * .5 + .25, 1760, .04, .05, true);
            // 25 発進: 3・2・1 のピッ (880Hz) と、発進のゴーッ (低い唸り + 高いピー)
            foreach (var t in new[] { 25, 25.7, 26.4 }) Tone(b, rate, t, 880, .3, .45, false);
            Kick(b, rate, 27.1, .9, 1.4);
            Noise(b, rate, 27.1, 1.6, .5, 300, 60, seed++);
            Tone(b, rate, 27.1, 1760, .5, .25, false);
            // 28 タイトル: 長い和音
            Pad(b, rate, 28, new double[] { 220, 277.2, 329.6, 440 }, 2.4, .08, tail: .3);
            Tone(b, rate, 28, 880, 2, .05, false);
            // 重なって割れないように軽く抑える (いちばん大きいところを 0.9 に)
            float peak = SoundSynth.Peak(b);
            if (peak > 0.9f) SoundSynth.Normalize(b, 0.9f);
            return b;
        }

        /// <summary>モックの tone(): 0.01 秒で立ち上がり、d 秒で 1/2000 まで指数で減る。</summary>
        private static void Tone(float[] b, int rate, double at, double hz, double d, double v, bool square, bool tri = false)
        {
            double tau = d / Math.Log(Math.Max(1.0001, v / 0.0005));
            var wave = square ? SoundSynth.Wave.Soft : tri ? SoundSynth.Wave.Triangle : SoundSynth.Wave.Sine;
            SoundSynth.AddNote(b, rate, at, d, hz, v, wave, 0.01, 0.03, tau);
        }

        /// <summary>モックの pad(): 三角波と、1 オクターブ上の弱いサイン。</summary>
        private static void Pad(float[] b, int rate, double at, double[] chord, double d, double v, double tail = 0)
        {
            foreach (var f in chord)
            {
                Tone(b, rate, at, f, d + tail, v, false, tri: true);
                Tone(b, rate, at, f * 2.005, d + tail, v * .3, false);
            }
        }

        /// <summary>モックの kick(): 150→40Hz に下がるサイン、0.3 秒で減る。</summary>
        private static void Kick(float[] b, int rate, double at, double v, double length = 0.3)
        {
            int s0 = (int)Math.Round(at * rate), n = (int)(length * rate);
            double phase = 0, tau = length / Math.Log(Math.Max(1.0001, v / 0.001));
            for (int i = 0; i < n && s0 + i < b.Length; i++)
            {
                double t = (double)i / rate;
                double f = 150 * Math.Pow(40.0 / 150.0, Math.Min(1.0, t / 0.25));
                phase += 2 * Math.PI * f / rate;
                double env = Math.Exp(-t / tau) * Math.Min(1.0, t / 0.002);
                b[s0 + i] += (float)(v * env * Math.Sin(phase));
            }
        }

        /// <summary>モックの noise(): 白い雑音を、f0→f1 に動く低域通過で丸め、d 秒で 1/1000 まで減らす。</summary>
        private static void Noise(float[] b, int rate, double at, double d, double v, double f0, double f1, int seed)
        {
            var rng = new Random(seed * 7919);
            int s0 = (int)Math.Round(at * rate), n = (int)(d * rate);
            double y1 = 0, y2 = 0, tau = d / Math.Log(Math.Max(1.0001, v / 0.001));
            for (int i = 0; i < n && s0 + i < b.Length; i++)
            {
                double t = (double)i / rate;
                double f = f0 * Math.Pow(f1 / f0, t / d);
                double a = 1 - Math.Exp(-2 * Math.PI * Math.Min(f, rate * 0.45) / rate);
                double x = rng.NextDouble() * 2 - 1;
                y1 += a * (x - y1);   // 2 段の低域通過 (WebAudio の biquad の傾きに近づける)
                y2 += a * (y1 - y2);
                double env = Math.Exp(-t / tau) * Math.Min(1.0, t / 0.005) * Math.Min(1.0, (n - i) / (0.01 * rate));
                b[s0 + i] += (float)(v * env * y2 * 1.6);
            }
        }
    }
}
