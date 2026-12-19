using System;
using System.Collections.Generic;
using UnityEngine;
using WakuseiKojocho.Core.Bgm;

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
        /// <summary>マージ (Issue #85)。段で高さの変わる和音は <see cref="GameAudio.PlayMerge"/>。これは段1の和音。</summary>
        Merge,
        /// <summary>スキルを上げた (Issue #85。きらっと上がる4音)。</summary>
        SkillUp,
        /// <summary>設備を買った (Issue #85。置かれる「トン」)。</summary>
        Drop,
        /// <summary>脱出の 3-2-1 (短いピッ)。</summary>
        Countdown,
        /// <summary>脱出の離陸 (低いゴーッ)。</summary>
        Liftoff,
        /// <summary>ブースター分離 (ガコッ + 下がる音)。</summary>
        Separate,
        /// <summary>ワープ (駆け上がる音ときらめき)。</summary>
        Warp,
        // ---- ブラックホールのミニゲーム「全員を守れ」(Issue #253。モック Tools/design-mock-blackhole-hold の CUES) ----
        /// <summary>発生の演出の予兆 (低い唸りが上がる。約 1.3 秒)。</summary>
        BhOmen,
        /// <summary>衝撃の「ドン！」。</summary>
        BhImpact,
        /// <summary>「ブラックホール発生！」のバナー。</summary>
        BhBanner,
        /// <summary>設備が軌道に乗る (1 台ごとに高さが少し上がる。<see cref="GameAudio.PlayBhLand"/>)。</summary>
        BhLand,
        /// <summary>「踏ん張れ！」(上がる 2 音)。</summary>
        BhReady,
        /// <summary>噴射 (設備をタップ)。</summary>
        BhJet,
        /// <summary>設備が金の枠に入った。</summary>
        BhDanger,
        /// <summary>大きな引力の 1 秒前の予告 (<see cref="GameAudio.PlayAlarm"/> で鳴らす)。</summary>
        BhWarn,
        /// <summary>大きな引力。</summary>
        BhSurge,
        /// <summary>アウト (下降音とドスッ)。</summary>
        BhOut,
        // ---- 停電の発電機のクランク (Issue #237。モック Tools/design-mock-blackout の A.click・A.lap) ----
        /// <summary>発電機を 30° 回すごとのラチェットの「カチッ」(回す速さで高さが変わる。<see cref="GameAudio.PlayBlackoutClick"/>)。</summary>
        BoClick,
        /// <summary>発電機を 1 周回した「ピッピ」(上がる 2 音)。</summary>
        BoLap,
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
        /// <summary>タップの音の高さ (MIDI。E5。フェーズ1でコンボの段による高さの変化はなくし、1種類にした)。</summary>
        public const int TapMidi = 76;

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
                case Sfx.Merge: return MergeSeconds;
                case Sfx.SkillUp: return 0.6;
                case Sfx.Drop: return 0.28;
                case Sfx.Countdown: return 0.2;
                case Sfx.Liftoff: return 2.2;
                case Sfx.Separate: return 0.5;
                case Sfx.Warp: return 1.0;
                case Sfx.BhOmen: return 1.4;
                case Sfx.BhImpact: return 1.0;
                case Sfx.BhBanner: return 1.1;
                case Sfx.BhLand: return 0.2;
                case Sfx.BhReady: return 0.4;
                case Sfx.BhJet: return 0.32;
                case Sfx.BhDanger: return 0.18;
                case Sfx.BhWarn: return 0.6;
                case Sfx.BhSurge: return 1.3;
                case Sfx.BhOut: return 1.3;
                case Sfx.BoClick: return 0.05;
                case Sfx.BoLap: return 0.3;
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
                case Sfx.Drop: return 0.55f;
                case Sfx.Countdown: return 0.5f;
                case Sfx.Liftoff: return 0.6f;
                case Sfx.BhOmen: return 0.55f;
                case Sfx.BhLand: return 0.45f; // 12 台ぶんが 0.9 秒に並ぶので控えめ
                case Sfx.BhReady: return 0.5f;
                case Sfx.BhJet: return 0.5f;
                case Sfx.BhDanger: return 0.4f;
                case Sfx.BoClick: return 0.4f;
                case Sfx.BoLap: return 0.5f;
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
                case Sfx.Merge:
                    RenderMergeChord(buf, rate, 1);
                    break;
                case Sfx.SkillUp:
                {
                    // きらっと上がる: C6 E6 G6 C7 を速く、最後を少し伸ばす
                    int[] notes = { 84, 88, 91, 96 };
                    for (int i = 0; i < notes.Length; i++)
                    {
                        bool last = i == notes.Length - 1;
                        AddNote(buf, rate, 0.06 * i, last ? 0.12 : 0.04, MidiToHz(notes[i]), 0.6, Wave.Triangle, 0.003, last ? 0.3 : 0.05, decayTau: last ? 0.25 : 0.1);
                        AddNote(buf, rate, 0.06 * i, 0.04, MidiToHz(notes[i]) * 2, 0.12, Wave.Sine, 0.003, 0.08, decayTau: 0.08);
                    }
                    break;
                }
                case Sfx.Drop:
                    // トン: 低い音がすぐ下がり、こすれる音が少し
                    AddNote(buf, rate, 0, 0.06, 220, 0.9, Wave.Sine, 0.002, 0.16, decayTau: 0.07, hzEnd: 110);
                    AddNoise(buf, rate, 0, 0.08, 0.35, 0.02, 85, 0.6);
                    break;
                case Sfx.Countdown:
                    AddNote(buf, rate, 0, 0.1, MidiToHz(81), 0.7, Wave.Sine, 0.003, 0.08, decayTau: 0.2);
                    AddNote(buf, rate, 0, 0.1, MidiToHz(93), 0.15, Wave.Sine, 0.003, 0.06, decayTau: 0.1);
                    break;
                case Sfx.Liftoff:
                    // ゴーッ: 丸めた雑音を長く (立ち上がりは 0.3 秒) + 低い唸りが少し上がる
                    AddNoise(buf, rate, 0, 2.2, 1.0, 0.9, 851, 0.985);
                    AddNoise(buf, rate, 0, 1.2, 0.25, 0.3, 852, 0.9);
                    AddNote(buf, rate, 0, 1.6, 48, 0.5, Wave.Soft, 0.3, 0.6, hzEnd: 70);
                    FadeIn(buf, rate, 0.25);
                    break;
                case Sfx.Separate:
                    AddNoise(buf, rate, 0, 0.12, 0.8, 0.04, 853, 0.5);
                    AddNote(buf, rate, 0, 0.06, 140, 0.7, Wave.Triangle, 0.002, 0.1, decayTau: 0.06);
                    AddNote(buf, rate, 0.08, 0.3, 660, 0.35, Wave.Sine, 0.01, 0.1, hzEnd: 220);
                    break;
                case Sfx.Warp:
                    // 駆け上がる音 (2オクターブ半) と、上の方のきらめき
                    AddNote(buf, rate, 0, 0.7, 180, 0.7, Wave.Soft, 0.05, 0.3, hzEnd: 1000);
                    AddNote(buf, rate, 0, 0.7, 270, 0.35, Wave.Triangle, 0.05, 0.3, hzEnd: 1500);
                    for (int i = 0; i < 5; i++)
                        AddNote(buf, rate, 0.4 + 0.08 * i, 0.03, MidiToHz(96 + 2 * i), 0.18, Wave.Sine, 0.002, 0.12, decayTau: 0.06);
                    break;
                case Sfx.Boost:
                    // 力強い上昇: 低い所から2オクターブ駆け上がり、最後に明るい和音
                    AddNote(buf, rate, 0, 0.42, 220, 0.8, Wave.Soft, 0.02, 0.06, hzEnd: 880);
                    AddNote(buf, rate, 0, 0.42, 110, 0.45, Wave.Triangle, 0.02, 0.06, hzEnd: 440);
                    AddNote(buf, rate, 0.42, 0.05, MidiToHz(81), 0.6, Wave.Triangle, 0.003, 0.3, decayTau: 0.2);
                    AddNote(buf, rate, 0.42, 0.05, MidiToHz(88), 0.5, Wave.Sine, 0.003, 0.3, decayTau: 0.2);
                    break;
                case Sfx.BhOmen:
                    // 低い唸りが上がる (40 → 95Hz。1.25 秒かけて大きくなる)
                    AddNote(buf, rate, 0, 1.25, 40, 0.55, Wave.Sine, 1.25, 0.1, hzEnd: 95);
                    AddNote(buf, rate, 0, 1.25, 80, 0.12, Wave.Triangle, 1.25, 0.1, hzEnd: 190);
                    AddSweepNoise(buf, rate, 0, 1.3, 0.28, 1.2, 0, 301, 150, 700);
                    break;
                case Sfx.BhImpact:
                    // ドン！: 低い音が落ち、雑音が閉じていく
                    AddNote(buf, rate, 0, 0.9, 150, 1.0, Wave.Sine, 0.005, 0.1, decayTau: 0.15, hzEnd: 30);
                    AddSweepNoise(buf, rate, 0, 0.9, 0.7, 0.005, 0.2, 302, 3000, 120);
                    AddNote(buf, rate, 0, 0.5, 900, 0.14, Wave.Triangle, 0.005, 0.08, decayTau: 0.1, hzEnd: 120);
                    AddNote(buf, rate, 0.05, 0.8, 1760, 0.05, Wave.Sine, 0.005, 0.1, decayTau: 0.15, hzEnd: 440);
                    break;
                case Sfx.BhBanner:
                    AddNote(buf, rate, 0, 0.9, 98, 0.28, Wave.Triangle, 0.02, 0.1, decayTau: 0.3);
                    AddNote(buf, rate, 0, 0.9, 147, 0.2, Wave.Triangle, 0.02, 0.1, decayTau: 0.3);
                    AddNote(buf, rate, 0, 1.0, 49, 0.35, Wave.Sine, 0.02, 0.1, decayTau: 0.35);
                    break;
                case Sfx.BhLand:
                    RenderBhLand(buf, rate, 0);
                    break;
                case Sfx.BhReady:
                    // 踏ん張れ！: 上がる 2 音 (E5 → B5)
                    AddNote(buf, rate, 0, 0.09, 660, 0.2, Wave.Triangle, 0.003, 0.05, decayTau: 0.06);
                    AddNote(buf, rate, 0.1, 0.16, 990, 0.22, Wave.Triangle, 0.003, 0.1, decayTau: 0.1);
                    break;
                case Sfx.BhJet:
                    // シュッ: 雑音が開いていく + 上がる短い音
                    AddSweepNoise(buf, rate, 0, 0.22, 0.32, 0.005, 0.1, 303, 600, 3200);
                    AddNote(buf, rate, 0, 0.12, 300, 0.12, Wave.Triangle, 0.003, 0.05, hzEnd: 760);
                    break;
                case Sfx.BhDanger:
                    AddNote(buf, rate, 0, 0.1, 760, 0.16, Wave.Triangle, 0.003, 0.05, decayTau: 0.08, hzEnd: 520);
                    break;
                case Sfx.BhWarn:
                    // 予告: 高・低・高 の 3 連 (大きな引力の 1 秒前)
                    AddNote(buf, rate, 0, 0.11, 880, 0.22, Wave.Triangle, 0.003, 0.05, decayTau: 0.08);
                    AddNote(buf, rate, 0.16, 0.11, 660, 0.22, Wave.Triangle, 0.003, 0.05, decayTau: 0.08);
                    AddNote(buf, rate, 0.32, 0.11, 880, 0.22, Wave.Triangle, 0.003, 0.05, decayTau: 0.08);
                    break;
                case Sfx.BhSurge:
                    AddNote(buf, rate, 0, 0.5, 55, 0.5, Wave.Sine, 0.5, 0.7, decayTau: 0.4, hzEnd: 120);
                    AddSweepNoise(buf, rate, 0, 1.2, 0.22, 0.5, 0.5, 304, 200, 900);
                    break;
                case Sfx.BoClick:
                    RenderBoClick(buf, rate, 1000);
                    break;
                case Sfx.BoLap:
                    // ピッピ: 上がる 2 音 (A5 → D6)。モックの A.lap と同じ高さ・間
                    AddNote(buf, rate, 0, 0.09, 880, 0.9, Wave.Triangle, 0.01, 0.09, decayTau: 0.06);
                    AddNote(buf, rate, 0.07, 0.09, 1175, 0.9, Wave.Triangle, 0.01, 0.1, decayTau: 0.06);
                    break;
                case Sfx.BhOut:
                    // 下降音 + 少しあとにドスッ
                    AddNote(buf, rate, 0, 0.7, 620, 0.45, Wave.Sine, 0.005, 0.1, decayTau: 0.25, hzEnd: 55);
                    AddSweepNoise(buf, rate, 0, 0.7, 0.4, 0.005, 0.25, 305, 3200, 180);
                    AddNote(buf, rate, 0.62, 0.5, 70, 0.9, Wave.Sine, 0.005, 0.1, decayTau: 0.15, hzEnd: 28);
                    break;
            }
            Normalize(buf, SfxPeak(id));
            return buf;
        }

        /// <summary>設備が軌道に乗る音 (index が 1 つ上がるごとに高くなる。8 台で 1 周)。</summary>
        /// <summary>発電機のラチェットの「カチッ」。hz が高いほど速く回している (モックの 900Hz + 速さ×60Hz)。</summary>
        public static float[] RenderBoClick(double hz, int rate = SfxRate)
        {
            var buf = new float[Math.Max(1, (int)Math.Round(SfxSeconds(Sfx.BoClick) * rate))];
            RenderBoClick(buf, rate, hz);
            Normalize(buf, SfxPeak(Sfx.BoClick));
            return buf;
        }

        private static void RenderBoClick(float[] buf, int rate, double hz)
            => AddNote(buf, rate, 0, 0.012, hz, 0.9, Wave.Soft, 0.0008, 0.03, decayTau: 0.012);

        public static float[] RenderBhLand(int index, int rate = SfxRate)
        {
            var buf = new float[Math.Max(1, (int)Math.Round(SfxSeconds(Sfx.BhLand) * rate))];
            RenderBhLand(buf, rate, index);
            Normalize(buf, SfxPeak(Sfx.BhLand));
            return buf;
        }

        private static void RenderBhLand(float[] buf, int rate, int index)
        {
            double f = 420 + (Math.Abs(index) % 8) * 45;
            AddNote(buf, rate, 0, 0.08, f, 0.13, Wave.Triangle, 0.003, 0.06, decayTau: 0.06, hzEnd: f * 0.9);
        }

        /// <summary>
        /// 丸めた雑音を、切れ目の周波数を f0 → f1 (指数) へ動かしながら足す (予兆の唸り・衝撃・噴射)。
        /// attack で立ち上がり、decayTau (0 なら減衰なし) で減衰し、終わりは length に向けて 0 へ。
        /// </summary>
        public static void AddSweepNoise(float[] buf, int rate, double start, double length, double amp, double attack, double decayTau,
            int seed, double f0, double f1)
        {
            var rng = new System.Random(seed);
            int s0 = (int)Math.Round(start * rate);
            int len = (int)Math.Round(length * rate);
            double y1 = 0, y2 = 0;
            for (int i = 0; i < len && s0 + i < buf.Length; i++)
            {
                double t = (double)i / rate;
                double f = f0 * Math.Pow(f1 / f0, Math.Min(1.0, t / length));
                double k = 1.0 - Math.Exp(-2.0 * Math.PI * f / rate);
                double x = rng.NextDouble() * 2 - 1;
                y1 += k * (x - y1);
                y2 += k * (y1 - y2);
                double env = (attack > 0 ? Math.Min(1.0, t / attack) : 1.0) * (decayTau > 0 ? Math.Exp(-t / decayTau) : 1.0) * (1.0 - (double)i / len);
                // 切れ目が低いほど雑音の量が減るので、そのぶん持ち上げる
                double lift = Math.Min(4.0, Math.Sqrt(8000.0 / Math.Max(60.0, f)));
                buf[s0 + i] += (float)(amp * env * y2 * lift);
            }
        }

        /// <summary>マージの和音の長さ (秒)。</summary>
        public const double MergeSeconds = 0.9;
        /// <summary>和音の高さが上がるのはこの段まで (それより上は同じ高さ)。</summary>
        public const int MergeTopTier = 12;

        /// <summary>マージの和音の根音 (MIDI)。段1 が C5、段が1つ上がるごとに全音ずつ上がる (段12 で A#6 まで)。</summary>
        public static int MergeRootMidi(int tier) => 72 + 2 * (Math.Max(1, Math.Min(MergeTopTier, tier)) - 1);

        /// <summary>マージの和音 (段で高さが変わる。Issue #85)。</summary>
        public static float[] RenderMerge(int tier, int rate = SfxRate)
        {
            var buf = new float[(int)Math.Round(MergeSeconds * rate)];
            RenderMergeChord(buf, rate, tier);
            Normalize(buf, SfxPeak(Sfx.Merge));
            return buf;
        }

        /// <summary>長三和音 + 1オクターブ上を、下から 0.04 秒ずつずらして鳴らし、最後に高いきらめき。</summary>
        private static void RenderMergeChord(float[] buf, int rate, int tier)
        {
            int root = MergeRootMidi(tier);
            int[] chord = { root, root + 4, root + 7, root + 12 };
            for (int i = 0; i < chord.Length; i++)
            {
                double hz = MidiToHz(chord[i]);
                AddNote(buf, rate, 0.04 * i, 0.22, hz, 0.55, Wave.Triangle, 0.004, 0.5, decayTau: 0.45);
                AddNote(buf, rate, 0.04 * i, 0.22, hz * 2, 0.1, Wave.Sine, 0.004, 0.3, decayTau: 0.25);
            }
            AddNote(buf, rate, 0, 0.1, MidiToHz(root - 12), 0.4, Wave.Sine, 0.01, 0.4, decayTau: 0.3);
            AddNote(buf, rate, 0.18, 0.04, MidiToHz(root + 24), 0.15, Wave.Sine, 0.002, 0.2, decayTau: 0.1);
        }

        /// <summary>出だしを seconds 秒かけて 0 から大きくする。</summary>
        private static void FadeIn(float[] buf, int rate, double seconds)
        {
            int n = Math.Min(buf.Length, (int)Math.Round(seconds * rate));
            for (int i = 0; i < n; i++) buf[i] *= (float)i / n;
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
                case Sfx.Drop: return 0.08f;
                case Sfx.Countdown: return 0.3f;
                case Sfx.Merge: return 0.15f;
                case Sfx.BhLand: return 0.05f; // 12 台が 0.07 秒ずつ着地する
                case Sfx.BhJet: return 0.08f;  // タップは毎秒 4〜5 回
                case Sfx.BhDanger: return 0.4f; // 同時に何台入っても 0.4 秒に 1 回 (モックと同じ)
                case Sfx.BoClick: return 0.04f; // 30° ごと。速く回すと毎秒 20 回ほど
                case Sfx.BoLap: return 0.2f;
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
    ///   曲は Core の BgmCatalog・BgmSynth (Issue #60。Tools/bgm-proto の試作10曲を移したもの)。場面 (<see cref="BgmScene"/>) で曲を変える:
    ///   タイトルは 05、本編は設定で選んだ曲 (<see cref="BgmTrackKey"/>)、脱出の演出は 10 を1回だけ (終わったら本編の曲へ)。
    ///   波形は曲が要るときに、毎フレーム少しずつ作る (<see cref="RenderBudgetMs"/>)。出来るまでは前の曲がそのまま鳴る。
    ///   鳴り始めは 1.5 秒でふわっと大きくする
    /// - 試聴 (設定→サウンド): 別の AudioSource で 30 秒。その間は本編の曲を一時停止し、終わるか止めると続きから再開する。
    ///   試聴の音量も BGM の音量に従う
    /// - 効果音の ON/OFF (<see cref="SeOnKey"/>)。OFF でも音量の値は残す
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
        public const string BgmTrackKey = "wk_bgm_track";
        public const string SeOnKey = "wk_se_on";
        /// <summary>警告音の音量 (設定の見直し。ラスト1分・障害・マイナスの特殊イベントの知らせ)。</summary>
        public const string AlarmVolumeKey = "wk_alarm_volume";
        /// <summary>音を出さない (ミュート。音量はそのまま残る)。</summary>
        public const string MuteKey = "wk_mute";
        /// <summary>アプリを裏にしたら音を止める (初期値: 止める)。</summary>
        public const string BackgroundMuteKey = "wk_bg_mute";
        /// <summary>曲の波形を作るのに、1フレームで使ってよい時間 (ミリ秒)。</summary>
        public const double RenderBudgetMs = 5;
        /// <summary>
        /// 曲の音の大きさ (試作の曲は最大 0.82 にそろえてあり、前の BGM より大きいので、BGM 50% で前と同じくらいに聞こえるよう下げる)。
        /// </summary>
        public const float MusicLevel = 0.6f;
        /// <summary>作った曲を覚えておく数 (1曲 13MB 前後。スマホのメモリに合わせ、鳴らしている曲と試聴の2曲に絞る。Issue #68)。</summary>
        private const int ClipCacheSize = 2;

        private AudioSource _bgmSource;
        private AudioSource _seSource;
        private AudioSource _alarmSource;
        private bool _away; // アプリを裏にしている (止める設定のときだけ音を止める)
        private readonly Dictionary<int, AudioClip> _clips = new Dictionary<int, AudioClip>();
        private readonly SfxGate _gate = new SfxGate();
        private bool _ready;
        private bool _volumeDirty;
        private float _volumeChangedAt;
        /// <summary>音量を動かし終えてから書き出すまでの時間 (秒)。</summary>
        public const float VolumeSaveDelay = 0.5f;
        private bool _bgmStarted;
        private float _fade;

        private AudioSource _previewSource;
        private readonly Dictionary<string, AudioClip> _songClips = new Dictionary<string, AudioClip>();
        private readonly List<string> _songOrder = new List<string>(); // 古い順 (覚えておく数を超えたら古いものから捨てる)
        private BgmRender _render;
        private readonly List<string> _renderWanted = new List<string>(); // 先頭から作る
        private BgmScene _scene = BgmScene.Game;
        private string _mainId;            // 本編の AudioSource に今入っている曲
        private string _previewId;         // 試聴中 (または準備中) の曲
        private bool _previewPlaying;
        private float _previewStartedAt;
        private bool _mainPausedForPreview;
        // ---- BGM のゆがみ (Issue #253。ブラックホールのミニゲーム) ----
        private AudioSource _warpSource;   // ゆがみ版を、本編と同じ位置で同時に鳴らす
        private AudioClip _warpClip;
        private string _warpClipFor;       // ゆがみ版の元の曲 (SelectedBgm)
        private BgmWarpRender _warpJob;
        private string _warpJobFor;
        private bool _warpWanted;          // 先に作っておく (PrepareBgmWarp)
        private bool _warpActive;          // ゆがませている (SetBgmWarp から BgmWarpEnd が終わるまで)
        private float _warpTarget, _warpDuck = 1f, _warpCur, _warpDuckCur = 1f;
        private bool _warpEnding, _tape;
        private float _tapeT;
        private float _warpTime;
        private bool _urgent;              // 酸素ラスト1分: 本編の曲を急ぎ版 (同じ音程でテンポだけ速い) にする

        /// <summary>BGM を鳴らす場面。</summary>
        public enum BgmScene { Title, Game, Escape }

        /// <summary>設定で選んでいる曲 (本編の曲)。</summary>
        public string SelectedBgm { get; private set; } = BgmCatalog.DefaultId;
        /// <summary>効果音を鳴らすか。</summary>
        public bool SeEnabled { get; private set; } = true;
        /// <summary>今の場面。</summary>
        public BgmScene Scene => _scene;
        /// <summary>本編の AudioSource で今流している曲 (まだ無ければ null)。</summary>
        public string PlayingBgm => _bgmStarted && _bgmSource != null && _bgmSource.isPlaying ? BgmCatalog.FindKey(_mainId)?.Id : null;
        /// <summary>本編の曲を急ぎ版 (酸素ラスト1分。同じ音程でテンポだけ速い) で流しているか。</summary>
        public bool PlayingUrgent => PlayingBgm != null && _mainId.EndsWith(BgmCatalog.UrgentSuffix, StringComparison.Ordinal);
        /// <summary>試聴している曲 (準備中も含む。していなければ null)。</summary>
        public string PreviewBgm => _previewId;
        /// <summary>試聴の波形を作っている途中か。</summary>
        public bool PreviewLoading => _previewId != null && !_previewPlaying;
        /// <summary>試聴の経過 (秒)。</summary>
        public float PreviewElapsed => _previewPlaying ? Mathf.Min((float)BgmCatalog.PreviewSeconds, Time.unscaledTime - _previewStartedAt) : 0f;
        /// <summary>本編の曲を試聴のために止めているか。</summary>
        public bool MainPausedForPreview => _mainPausedForPreview;

        /// <summary>BGM の音量 (スライダーの値 0..1)。</summary>
        public float BgmVolume { get; private set; } = DefaultBgmVolume;
        /// <summary>効果音の音量 (スライダーの値 0..1)。</summary>
        public float SeVolume { get; private set; } = DefaultSeVolume;
        /// <summary>警告音の音量 (スライダーの値 0..1)。</summary>
        public float AlarmVolume { get; private set; } = WakuseiKojocho.Core.GameSettings.DefaultAlarmVolume;
        /// <summary>音を出さない (すべての音を止める。音量の値は残す)。</summary>
        public bool Muted { get; private set; }
        /// <summary>アプリを裏にしたら音を止めるか。</summary>
        public bool BackgroundMute { get; private set; } = true;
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
            SelectedBgm = WakuseiKojocho.Core.GameSettings.Bgm(PlayerPrefs.GetString(BgmTrackKey, BgmCatalog.DefaultId));
            // 効果音の ON/OFF は設定から無くした (代わりに「音を出さない」と効果音の音量)。前に OFF にしていても鳴らす
            SeEnabled = true;
            LoadSoundPrefs();
            _bgmSource = gameObject.AddComponent<AudioSource>();
            _seSource = gameObject.AddComponent<AudioSource>();
            _alarmSource = gameObject.AddComponent<AudioSource>();
            if (_alarmSource != null)
            {
                _alarmSource.playOnAwake = false;
                _alarmSource.loop = false;
                _alarmSource.spatialBlend = 0f;
                _alarmSource.volume = Gain(AlarmVolume);
            }
            _warpSource = gameObject.AddComponent<AudioSource>();
            if (_warpSource != null)
            {
                _warpSource.playOnAwake = false;
                _warpSource.loop = true;
                _warpSource.spatialBlend = 0f;
                _warpSource.volume = 0f;
            }
            _previewSource = gameObject.AddComponent<AudioSource>();
            if (_previewSource != null)
            {
                _previewSource.playOnAwake = false;
                _previewSource.loop = true;
                _previewSource.spatialBlend = 0f;
                _previewSource.volume = 0f;
            }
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
            Want(SceneTrack()); // 作るのは最初の操作のあと (PumpRender)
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
            if (_seSource == null || SeVolume <= 0f || !SeEnabled) return;
            if (!_gate.Allow(id, Time.unscaledTime, Time.frameCount)) return;
            var clip = Clip(id);
            if (clip != null) _seSource.PlayOneShot(clip, 1f);
        }

        /// <summary>
        /// 警告の音 (ラスト1分・障害・マイナスの特殊イベント)。効果音の音量ではなく「警告音」の音量で鳴らす。
        /// </summary>
        public void PlayAlarm(Sfx id)
        {
            Setup();
            StartBgm();
            if (_alarmSource == null || AlarmVolume <= 0f) return;
            if (!_gate.Allow(id, Time.unscaledTime, Time.frameCount)) return;
            var clip = Clip(id);
            if (clip != null) _alarmSource.PlayOneShot(clip, 1f);
        }

        private void LoadSoundPrefs()
        {
            AlarmVolume = LoadVolume(AlarmVolumeKey, WakuseiKojocho.Core.GameSettings.DefaultAlarmVolume);
            Muted = PlayerPrefs.GetInt(MuteKey, 0) == 1;
            BackgroundMute = PlayerPrefs.GetInt(BackgroundMuteKey, 1) != 0;
            ApplyListener();
            SetPageMute(BackgroundMute);
        }

        /// <summary>「すべてのデータを消す」のあと: 音量・曲・ミュートを初期値で読み直す。</summary>
        public void ReloadPrefs()
        {
            BgmVolume = LoadVolume(BgmVolumeKey, DefaultBgmVolume);
            SeVolume = LoadVolume(SeVolumeKey, DefaultSeVolume);
            if (_seSource != null) _seSource.volume = Gain(SeVolume);
            LoadSoundPrefs();
            if (_alarmSource != null) _alarmSource.volume = Gain(AlarmVolume);
            SelectBgm(WakuseiKojocho.Core.GameSettings.Bgm(BgmCatalog.DefaultId));
        }

        public void SetAlarmVolume(float v)
        {
            AlarmVolume = ClampVolume(v, WakuseiKojocho.Core.GameSettings.DefaultAlarmVolume);
            if (_alarmSource != null) _alarmSource.volume = Gain(AlarmVolume);
            PlayerPrefs.SetFloat(AlarmVolumeKey, AlarmVolume);
            _volumeDirty = true;
            _volumeChangedAt = Time.unscaledTime;
        }

        public void SetMuted(bool on)
        {
            Muted = on;
            PlayerPrefs.SetInt(MuteKey, on ? 1 : 0);
            PlayerPrefs.Save();
            ApplyListener();
        }

        public void SetBackgroundMute(bool on)
        {
            BackgroundMute = on;
            PlayerPrefs.SetInt(BackgroundMuteKey, on ? 1 : 0);
            PlayerPrefs.Save();
            SetPageMute(on);
            ApplyListener();
        }

        /// <summary>ミュート・裏にしている間は、耳 (AudioListener) の音量を 0 にする (どの AudioSource も止まる)。</summary>
        private void ApplyListener() => AudioListener.volume = Muted || (_away && BackgroundMute) ? 0f : 1f;

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern void WakuseiSetPageMute(int on);
        private static void SetPageMute(bool on) { try { WakuseiSetPageMute(on ? 1 : 0); } catch (Exception) { } }
#else
        private static void SetPageMute(bool on) { }
#endif

        /// <summary>ユーザーが何か操作した (BGM を鳴らし始めてよい)。</summary>
        public void NotifyUserAction() => StartBgm();

        private bool _held;
        /// <summary>BGM を消している (オープニングムービーを流している間)。</summary>
        public bool MusicHeld => _held;

        /// <summary>
        /// BGM を一時的に消す / 戻す (オープニングムービーの間)。曲は裏で流れたまま音量だけ 0 にし、戻すときはフェードインする。試聴は止める。
        /// </summary>
        public void HoldMusic(bool on)
        {
            if (_held == on) return;
            _held = on;
            if (on && _previewId != null) StopPreview();
            _fade = 0f;
            if (on && _bgmSource != null) _bgmSource.volume = 0f;
        }

        /// <summary>マージの和音 (段で高さが変わる。Issue #85)。鳴らしすぎ防止は Sfx.Merge と同じ扱い。</summary>
        public void PlayMerge(int tier)
        {
            Setup();
            StartBgm();
            if (_seSource == null || SeVolume <= 0f || !SeEnabled) return;
            if (!_gate.Allow(Sfx.Merge, Time.unscaledTime, Time.frameCount)) return;
            int t = Math.Max(1, Math.Min(SoundSynth.MergeTopTier, tier));
            int key = 1000 + t;
            if (!_clips.TryGetValue(key, out var clip))
            {
                var data = SoundSynth.RenderMerge(t, SoundSynth.SfxRate);
                clip = AudioClip.Create($"sfx_merge{t}", data.Length, 1, SoundSynth.SfxRate, false);
                if (clip != null) clip.SetData(data, 0);
                _clips[key] = clip;
            }
            if (clip != null) _seSource.PlayOneShot(clip, 1f);
        }

        /// <summary>鳴っている効果音を止める (ブラックホールの演出をタップでとばしたとき。警告音は止めない)。</summary>
        public void StopSfx()
        {
            if (_seSource != null) _seSource.Stop();
        }

        /// <summary>設備が軌道に乗る音 (ブラックホールのミニゲーム。index で高さが上がる。Issue #253)。</summary>
        public void PlayBhLand(int index)
        {
            Setup();
            StartBgm();
            if (_seSource == null || SeVolume <= 0f || !SeEnabled) return;
            if (!_gate.Allow(Sfx.BhLand, Time.unscaledTime, Time.frameCount)) return;
            int key = 2000 + Math.Abs(index) % 8;
            if (!_clips.TryGetValue(key, out var clip))
            {
                var data = SoundSynth.RenderBhLand(index, SoundSynth.SfxRate);
                clip = AudioClip.Create($"sfx_bhland{key - 2000}", data.Length, 1, SoundSynth.SfxRate, false);
                if (clip != null) clip.SetData(data, 0);
                _clips[key] = clip;
            }
            if (clip != null) _seSource.PlayOneShot(clip, 1f);
        }

        private readonly Dictionary<string, AudioClip> _wavClips = new Dictionary<string, AudioClip>();

        /// <summary>確かめ用: 鳴らしたカウントダウンの音の名前 (新しい順に 8 つまで。音量 0 でも記録する)。</summary>
        public readonly List<string> CountdownLog = new List<string>();

        /// <summary>
        /// ショップのあとのカウントダウンの音 (Design のカウントダウン音、Core の CountdownSound)。n = 3・2・1、0 = 発進。
        /// 効果音の音量で鳴らす。数字は1秒に1回なので鳴らしすぎ防止 (SfxGate) は通さない。
        /// </summary>
        public void PlayCountdown(int n)
        {
            Setup();
            StartBgm();
            string cue = WakuseiKojocho.Core.CountdownSound.Cue(n);
            CountdownLog.Insert(0, cue);
            if (CountdownLog.Count > 8) CountdownLog.RemoveAt(CountdownLog.Count - 1);
            if (_seSource == null || SeVolume <= 0f || !SeEnabled) return;
            var clip = WavClip(cue);
            if (clip != null) _seSource.PlayOneShot(clip, 1f);
        }

        // ---- 停電の BGM と発電機の音 (Issue #237) ----
        /// <summary>停電の BGM の名前 (Resources/Sounds の ogg。Tools/bgm-proto/make_bgm_blackout.py で作った試作)。</summary>
        public const string BlackoutOmen = "blackout_omen", BlackoutMain = "blackout_main", BlackoutRestore = "blackout_restore";
        /// <summary>停電の BGM の音の大きさ (BGM の音量に掛ける。曲の山は 0.62〜0.66 で、ふだんの曲 0.82 より小さいので上げすぎない)。耳で決める仮の値。</summary>
        public const float BlackoutBgmLevel = 1f;

        /// <summary>停電の BGM 1 本ぶんの口。前の曲を消しながら次の曲を鳴らせるよう 2 つ使う (早く復旧したとき、main を 0.4 秒で消して restore を鳴らす)。</summary>
        private sealed class OutageVoice
        {
            public AudioSource Src;
            public string Cue;
            public float FadeLeft, FadeTotal;
            public bool Paused;
        }

        private readonly OutageVoice[] _outage = { new OutageVoice(), new OutageVoice() };
        private int _outageCur;
        private AudioSource _humSource;
        private readonly Dictionary<string, AudioClip> _outageClips = new Dictionary<string, AudioClip>();
        private AudioClip _humClip;
        private bool _outageHold;
        private float _outageDuck = 1f;
        /// <summary>確かめ用: 鳴らした停電の BGM の名前 (新しい順に 8 つまで。音量 0 でも記録する)。</summary>
        public readonly List<string> BlackoutLog = new List<string>();
        /// <summary>停電のあいだ、ふだんの BGM を消しておくか (前兆のはじまり〜復旧の音が終わるまで)。</summary>
        public bool BlackoutHold => _outageHold;
        /// <summary>いま鳴っている停電の BGM (無ければ null)。</summary>
        public string BlackoutPlaying => _outage[_outageCur].Src != null && _outage[_outageCur].Src.isPlaying ? _outage[_outageCur].Cue : null;

        /// <summary>停電の BGM を先に読んでおく (鳴らす瞬間に止まらないように。前兆のはじまりで呼ぶ)。</summary>
        public void PrepareBlackoutBgm()
        {
            OutageClip(BlackoutOmen);
            OutageClip(BlackoutMain);
            OutageClip(BlackoutRestore);
        }

        private AudioClip OutageClip(string cue)
        {
            if (_outageClips.TryGetValue(cue, out var clip)) return clip;
            clip = Resources.Load<AudioClip>("Sounds/" + cue); // 無ければ null (BGM は鳴らさず、画面だけ進む)
            _outageClips[cue] = clip;
            return clip;
        }

        /// <summary>ふだんの BGM を消す / 戻す。前兆のはじまりで true、復旧の音が終わったら false (消すときは約 0.25 秒、戻すときは約 1 秒かけて)。</summary>
        public void SetBlackoutHold(bool on)
        {
            Setup();
            _outageHold = on;
        }

        /// <summary>
        /// 停電の BGM を鳴らす。鳴っている前の曲は fadeOld 秒で消えて切り替わる (0 ならすぐ)。BGM の音量に従う。
        /// startAt は曲の頭からの秒 (途中から読み直したとき)。
        /// </summary>
        public void PlayBlackoutBgm(string cue, float startAt = 0f, float fadeOld = 0.3f)
        {
            Setup();
            StartBgm();
            BlackoutLog.Insert(0, cue);
            if (BlackoutLog.Count > 8) BlackoutLog.RemoveAt(BlackoutLog.Count - 1);
            _outageHold = true;
            StopBlackoutBgm(fadeOld);
            if (BgmVolume <= 0f) return;
            var clip = OutageClip(cue);
            if (clip == null) return;
            _outageCur = 1 - _outageCur; // 前の曲は消えていく側に回し、新しい曲はもう一方の口で鳴らす
            var v = _outage[_outageCur];
            if (v.Src == null)
            {
                v.Src = gameObject.AddComponent<AudioSource>();
                v.Src.playOnAwake = false;
                v.Src.loop = false;
                v.Src.spatialBlend = 0f;
            }
            v.Src.Stop();
            v.Src.clip = clip;
            v.Src.volume = Gain(BgmVolume) * MusicLevel * BlackoutBgmLevel;
            v.Src.time = Mathf.Clamp(startAt, 0f, Mathf.Max(0f, clip.length - 0.05f));
            v.Src.Play();
            v.Cue = cue;
            v.FadeLeft = 0f;
            v.Paused = false;
        }

        /// <summary>鳴っている停電の BGM を止める。fadeSeconds が 0 ならすぐ、そうでなければその秒数で小さくして止める (早く復旧したら 0.4 秒)。</summary>
        public void StopBlackoutBgm(float fadeSeconds)
        {
            var v = _outage[_outageCur];
            if (v.Src == null || (!v.Src.isPlaying && !v.Paused)) { v.Cue = null; return; }
            if (fadeSeconds <= 0f) { v.Src.Stop(); v.Cue = null; v.Paused = false; return; }
            if (v.Paused) { v.Src.UnPause(); v.Paused = false; }
            v.FadeLeft = v.FadeTotal = fadeSeconds;
        }

        /// <summary>
        /// 画面の時刻 t (その場面の始まりから) に曲をそろえる。倍速や一時停止でずれた分を直す (run が false の間は止めておく)。
        /// </summary>
        public void SyncBlackoutBgm(float t, bool run)
        {
            var v = _outage[_outageCur];
            if (v.Src == null || v.FadeLeft > 0f || (!v.Src.isPlaying && !v.Paused)) return;
            if (!run)
            {
                if (!v.Paused) { v.Src.Pause(); v.Paused = true; }
                return;
            }
            if (v.Paused) { v.Src.UnPause(); v.Paused = false; }
            if (v.Src.clip != null && Mathf.Abs(v.Src.time - t) > 0.25f && t < v.Src.clip.length - 0.1f) v.Src.time = Mathf.Max(0f, t);
        }

        /// <summary>毎フレーム (Update から): 停電の BGM の音量と、ふだんの BGM の消し入れ。</summary>
        private void UpdateBlackoutAudio()
        {
            float dt = Time.unscaledDeltaTime;
            float target = _outageHold ? 0f : 1f;
            _outageDuck += (target - _outageDuck) * Mathf.Min(1f, dt * (_outageHold ? 8f : 1.2f));
            foreach (var v in _outage)
            {
                if (v.Src == null || !v.Src.isPlaying) continue;
                float vol = Gain(BgmVolume) * MusicLevel * BlackoutBgmLevel;
                if (v.FadeLeft > 0f)
                {
                    v.FadeLeft -= dt;
                    if (v.FadeLeft <= 0f) { v.Src.Stop(); v.Cue = null; continue; }
                    vol *= v.FadeLeft / v.FadeTotal;
                }
                v.Src.volume = vol;
            }
        }

        /// <summary>発電機のラチェットの「カチッ」。speed = 回す速さ (ラジアン/秒)。速いほど高い (モックの 900Hz + 速さ×60Hz。6 段に丸める)。</summary>
        public void PlayBlackoutClick(float speed)
        {
            Setup();
            StartBgm();
            if (_seSource == null || SeVolume <= 0f || !SeEnabled) return;
            if (!_gate.Allow(Sfx.BoClick, Time.unscaledTime, Time.frameCount)) return;
            int bucket = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(speed, 12f) / 2.4f), 0, 5);
            int key = 3000 + bucket;
            if (!_clips.TryGetValue(key, out var clip))
            {
                var data = SoundSynth.RenderBoClick(900 + bucket * 2.4 * 60, SoundSynth.SfxRate);
                clip = AudioClip.Create($"sfx_boclick{bucket}", data.Length, 1, SoundSynth.SfxRate, false);
                if (clip != null) clip.SetData(data, 0);
                _clips[key] = clip;
            }
            if (clip != null) _seSource.PlayOneShot(clip, 1f);
        }

        /// <summary>発電機を回している間の低い唸り (回す速さで高さと大きさが変わる)。毎フレーム呼んでよい。</summary>
        public void SetBlackoutHum(float speed)
        {
            Setup();
            StartBgm();
            if (SeVolume <= 0f || !SeEnabled) { StopBlackoutHum(); return; }
            if (_humSource == null)
            {
                _humSource = gameObject.AddComponent<AudioSource>();
                _humSource.playOnAwake = false;
                _humSource.loop = true;
                _humSource.spatialBlend = 0f;
            }
            if (_humClip == null)
            {
                // 110Hz ののこぎり波を 1 秒ぶん、やわらかくなるようにならしたもの (ちょうど 110 周期なのでつなぎ目でプツッと鳴らない)
                int n = SoundSynth.SfxRate;
                var data = new float[n];
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float ph = (i * 110f / n) % 1f;
                    lp += (ph * 2f - 1f - lp) * 0.12f;
                    data[i] = lp * 0.8f;
                }
                _humClip = AudioClip.Create("sfx_bohum", n, 1, SoundSynth.SfxRate, false);
                if (_humClip != null) _humClip.SetData(data, 0);
            }
            if (_humClip == null) return;
            float sp = Mathf.Clamp(speed, 0f, 14f);
            if (!_humSource.isPlaying) { _humSource.clip = _humClip; _humSource.Play(); }
            _humSource.pitch = Mathf.Min(3f, (110f + sp * 22f) / 110f); // モックの 110 + 速さ×22 Hz (Unity の pitch は 3 まで)
            _humSource.volume = Gain(SeVolume) * Mathf.Min(sp / 14f, 1f) * 0.5f;
        }

        public void StopBlackoutHum()
        {
            if (_humSource != null && _humSource.isPlaying) _humSource.Stop();
        }

        // ---- ブラックホールの専用演出の音 (Issue #272。Core の BlackholeSound) ----
        private AudioSource _holeSource; // 前ぶれ・発生の音 (途中で止められるよう、鳴らしっぱなしにせず専用の再生口で鳴らす)
        private string _holeCue;
        private float _holeFadeLeft, _holeFadeTotal;
        /// <summary>確かめ用: 鳴らしたブラックホールの音の名前 (新しい順に 8 つまで。音量 0 でも記録する)。</summary>
        public readonly List<string> BlackholeLog = new List<string>();

        /// <summary>
        /// ブラックホールの音を鳴らす (効果音の音量に従う)。前ぶれ・発生は専用の口で鳴らして止められるようにし、
        /// 前の音 (前ぶれ → 発生) は切り替える。逃げ切った・吸い込まれたは重ねて鳴らす。
        /// </summary>
        public void PlayBlackhole(string cue)
        {
            Setup();
            StartBgm();
            BlackholeLog.Insert(0, cue);
            if (BlackholeLog.Count > 8) BlackholeLog.RemoveAt(BlackholeLog.Count - 1);
            bool loop = cue == WakuseiKojocho.Core.BlackholeSound.Notice || cue == WakuseiKojocho.Core.BlackholeSound.Occur;
            if (loop) StopBlackhole(0f);
            if (SeVolume <= 0f || !SeEnabled) return;
            var clip = WavClip(cue);
            if (clip == null) return;
            float level = WakuseiKojocho.Core.BlackholeSound.Level(cue);
            if (!loop) { if (_seSource != null) _seSource.PlayOneShot(clip, level); return; }
            if (_holeSource == null)
            {
                _holeSource = gameObject.AddComponent<AudioSource>();
                _holeSource.playOnAwake = false;
                _holeSource.loop = false;
                _holeSource.spatialBlend = 0f;
            }
            _holeSource.clip = clip;
            _holeSource.volume = Gain(SeVolume) * level;
            _holeSource.Play();
            _holeCue = cue;
            _holeFadeLeft = 0f;
        }

        /// <summary>前ぶれ・発生の音を止める。fadeSeconds が 0 ならすぐ、そうでなければその秒数で小さくして止める (発生の演出を飛ばしたとき)。</summary>
        public void StopBlackhole(float fadeSeconds)
        {
            if (_holeSource == null || !_holeSource.isPlaying) { _holeCue = null; return; }
            if (fadeSeconds <= 0f) { _holeSource.Stop(); _holeCue = null; return; }
            _holeFadeLeft = _holeFadeTotal = fadeSeconds;
        }

        /// <summary>止まる音の動き (Update から)。効果音の音量を動かしたら追いかける。</summary>
        private void UpdateBlackholeSound()
        {
            if (_holeSource == null || !_holeSource.isPlaying) return;
            if (_holeFadeLeft > 0f)
            {
                _holeFadeLeft -= Time.unscaledDeltaTime;
                if (_holeFadeLeft <= 0f) { _holeSource.Stop(); _holeCue = null; return; }
                _holeSource.volume = Gain(SeVolume) * WakuseiKojocho.Core.BlackholeSound.Level(_holeCue) * (_holeFadeLeft / _holeFadeTotal);
            }
            else _holeSource.volume = Gain(SeVolume) * WakuseiKojocho.Core.BlackholeSound.Level(_holeCue);
        }

        /// <summary>Resources/Sounds の WAV (.bytes) を AudioClip にする (読めなければ null。1度作ったら覚えておく)。</summary>
        private AudioClip WavClip(string name)
        {
            if (_wavClips.TryGetValue(name, out var clip)) return clip;
            var asset = Resources.Load<TextAsset>(WakuseiKojocho.Core.CountdownSound.Folder + name);
            if (asset != null && WakuseiKojocho.Core.WavPcm.TryDecode(asset.bytes, out var data, out int ch, out int rate) && data.Length > 0)
            {
                clip = AudioClip.Create(name, data.Length / ch, ch, rate, false);
                if (clip != null) clip.SetData(data, 0);
            }
            if (asset != null) Resources.UnloadAsset(asset);
            _wavClips[name] = clip;
            return clip;
        }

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

        // ================= 曲 (Issue #60) =================

        /// <summary>今の場面で流す曲。</summary>
        private string SceneTrack() => _scene switch
        {
            BgmScene.Title => BgmCatalog.TitleId,
            BgmScene.Escape => BgmCatalog.EscapeId,
            _ => _urgent ? SelectedBgm + BgmCatalog.UrgentSuffix : SelectedBgm,
        };

        /// <summary>場面を変える (タイトル・本編・脱出)。曲が変わるなら頭から流し直す。</summary>
        public void SetScene(BgmScene scene)
        {
            Setup();
            if (_scene == scene) return;
            BgmWarpEnd(); // 場面が変わったら、ゆがみは必ず元に戻す (Issue #253)
            _scene = scene;
            Want(SceneTrack());
            SwitchMainIfReady();
        }

        /// <summary>
        /// 酸素のラスト1分 (Issue #80・#123): 本編の曲を、同じ音程のままテンポだけ 1.25 倍にした版へ。
        /// 前は再生の速さを上げていたので音も高くなっていた。急ぎ版は別に作るので、出来るまでは元の曲のまま。
        /// 入れ替えるときは曲の同じ所から続ける (頭に戻さない)。
        /// </summary>
        public void SetBgmUrgent(bool on)
        {
            Setup();
            if (_urgent == on) return;
            _urgent = on;
            if (_scene != BgmScene.Game) return;
            Want(SceneTrack(), front: true);
            SwitchMainIfReady();
        }

        /// <summary>急ぎ版を先に作っておく (ラスト1分の少し前から。作るのに数秒かかるため)。</summary>
        public void PrepareBgmUrgent()
        {
            Setup();
            Want(SelectedBgm + BgmCatalog.UrgentSuffix);
        }

        /// <summary>
        /// BGM のゆがみ版を先に作っておく (ブラックホールのミニゲームに入る前。作るのに数秒かかる)。間に合わなければ、
        /// ゆがみ版なしで pitch と音量だけでゆがめる。作るのは、鳴らしている曲の波形を、高い音を落として少しつぶしたもの (BgmWarpRender)。
        /// </summary>
        public void PrepareBgmWarp()
        {
            Setup();
            _warpWanted = true;
            Want(SelectedBgm, front: true);
        }

        /// <summary>
        /// BGM をゆがませる (毎フレーム呼んでよい)。amount 0〜1 (1 で最大 −8 半音・こもり・つぶれ・ゆらぎ)、duck は音量の倍率。
        /// ゆがみが増えるときは速く (約 0.25 秒)、戻るときはゆっくり (約 0.7 秒) 動く。
        /// 「音を出さない」・BGM の音量・裏に回ったときの無音は、ふだんと同じく効く。
        /// </summary>
        public void SetBgmWarp(float amount, float duck = 1f)
        {
            Setup();
            if (!_warpActive) { _warpTime = 0f; PrepareBgmWarp(); }
            _warpActive = true;
            _warpEnding = false;
            _warpTarget = Mathf.Clamp01(amount);
            _warpDuck = Mathf.Clamp(duck, 0f, 1f);
        }

        /// <summary>アウト: テープが止まるように、音が下がって (−24 半音) こもって、約 0.9 秒で無音になる。<see cref="BgmWarpEnd"/> までは無音のまま。</summary>
        public void BgmTapeStop()
        {
            Setup();
            if (!_warpActive) SetBgmWarp(1f, 1f);
            _tape = true;
            _tapeT = 0f;
            _warpTarget = 1f;
        }

        /// <summary>
        /// ゆがみをやめて元に戻す (勝ち・「工場へ戻る」・ミニゲームの強制終了・アプリが裏に回った・場面が変わったとき、どの経路でも)。
        /// テープ停止のあとは、いつもの BGM が <see cref="BgmFadeInSeconds"/> でフェードインして戻る。何度呼んでもよい。
        /// </summary>
        public void BgmWarpEnd()
        {
            if (!_warpActive) { if (_warpWanted || _warpClip != null || _warpJob != null) FinishWarp(); return; } // 作っておいただけのゆがみ版も捨てる
            _warpTarget = 0f;
            _warpDuck = 1f;
            _warpEnding = true;
            if (_tape)
            {
                // テープ停止からは、いつもの BGM が頭から (フェードインで) 戻る。ゆがみはその場でやめる
                _tape = false;
                _warpCur = 0f;
                _warpDuckCur = 1f;
                _fade = 0f;
                FinishWarp();
            }
        }

        /// <summary>BGM がゆがんでいる (または戻している途中) か。</summary>
        public bool WarpActive => _warpActive;
        /// <summary>いまのゆがみ (確かめ用)。</summary>
        public float WarpAmount => _warpCur;
        /// <summary>ゆがみ版が出来ているか (確かめ用)。</summary>
        public bool WarpClipReady => _warpClip != null && _warpClipFor == SelectedBgm;

        private void FinishWarp()
        {
            _warpActive = false;
            _warpEnding = false;
            _warpCur = 0f;
            _tape = false;
            if (_bgmSource != null) _bgmSource.pitch = 1f;
            if (_warpSource != null) { _warpSource.Stop(); _warpSource.pitch = 1f; _warpSource.volume = 0f; }
            if (_warpClip != null) { Destroy(_warpClip); _warpClip = null; _warpClipFor = null; } // 13MB 前後。使い終わったら捨てる
            _warpJob = null;
            _warpJobFor = null;
            _warpWanted = false;
        }

        /// <summary>毎フレーム: ゆがみ版の波形を少しずつ作る (曲の波形を作っていないフレームだけ)。</summary>
        private void PumpWarp()
        {
            if (!_warpWanted || _render != null) return;
            if (_warpClip != null && _warpClipFor == SelectedBgm) return;
            if (_warpJob == null)
            {
                if (!_songClips.TryGetValue(SelectedBgm, out var src) || src == null) return; // 元の曲が出来てから
                var data = new float[src.samples * src.channels];
                if (!src.GetData(data, 0)) return;
                _warpJob = new BgmWarpRender(data, src.frequency);
                _warpJobFor = SelectedBgm;
                _warpChannels = src.channels;
                _warpFreq = src.frequency;
            }
            if (!_warpJob.StepFor(RenderBudgetMs)) return;
            var clip = AudioClip.Create("bgm_warp_" + _warpJobFor, _warpJob.Result.Length / _warpChannels, _warpChannels, _warpFreq, false);
            if (clip != null) { clip.SetData(_warpJob.Result, 0); _warpClip = clip; _warpClipFor = _warpJobFor; }
            _warpJob = null;
        }
        private int _warpChannels = 2, _warpFreq = BgmSynth.Rate;

        /// <summary>
        /// 毎フレーム (Update の最後): ゆがみを本編とゆがみ版の AudioSource に反映する。baseVolume = ふだんの BGM の音量。
        /// pitch は 2 つとも同じ。ゆがみ版が出来ていれば、同じ位置で同時に鳴らして音量を入れ替える (クロスフェード)。
        /// </summary>
        private void ApplyWarp(float baseVolume)
        {
            float dt = Time.unscaledDeltaTime;
            _warpTime += dt;
            float rate = _warpTarget > _warpCur ? 4f : 1.5f; // 増えるときは速く (約 0.25 秒)、戻るときはゆっくり (約 0.7 秒)
            _warpCur += (_warpTarget - _warpCur) * Mathf.Min(1f, dt * rate);
            _warpDuckCur += (_warpDuck - _warpDuckCur) * Mathf.Min(1f, dt * 4f);
            if (_tape) _tapeT = Mathf.Min(1f, _tapeT + dt / 0.9f);
            if (_warpEnding && !_tape && _warpCur < 0.01f) { FinishWarp(); return; }

            float w = _warpCur;
            float cents = -w * 800f - _tapeT * 2400f + Mathf.Sin(_warpTime * 2f * Mathf.PI * 5.5f) * w * 50f;
            float pitch = Mathf.Pow(2f, cents / 1200f);
            float vol = baseVolume * _warpDuckCur * (1f - _tapeT);
            bool haveWarp = WarpClipReady && _warpSource != null && _bgmSource != null && _bgmSource.clip != null;
            float mix = haveWarp ? Mathf.Clamp01(w * 1.15f) : 0f;
            if (haveWarp && !_warpSource.isPlaying)
            {
                _warpSource.clip = _warpClip;
                _warpSource.loop = _bgmSource.loop;
                _warpSource.timeSamples = Mathf.Clamp(_bgmSource.timeSamples, 0, Mathf.Max(0, _warpClip.samples - 1));
                _warpSource.Play();
            }
            else if (haveWarp && Mathf.Abs(_warpSource.timeSamples - _bgmSource.timeSamples) > _warpClip.frequency * 0.08f
                     && _warpClip.samples - Mathf.Abs(_warpSource.timeSamples - _bgmSource.timeSamples) > _warpClip.frequency * 0.08f)
                _warpSource.timeSamples = Mathf.Clamp(_bgmSource.timeSamples, 0, Mathf.Max(0, _warpClip.samples - 1)); // ずれたら合わせる
            if (_bgmSource != null)
            {
                _bgmSource.pitch = pitch;
                // ゆがみ版が無いときは、そのぶん音量を少し絞ってこもった感じに寄せる
                _bgmSource.volume = vol * (haveWarp ? 1f - mix : 1f - 0.25f * w);
            }
            if (_warpSource != null)
            {
                _warpSource.pitch = pitch;
                _warpSource.volume = haveWarp ? vol * mix : 0f;
            }
        }

        /// <summary>脱出の演出の曲 (10) を1回だけ流す。終わったら本編の曲へ戻る。</summary>
        public void PlayEscape()
        {
            StopPreview();
            _scene = BgmScene.Game; // 同じ場面でも頭から流し直すため、いったん外す
            SetScene(BgmScene.Escape);
            StartBgm();
        }

        /// <summary>設定で曲を選ぶ (「これにする」)。保存して、本編ならすぐ頭から流す (試聴中ならやめる)。</summary>
        public void SelectBgm(string id)
        {
            Setup();
            id = WakuseiKojocho.Core.GameSettings.Bgm(id);
            StopPreview();
            SelectedBgm = id;
            PlayerPrefs.SetString(BgmTrackKey, id);
            MarkVolumeChanged(); // 書き出しは音量と同じく少しあとにまとめて
            if (_scene == BgmScene.Game)
            {
                _mainId = null; // 同じ曲を選び直しても頭から
                Want(id);
                SwitchMainIfReady();
            }
            StartBgm();
        }

        /// <summary>効果音の ON/OFF。</summary>
        public void SetSeEnabled(bool on)
        {
            Setup();
            SeEnabled = on;
            PlayerPrefs.SetInt(SeOnKey, on ? 1 : 0);
            MarkVolumeChanged();
        }

        /// <summary>試聴を始める (30 秒。本編の曲は一時停止)。同じ曲をもう一度なら止める。</summary>
        public void TogglePreview(string id)
        {
            if (_previewId == id) { StopPreview(); return; }
            StartPreview(id);
        }

        public void StartPreview(string id)
        {
            Setup();
            var t = BgmCatalog.Find(id);
            if (t == null || _previewSource == null) return;
            StopPreview();
            _previewId = id;
            _bgmStarted = _bgmStarted || _bgmSource != null; // 試聴はユーザーの操作なので、本編の曲もこのあと鳴らしてよい
            if (_bgmSource != null && _bgmSource.isPlaying) { _bgmSource.Pause(); _mainPausedForPreview = true; }
            Want(id, front: true);
            TryStartPreview();
        }

        /// <summary>試聴をやめて、本編の曲を続きから再開する (設定を閉じた・カテゴリを変えたときも)。</summary>
        public void StopPreview()
        {
            if (_previewId == null) return;
            _previewId = null;
            _previewPlaying = false;
            if (_previewSource != null) { _previewSource.Stop(); _previewSource.clip = null; }
            if (_mainPausedForPreview && _bgmSource != null)
            {
                _mainPausedForPreview = false;
                if (_bgmSource.clip != null) _bgmSource.UnPause();
            }
            _mainPausedForPreview = false;
            SwitchMainIfReady();
            // 試聴が最初の音だった (本編の曲がまだ鳴っていなかった) ときは、ここから鳴らし始める
            if (_bgmStarted && _bgmSource != null && _bgmSource.clip != null && !_bgmSource.isPlaying && _bgmSource.loop)
            {
                _fade = 0f;
                _bgmSource.volume = 0f;
                _bgmSource.Play();
            }
        }

        private void TryStartPreview()
        {
            if (_previewId == null || _previewPlaying) return;
            if (!_songClips.TryGetValue(_previewId, out var clip) || clip == null) return;
            var t = BgmCatalog.Find(_previewId);
            _previewSource.clip = clip;
            _previewSource.loop = true; // 曲が 30 秒より短ければ頭へ戻って続ける
            _previewSource.time = Mathf.Clamp((float)t.PreviewStart, 0f, Mathf.Max(0f, clip.length - 0.05f));
            _previewSource.volume = Gain(BgmVolume) * MusicLevel;
            _previewSource.Play();
            _previewPlaying = true;
            _previewStartedAt = Time.unscaledTime;
        }

        /// <summary>曲の波形を作る順番に入れる (front なら先頭)。作ってあれば何もしない。</summary>
        private void Want(string id)
            => Want(id, front: false);

        private void Want(string id, bool front)
        {
            if (string.IsNullOrEmpty(id) || _songClips.ContainsKey(id)) return;
            if (_render != null && _render.Track.Key == id) return;
            _renderWanted.Remove(id);
            if (front) _renderWanted.Insert(0, id); else _renderWanted.Add(id);
        }

        /// <summary>毎フレーム: 曲の波形を少しずつ作る。出来たら AudioClip にして、待っていた場所で鳴らす。</summary>
        private void PumpRender()
        {
            if (_render == null)
            {
                // 最初の操作までは曲を作り始めない。起動直後に大きな配列をいくつも取ると、
                // iPhone の Safari でメモリが足りず起動で止まる (Issue #68)。鳴らせるのも操作のあとなので待たせる時間は同じくらい
                if (!_bgmStarted && _previewId == null) return;
                while (_renderWanted.Count > 0 && _songClips.ContainsKey(_renderWanted[0])) _renderWanted.RemoveAt(0);
                if (_renderWanted.Count == 0) return;
                var t = BgmCatalog.FindKey(_renderWanted[0]);
                _renderWanted.RemoveAt(0);
                if (t == null) return;
                _render = BgmSynth.Begin(t);
            }
            if (!_render.StepFor(RenderBudgetMs)) return;
            var done = _render;
            _render = null;
            var data = done.Result;
            var clip = AudioClip.Create("bgm_" + done.Track.Key, data.Length / 2, 2, BgmSynth.Rate, false);
            if (clip == null) return;
            clip.SetData(data, 0);
            Remember(done.Track.Key, clip);
            TryStartPreview();
            SwitchMainIfReady();
        }

        private void Remember(string id, AudioClip clip)
        {
            _songClips[id] = clip;
            _songOrder.Remove(id);
            _songOrder.Add(id);
            for (int i = 0; _songOrder.Count > ClipCacheSize && i < _songOrder.Count; )
            {
                string old = _songOrder[i];
                // 鳴らしている曲・試聴中・今の場面の曲は捨てない
                if (old == _mainId || old == _previewId || old == SceneTrack()) { i++; continue; }
                _songOrder.RemoveAt(i);
                if (_songClips.TryGetValue(old, out var c) && c != null) Destroy(c);
                _songClips.Remove(old);
            }
        }

        /// <summary>今の場面の曲が出来ていて、本編の AudioSource に入っている曲と違えば、入れ替えて頭から流す。</summary>
        private void SwitchMainIfReady()
        {
            if (_bgmSource == null || _previewId != null) return; // 試聴中は入れ替えない (止めたあとで)
            string want = SceneTrack();
            if (want == _mainId && _bgmSource.clip != null) return;
            if (!_songClips.TryGetValue(want, out var clip) || clip == null) { Want(want); return; }
            var t = BgmCatalog.FindKey(want);
            var was = BgmCatalog.FindKey(_mainId);
            // 同じ曲の急ぎ版⇔元の曲の入れ替えは、曲の同じ所から続ける (フェードもしない)
            bool sameSong = t != null && was != null && t.Id == was.Id && t.Key != was.Key && _bgmSource.clip != null && _bgmSource.isPlaying;
            float at = sameSong ? (float)(_bgmSource.time * was.Tempo / t.Tempo) : 0f; // 元の 10 秒目 = 急ぎ版の 8 秒目
            _mainId = want;
            _bgmSource.Stop();
            _bgmSource.clip = clip;
            _bgmSource.loop = t == null || t.Loop;
            if (sameSong)
            {
                _bgmSource.time = Mathf.Clamp(at, 0f, Mathf.Max(0f, clip.length - 0.05f));
                _bgmSource.Play();
            }
            else if (_bgmStarted)
            {
                _fade = 0f;
                _bgmSource.volume = 0f;
                _bgmSource.Play();
            }
        }

        private void StartBgm()
        {
            if (_bgmSource == null) return;
            bool first = !_bgmStarted;
            _bgmStarted = true;
            if (_previewId != null) return;
            if (_bgmSource.clip == null || _mainId != SceneTrack()) { SwitchMainIfReady(); return; }
            if (first || !_bgmSource.isPlaying && _bgmSource.loop)
            {
                _fade = 0f;
                _bgmSource.volume = 0f;
                _bgmSource.Play();
            }
        }

        private void Update()
        {
            // 音量の保存: スライダーを動かし終えて少ししてから1回だけ書き出す (WebGL では書き出しのたびに IndexedDB へ同期するため)
            if (_volumeDirty && Time.unscaledTime - _volumeChangedAt >= VolumeSaveDelay) FlushVolumes();
            PumpRender();
            UpdateBlackholeSound();
            UpdateBlackoutAudio();
            PumpWarp();
            if (_previewId != null)
            {
                if (_previewPlaying && _previewSource != null) _previewSource.volume = Gain(BgmVolume) * MusicLevel;
                if (_previewPlaying && Time.unscaledTime - _previewStartedAt >= BgmCatalog.PreviewSeconds) StopPreview(); // 30 秒で終わり
            }
            if (!_bgmStarted || _bgmSource == null) return;
            // 脱出の曲は1回だけ。鳴り終わったら本編の曲へ
            if (_scene == BgmScene.Escape && _mainId == BgmCatalog.EscapeId && _bgmSource.clip != null && !_bgmSource.isPlaying && _previewId == null)
                SetScene(BgmScene.Game);
            if (_held) { _fade = 0f; _bgmSource.volume = 0f; if (_warpSource != null) _warpSource.volume = 0f; return; }
            if (_fade < 1f) _fade = Math.Min(1f, _fade + Time.unscaledDeltaTime / BgmFadeInSeconds);
            float baseVol = Gain(BgmVolume) * MusicLevel * _fade * _outageDuck; // 停電のあいだはふだんの BGM を消す (Issue #237)
            _bgmSource.volume = baseVol;
            if (_warpActive) ApplyWarp(baseVol);
        }

        /// <summary>変えた音量をまだ書き出していなければ書き出す (アプリの中断・終了のときも)。</summary>
        public void FlushVolumes()
        {
            if (!_volumeDirty) return;
            _volumeDirty = false;
            PlayerPrefs.Save();
        }

        // 裏にしたら音を止める: WebGL はページが隠れたとき (visibilitychange) に音の出口ごと止める (WindowSize.jslib の WakuseiSetPageMute)。
        // キャンバスの外を押しただけで止まらないよう、WebGL ではフォーカスでは止めない
#if UNITY_WEBGL && !UNITY_EDITOR
        private void OnApplicationPause(bool paused) { if (paused) FlushVolumes(); }
        private void OnApplicationFocus(bool focused) { if (!focused) FlushVolumes(); }
#else
        private void OnApplicationPause(bool paused) { if (paused) FlushVolumes(); _away = paused; ApplyListener(); }
        private void OnApplicationFocus(bool focused) { if (!focused) FlushVolumes(); _away = !focused; ApplyListener(); }
#endif
        private void OnApplicationQuit() => FlushVolumes();
        private void OnDisable() => BgmWarpEnd();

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
            if (_bgmSource != null && _bgmStarted) _bgmSource.volume = Gain(BgmVolume) * MusicLevel * _fade;
            if (_previewSource != null && _previewPlaying) _previewSource.volume = Gain(BgmVolume) * MusicLevel; // 試聴中もすぐ効く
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
