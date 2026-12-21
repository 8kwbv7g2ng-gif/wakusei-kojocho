using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Bgm
{
    /// <summary>
    /// 闇市の曲 2 つ (Issue #271)。Tools/bgm-proto/make_bgm_blackmarket.py (numpy・scipy の試作) の移し。
    /// 音符・音色・音量・定位・こだま・時刻の数字は試作と同じ。違いは次の 3 つだけ (BgmSynth と同じ考え方):
    /// - ノイズは C# の決まった乱数 (並びは試作の numpy と違うが、性質は同じ)
    /// - scipy の Butterworth (2 次) は同じ式の biquad で、長い持続音は 0.5 秒ずつ小分けにして作る (1 回の作業を数ミリ秒に)
    /// - ささやき (試作は FFT で周期的な雑音を作る) は、フィルタをかけた雑音の頭と尾を重ねてループの継ぎ目をなくす
    /// 11 (前兆 6 秒 + 前ぶれ 24 秒) は 1 回だけ鳴らす。12 (店の中 16 秒) は継ぎ目なしのループ。
    /// 仕上げ (こだま → 直流を引く → 音量をそろえる → tanh で丸める → 1 回だけの曲は頭と尾をフェード) は試作どおり。
    /// </summary>
    public sealed partial class BgmRender
    {
        private const double BmRms = 0.11;
        private const int BmChunk = 22050; // 小分けにする長さ (0.5 秒)

        // ================= 曲 11：前兆 + 前ぶれ (30 秒・1 回だけ) =================

        private void BlackmarketApproach()
        {
            Alloc(BlackmarketBeat.ApproachSeconds);
            _work.Add(PlanBlackmarketApproach);
        }

        private void PlanBlackmarketApproach()
        {
            const double Beat = 0.75, Bar = Beat * 4; // 80 bpm。前ぶれの 24 秒 = 8 小節
            double omen = BlackmarketBeat.Omen, notice = BlackmarketBeat.Notice, len = BlackmarketBeat.ApproachSeconds;
            double a0 = omen; // 前ぶれの始まり (= 来た瞬間)
            int n = _n;

            // 低い持続音 (D2) と、そのトライトーン (A♭2)。前兆は無音から 4 秒かけて立ち上がり、近づくほど太くなる
            Func<double, double> env = t => Math.Min(1, t / 4.0) * (0.55 + 0.45 * t / len);
            BmStream(n, 0, 0.13, 0, BmDrone(38, len, false, env));
            BmStream(n, 0, 0.06, 0.1, BmDrone(44, len, false, t => env(t) * Clamp01((t - omen) / 6)));

            // 耳鳴りのような高い音 (3150 Hz)。前兆のあいだだけ少しずつ大きく。来た瞬間に切る
            BmStream(n, 0, 0.028, -0.2, i =>
            {
                double t = (double)i / SR;
                if (t >= omen) return 0;
                double u = Clamp01((t - 1.5) / 4.5);
                return Math.Sin(2 * Math.PI * 3150 * t) * u * u;
            });

            // 照明のちらつき (画面の暗転と同時)
            for (int i = 0; i < BlackmarketBeat.Flicker.Length; i++)
            {
                int k = i;
                _work.Add(() => BmAdd(BlackmarketBeat.Flicker[k], BmFlick(), 0.22 + 0.04 * (k % 3), k % 2 != 0 ? -0.6 : 0.6, false));
            }

            // 心音: 間隔がだんだん短くなる。音量は近づくほど上がる
            BmHeartbeat(BlackmarketBeat.HeartTimes(len - 0.4), tt => 0.10 + 0.34 * Math.Min(1, tt / len), false);

            // 来る前のざあっという上昇 (3.8〜6.0 秒) と、来た瞬間の低い一撃 + 不協和の金属音
            _work.Add(() => BmAdd(3.8, BmRiser(omen - 3.8, 300, 5200), 0.09, 0, false));
            _work.Add(() => BmAdd(a0, BmThump(1.8, 62, 28, 2.2), 0.95, 0, false));
            _work.Add(() =>
            {
                int m = (int)(0.5 * SR);
                var nz = BmNoise(m);
                var f = BmBiquad.Low(900);
                for (int i = 0; i < m; i++) nz[i] = f.Process(nz[i]) * Math.Exp(-(double)i / SR * 9);
                BmAdd(a0, nz, 0.30, 0, false);
            });
            _work.Add(() => BmAdd(a0, BmClang(74), 0.060, -0.3, false));   // D5
            _work.Add(() => BmAdd(a0 + 0.03, BmClang(80), 0.050, 0.3, false)); // A♭5

            // 前ぶれ: 弦のかたまり (D3・E♭3・A♭3)。小節 4 から G♭4 などを足して、ぶつかりを強くする
            Func<double, double> envc = t => Clamp01((t - a0 + 1) / 3.0) * (0.5 + 0.5 * Clamp01((t - a0) / notice));
            BmStream(n, 0, 0.095, 0.0, BmCluster(len, new[] { 50, 51, 56 }, false, 1100, envc, 0.18, null));
            BmStream(n, 0, 0.075, 0.2, BmCluster(len, new[] { 57, 62, 66 }, false, 1800, t => envc(t) * Clamp01((t - a0 - 3 * Bar) / (2 * Bar)), 0.3, null));

            // オルゴール (前ぶれの 1 小節あとから)。2 小節の短い歌を A・B・A・B' と繰り返す。B は D の根に対してトライトーン (A♭) で終わる = 解決しない
            var pa = new[] { (0.0, 74), (1.5, 75), (2.0, 74), (3.0, 72), (4.0, 70), (6.0, 69) };
            var pb = new[] { (0.0, 74), (1.5, 75), (2.0, 74), (3.0, 72), (4.0, 70), (6.0, 68) };
            var phrases = new[] { (pa, 1, 0.14), (pb, 3, 0.16), (pa, 5, 0.19), (pb, 7, 0.22) };
            for (int pi = 0; pi < phrases.Length; pi++)
            {
                var (notes, b0, g) = phrases[pi];
                int phraseIndex = pi;
                foreach (var (bt, m) in notes)
                {
                    double at = a0 + (b0 - 1) * Bar + bt * Beat;
                    if (at + 0.3 > len) continue;
                    double pan = (bt * 2) % 2 != 0 ? -0.35 : 0.35;
                    int midi = m;
                    _work.Add(() => BmAdd(at, BmMusicBox(midi, 2.4, 1 + 0.4 * phraseIndex), g, pan, false));
                    if (pi >= 2) _work.Add(() => BmAdd(at, BmMusicBox(midi - 12, 2.4, 1.2), g * 0.7, -pan, false)); // 近づくと 1 オクターブ下も重なる
                }
            }

            // 目の前 (残り 6 秒 = 小節 6 から): D3 の震える弦と、ざあっという雑音がふくらむ
            double rampAt = a0 + 18;
            BmStream(n, 0, 0.12, -0.1, BmCluster(len, new[] { 50, 56 }, false, 2200, t => Math.Pow(Clamp01((t - rampAt) / 6), 1.3), 0, t => t <= rampAt ? 5 : t >= len ? 10 : 5 + 5 * (t - rampAt) / (len - rampAt)));
            _work.Add(() => BmAdd(rampAt, BmRiser(6.0, 500, 6500), 0.060, 0, false));

            // ささやき (人の声のような息) を前ぶれの間だけうっすら。ラジオのノイズは近づくほど増える
            _work.Add(() =>
            {
                var wh = BmWhisper(n, false, 5);
                for (int i = 0; i < n; i++) wh[i] = (float)(wh[i] * Clamp01(((double)i / SR - a0) / 6));
                BmAddFloat(wh, 0.05, 0, false);
            });
            _work.Add(() => BmCrackles(len, tt => 1.0 + 9.0 * Math.Pow(tt / len, 1.5), 0.045, false));

            _bmEcho = 0.30; _bmEchoSec = Beat * 0.75; _bmLoop = false;
        }

        // ================= 曲 12：店の中 (16 秒ループ) =================

        private void BlackmarketShop()
        {
            Alloc(BlackmarketBeat.ShopSeconds);
            _work.Add(PlanBlackmarketShop);
        }

        private void PlanBlackmarketShop()
        {
            double len = BlackmarketBeat.ShopSeconds, beat = 1.0; // 60 bpm。4 小節
            int n = _n, prime = (int)(0.2 * SR); // ループは頭の前の 0.2 秒ぶんでフィルタを温めてから作る (継ぎ目に立ち上がりの段差を出さない)
            Func<double, double> lfo = t => 0.75 + 0.25 * Math.Sin(2 * Math.PI * t / 8.0); // 8 秒周期 (16 秒に 2 回)
            BmStream(n, prime, 0.13, 0, BmDrone(38, len, true, lfo));
            BmStream(n, prime, 0.06, 0.1, BmDrone(44, len, true, lfo));
            BmStream(n, prime, 0.085, 0, BmCluster(len, new[] { 50, 51, 56 }, true, 1100, lfo, 1 / 8.0, null));
            BmStream(n, prime, 0.060, 0.2, BmCluster(len, new[] { 57, 62, 66 }, true, 1800, t => 0.6 + 0.4 * Math.Sin(2 * Math.PI * t / 16.0 + 1.0), 0.25, null));

            // 心音: 落ち着いた間隔 (1.6 秒)。ドクンの音量は一定
            var beats = new List<double>();
            for (int k = 0; k < (int)(len / BlackmarketBeat.ShopHeartInterval); k++) beats.Add(k * BlackmarketBeat.ShopHeartInterval);
            BmHeartbeat(beats, tt => 0.20, true);

            // オルゴール: A と B を 8 秒ずつ。B の終わりがトライトーン = 解決しないままループの頭へ戻る
            var pa = new[] { (0.0, 74), (1.5, 75), (2.0, 74), (3.0, 72), (4.0, 70), (6.0, 69) };
            var pb = new[] { (0.0, 74), (1.5, 75), (2.0, 74), (3.0, 72), (4.0, 70), (6.0, 68) };
            foreach (var (off, notes, g) in new[] { (0.0, pa, 0.17), (8.0, pb, 0.18) })
                foreach (var (bt, m) in notes)
                {
                    double at = off + bt * beat;
                    double pan = (bt * 2) % 2 != 0 ? -0.35 : 0.35;
                    int midi = m;
                    double gain = g;
                    _work.Add(() => BmAdd(at, BmMusicBox(midi, 3.0, 1.0), gain, pan, true));
                }

            // 店のざわめき (ささやき)・ときどき鳴るコイン・ラジオのノイズ
            _work.Add(() => BmAddFloat(BmWhisper(n, true, 7), 0.06, 0, true));
            foreach (var (ct, cm) in new[] { (2.3, 100), (5.1, 104), (7.7, 98), (11.9, 106), (13.4, 100) })
            {
                double at = ct; int midi = cm;
                _work.Add(() => BmAdd(at, BmCoin(midi), 0.040, midi % 2 != 0 ? -0.5 : 0.5, true));
            }
            _work.Add(() => BmCrackles(len, tt => 2.5, 0.040, true));

            _bmEcho = 0.28; _bmEchoSec = 0.75; _bmLoop = true;
        }

        // ================= 仕上げ (試作の finish) =================

        private double _bmEcho, _bmEchoSec;
        private bool _bmLoop;

        private void AddBlackmarketFinish()
        {
            // 1〜3 回目のこだまを順に重ねる (前の回で重ねた音にも次のこだまが付く)。1 回だけの曲は頭へ回さない
            for (int k = 1; k <= 3; k++)
            {
                int kk = k;
                _work.Add(() =>
                {
                    if (_bmEcho <= 0) return;
                    int shift = (int)(_bmEchoSec * kk * SR);
                    double g = Math.Pow(_bmEcho, kk);
                    BmRoll(_l, shift, g, _bmLoop);
                    BmRoll(_r, shift, g, _bmLoop);
                });
            }
            _work.Add(BmNormalize);
            _work.Add(BmWriteOut);
        }

        private void BmNormalize()
        {
            // 直流を引く → 全体の 2 乗平均を 0.11 にそろえる → tanh で丸める (一撃のときだけ大きくなりすぎないように)
            double ml = 0, mr = 0;
            for (int i = 0; i < _n; i++) { ml += _l[i]; mr += _r[i]; }
            ml /= _n; mr /= _n;
            double sum = 0;
            for (int i = 0; i < _n; i++)
            {
                double a = _l[i] - ml, b = _r[i] - mr;
                sum += a * a + b * b;
            }
            double rms = Math.Sqrt(sum / (2.0 * _n));
            double k = rms > 0 ? BmRms / rms : 0;
            for (int i = 0; i < _n; i++)
            {
                _l[i] = (float)(Math.Tanh((_l[i] - ml) * k / 0.8) * 0.8);
                _r[i] = (float)(Math.Tanh((_r[i] - mr) * k / 0.8) * 0.8);
            }
            if (_bmLoop) return;
            int fade = (int)(0.25 * SR), fi = (int)(0.05 * SR); // 1 回だけの曲: 尾を 0.25 秒、頭を 0.05 秒でなめらかに
            for (int i = 0; i < fade && i < _n; i++)
            {
                double g = fade > 1 ? 1 - (double)i / (fade - 1) : 0; // 試作: linspace(1, 0, fade)
                int e = _n - fade + i;
                if (e < 0) continue;
                _l[e] = (float)(_l[e] * g); _r[e] = (float)(_r[e] * g);
            }
            for (int i = 0; i < fi && i < _n; i++)
            {
                double up = fi > 1 ? (double)i / (fi - 1) : 1;
                _l[i] = (float)(_l[i] * up); _r[i] = (float)(_r[i] * up);
            }
        }

        private void BmWriteOut()
        {
            var outBuf = new float[_n * 2];
            for (int i = 0; i < _n; i++) { outBuf[2 * i] = _l[i]; outBuf[2 * i + 1] = _r[i]; }
            Result = outBuf;
            _l = _r = null;
            _tail = null;
        }

        /// <summary>a += roll(a, shift) * g。loop = false なら頭へ回さない (試作: 回ってきた分を 0 にする)。</summary>
        private static void BmRoll(float[] a, int shift, double g, bool loop)
        {
            int n = a.Length;
            if (n == 0) return;
            int s = ((shift % n) + n) % n;
            if (s == 0) return;
            if (!loop)
            {
                for (int i = n - 1; i >= s; i--) a[i] = (float)(a[i] + a[i - s] * g);
                return;
            }
            var tail = new float[s];
            Array.Copy(a, n - s, tail, 0, s);
            for (int i = n - 1; i >= s; i--) a[i] = (float)(a[i] + a[i - s] * g);
            for (int i = 0; i < s; i++) a[i] = (float)(a[i] + tail[i] * g);
        }

        // ================= 道具 =================

        private static double Clamp01(double x) => x < 0 ? 0 : x > 1 ? 1 : x;

        /// <summary>音を足す (試作の add)。start 秒の位置から。wrap ならはみ出しを頭へ回す。</summary>
        private void BmAdd(double startSec, double[] sig, double gain, double pan, bool wrap)
        {
            PanGains(gain, pan, out double gl, out double gr);
            int n = _n, i0 = (int)Math.Round(startSec * SR), len = sig.Length;
            if (wrap)
            {
                i0 = ((i0 % n) + n) % n;
                for (int i = 0; i < len && i < n; i++)
                {
                    int idx = (i0 + i) % n;
                    _l[idx] = (float)(_l[idx] + sig[i] * gl);
                    _r[idx] = (float)(_r[idx] + sig[i] * gr);
                }
                return;
            }
            for (int i = 0; i < len && i0 + i < n; i++)
            {
                _l[i0 + i] = (float)(_l[i0 + i] + sig[i] * gl);
                _r[i0 + i] = (float)(_r[i0 + i] + sig[i] * gr);
            }
        }

        private void BmAddFloat(float[] sig, double gain, double pan, bool wrap)
        {
            PanGains(gain, pan, out double gl, out double gr);
            int n = Math.Min(_n, sig.Length);
            for (int i = 0; i < n; i++) { _l[i] = (float)(_l[i] + sig[i] * gl); _r[i] = (float)(_r[i] + sig[i] * gr); }
        }

        /// <summary>長い持続音を 0.5 秒ずつ作って足す。gen は i = 0, 1, 2... の順に 1 回ずつ呼ばれる (フィルタの状態を持ってよい)。prime &gt; 0 なら、最後の prime 個を先に空打ちして温める。</summary>
        private void BmStream(int total, int prime, double gain, double pan, Func<int, double> gen)
        {
            PanGains(gain, pan, out double gl, out double gr);
            for (int a = 0; a < total; a += BmChunk)
            {
                int from = a, to = Math.Min(total, a + BmChunk);
                bool first = a == 0;
                _work.Add(() =>
                {
                    if (first && prime > 0) for (int i = Math.Max(0, total - prime); i < total; i++) gen(i);
                    for (int i = from; i < to; i++)
                    {
                        double v = gen(i);
                        _l[i] = (float)(_l[i] + v * gl);
                        _r[i] = (float)(_r[i] + v * gr);
                    }
                });
            }
        }

        private double[] BmNoise(int len)
        {
            var s = new double[len];
            if (_noise) for (int i = 0; i < len; i++) s[i] = _rng.Normal();
            return s;
        }

        private static double[] BmSawWeights(int k, double p)
        {
            var w = new double[k];
            for (int h = 1; h <= k; h++) w[h - 1] = 1.0 / Math.Pow(h, p);
            return w;
        }

        private static readonly double[] BmSaw8 = BmSawWeights(8, 1.3), BmSaw6 = BmSawWeights(6, 1.5);

        /// <summary>低い持続音。のこぎり波 2 本を少しずらして重ね、ゆっくりうなる。loop なら周期がちょうど L 秒に収まる音程にそろえる。</summary>
        private static Func<int, double> BmDrone(double m, double len, bool loop, Func<double, double> env)
        {
            double f = BgmSynth.Freq(m), f1, f2;
            if (loop) { f = Math.Round(f * len) / len; f1 = f - 1.0 / len; f2 = f + 1.0 / len; }
            else { f1 = f * Math.Pow(2, -4 / 1200.0); f2 = f * Math.Pow(2, 4 / 1200.0); }
            var lp = BmBiquad.Low(700);
            return i =>
            {
                double t = (double)i / SR;
                double s = Harmonics(2 * Math.PI * f1 * t, BmSaw8) + Harmonics(2 * Math.PI * f2 * t, BmSaw8);
                return lp.Process(s) * env(t);
            };
        }

        /// <summary>半音でぶつかる持続音 (弦のかたまり)。tremConst / tremFn は震わせる速さ (Hz。どちらも 0 / null なら震わせない)。</summary>
        private static Func<int, double> BmCluster(double len, int[] notes, bool loop, double cutoff, Func<double, double> env, double tremConst, Func<double, double> tremFn)
        {
            var freqs = new List<double>();
            foreach (int m in notes)
            {
                double f = BgmSynth.Freq(m);
                foreach (int d in new[] { -1, 1 })
                    freqs.Add(loop ? Math.Round(f * len) / len + d * (1.0 / len) : f * Math.Pow(2, d * 7 / 1200.0));
            }
            var lp = BmBiquad.Low(cutoff);
            double acc = 0;
            return i =>
            {
                double t = (double)i / SR, s = 0;
                foreach (double f in freqs) s += Harmonics(2 * Math.PI * f * t, BmSaw6);
                s = lp.Process(s);
                if (tremFn != null) { acc += tremFn(t) / SR; s *= 0.65 + 0.35 * Math.Sin(2 * Math.PI * acc); }
                else if (tremConst != 0) s *= 0.65 + 0.35 * Math.Sin(2 * Math.PI * tremConst * t);
                return s * env(t);
            };
        }

        /// <summary>ドクン (0.32 秒) → 0.27 秒あとにドクッ (0.24 秒・0.6 倍)。gainFn は鳴らす時刻から音量を決める。</summary>
        private void BmHeartbeat(List<double> times, Func<double, double> gainFn, bool wrap)
        {
            foreach (double tt in times)
            {
                double at = tt, g = gainFn(tt);
                _work.Add(() =>
                {
                    BmAdd(at, BmThump(0.32, 84, 40, 10), g, 0, wrap);
                    BmAdd(at + BlackmarketBeat.HeartSecond, BmThump(0.24, 70, 38, 13), g * 0.6, 0, wrap);
                });
            }
        }

        private double[] BmThump(double dur, double f0, double f1, double decay)
        {
            int len = (int)(dur * SR);
            var nz = BmNoise(len);
            var lp = BmBiquad.Low(700);
            var s = new double[len];
            double ph = 0;
            for (int i = 0; i < len; i++)
            {
                double t = (double)i / SR;
                double f = f1 + (f0 - f1) * Math.Exp(-t * 28);
                ph += f / SR; // cumsum(f)/SR
                s[i] = Math.Sin(2 * Math.PI * ph) * Math.Exp(-t * decay) * (1 - Math.Exp(-t * 300))
                       + lp.Process(nz[i]) * Math.Exp(-t * 45) * 0.55
                       + Math.Sin(2 * Math.PI * 190 * t) * Math.Exp(-t * 26) * 0.25;
            }
            return s;
        }

        /// <summary>蛍光灯が落ちかけるときの音 (うなり + パチッ)。</summary>
        private double[] BmFlick()
        {
            int len = (int)(0.1 * SR);
            var nz = BmNoise(len);
            var hp = BmBiquad.High(1500);
            var s = new double[len];
            for (int i = 0; i < len; i++)
            {
                double t = (double)i / SR;
                double click = hp.Process(nz[i]) * Math.Exp(-t * 120) * 0.9;
                s[i] = (Math.Sin(2 * Math.PI * 100 * t) * 0.5 + Math.Sin(2 * Math.PI * 200 * t) * 0.25) * Math.Exp(-t * 38) + click;
            }
            return s;
        }

        /// <summary>ゆがんだオルゴール。少し低めで、音程がゆっくり揺れる。</summary>
        private static double[] BmMusicBox(int m, double dur, double warp)
        {
            int len = (int)(dur * SR);
            var s = new double[len];
            double f0 = BgmSynth.Freq(m), ph = 0;
            for (int i = 0; i < len; i++)
            {
                double t = (double)i / SR;
                ph += 2 * Math.PI * f0 * Math.Pow(2, (-22 + 14 * warp * Math.Sin(2 * Math.PI * 0.7 * t)) / 1200.0) / SR;
                s[i] = (Math.Sin(ph) + 0.4 * Math.Sin(2.0 * ph) * Math.Exp(-t * 5) + 0.18 * Math.Sin(3.01 * ph) * Math.Exp(-t * 9))
                       * Math.Exp(-t * 2.0) * (1 - Math.Exp(-t * 600));
            }
            return s;
        }

        /// <summary>鈍い金属の響き (来た瞬間。ずらした 2 音 = 不協和)。</summary>
        private static double[] BmClang(int m)
        {
            int len = (int)(2.6 * SR);
            var s = new double[len];
            double f = BgmSynth.Freq(m);
            for (int i = 0; i < len; i++)
            {
                double t = (double)i / SR;
                s[i] = (Math.Sin(2 * Math.PI * f * t) + 0.55 * Math.Sin(2 * Math.PI * f * 2.76 * t) * Math.Exp(-t * 3) + 0.3 * Math.Sin(2 * Math.PI * f * 5.4 * t) * Math.Exp(-t * 7)) * Math.Exp(-t * 1.6);
            }
            return s;
        }

        private static double[] BmCoin(int m)
        {
            int len = (int)(0.5 * SR);
            var s = new double[len];
            double f = BgmSynth.Freq(m);
            for (int i = 0; i < len; i++)
            {
                double t = (double)i / SR;
                s[i] = (Math.Sin(2 * Math.PI * f * t) + 0.5 * Math.Sin(2 * Math.PI * f * 1.51 * t)) * Math.Exp(-t * 11) * (1 - Math.Exp(-t * 800));
            }
            return s;
        }

        /// <summary>ざあっと上がっていく雑音 (逆回しのシンバルのような)。0.25 秒の窓をずらしながら、窓ごとに高い音だけ通す周波数を f0 → f1 へ上げる。</summary>
        private double[] BmRiser(double dur, double f0, double f1)
        {
            int n = (int)(dur * SR), win = (int)(0.25 * SR), hop = win / 2;
            var noise = BmNoise(n + SR);
            var o = new double[n];
            for (int s0 = 0; s0 < n - win; s0 += hop)
            {
                double fc = f0 * Math.Pow(f1 / f0, (double)s0 / n);
                var hp = BmBiquad.High(Math.Min(fc, SR / 2.0 - 100));
                for (int i = 0; i < win; i++)
                {
                    double hann = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (win - 1)); // numpy.hanning
                    o[s0 + i] += hp.Process(noise[s0 + i]) * hann;
                }
            }
            for (int i = 0; i < n; i++) { double u = (double)i / SR / dur; o[i] *= u * u; }
            return o;
        }

        /// <summary>
        /// 人の声のような、息のようなささやき (母音の山を 2 つ重ねた雑音に、ゆるい強弱を付ける)。
        /// loop なら頭と尾を重ねて継ぎ目をなくす (雑音の無相関な 2 つを等パワーで混ぜる)。
        /// </summary>
        private float[] BmWhisper(int n, bool loop, int seed)
        {
            var r = new NoiseRng(seed * 7919 + 13);
            int warm = SR, fade = loop ? (int)(1.5 * SR) : 0, total = warm + n + fade;
            var voice = new float[n + fade];
            var env = new float[n + fade];
            var bpLo1 = BmBiquad.High(550); var bpHi1 = BmBiquad.Low(900);
            var bpLo2 = BmBiquad.High(1500); var bpHi2 = BmBiquad.Low(2400);
            var slow1 = BmBiquad.Low(5); var slow2 = BmBiquad.Low(5);
            for (int i = 0; i < total; i++)
            {
                double a = r.Normal(), b = r.Normal(), c = r.Normal();
                double v = bpHi1.Process(bpLo1.Process(a)) + 0.7 * bpHi2.Process(bpLo2.Process(b));
                double e = slow2.Process(slow1.Process(c));
                int k = i - warm;
                if (k < 0) continue;
                voice[k] = (float)v; env[k] = (float)e;
            }
            if (loop) { BmSeam(voice, n, fade); BmSeam(env, n, fade); }
            double sv = 0, se = 0;
            for (int i = 0; i < n; i++) { sv += (double)voice[i] * voice[i]; se += (double)env[i] * env[i]; }
            sv = Math.Sqrt(sv / n) + 1e-9; se = Math.Sqrt(se / n) + 1e-9;
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                double ev = Math.Max(0, env[i] / se);
                o[i] = (float)(voice[i] / sv * Math.Pow(ev, 1.6) * 0.5);
            }
            return o;
        }

        /// <summary>頭の fade 個を、尾の続き (a[n + i]) と等パワーで混ぜる。a[n - 1] → a[0] が滑らかにつながる。</summary>
        private static void BmSeam(float[] a, int n, int fade)
        {
            for (int i = 0; i < fade; i++)
            {
                double th = Math.PI / 2 * i / fade;
                a[i] = (float)(a[i] * Math.Sin(th) + a[n + i] * Math.Cos(th));
            }
        }

        /// <summary>ラジオのノイズのような、ぱちぱちという小さな雑音。density は 1 秒あたりの数。</summary>
        private void BmCrackles(double len, Func<double, double> density, double gain, bool wrap)
        {
            if (!_noise) return;
            double t = 0;
            while (true)
            {
                double d = density(t);
                t += -Math.Log(1 - _rng.Uniform()) / Math.Max(d, 0.05); // exponential(1/d)
                if (t >= len) break;
                int m = (int)((0.001 + _rng.Uniform() * 0.003) * SR);
                var s = new double[m];
                for (int i = 0; i < m; i++) s[i] = _rng.Normal() * (m > 1 ? 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (m - 1)) : 1);
                double g = gain * (0.4 + 0.6 * _rng.Uniform());
                double pan = -0.8 + 1.6 * _rng.Uniform();
                BmAdd(t, s, g, pan, wrap);
            }
        }
    }

    /// <summary>2 次の Butterworth (scipy の butter(2) と同じ式)。</summary>
    internal sealed class BmBiquad
    {
        private readonly double _b0, _b1, _b2, _a1, _a2;
        private double _x1, _x2, _y1, _y2;

        private BmBiquad(double b0, double b1, double b2, double a0, double a1, double a2)
        {
            _b0 = b0 / a0; _b1 = b1 / a0; _b2 = b2 / a0; _a1 = a1 / a0; _a2 = a2 / a0;
        }

        public static BmBiquad Low(double fc)
        {
            Prep(fc, out double cos, out double alpha);
            return new BmBiquad((1 - cos) / 2, 1 - cos, (1 - cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
        }

        public static BmBiquad High(double fc)
        {
            Prep(fc, out double cos, out double alpha);
            return new BmBiquad((1 + cos) / 2, -(1 + cos), (1 + cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
        }

        private static void Prep(double fc, out double cos, out double alpha)
        {
            double w0 = 2 * Math.PI * fc / BgmSynth.Rate;
            cos = Math.Cos(w0);
            alpha = Math.Sin(w0) / (2 * (1 / Math.Sqrt(2.0)));
        }

        public double Process(double x)
        {
            double y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
            return y;
        }
    }
}
