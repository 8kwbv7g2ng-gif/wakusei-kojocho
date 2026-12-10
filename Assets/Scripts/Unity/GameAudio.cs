using System;
using System.Collections.Generic;
using UnityEngine;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>効果音の種類 (鳴らす場面ごと)。</summary>
    public enum Sfx
    {
        /// <summary>鉱脈のタップ (手掘り)。1種類 (E5)。</summary>
        Tap,
        /// <summary>クリティカル (通常のタップより明るく強い)。</summary>
        Critical,
        /// <summary>星のかけら・装飾品を見つけた (キラキラした3音)。</summary>
        Star,
        /// <summary>設備の配置 (コトッ)。</summary>
        Place,
        /// <summary>撤去 (配置より低い)。</summary>
        Remove,
        /// <summary>購入・強化・レシピの切替・売却 (コインっぽい上昇音)。</summary>
        Purchase,
        /// <summary>買えない・置けないなどの失敗 (低いブッ)。</summary>
        Fail,
        /// <summary>ボタン (ごく小さいクリック)。</summary>
        Click,
        /// <summary>目標達成・実績の解放・船の完成・惑星への到着 (小さなファンファーレ)。</summary>
        Fanfare,
        /// <summary>ごほうびゲージの発動 (力強い上昇音)。</summary>
        Boost,
        /// <summary>ピッケルの1振り (カツッ: 金属の高い音 + 岩の低い音)。</summary>
        Dig,
        /// <summary>ドリル (ピッケルの最終段階) の1振り (短いギュイン: 唸る低音 + こすれる雑音)。</summary>
        Drill,
        /// <summary>収取場所からの受け取り (チャリン: 明るい2音。購入のコインの音とは別の高さ)。</summary>
        Collect,
    }

    /// <summary>
    /// 音の波形をコードで作る (音声ファイルは使わない)。どれも純粋な関数で、同じ引数なら同じ波形になる。
    /// 音色は「SF の工場」: 短く軽い電子音 (サイン波・三角波・奇数倍音を少し足した柔らかい矩形波) に、
    /// 立ち上がりと指数の減衰を掛けたもの。出だしと終わりは 0 に寄せる (プツッと鳴らないように)。
    /// </summary>
    public static class SoundSynth
    {
        /// <summary>効果音のサンプリング周波数。</summary>
        public const int SfxRate = 44100;
        /// <summary>BGM のサンプリング周波数 (柔らかい音だけなので低めにして、作る時間とメモリを抑える)。</summary>
        public const int BgmRate = 22050;
        /// <summary>タップの音の高さ (MIDI。E5。フェーズ1でコンボの段による高さの変化はなくし、1種類にした)。</summary>
        public const int TapMidi = 76;

        /// <summary>BGM のコード進行 (Am – F – C – G)。1つのコードの長さ (秒) とコードの数でループの長さが決まる。</summary>
        public const double BgmChordSeconds = 6.0;
        /// <summary>コードの構成音 (MIDI ノート番号。ルート音を最後に低く足す)。声部が大きく跳ばないように並べてある。</summary>
        private static readonly int[][] BgmChords =
        {
            new[] { 57, 60, 64, 45 }, // Am: A3 C4 E4 / A2
            new[] { 57, 60, 65, 41 }, // F : A3 C4 F4 / F2
            new[] { 55, 60, 64, 48 }, // C : G3 C4 E4 / C3
            new[] { 55, 59, 62, 43 }, // G : G3 B3 D4 / G2
        };
        /// <summary>アルペジオで鳴らす構成音の順番 (1コードに8音。0..2 = 上の3音)。</summary>
        private static readonly int[] ArpPattern = { 0, 1, 2, 1, 0, 2, 1, 2 };

        /// <summary>BGM のループの長さ (秒)。</summary>
        public static double BgmLoopSeconds => BgmChordSeconds * BgmChords.Length;

        public enum Wave { Sine, Triangle, Soft }

        /// <summary>MIDI のノート番号 → 周波数 (A4 = 69 = 440Hz)。</summary>
        public static double MidiToHz(double midi) => 440.0 * Math.Pow(2.0, (midi - 69.0) / 12.0);

        /// <summary>音の長さ (秒)。鳴らしすぎ防止の「いま鳴っている数」の見積もりにも使う。</summary>
        public static double SfxSeconds(Sfx id)
        {
            switch (id)
            {
                case Sfx.Tap: return 0.14;
                case Sfx.Critical: return 0.26;
                case Sfx.Star: return 0.55;
                case Sfx.Place: return 0.16;
                case Sfx.Remove: return 0.22;
                case Sfx.Purchase: return 0.36;
                case Sfx.Fail: return 0.24;
                case Sfx.Click: return 0.06;
                case Sfx.Dig: return 0.13;
                case Sfx.Drill: return 0.2;
                case Sfx.Collect: return 0.32;
                case Sfx.Fanfare: return 1.05;
                case Sfx.Boost: return 0.8;
                default: return 0.2;
            }
        }

        /// <summary>音の大きさの山 (0..1)。小さいほど控えめ (クリックはごく小さく)。</summary>
        public static float SfxPeak(Sfx id)
        {
            switch (id)
            {
                case Sfx.Click: return 0.36f; // UI 修正 第3弾: 0.22 → 0.36 (スマホのスピーカーで聞こえなかった)
                case Sfx.Dig: return 0.5f;
                case Sfx.Drill: return 0.42f;
                case Sfx.Collect: return 0.55f;
                case Sfx.Tap: return 0.5f;
                case Sfx.Place: return 0.6f;
                case Sfx.Remove: return 0.6f;
                case Sfx.Fail: return 0.5f;
                default: return 0.7f;
            }
        }

        /// <summary>効果音1つ分の波形 (モノラル、rate Hz)。</summary>
        public static float[] RenderSfx(Sfx id, int rate = SfxRate)
        {
            var buf = new float[Math.Max(1, (int)Math.Round(SfxSeconds(id) * rate))];
            switch (id)
            {
                case Sfx.Tap:
                {
                    // 短いポップ: 出だしだけ少し高い所から落ちる (ポッ)
                    double hz = MidiToHz(TapMidi);
                    AddNote(buf, rate, 0, 0.02, hz * 1.5, 1.0, Wave.Sine, 0.002, 0.11, decayTau: 0.035, hzEnd: hz);
                    AddNote(buf, rate, 0, 0.02, hz * 0.5, 0.35, Wave.Triangle, 0.002, 0.08, decayTau: 0.03);
                    break;
                }
                case Sfx.Critical:
                {
                    // 明るく強い: 上がる2音 (長3度) に倍音を足す
                    double a = MidiToHz(84), b = MidiToHz(88);
                    AddNote(buf, rate, 0, 0.03, a * 0.8, 0.8, Wave.Soft, 0.002, 0.12, decayTau: 0.06, hzEnd: a);
                    AddNote(buf, rate, 0.045, 0.03, b, 1.0, Wave.Triangle, 0.002, 0.17, decayTau: 0.07);
                    AddNote(buf, rate, 0.045, 0.03, b * 2, 0.25, Wave.Sine, 0.002, 0.12, decayTau: 0.04);
                    break;
                }
                case Sfx.Star:
                {
                    // キラキラした3音のアルペジオ (C6 E6 G6)。鐘のような少しずれた倍音を足す
                    int[] notes = { 84, 88, 91 };
                    for (int i = 0; i < notes.Length; i++)
                    {
                        double hz = MidiToHz(notes[i]);
                        double t = 0.065 * i;
                        AddNote(buf, rate, t, 0.02, hz, 0.8, Wave.Sine, 0.003, 0.3, decayTau: 0.12);
                        AddNote(buf, rate, t, 0.02, hz * 2.76, 0.2, Wave.Sine, 0.002, 0.12, decayTau: 0.04);
                    }
                    break;
                }
                case Sfx.Place:
                    // コトッ: 低い音が少し下がり、ごく短い雑音を重ねる
                    AddNote(buf, rate, 0, 0.03, 190, 1.0, Wave.Sine, 0.001, 0.12, decayTau: 0.04, hzEnd: 125);
                    AddNote(buf, rate, 0, 0.01, 760, 0.25, Wave.Triangle, 0.001, 0.03, decayTau: 0.01);
                    AddNoise(buf, rate, 0, 0.018, 0.35, 0.006, seed: 11, smooth: 0.35);
                    break;
                case Sfx.Remove:
                    // 配置より低く、下がっていく
                    AddNote(buf, rate, 0, 0.06, 150, 1.0, Wave.Sine, 0.001, 0.15, decayTau: 0.06, hzEnd: 70);
                    AddNote(buf, rate, 0, 0.04, 300, 0.25, Wave.Triangle, 0.001, 0.08, decayTau: 0.03, hzEnd: 150);
                    AddNoise(buf, rate, 0, 0.025, 0.3, 0.01, seed: 23, smooth: 0.5);
                    break;
                case Sfx.Purchase:
                {
                    // コイン: B5 → E6 の上昇。柔らかい矩形波で少し金属っぽく
                    double a = MidiToHz(83), b = MidiToHz(88);
                    AddNote(buf, rate, 0, 0.06, a, 0.7, Wave.Soft, 0.002, 0.05, decayTau: 0.08);
                    AddNote(buf, rate, 0.07, 0.05, b, 0.9, Wave.Soft, 0.002, 0.22, decayTau: 0.09);
                    AddNote(buf, rate, 0.07, 0.05, b * 2, 0.15, Wave.Sine, 0.002, 0.15, decayTau: 0.05);
                    break;
                }
                case Sfx.Fail:
                    // 低いブッ: 低い柔らかい矩形波を短く平らに鳴らす
                    AddNote(buf, rate, 0, 0.16, 110, 1.0, Wave.Soft, 0.006, 0.05, hzEnd: 96);
                    AddNote(buf, rate, 0, 0.16, 220, 0.2, Wave.Triangle, 0.006, 0.05, hzEnd: 192);
                    break;
                case Sfx.Click:
                    // コッ: 短い高めの音に、少し低い胴の音を重ねる (UI 修正 第3弾: 以前の 2200Hz・35ms は
                    // スマホの小さなスピーカーでは聞こえなかったので、低めの成分を足して長さも少し伸ばした)
                    AddNote(buf, rate, 0, 0.004, 1500, 1.0, Wave.Sine, 0.0008, 0.035, decayTau: 0.01, hzEnd: 1250);
                    AddNote(buf, rate, 0, 0.006, 620, 0.55, Wave.Triangle, 0.0008, 0.045, decayTau: 0.014);
                    AddNoise(buf, rate, 0, 0.008, 0.25, 0.003, seed: 5, smooth: 0.2);
                    break;
                case Sfx.Dig:
                    // カツッ: 金属が岩に当たる高い音 (倍音をずらして金属っぽく) + 岩の低い音 + 砕ける雑音
                    AddNote(buf, rate, 0, 0.003, 1900, 0.75, Wave.Sine, 0.0005, 0.07, decayTau: 0.018);
                    AddNote(buf, rate, 0, 0.003, 1900 * 1.58, 0.4, Wave.Sine, 0.0005, 0.05, decayTau: 0.012);
                    AddNote(buf, rate, 0, 0.02, 160, 1.0, Wave.Sine, 0.001, 0.09, decayTau: 0.035, hzEnd: 110);
                    AddNoise(buf, rate, 0, 0.06, 0.55, 0.018, seed: 31, smooth: 0.45);
                    break;
                case Sfx.Drill:
                    // ギュイン: 唸る低い柔らかい矩形波 (少し高さが上がる) + こすれる雑音。短く切って連打でも団子にならないように
                    AddNote(buf, rate, 0, 0.12, 120, 1.0, Wave.Soft, 0.006, 0.06, hzEnd: 150);
                    AddNote(buf, rate, 0, 0.12, 241, 0.35, Wave.Triangle, 0.006, 0.06, hzEnd: 302);
                    AddNoise(buf, rate, 0, 0.16, 0.5, 0.08, seed: 47, smooth: 0.7);
                    break;
                case Sfx.Collect:
                {
                    // チャリン: E6 → B6 の短い2音に、鐘のような倍音を少し
                    double a = MidiToHz(88), b = MidiToHz(95);
                    AddNote(buf, rate, 0, 0.03, a, 0.75, Wave.Sine, 0.002, 0.09, decayTau: 0.05);
                    AddNote(buf, rate, 0.06, 0.03, b, 1.0, Wave.Sine, 0.002, 0.22, decayTau: 0.09);
                    AddNote(buf, rate, 0.06, 0.03, b * 2.76, 0.18, Wave.Sine, 0.002, 0.1, decayTau: 0.03);
                    break;
                }
                case Sfx.Fanfare:
                {
                    // 小さなファンファーレ: G5 C6 E6 と短く上がり、G6 を伸ばす (下に C5 の支え)
                    int[] notes = { 79, 84, 88, 91 };
                    for (int i = 0; i < notes.Length; i++)
                    {
                        bool last = i == notes.Length - 1;
                        double hz = MidiToHz(notes[i]);
                        double t = 0.11 * i;
                        AddNote(buf, rate, t, last ? 0.32 : 0.08, hz, 0.75, Wave.Triangle, 0.004, last ? 0.3 : 0.06, decayTau: last ? 0.45 : 0.2);
                        AddNote(buf, rate, t, last ? 0.32 : 0.08, hz * 2, 0.12, Wave.Sine, 0.004, 0.1, decayTau: 0.15);
                    }
                    AddNote(buf, rate, 0.33, 0.3, MidiToHz(72), 0.35, Wave.Sine, 0.02, 0.35, decayTau: 0.5);
                    break;
                }
                case Sfx.Boost:
                    // 力強い上昇: 低い所から2オクターブ駆け上がり、最後に明るい和音
                    AddNote(buf, rate, 0, 0.42, 220, 0.8, Wave.Soft, 0.02, 0.06, hzEnd: 880);
                    AddNote(buf, rate, 0, 0.42, 110, 0.45, Wave.Triangle, 0.02, 0.06, hzEnd: 440);
                    AddNote(buf, rate, 0.42, 0.05, MidiToHz(81), 0.6, Wave.Triangle, 0.003, 0.3, decayTau: 0.2);
                    AddNote(buf, rate, 0.42, 0.05, MidiToHz(88), 0.5, Wave.Sine, 0.003, 0.3, decayTau: 0.2);
                    break;
            }
            Normalize(buf, SfxPeak(id));
            return buf;
        }

        /// <summary>
        /// BGM 1ループ分 (モノラル、rate Hz)。Am–F–C–G のパッド (少しずらした2本のサインで揺らす) と、
        /// ごく薄いアルペジオ。音の終わりはループの頭へ折り返して書くので、ループの継ぎ目でも音が途切れない。
        /// transpose は半音単位の移調 (いまは 0 だけを使う)。
        /// </summary>
        public static float[] RenderBgm(int rate = BgmRate, int transpose = 0)
        {
            int n = (int)Math.Round(BgmLoopSeconds * rate);
            var buf = new float[n];
            for (int c = 0; c < BgmChords.Length; c++)
            {
                double start = c * BgmChordSeconds;
                var chord = BgmChords[c];
                // パッド: ゆっくり立ち上がり、次のコードへ重なりながら消える
                for (int v = 0; v < chord.Length; v++)
                {
                    bool bass = v == chord.Length - 1;
                    double hz = MidiToHz(chord[v] + transpose);
                    double amp = bass ? 0.5 : 0.32;
                    AddNote(buf, rate, start, BgmChordSeconds - 0.6, hz * 0.9988, amp, Wave.Sine, 1.4, 2.2, wrap: true);
                    AddNote(buf, rate, start, BgmChordSeconds - 0.6, hz * 1.0012, amp, Wave.Sine, 1.4, 2.2, wrap: true);
                    if (!bass) AddNote(buf, rate, start, BgmChordSeconds - 0.6, hz * 2, 0.04, Wave.Triangle, 1.6, 2.0, wrap: true);
                }
                // アルペジオ: 上の3音を1オクターブ上で、0.75 秒おきに小さく
                double step = BgmChordSeconds / ArpPattern.Length;
                for (int k = 0; k < ArpPattern.Length; k++)
                {
                    double hz = MidiToHz(chord[ArpPattern[k]] + 12 + transpose);
                    AddNote(buf, rate, start + k * step + 0.05, 0.02, hz, 0.13, Wave.Sine, 0.01, 1.2, decayTau: 0.45, wrap: true);
                }
            }
            Normalize(buf, 0.6f);
            return buf;
        }

        /// <summary>
        /// 音を1つ足す。attack で立ち上がり、decayTau (0 なら減衰なし) で指数に減衰し、hold 秒後から release 秒で消える。
        /// hzEnd を指定すると hold の間に周波数が hz → hzEnd へ (指数で) 移る。wrap なら buf の終わりを越えた分を頭へ折り返す。
        /// </summary>
        public static void AddNote(float[] buf, int rate, double start, double hold, double hz, double amp, Wave wave,
            double attack, double release, double decayTau = 0, double hzEnd = 0, bool wrap = false)
        {
            int n = buf.Length;
            int s0 = (int)Math.Round(start * rate);
            int len = (int)Math.Round((hold + release) * rate);
            double ratio = hzEnd > 0 ? hzEnd / hz : 1.0;
            // 周波数が変わらないサインは、sin を毎回呼ばずに回転の漸化式で作る (BGM を作る時間を抑える。WebGL では重い)
            bool fastSine = wave == Wave.Sine && ratio == 1.0;
            double w = 2 * Math.PI * hz / rate;
            double k2 = 2 * Math.Cos(w);
            double y1 = Math.Sin(w), y2 = 0; // 1つ目の値は sin(w) (位相は1サンプル進めてから使う。下の一般の場合と同じ)
            // 減衰は1サンプルごとに同じ割合を掛ける (exp を毎回呼ばない)
            double decayStep = decayTau > 0 ? Math.Exp(-1.0 / (decayTau * rate)) : 1.0;
            double decay = 1.0;
            int attackEnd = (int)Math.Round(attack * rate);
            double phase = 0;
            for (int i = 0; i < len; i++)
            {
                int idx = s0 + i;
                if (idx >= n)
                {
                    if (!wrap) break;
                    idx %= n;
                }
                double t = (double)i / rate;
                double osc;
                if (fastSine)
                {
                    osc = y1;
                    double y0 = k2 * y1 - y2;
                    y2 = y1;
                    y1 = y0;
                }
                else
                {
                    double f = ratio == 1.0 ? hz : hz * Math.Pow(ratio, Math.Min(1.0, hold > 0 ? t / hold : 1.0));
                    phase += 2 * Math.PI * f / rate;
                    if (phase > 2 * Math.PI) phase -= 2 * Math.PI;
                    osc = Osc(wave, phase);
                }
                if (i >= attackEnd) decay *= decayStep;
                double a = attack > 0 ? Math.Min(1.0, t / attack) : 1.0;
                double r = 1.0;
                if (t > hold) { r = release > 0 ? Math.Max(0, 1.0 - (t - hold) / release) : 0; r *= r; }
                buf[idx] += (float)(amp * a * decay * r * osc);
            }
        }

        /// <summary>波形 (位相はラジアン)。Soft = 奇数倍音を少しだけ足した柔らかい矩形波。</summary>
        public static double Osc(Wave wave, double phase)
        {
            switch (wave)
            {
                case Wave.Triangle:
                {
                    double x = phase / (2 * Math.PI);
                    x -= Math.Floor(x);
                    return x < 0.5 ? 4 * x - 1 : 3 - 4 * x;
                }
                case Wave.Soft:
                    return (Math.Sin(phase) + Math.Sin(3 * phase) / 3 + Math.Sin(5 * phase) / 8) * 0.8;
                default:
                    return Math.Sin(phase);
            }
        }

        /// <summary>ごく短い雑音 (コトッの「ト」)。smooth (0..1) が大きいほど丸い (高い音を落とす)。</summary>
        public static void AddNoise(float[] buf, int rate, double start, double length, double amp, double decayTau, int seed, double smooth)
        {
            var rng = new System.Random(seed);
            int s0 = (int)Math.Round(start * rate);
            int len = (int)Math.Round(length * rate);
            double y = 0;
            for (int i = 0; i < len && s0 + i < buf.Length; i++)
            {
                double t = (double)i / rate;
                double x = rng.NextDouble() * 2 - 1;
                y = y * smooth + x * (1 - smooth);
                double env = Math.Exp(-t / decayTau) * Math.Min(1.0, t / 0.0005) * (1 - (double)i / len);
                buf[s0 + i] += (float)(amp * env * y);
            }
        }

        /// <summary>いちばん大きい振幅を peak にそろえる (無音ならそのまま)。</summary>
        public static void Normalize(float[] buf, float peak)
        {
            float max = Peak(buf);
            if (max <= 1e-6f) return;
            float k = peak / max;
            for (int i = 0; i < buf.Length; i++) buf[i] *= k;
        }

        public static float Peak(float[] buf)
        {
            float max = 0;
            foreach (var v in buf) { float a = Math.Abs(v); if (a > max) max = a; }
            return max;
        }
    }

    /// <summary>
    /// 鳴らしすぎ防止 (純粋なロジック)。連打で音が割れたり、同じ音が団子にならないように:
    /// - 同じ音は最小間隔より詰めて鳴らさない
    /// - いま鳴っている音 (長さから見積もる) が上限に達していたら、タップ・クリック・掘る音・受け取りの音は鳴らさない
    /// - ボタンのクリック音は、同じフレームでほかの音が鳴ったら鳴らさない (購入ボタンならコインの音だけにする)
    /// </summary>
    public sealed class SfxGate
    {
        /// <summary>同時に鳴らす音の上限 (タップ・クリック)。</summary>
        public const int MaxVoices = 8;
        /// <summary>これを超えたら大事な音も鳴らさない (異常な連打・一度に大量の知らせ)。</summary>
        public const int HardMaxVoices = 12;

        private readonly Dictionary<Sfx, float> _last = new Dictionary<Sfx, float>();
        private readonly List<float> _voiceEnds = new List<float>();
        private int _frame = int.MinValue;
        private bool _playedThisFrame;

        /// <summary>同じ音を続けて鳴らす最小の間隔 (秒)。</summary>
        public static float MinInterval(Sfx id)
        {
            switch (id)
            {
                case Sfx.Tap: return 0.035f;
                case Sfx.Critical: return 0.04f;
                case Sfx.Click: return 0.05f;
                case Sfx.Place: return 0.05f;
                case Sfx.Star: return 0.08f;
                case Sfx.Remove: return 0.08f;
                case Sfx.Purchase: return 0.08f;
                case Sfx.Fail: return 0.15f;
                case Sfx.Dig: return 0.06f;   // ピッケルの最速 (毎秒 3.5 回) より十分短い
                case Sfx.Drill: return 0.07f;
                case Sfx.Collect: return 0.06f;
                default: return 0.4f; // ファンファーレ・ブースト
            }
        }

        /// <summary>いま鳴っている (と見積もった) 音の数。</summary>
        public int ActiveVoices(float now)
        {
            _voiceEnds.RemoveAll(end => end <= now);
            return _voiceEnds.Count;
        }

        /// <summary>鳴らしてよいか。よければ鳴らしたことにする (以後の判定に数える)。</summary>
        public bool Allow(Sfx id, float now, int frame)
        {
            if (frame != _frame) { _frame = frame; _playedThisFrame = false; }
            if (id == Sfx.Click && _playedThisFrame) return false;
            if (_last.TryGetValue(id, out var last) && now - last < MinInterval(id)) return false;
            int active = ActiveVoices(now);
            bool minor = id == Sfx.Tap || id == Sfx.Click || id == Sfx.Dig || id == Sfx.Drill || id == Sfx.Collect;
            if (active >= HardMaxVoices || (minor && active >= MaxVoices)) return false;
            _last[id] = now;
            _voiceEnds.Add(now + (float)SoundSynth.SfxSeconds(id));
            _playedThisFrame = true;
            return true;
        }
    }

    /// <summary>
    /// 音の流れ (GameUI が GameBootstrap の GameObject に付ける)。BGM と効果音の AudioSource をコードで作り、
    /// 波形は SoundSynth で作る (音声ファイル・Resources・シーンに置く物は使わない)。
    /// 判定やゲームの進行には関わらない (鳴らすだけ)。
    ///
    /// - 効果音は PlayOneShot で重ねて鳴らす。鳴らしすぎは SfxGate で止める
    /// - BGM は最初の操作 (ボタン・マスのタップ) で鳴り始める (WebGL はユーザーの操作の前に音を出せないため)。
    ///   タイトルと本編で同じ曲を流し続ける。鳴り始めは 1.5 秒でふわっと大きくする
    /// - 音量は PlayerPrefs (全スロット共通): BGM <see cref="BgmVolumeKey"/>・効果音 <see cref="SeVolumeKey"/> (0..1)。
    ///   スライダーの値は耳の感じ方に合わせて2乗して掛ける (50% で聞こえ方がおおよそ半分)。0% は無音
    /// - 演出の ON/OFF (wk_fx_enabled) とは連動しない
    /// </summary>
    public sealed class GameAudio : MonoBehaviour
    {
        public const string BgmVolumeKey = "wk_bgm_volume";
        public const string SeVolumeKey = "wk_se_volume";
        public const float DefaultBgmVolume = 0.5f;
        public const float DefaultSeVolume = 0.8f;
        /// <summary>BGM の鳴り始めをふわっと大きくする時間 (秒)。</summary>
        public const float BgmFadeInSeconds = 1.5f;

        private AudioSource _bgmSource;
        private AudioSource _seSource;
        private readonly Dictionary<int, AudioClip> _clips = new Dictionary<int, AudioClip>();
        private readonly SfxGate _gate = new SfxGate();
        private bool _ready;
        private bool _volumeDirty;
        private float _volumeChangedAt;
        /// <summary>音量を動かし終えてから書き出すまでの時間 (秒)。</summary>
        public const float VolumeSaveDelay = 0.5f;
        private bool _bgmStarted;
        private float _fade;

        /// <summary>BGM の音量 (スライダーの値 0..1)。</summary>
        public float BgmVolume { get; private set; } = DefaultBgmVolume;
        /// <summary>効果音の音量 (スライダーの値 0..1)。</summary>
        public float SeVolume { get; private set; } = DefaultSeVolume;
        /// <summary>BGM が鳴り始めたか (最初の操作のあと)。</summary>
        public bool BgmStarted => _bgmStarted;

        /// <summary>host に付ける (すでに付いていればそれを返す)。</summary>
        public static GameAudio Attach(GameObject host)
        {
            if (host == null) return null;
            var a = host.GetComponent<GameAudio>();
            if (a == null) a = host.AddComponent<GameAudio>();
            if (a != null) a.Setup();
            return a;
        }

        /// <summary>保存された音量 (無ければ既定値。範囲外・壊れた値は 0..1 に寄せる)。</summary>
        public static float LoadVolume(string key, float fallback) => ClampVolume(PlayerPrefs.GetFloat(key, fallback), fallback);

        /// <summary>音量を 0..1 に寄せる (NaN は fallback)。</summary>
        public static float ClampVolume(float v, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return Math.Max(0f, Math.Min(1f, fallback));
            return Math.Max(0f, Math.Min(1f, v));
        }

        /// <summary>スライダーの値 (0..1) → 実際に掛ける音量 (2乗。0 は無音)。</summary>
        public static float Gain(float slider)
        {
            float v = ClampVolume(slider, 0f);
            return v * v;
        }

        /// <summary>設定パネルに出す「50%」。</summary>
        public static string PercentText(float v) => $"{Math.Round(ClampVolume(v, 0f) * 100f):0}%";

        private void Awake() => Setup();

        private void Setup()
        {
            if (_ready) return;
            _ready = true;
            BgmVolume = LoadVolume(BgmVolumeKey, DefaultBgmVolume);
            SeVolume = LoadVolume(SeVolumeKey, DefaultSeVolume);
            _bgmSource = gameObject.AddComponent<AudioSource>();
            _seSource = gameObject.AddComponent<AudioSource>();
            if (_bgmSource != null)
            {
                _bgmSource.playOnAwake = false;
                _bgmSource.loop = true;
                _bgmSource.spatialBlend = 0f;
                _bgmSource.volume = 0f;
            }
            if (_seSource != null)
            {
                _seSource.playOnAwake = false;
                _seSource.loop = false;
                _seSource.spatialBlend = 0f;
                _seSource.volume = Gain(SeVolume);
            }
            EnsureListener();
            PrepareBgm();
            // よく鳴る短い音も先に作っておく (最初のタップで作る時間を待たせない)
            Clip(Sfx.Tap);
            Clip(Sfx.Click);
            Clip(Sfx.Dig);
        }

        /// <summary>
        /// 音を聞く耳 (AudioListener) がシーンに無ければ、ここに付ける (画面はコードで作っていて、
        /// カメラが無いシーンもあるため。2つあると Unity が警告するので、無いときだけ)。
        /// </summary>
        private void EnsureListener()
        {
#if UNITY_2023_1_OR_NEWER
            var listener = FindFirstObjectByType<AudioListener>();
#else
            var listener = FindObjectOfType<AudioListener>();
#endif
            if (listener == null) gameObject.AddComponent<AudioListener>();
        }

        /// <summary>効果音を鳴らす。最初の音で BGM も鳴り始める。</summary>
        public void Play(Sfx id)
        {
            Setup();
            StartBgm(); // 音を鳴らす = ユーザーの操作のあと
            if (_seSource == null || SeVolume <= 0f) return;
            if (!_gate.Allow(id, Time.unscaledTime, Time.frameCount)) return;
            var clip = Clip(id);
            if (clip != null) _seSource.PlayOneShot(clip, 1f);
        }

        /// <summary>ユーザーが何か操作した (BGM を鳴らし始めてよい)。</summary>
        public void NotifyUserAction() => StartBgm();

        private AudioClip Clip(Sfx id)
        {
            int key = (int)id;
            if (_clips.TryGetValue(key, out var clip)) return clip;
            var data = SoundSynth.RenderSfx(id, SoundSynth.SfxRate);
            clip = AudioClip.Create($"sfx_{id}", data.Length, 1, SoundSynth.SfxRate, false);
            if (clip != null) clip.SetData(data, 0);
            _clips[key] = clip;
            return clip;
        }

        /// <summary>BGM の波形を作っておく (起動時。最初の操作のときに作ると、その瞬間に画面が引っかかるため)。</summary>
        private void PrepareBgm()
        {
            if (_bgmSource == null || _bgmSource.clip != null) return;
            var data = SoundSynth.RenderBgm(SoundSynth.BgmRate);
            var clip = AudioClip.Create("bgm_frontier", data.Length, 1, SoundSynth.BgmRate, false);
            if (clip == null) return;
            clip.SetData(data, 0);
            _bgmSource.clip = clip;
        }

        private void StartBgm()
        {
            if (_bgmStarted || _bgmSource == null) return;
            PrepareBgm();
            if (_bgmSource.clip == null) return;
            _bgmStarted = true;
            _fade = 0f;
            _bgmSource.volume = 0f;
            _bgmSource.Play();
        }

        private void Update()
        {
            // 音量の保存: スライダーを動かし終えて少ししてから1回だけ書き出す (WebGL では書き出しのたびに IndexedDB へ同期するため)
            if (_volumeDirty && Time.unscaledTime - _volumeChangedAt >= VolumeSaveDelay) FlushVolumes();
            if (!_bgmStarted || _bgmSource == null) return;
            if (_fade < 1f) _fade = Math.Min(1f, _fade + Time.unscaledDeltaTime / BgmFadeInSeconds);
            _bgmSource.volume = Gain(BgmVolume) * _fade;
        }

        /// <summary>変えた音量をまだ書き出していなければ書き出す (アプリの中断・終了のときも)。</summary>
        public void FlushVolumes()
        {
            if (!_volumeDirty) return;
            _volumeDirty = false;
            PlayerPrefs.Save();
        }

        private void OnApplicationPause(bool paused) { if (paused) FlushVolumes(); }
        private void OnApplicationFocus(bool focused) { if (!focused) FlushVolumes(); }
        private void OnApplicationQuit() => FlushVolumes();

        private void MarkVolumeChanged()
        {
            _volumeDirty = true;
            _volumeChangedAt = Time.unscaledTime;
        }

        /// <summary>BGM の音量を変える (すぐ反映。保存は動かし終えてから)。</summary>
        public void SetBgmVolume(float v)
        {
            BgmVolume = ClampVolume(v, DefaultBgmVolume);
            PlayerPrefs.SetFloat(BgmVolumeKey, BgmVolume);
            MarkVolumeChanged();
            if (_bgmSource != null && _bgmStarted) _bgmSource.volume = Gain(BgmVolume) * _fade;
        }

        /// <summary>効果音の音量を変える (すぐ反映。保存は動かし終えてから)。</summary>
        public void SetSeVolume(float v)
        {
            SeVolume = ClampVolume(v, DefaultSeVolume);
            PlayerPrefs.SetFloat(SeVolumeKey, SeVolume);
            MarkVolumeChanged();
            if (_seSource != null) _seSource.volume = Gain(SeVolume);
        }
    }
}
