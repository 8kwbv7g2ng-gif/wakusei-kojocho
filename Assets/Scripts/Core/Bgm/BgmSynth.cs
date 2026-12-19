using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Bgm
{
    /// <summary>
    /// BGM の波形を作る (Issue #60)。Tools/bgm-proto/make_bgm.py・make_bgm2.py (numpy の試作) をそのまま移したもの。
    /// 音符・音色・音量・定位・こだまの数字は試作と同じ。違いは次の3つだけ:
    /// - ノイズ (ハイハット・スネア・クラップ・レコードのチリチリ) の乱数は C# の決まった乱数 (試作の numpy と並びは違うが、性質は同じ)
    /// - ループする曲は、最後の小節からはみ出した音の尾を曲の頭へ回し、両端の 0.08 秒のフェードを付けない
    ///   (試作の WAV は1回聴く用で、ループの継ぎ目で音が切れて一瞬小さくなるため)。1回だけ鳴らす曲 (脱出) は試作どおり
    /// - 一度に作らず、小節ごとに少しずつ作れる (<see cref="BgmRender.Step"/>。曲を選んだ瞬間に画面が止まらないように)
    /// 波形はステレオ (左右交互)。試作と同じ 44100Hz。
    /// </summary>
    public static class BgmSynth
    {
        public const int Rate = 44100;

        /// <summary>曲を作り始める (Step を呼んで少しずつ作る)。wrapForLoop は試作との突き合わせ用 (false で試作の WAV と同じ作り方)。</summary>
        public static BgmRender Begin(BgmTrack track, int seed = 7, bool wrapForLoop = true, bool noise = true)
        {
            var r = new BgmRender(track, seed, noise, wrapForLoop && track.Loop);
            r.Plan();
            return r;
        }

        /// <summary>一度に全部作る (テスト・書き出し用)。</summary>
        public static float[] RenderAll(BgmTrack track, int seed = 7, bool wrapForLoop = true, bool noise = true)
        {
            var r = Begin(track, seed, wrapForLoop, noise);
            while (!r.Step(int.MaxValue)) { }
            return r.Result;
        }

        internal static double Freq(double m) => 440.0 * Math.Pow(2.0, (m - 69.0) / 12.0);
    }

    /// <summary>音色 (試作の tone の kind)。</summary>
    public enum ToneKind { Sine, Tri, Saw, Brass, Square, Bell, Pluck, Rhodes }

    /// <summary>
    /// 1曲を作る途中の状態。Plan で小節ごとの作業を並べ、Step で決まった数ずつ進め、最後にこだま・フェード・音量をそろえる。
    /// </summary>
    public sealed partial class BgmRender
    {
        private const int SR = BgmSynth.Rate;
        private static readonly double Sqrt2 = Math.Sqrt(2.0);

        private readonly BgmTrack _track;
        private readonly NoiseRng _rng;
        private readonly bool _noise;
        private readonly bool _wrap;
        private readonly List<Action> _work = new List<Action>();
        private int _next;
        // 左右の波形。float にして、作る途中のメモリを半分にする (スマホのブラウザはメモリが少ない。Issue #68)
        private float[] _l, _r;
        private int _n;
        private bool _done;
        private double _echo, _echoSec;
        private bool _crackle;
        private readonly double _tempo; // 急ぎ版はテンポを上げる (どの曲も bpm にかける。音の高さはそのまま)

        /// <summary>出来上がった波形 (左右交互、-1..1)。Step が true を返すまでは null。</summary>
        public float[] Result { get; private set; }

        /// <summary>進み具合 0..1。</summary>
        public double Progress => _work.Count == 0 ? 1 : (double)_next / _work.Count;

        public BgmTrack Track => _track;

        internal BgmRender(BgmTrack track, int seed, bool noise, bool wrap)
        {
            _track = track;
            _tempo = track.Tempo > 0 ? track.Tempo : 1;
            _rng = new NoiseRng(seed);
            _noise = noise;
            _wrap = wrap;
        }

        /// <summary>作業を最大 steps 個進める。出来上がったら true。</summary>
        public bool Step(int steps)
        {
            if (_done) return true;
            for (int k = 0; k < steps && _next < _work.Count; k++) _work[_next++]();
            if (_next < _work.Count) return false;
            _done = true;
            return true;
        }

        /// <summary>作業を、おおよそ budgetMs ミリ秒ぶん進める (少なくとも1つ)。出来上がったら true。</summary>
        public bool StepFor(double budgetMs)
        {
            if (_done) return true;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                if (Step(1)) return true;
            } while (sw.Elapsed.TotalMilliseconds < budgetMs);
            return false;
        }

        // ================= 曲の中身 (試作の関数と同じ順・同じ式) =================

        /// <summary>
        /// 曲の作業を並べる。小節ごとの組み立てはここで全部走らせ、音1つ1つ (Tone・Kick など) を作業として積む
        /// (Step 1回 = 音1つ。いちばん重い音でも数ミリ秒)。ノイズの乱数はここで試作と同じ順に引いておく。
        /// </summary>
        internal void Plan()
        {
            PlanBars();
            var bars = new List<Action>(_work);
            _work.Clear();
            foreach (var bar in bars) bar(); // 小節を組み立てる = 音を積む
            AddFinishWork();
        }

        private void PlanBars()
        {
            switch (_track.Id)
            {
                case "01": Track1(100, new[] { (57, new[] { 57, 60, 64 }), (53, new[] { 53, 57, 60 }), (48, new[] { 48, 52, 55 }), (55, new[] { 55, 59, 62 }) }, "warm"); break;
                case "02": Track1(72, new[] { (48, new[] { 48, 52, 55, 59 }), (57, new[] { 57, 60, 64, 67 }), (53, new[] { 53, 57, 60, 64 }), (55, new[] { 55, 59, 62, 64 }) }, "ice"); break;
                case "03": Track1(112, new[] { (50, new[] { 50, 53, 57 }), (50, new[] { 50, 53, 57 }), (46, new[] { 46, 50, 53 }), (45, new[] { 45, 49, 52 }) }, "volcan"); break;
                case "04": Track1(128, new[] { (48, new[] { 48, 52, 55 }), (55, new[] { 55, 59, 62 }), (57, new[] { 57, 60, 64 }), (53, new[] { 53, 57, 60 }) }, "fever"); break;
                case "05": TitleEpic(); break;
                case "06": NightChill(); break;
                case "07": Chiptune(); break;
                case "08": JazzWork(); break;
                case "09": SpaceAmbient(); break;
                case "10": EscapeClear(); break;
                case "11": BlackmarketApproach(); break; // 闇市 (Issue #271。BgmSynth.Blackmarket.cs)
                case "12": BlackmarketShop(); break;
                default: throw new ArgumentException("知らない曲: " + _track.Id);
            }
        }

        private void Alloc(double seconds)
        {
            _n = (int)(seconds * SR);
            _l = new float[_n];
            _r = new float[_n];
        }

        /// <summary>make_bgm.py の track(bpm, prog, 2, style)。</summary>
        private void Track1(double bpm, (int root, int[] tones)[] prog, string style)
        {
            bpm *= _tempo;
            double beat = 60 / bpm, bar = beat * 4, total = bar * prog.Length * 2;
            Alloc(total);
            for (int rep = 0; rep < 2; rep++)
                for (int bi = 0; bi < prog.Length; bi++)
                {
                    int rr = rep, b = bi;
                    _work.Add(() => Track1Bar(beat, bar, prog, rr, b, style));
                }
        }

        private void Track1Bar(double beat, double bar, (int root, int[] tones)[] prog, int rep, int bi, string style)
        {
            var (root, tones) = prog[bi];
            double b0 = (rep * prog.Length + bi) * bar;
            for (int j = 0; j < tones.Length; j++)
                Tone(b0, tones[j], bar, style != "ice" ? ToneKind.Tri : ToneKind.Sine, 0.4, 0, 0, style != "volcan" ? 0.055 : 0.04, (j - 1) * 0.25);
            if (style == "warm")
            {
                for (int bt = 0; bt < 4; bt++)
                {
                    Kick(b0 + bt * beat, 0.18, 110, 0.35);
                    Hat(b0 + bt * beat + beat / 2, 0.05, false, 0.10, 0.2);
                    Tone(b0 + bt * beat, root - 12, beat * 0.95, ToneKind.Sine, 0.005, 0, 0, 0.20, 0);
                }
                int[] arp = { tones[0] + 12, tones[1] + 12, tones[2] + 12, tones[1] + 12, tones[0] + 24, tones[2] + 12, tones[1] + 12, tones[2] + 12 };
                for (int i = 0; i < arp.Length; i++) Tone(b0 + i * beat / 2, arp[i], beat * 0.9, ToneKind.Pluck, 0.01, 5, 0, 0.10, i % 2 != 0 ? -0.15 : 0.15);
            }
            else if (style == "ice")
            {
                Tone(b0, root - 12, bar, ToneKind.Sine, 0.2, 0, 0, 0.12, 0);
                int[] notes = { tones[2] + 12, tones[1] + 12, tones[0] + 24, tones[2] + 12 };
                for (int i = 0; i < notes.Length; i++)
                    if ((bi + i) % 3 != 2) Tone(b0 + i * beat, notes[i], beat * 1.8, ToneKind.Bell, 0.01, 2.2, 0, 0.13, (i - 1.5) * 0.2);
                Tone(b0 + beat * 1.5, tones[0] + 24, beat, ToneKind.Bell, 0.01, 3, 0, 0.05, 0.3);
            }
            else if (style == "volcan")
            {
                for (int i = 0; i < 8; i++)
                {
                    Tone(b0 + i * beat / 2, root - 12 + (i % 4 == 3 ? 12 : 0), beat * 0.45, ToneKind.Saw, 0.003, 6, 0, 0.13, 0);
                    if (i % 2 == 1) Metal(b0 + i * beat / 2, 84 + (bi % 3) * 2, 0.12, 28, 0.05, 0.25);
                }
                for (int bt = 0; bt < 4; bt++) Kick(b0 + bt * beat, 0.18, 110, 0.42);
                int[] arp = { tones[0] + 12, tones[0] + 12, tones[1] + 12, tones[0] + 12, tones[2] + 12, tones[1] + 12 };
                for (int i = 0; i < arp.Length; i++) Tone(b0 + i * beat * 2 / 3, arp[i], beat * 0.6, ToneKind.Pluck, 0.01, 7, 0, 0.07, -0.2);
            }
            else // fever
            {
                for (int bt = 0; bt < 4; bt++)
                {
                    Kick(b0 + bt * beat, 0.18, 110, 0.45);
                    if (bt % 2 == 1) Clap(b0 + bt * beat, 0.16, 0.16, 0);
                    Hat(b0 + bt * beat + beat / 2, 0.09, true, 0.12, 0.2);
                    Tone(b0 + bt * beat, root - 12, beat * 0.9, ToneKind.Tri, 0.004, 0, 0, 0.20, 0);
                    Tone(b0 + bt * beat + beat / 2, root, beat * 0.4, ToneKind.Tri, 0.004, 8, 0, 0.10, 0);
                }
                for (int i = 0; i < 16; i++)
                {
                    int m = (i % 4) switch { 0 => tones[0] + 12, 1 => tones[2] + 12, 2 => tones[1] + 12, _ => tones[2] + 12 };
                    Tone(b0 + i * beat / 4, m, beat * 0.45, ToneKind.Pluck, 0.01, 9, 0, 0.065, i % 2 != 0 ? -0.2 : 0.2);
                }
            }
        }

        private void TitleEpic()
        {
            double bpm = 84 * _tempo, beat = 60 / bpm, bar = beat * 4;
            var prog = new[] { (48, new[] { 48, 52, 55 }), (55, new[] { 55, 59, 62 }), (57, new[] { 57, 60, 64 }), (53, new[] { 53, 57, 60 }) };
            int[][] melody = { new[] { 72, 76, 79, 76 }, new[] { 74, 71, 74, 79 }, new[] { 76, 72, 76, 81 }, new[] { 77, 76, 72, 74 } };
            Alloc(bar * 4 * 3);
            _echo = 0.35; _echoSec = beat * 0.75;
            for (int rep = 0; rep < 3; rep++)
                for (int bi = 0; bi < 4; bi++)
                {
                    int rr = rep, b = bi;
                    _work.Add(() =>
                    {
                        var (root, tones) = prog[b];
                        double b0 = (rr * 4 + b) * bar;
                        for (int j = 0; j < tones.Length; j++)
                            foreach (int d in new[] { -6, 6 })
                                Tone(b0, tones[j] + 12, bar, ToneKind.Saw, 0.5, 0, d, 0.020, (j - 1) * 0.3 + d * 0.01);
                        Tone(b0, root - 12, bar, ToneKind.Sine, 0.15, 0, 0, 0.16, 0);
                        Kick(b0, 0.5, 80, 0.5); Kick(b0 + beat * 2, 0.4, 90, 0.32);
                        for (int i = 0; i < 4; i++) Tone(b0 + i * beat, melody[b][i], beat * 0.98, ToneKind.Brass, 0.06, 0, 0, 0.085, 0);
                        int[] arp4 = { tones[0] + 24, tones[1] + 24, tones[2] + 24, tones[1] + 24 };
                        for (int i = 0; i < 8; i++) Tone(b0 + i * beat / 2, arp4[i % 4], beat * 0.8, ToneKind.Bell, 0.01, 4, 0, 0.028, i % 2 != 0 ? -0.25 : 0.25);
                        if (b == 0) Hat(b0, 1.2, true, 0.05, 0);
                    });
                }
        }

        private void NightChill()
        {
            double bpm = 76 * _tempo, beat = 60 / bpm, bar = beat * 4, swing = beat * 0.12;
            var prog = new[] { (50, new[] { 53, 57, 60, 64 }), (55, new[] { 53, 59, 62, 64 }), (48, new[] { 52, 55, 59, 62 }), (57, new[] { 55, 60, 64, 67 }) };
            Alloc(bar * 4 * 3);
            _echo = 0.22; _echoSec = beat * 0.75; _crackle = true;
            for (int rep = 0; rep < 3; rep++)
                for (int bi = 0; bi < 4; bi++)
                {
                    int rr = rep, b = bi;
                    _work.Add(() =>
                    {
                        var (root, tones) = prog[b];
                        double b0 = (rr * 4 + b) * bar;
                        for (int j = 0; j < tones.Length; j++)
                        {
                            Tone(b0, tones[j] + 12, bar * 0.95, ToneKind.Rhodes, 0.02, 1.1, 0, 0.055, (j - 1.5) * 0.18);
                            Tone(b0 + beat * 2.5 + swing, tones[j] + 12, beat * 1.4, ToneKind.Rhodes, 0.01, 1.6, 0, 0.035, (j - 1.5) * 0.18);
                        }
                        Tone(b0, root - 12, beat * 1.8, ToneKind.Sine, 0.01, 0, 0, 0.20, 0);
                        Tone(b0 + beat * 2.5 + swing, root - 5, beat * 1.2, ToneKind.Sine, 0.01, 0, 0, 0.14, 0);
                        Kick(b0, 0.22, 95, 0.30); Kick(b0 + beat * 2.5 + swing, 0.2, 95, 0.22);
                        Snare(b0 + beat, 0.16, false, 0.10); Snare(b0 + beat * 3, 0.16, false, 0.10);
                        for (int i = 0; i < 8; i++)
                            Hat(b0 + i * beat / 2 + (i % 2 != 0 ? swing : 0), 0.04, false, i % 2 != 0 ? 0.045 : 0.07, 0.25);
                        int[] lead = { tones[3] + 12, tones[2] + 12, tones[1] + 12 };
                        for (int i = 0; i < 3; i++)
                            if ((b + i) % 2 == 0) Tone(b0 + (i * 1.5 + 0.5) * beat, lead[i], beat, ToneKind.Bell, 0.01, 2.5, 0, 0.045, -0.2);
                    });
                }
        }

        private void Chiptune()
        {
            double bpm = 144 * _tempo, beat = 60 / bpm, bar = beat * 4;
            var prog = new[] { (48, new[] { 48, 52, 55 }), (57, new[] { 57, 60, 64 }), (53, new[] { 53, 57, 60 }), (55, new[] { 55, 59, 62 }) };
            Alloc(bar * 4 * 5);
            for (int rep = 0; rep < 5; rep++)
                for (int bi = 0; bi < 4; bi++)
                {
                    int rr = rep, b = bi;
                    _work.Add(() =>
                    {
                        var (root, tones) = prog[b];
                        double b0 = (rr * 4 + b) * bar;
                        int[] arp = { tones[0] + 12, tones[1] + 12, tones[2] + 12, tones[0] + 24, tones[2] + 12, tones[1] + 12 };
                        for (int i = 0; i < 16; i++) Tone(b0 + i * beat / 4, arp[i % 6], beat / 4 * 0.92, ToneKind.Square, 0.002, 0, 0, 0.075, i % 2 != 0 ? -0.1 : 0.1);
                        for (int i = 0; i < 8; i++) Tone(b0 + i * beat / 2, root - 12 + (i % 4 == 2 ? 7 : 0), beat / 2 * 0.9, ToneKind.Tri, 0.002, 0, 0, 0.20, 0);
                        for (int bt = 0; bt < 4; bt++)
                        {
                            Kick(b0 + bt * beat, 0.12, 130, 0.34);
                            if (bt % 2 == 1) Snare(b0 + bt * beat, 0.09, true, 0.16);
                            Hat(b0 + bt * beat + beat / 2, 0.03, false, 0.09, 0.2);
                        }
                        if (rr % 2 == 1)
                        {
                            int[] lead = { tones[2] + 24, tones[1] + 24, tones[0] + 24, tones[1] + 24 };
                            for (int i = 0; i < 4; i++) Tone(b0 + i * beat, lead[i], beat * 0.9, ToneKind.Square, 0.003, 0, 0, 0.05, 0);
                        }
                    });
                }
        }

        private void JazzWork()
        {
            double bpm = 100 * _tempo, beat = 60 / bpm, bar = beat * 4, swing = beat * 0.14;
            var prog = new[] { (50, new[] { 53, 57, 60 }), (55, new[] { 53, 59, 62 }), (48, new[] { 52, 55, 59 }), (57, new[] { 55, 61, 64 }) };
            Alloc(bar * 4 * 4);
            _echo = 0.15; _echoSec = beat * 0.5;
            for (int rep = 0; rep < 4; rep++)
                for (int bi = 0; bi < 4; bi++)
                {
                    int rr = rep, b = bi;
                    _work.Add(() =>
                    {
                        var (root, tones) = prog[b];
                        double b0 = (rr * 4 + b) * bar;
                        int nxt = prog[(b + 1) % 4].Item1;
                        int[] walk = { root - 12, tones[0] - 12, tones[1] - 12, nxt - 13 };
                        for (int i = 0; i < 4; i++) Tone(b0 + i * beat, walk[i], beat * 0.92, ToneKind.Tri, 0.008, 0, 0, 0.20, 0);
                        for (int i = 0; i < 8; i++)
                            if (i % 2 == 0 || i == 3 || i == 7)
                            {
                                Metal(b0 + i * beat / 2 + (i % 2 != 0 ? swing : 0), 95, 0.1, 30, 0.035, 0.3);
                                Hat(b0 + i * beat / 2 + (i % 2 != 0 ? swing : 0), 0.05, false, 0.05, 0.3);
                            }
                        Hat(b0 + beat, 0.08, true, 0.07, -0.3); Hat(b0 + beat * 3, 0.08, true, 0.07, -0.3);
                        foreach (double t0 in new[] { beat * 1.5 + swing, beat * 3.5 + swing })
                            for (int j = 0; j < tones.Length; j++)
                                Tone(b0 + t0, tones[j] + 12, beat * 0.7, ToneKind.Rhodes, 0.01, 3.5, 0, 0.05, (j - 1) * 0.15);
                        int[] vib = { tones[2] + 12, tones[1] + 12, tones[0] + 12, tones[1] + 12 };
                        for (int i = 0; i < 4; i++)
                            if ((rr + b + i) % 3 != 2)
                                Tone(b0 + i * beat + (i % 2 != 0 ? swing : 0), vib[i] + 12, beat * 1.2, ToneKind.Bell, 0.01, 2.8, 0, 0.05, -0.2);
                    });
                }
        }

        private void SpaceAmbient()
        {
            double bpm = 56 * _tempo, beat = 60 / bpm, bar = beat * 4;
            var prog = new[] { (48, new[] { 52, 55, 59, 62 }), (57, new[] { 60, 64, 67, 71 }), (53, new[] { 57, 60, 64, 67 }), (55, new[] { 59, 62, 64, 67 }) };
            Alloc(bar * 4 * 2);
            _echo = 0.45; _echoSec = beat * 0.75;
            for (int rep = 0; rep < 2; rep++)
                for (int bi = 0; bi < 4; bi++)
                {
                    int rr = rep, b = bi;
                    _work.Add(() =>
                    {
                        var (root, tones) = prog[b];
                        double b0 = (rr * 4 + b) * bar;
                        for (int j = 0; j < tones.Length; j++)
                            foreach (int d in new[] { -8, 8 })
                                Tone(b0, tones[j], bar * 1.05, ToneKind.Tri, bar * 0.35, 0, d, 0.030, (j - 1.5) * 0.3 + d * 0.008, lfoHz: 0.07, lfoPhase: j);
                        Tone(b0, root - 24, bar, ToneKind.Sine, 1.0, 0, 0, 0.14, 0);
                        int[] notes = { tones[3] + 12, tones[1] + 12, tones[2] + 12 };
                        for (int i = 0; i < 3; i++)
                            if ((b * 2 + i) % 3 != 1) Tone(b0 + (i * 1.33 + 0.4) * beat, notes[i], beat * 2, ToneKind.Bell, 0.01, 1.4, 0, 0.06, (i - 1) * 0.35);
                    });
                }
        }

        private void EscapeClear()
        {
            double bpm = 132 * _tempo, beat = 60 / bpm, bar = beat * 4;
            var prog = new[] { (48, new[] { 48, 52, 55 }), (55, new[] { 55, 59, 62 }), (57, new[] { 57, 60, 64 }), (53, new[] { 53, 57, 60 }) };
            int[][] melody = { new[] { 72, 72, 76, 79 }, new[] { 79, 74, 79, 83 }, new[] { 81, 76, 81, 84 }, new[] { 79, 77, 76, 74 } };
            Alloc(bar * 4 * 5);
            _echo = 0.2; _echoSec = beat * 0.75;
            for (int rep = 0; rep < 5; rep++)
                for (int bi = 0; bi < 4; bi++)
                {
                    int rr = rep, b = bi;
                    _work.Add(() =>
                    {
                        var (root, tones) = prog[b];
                        double b0 = (rr * 4 + b) * bar;
                        for (int j = 0; j < tones.Length; j++) Tone(b0, tones[j] + 12, bar, ToneKind.Saw, 0.08, 0, 0, 0.022, (j - 1) * 0.25);
                        for (int bt = 0; bt < 4; bt++)
                        {
                            Kick(b0 + bt * beat, 0.18, 110, 0.44);
                            if (bt % 2 == 1) Clap(b0 + bt * beat, 0.16, 0.15, 0);
                            Hat(b0 + bt * beat + beat / 2, 0.09, true, 0.11, 0.2);
                            Tone(b0 + bt * beat, root - 12, beat * 0.85, ToneKind.Tri, 0.004, 0, 0, 0.20, 0);
                            Tone(b0 + bt * beat + beat / 2, root, beat * 0.4, ToneKind.Tri, 0.004, 8, 0, 0.10, 0);
                        }
                        for (int i = 0; i < 4; i++)
                        {
                            Tone(b0 + i * beat, melody[b][i], beat * 0.95, ToneKind.Brass, 0.02, 0, 0, 0.075, 0);
                            Tone(b0 + i * beat, melody[b][i] + 12, beat * 0.6, ToneKind.Bell, 0.01, 5, 0, 0.025, 0.2);
                        }
                        for (int i = 0; i < 16; i++)
                        {
                            int m = (i % 4) switch { 0 => tones[0] + 12, 1 => tones[2] + 12, 2 => tones[1] + 12, _ => tones[2] + 12 };
                            Tone(b0 + i * beat / 4, m, beat * 0.4, ToneKind.Pluck, 0.01, 9, 0, 0.045, i % 2 != 0 ? -0.2 : 0.2);
                        }
                    });
                }
        }

        // ================= 仕上げ (試作の finish・track の終わり) =================

        private float[] _tail;
        private double _scale;

        /// <summary>仕上げの作業 (チリチリ・こだま3回・フェード・音量そろえ・書き出し) を、それぞれ1つの作業として積む。</summary>
        private void AddFinishWork()
        {
            if (_track.Use == BgmUse.Event) { AddBlackmarketFinish(); return; } // 闇市の 2 曲は試作 (make_bgm_blackmarket.py) の finish と同じ仕上げ
            if (_crackle) _work.Add(AddCrackle);
            if (_echo > 0)
            {
                // 試作: 1〜3回目のこだまを順に重ねる (前の回で重ねた音にも次のこだまが付く)。roll なので頭へ回る
                for (int k = 1; k <= 3; k++)
                {
                    int shift = (int)(_echoSec * k * SR);
                    double g = Math.Pow(_echo, k);
                    _work.Add(() => Roll(_l, shift, g));
                    _work.Add(() => Roll(_r, shift, g));
                }
            }
            if (!_wrap) _work.Add(FadeEnds);
            _work.Add(MeasurePeak);
            _work.Add(WriteOut);
        }

        private void FadeEnds()
        {
            int fade = (int)(0.08 * SR);
            for (int i = 0; i < fade && i < _n; i++)
            {
                double up = fade > 1 ? (double)i / (fade - 1) : 1;
                _l[i] = (float)(_l[i] * up); _r[i] = (float)(_r[i] * up);
                int e = _n - fade + i;
                if (e < 0) continue;
                double down = fade > 1 ? 1 - (double)i / (fade - 1) : 0;
                _l[e] = (float)(_l[e] * down); _r[e] = (float)(_r[e] * down);
            }
        }

        private void MeasurePeak()
        {
            double peak = 0;
            for (int i = 0; i < _n; i++) peak = Math.Max(peak, Math.Max(Math.Abs(_l[i]), Math.Abs(_r[i])));
            _scale = peak > 0 ? 0.82 / peak : 0;
        }

        private void WriteOut()
        {
            var outBuf = new float[_n * 2];
            for (int i = 0; i < _n; i++)
            {
                outBuf[2 * i] = (float)(_l[i] * _scale);
                outBuf[2 * i + 1] = (float)(_r[i] * _scale);
            }
            Result = outBuf;
            _l = _r = null;
            _tail = null;
        }

        /// <summary>
        /// a += roll(a, shift) * g。曲全体の写しを作らず、頭へ回る分 (末尾の shift 個) だけを取っておく。
        /// 後ろから足していけば、a[i - s] はまだ足す前の値のまま読める。
        /// </summary>
        private void Roll(float[] a, int shift, double g)
        {
            int n = a.Length;
            if (n == 0) return;
            int s = ((shift % n) + n) % n;
            if (s == 0) { for (int i = 0; i < n; i++) a[i] = (float)(a[i] + a[i] * g); return; }
            if (_tail == null || _tail.Length < s) _tail = new float[s];
            Array.Copy(a, n - s, _tail, 0, s);
            for (int i = n - 1; i >= s; i--) a[i] = (float)(a[i] + a[i - s] * g);
            for (int i = 0; i < s; i++) a[i] = (float)(a[i] + _tail[i] * g);
        }

        private void AddCrackle()
        {
            // 試作: (rng.random > 0.9993) * standard_normal * 0.12。右は 37 サンプルずらした同じもの (頭の 37 個は末尾の値)。
            // 曲全体の配列は作らず、右に回す分だけ 37 個の輪で持つ
            const int Lag = 37;
            if (!_noise || _n == 0) return;
            var head = new double[Math.Min(Lag, _n)]; // 右の頭に入る末尾の値は、最後まで引いてから足す
            var ring = new double[Lag];
            for (int i = 0; i < _n; i++)
            {
                bool hit = _rng.Uniform() > 0.9993;
                double g = _rng.Normal();
                double c = hit ? g * 0.12 : 0;
                _l[i] = (float)(_l[i] + c);
                if (i >= Lag) _r[i] = (float)(_r[i] + ring[i % Lag]);
                ring[i % Lag] = c;
                int k = i - (_n - head.Length);
                if (k >= 0) head[k] = c;
            }
            // 右の頭 i < 37 には c[i - 37 + n] (末尾の値)
            for (int i = 0; i < Math.Min(Lag, _n); i++)
            {
                int src = i - Lag + _n;
                if (src < 0) continue; // 曲が 37 サンプルより短い (起きない)
                int k = src - (_n - head.Length);
                if (k >= 0 && k < head.Length) _r[i] = (float)(_r[i] + head[k]);
            }
        }

        // ================= 音を足す (試作の add とその音色) =================

        /// <summary>試作の add: start 秒の位置から足す。左右の大きさは pan で決める。ループする曲ははみ出しを頭へ回す。</summary>
        private void Put(int start, int i, double v, double gl, double gr)
        {
            int idx = start + i;
            if (idx >= _n)
            {
                if (!_wrap) return;
                idx %= _n;
            }
            _l[idx] = (float)(_l[idx] + v * gl);
            _r[idx] = (float)(_r[idx] + v * gr);
        }

        private bool Range(double startSec, int len, out int start, out int count)
        {
            start = (int)(startSec * SR);
            count = _wrap ? Math.Min(len, _n) : Math.Min(len, _n - start);
            return count > 0;
        }

        private static void PanGains(double gain, double pan, out double gl, out double gr)
        {
            gl = gain * Math.Sqrt((1 - pan) / 2) * Sqrt2;
            gr = gain * Math.Sqrt((1 + pan) / 2) * Sqrt2;
        }

        /// <summary>試作の tone。lfoHz は space_ambient のゆっくり揺れる音量 (0.75 + 0.25 sin(2π·0.07·t + j))。</summary>
        private void Tone(double startSec, double m, double dur, ToneKind kind, double attack, double decay, double detune, double gain, double pan,
            double lfoHz = 0, double lfoPhase = 0)
            => _work.Add(() => DoTone(startSec, m, dur, kind, attack, decay, detune, gain, pan, lfoHz, lfoPhase));

        private void DoTone(double startSec, double m, double dur, ToneKind kind, double attack, double decay, double detune, double gain, double pan,
            double lfoHz, double lfoPhase)
        {
            int len = (int)(dur * SR);
            if (!Range(startSec, len, out int start, out int count)) return;
            PanGains(gain, pan, out double gl, out double gr);
            double f = BgmSynth.Freq(m) * Math.Pow(2, detune / 1200.0);
            double att = Math.Max(attack, 1e-4);
            double rel = Math.Min(0.15, dur * 0.4);
            double w = 2 * Math.PI * f / SR;
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / SR;
                double s = Wave(kind, f, w, i, t);
                double env = Math.Min(1, t / att);
                if (decay != 0) env *= Math.Exp(-t * decay);
                else if (t > dur - rel) env *= Math.Max(0, (dur - t) / rel);
                if (lfoHz > 0) s *= 0.75 + 0.25 * Math.Sin(2 * Math.PI * lfoHz * t + lfoPhase);
                Put(start, i, s * env, gl, gr);
            }
        }

        private static double Wave(ToneKind kind, double f, double w, int i, double t)
        {
            double p = w * i; // 2πft
            switch (kind)
            {
                case ToneKind.Sine: return Math.Sin(p);
                case ToneKind.Tri: { double x = f * t; x -= Math.Floor(x); return 2 * Math.Abs(2 * x - 1) - 1; }
                case ToneKind.Saw: return Harmonics(p, SawWeights);
                case ToneKind.Brass: return Harmonics(p, BrassWeights);
                case ToneKind.Square: return Math.Tanh(2.5 * Math.Sin(p));
                case ToneKind.Bell: return Math.Sin(p) + 0.4 * Math.Sin(p * 2.76) * Math.Exp(-t * 6) + 0.15 * Math.Sin(p * 5.4) * Math.Exp(-t * 12);
                case ToneKind.Pluck: return Math.Sin(p) + 0.5 * Math.Sin(p * 2) + 0.2 * Math.Sin(p * 3);
                case ToneKind.Rhodes: return Math.Sin(p) + 0.35 * Math.Sin(p * 2) * Math.Exp(-t * 4) + 0.12 * Math.Sin(p * 4) * Math.Exp(-t * 9);
                default: return 0;
            }
        }

        private static readonly double[] SawWeights = { 1, 1 / 2.0, 1 / 3.0, 1 / 4.0, 1 / 5.0, 1 / 6.0 };
        private static readonly double[] BrassWeights = { 1, 1 / Math.Pow(2, 1.6), 1 / Math.Pow(3, 1.6), 1 / Math.Pow(4, 1.6), 1 / Math.Pow(5, 1.6) };

        /// <summary>Σ w[k-1]·sin(k·p)。sin(kp) = 2cos(p)·sin((k-1)p) − sin((k-2)p) で sin を1回で済ませる。</summary>
        private static double Harmonics(double p, double[] w)
        {
            double s1 = Math.Sin(p), c = 2 * Math.Cos(p), prev = 0, cur = s1, sum = w[0] * s1;
            for (int k = 1; k < w.Length; k++)
            {
                double next = c * cur - prev;
                prev = cur; cur = next;
                sum += w[k] * cur;
            }
            return sum;
        }

        private void Kick(double startSec, double dur, double baseHz, double gain) => _work.Add(() => DoKick(startSec, dur, baseHz, gain));

        private void DoKick(double startSec, double dur, double baseHz, double gain)
        {
            int len = (int)(dur * SR);
            if (!Range(startSec, len, out int start, out int count)) return;
            PanGains(gain, 0, out double gl, out double gr);
            double ph = 0;
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / SR;
                ph += (baseHz * Math.Exp(-t * 18) + 42) / SR; // cumsum(f)/SR
                Put(start, i, Math.Sin(2 * Math.PI * ph) * Math.Exp(-t * 14), gl, gr);
            }
        }

        private double[] NoiseBuf(int len)
        {
            var s = new double[len];
            if (_noise) for (int i = 0; i < len; i++) s[i] = _rng.Normal();
            return s;
        }

        private void Hat(double startSec, double dur, bool open, double gain, double pan)
        {
            var noise = NoiseBuf((int)(dur * SR)); // 乱数は積む時に試作と同じ順で引く
            _work.Add(() => DoHat(startSec, dur, open, gain, pan, noise));
        }

        private void DoHat(double startSec, double dur, bool open, double gain, double pan, double[] s)
        {
            int len = s.Length;
            if (!Range(startSec, len, out int start, out int count)) return;
            PanGains(gain, pan, out double gl, out double gr);
            double prev = 0;
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / SR;
                double d = s[i] - prev; // diff (ざっくり高い音だけ)
                prev = s[i];
                Put(start, i, d * Math.Exp(-t * (open ? 10 : 30)) * 0.5, gl, gr);
            }
        }

        private void Snare(double startSec, double dur, bool chip, double gain)
        {
            var noise = NoiseBuf((int)(dur * SR));
            _work.Add(() => DoSnare(startSec, chip, gain, noise));
        }

        private void DoSnare(double startSec, bool chip, double gain, double[] s)
        {
            int len = s.Length;
            if (!chip)
            {
                // np.convolve(s, ones(24)/24, mode='same') * 2.2 : i-12..i+11 の平均
                var c = new double[len];
                for (int i = 0; i < len; i++)
                {
                    double sum = 0;
                    for (int k = i - 12; k <= i + 11; k++) if (k >= 0 && k < len) sum += s[k];
                    c[i] = sum / 24 * 2.2;
                }
                s = c;
            }
            if (!Range(startSec, len, out int start, out int count)) return;
            PanGains(gain, 0, out double gl, out double gr);
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / SR;
                Put(start, i, s[i] * Math.Exp(-t * 22) * 0.55, gl, gr);
            }
        }

        private void Clap(double startSec, double dur, double gain, double pan)
        {
            var noise = NoiseBuf((int)(dur * SR));
            _work.Add(() => DoClap(startSec, gain, pan, noise));
        }

        private void DoClap(double startSec, double gain, double pan, double[] s)
        {
            int len = s.Length;
            if (!Range(startSec, len, out int start, out int count)) return;
            PanGains(gain, pan, out double gl, out double gr);
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / SR;
                double env = Math.Exp(-t * 35) + 0.6 * Math.Exp(-Math.Abs(t - 0.02) * 60) + 0.5 * Math.Exp(-Math.Abs(t - 0.04) * 50);
                Put(start, i, s[i] * env * 0.4, gl, gr);
            }
        }

        private void Metal(double startSec, double m, double dur, double decay, double gain, double pan)
            => _work.Add(() => DoMetal(startSec, m, dur, decay, gain, pan));

        private void DoMetal(double startSec, double m, double dur, double decay, double gain, double pan)
        {
            int len = (int)(dur * SR);
            if (!Range(startSec, len, out int start, out int count)) return;
            PanGains(gain, pan, out double gl, out double gr);
            double f = BgmSynth.Freq(m);
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / SR;
                double p = 2 * Math.PI * f * t;
                double v = (Math.Sin(p) + 0.6 * Math.Sin(p * 1.51) + 0.3 * Math.Sin(p * 2.09)) * Math.Exp(-t * decay);
                Put(start, i, v, gl, gr);
            }
        }
    }

    /// <summary>ノイズ用の決まった乱数 (xorshift)。同じ seed なら毎回同じ曲になる。</summary>
    internal sealed class NoiseRng
    {
        private ulong _x;
        private double _spare;
        private bool _hasSpare;

        public NoiseRng(int seed) { _x = 0x9E3779B97F4A7C15UL ^ (ulong)(uint)seed; if (_x == 0) _x = 1; }

        public double Uniform()
        {
            _x ^= _x << 13; _x ^= _x >> 7; _x ^= _x << 17;
            return (_x >> 11) * (1.0 / 9007199254740992.0);
        }

        public double Normal()
        {
            if (_hasSpare) { _hasSpare = false; return _spare; }
            double u, v, s;
            do { u = Uniform() * 2 - 1; v = Uniform() * 2 - 1; s = u * u + v * v; } while (s >= 1 || s == 0);
            double m = Math.Sqrt(-2 * Math.Log(s) / s);
            _spare = v * m; _hasSpare = true;
            return u * m;
        }
    }
}
