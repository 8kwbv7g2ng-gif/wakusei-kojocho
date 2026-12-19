"""宇宙クジラ (whale) 用の BGM の試作 (Issue #262)。

2 曲を作る。make_bgm_planetsong.py の部品 (add・bell・pluck・thump・rise・reverb) をそのまま使う。
  whale_omen.wav ... 前兆の曲 (6 秒 + 余韻 1.2 秒、ループなし)。ふだんの曲から切り替わって鳴り始める。
  whale_main.wav ... 来た〜効いている間の曲 (16.0 秒 = 来た 1 小節 3.2 秒 + ループ 4 小節 12.8 秒)。
                     ループ点は 3.2 秒 → 16.0 秒 (16.0 秒に来たら 3.2 秒に戻る)。

曲の作りの狙い (宇宙クジラ = 深い宇宙をゆっくり泳ぐ大きな生き物。泡をタップして Cr をもらう):
  - 声: クジラの呼び声。音程がゆっくり滑り上がって降りる、低くて長い一声 (基音 + 倍音 + ゆらぎ)。人の声は使わない
        (惑星の歌＝人の声の合唱 と聞き分けるため)
  - 音階: A のマイナーペンタトニック (A C D E G)。濁らず、さびしさと広さが出る
  - 泡: 短い「ぽ」(高い音が一瞬だけ滑り上がる)。ペンタトニックの音。画面の光の泡が昇る時刻と同じ
  - 前兆: ドラムなし。遠くのクジラが 4 回呼ぶ (だんだん近く・高く・短く)。画面のひし形の輪が出る時刻と同じ。
          4.4 秒から空気の雑音がせり上がり、5.4 秒に低い一打が 2 回
  - 来た (0.00・0.55・1.10 秒): 画面のひし形の輪 3 つに合わせた昇る光の音 + 低い一打。0.3 秒から 2.6 秒かけてクジラが呼ぶ (画面でクジラが入ってくる)
  - 本編: テンポ 75、1 小節 3.2 秒。Am9 → Fmaj7 → C(add9) → Em7 の 4 小節がループ。ゆっくりした持続音の上で
          クジラが 5 回呼び、泡の「ぽ」が散る

時刻の一覧 (画面と同じ式。Tools/design-mock-event-fx/index.html の WH と揃える):
  前兆の呼び声 1.2 / 3.0 / 4.4 / 5.4 秒 (= 画面の輪の時刻)、前兆の泡 8 つ、来た 6.0 秒 (本編の 0 秒)
  来た: 輪 0.00 / 0.55 / 1.10 秒、呼び声 0.3 秒、泡 4 つ (1.9 / 2.2 / 2.5 / 2.8 秒)
  ループ: 呼び声は 0.0 / 3.6 / 6.4 / 10.0 / 11.4 秒 (ループの頭から。画面の輪と同じ)、泡 12 つ

使い方: python3 make_bgm_whale.py [--check]  → このフォルダに wav を書く。
ゲームやモックには ogg にして使う:
  ffmpeg -i whale_omen.wav -c:a libvorbis -q:a 2 whale_omen.ogg
  ffmpeg -i whale_main.wav -c:a libvorbis -q:a 2 whale_main.ogg
"""
import numpy as np, os, sys
from make_bgm_planetsong import (SR, add, env_ar, freq, bell, pluck, thump, rise, reverb,
                                 write_wav, band_power)

OUT = os.path.dirname(os.path.abspath(__file__))
BAR = 3.2
OMEN_SEC, OMEN_TAIL = 6.0, 1.2
INTRO_SEC, LOOP_SEC = BAR, BAR * 4
LOOP_BARS = 4

# 前兆の呼び声 (開始, 音程の曲線 [(0〜1, MIDI)], 長さ)。画面のひし形の輪と同じ時刻
OM_CALLS = [(1.2, [(0, 57), (1, 64)], 1.6), (3.0, [(0, 59), (1, 66)], 1.5),
            (4.4, [(0, 62), (1, 69)], 1.3), (5.4, [(0, 64), (1, 72)], 0.9)]
OM_PLIPS = [(2.6, 88), (3.5, 84), (4.1, 86), (4.7, 88), (5.0, 84), (5.3, 81), (5.6, 88), (5.8, 91)]
ARRIVE = [0.0, 0.55, 1.10]
ARR_CALL = (0.3, [(0, 45), (0.55, 57), (1, 52)], 2.6)
ARR_PLIPS = [(1.9, 81), (2.2, 84), (2.5, 88), (2.8, 91)]
# ループ内の呼び声 (ループの頭からの時刻, 曲線, 長さ)
LOOP_CALLS = [(0.0, [(0, 52), (0.5, 64), (1, 57)], 2.8), (3.6, [(0, 57), (0.45, 69), (1, 62)], 1.8),
              (6.4, [(0, 50), (0.5, 62), (1, 55)], 2.8), (10.0, [(0, 55), (0.4, 67), (1, 59)], 1.4),
              (11.4, [(0, 59), (0.5, 64), (1, 52)], 1.2)]
LOOP_PLIPS = [(0.9, 81), (1.5, 84), (2.1, 88), (2.5, 86), (4.3, 79), (4.8, 84), (5.4, 86),
              (7.0, 81), (7.5, 84), (8.4, 88), (10.6, 86), (11.4, 81)]
# 小節ごとの和音 (低い根音, 持続音)
CHORDS = [(45, [57, 60, 64, 71]), (41, [53, 57, 60, 64]), (48, [55, 60, 64, 74]), (40, [52, 55, 59, 62])]


def whale_call(curve, dur, far=0.0, seed=0):
    """クジラの呼び声。音程が曲線どおりにゆっくり動く。基音 + 倍音 + ゆるいゆらぎ。far=1 で遠く (高域を丸める)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    u = t / dur
    xs = [p[0] for p in curve]
    ms = [p[1] for p in curve]
    midi = np.interp(u, xs, ms)
    out = np.zeros(n)
    for v, cents in enumerate((-8.0, 8.0)):
        f = freq(midi) * 2 ** (cents / 1200)
        vib = 1 + 0.005 * np.sin(2 * np.pi * (3.8 + 0.5 * v) * t + seed + v) * np.minimum(1, t / 0.4)
        ph = 2 * np.pi * np.cumsum(f * vib) / SR
        for k, h in enumerate((1.0, 0.55, 0.30, 0.16, 0.08), start=1):
            h *= np.exp(-far * 0.9 * (k - 1))
            out += h * np.sin(k * ph + v)
    out *= env_ar(n, 0.35 + 0.2 * far, 0.55 + 0.25 * far)
    return out / 4.0


def plip(m, dur=0.22):
    """光の泡の「ぽ」。高い音が一瞬だけ滑り上がる。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m) * (0.82 + 0.18 * np.minimum(1, t / 0.05))
    ph = 2 * np.pi * np.cumsum(f) / SR
    return (np.sin(ph) + 0.2 * np.sin(2 * ph)) * np.minimum(1, t / 0.003) * np.exp(-t * 16)


def pad_note(m, dur, seed=0):
    """ゆっくり立ち上がる持続音 (やわらかい)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for v, cents in enumerate((-6.0, 0.0, 6.0)):
        f0 = freq(m) * 2 ** (cents / 1200)
        out += np.sin(2 * np.pi * f0 * t + v + seed) + 0.25 * np.sin(4 * np.pi * f0 * t + seed)
    trem = 1 + 0.06 * np.sin(2 * np.pi * 0.25 * t + seed)
    return out * trem * env_ar(n, 1.0, 1.1) / 4.0


def omen_track():
    total = OMEN_SEC + OMEN_TAIL
    buf = np.zeros((int(total * SR), 2))
    t = np.arange(len(buf)) / SR
    rng = np.random.default_rng(2621)
    tailfade = np.where(t > OMEN_SEC, np.clip(1 - (t - OMEN_SEC) / OMEN_TAIL, 0, 1), 1)
    # 深い持続音 (A と E)。だんだん大きくなる
    for k, (m, t0) in enumerate([(57, 0.0), (64, 1.0)]):
        add(buf, t0, pad_note(m, OMEN_SEC - t0 + OMEN_TAIL, k), 0.20 + 0.04 * k, pan=(-0.3, 0.3)[k])
    # 遠くのクジラの呼び声 4 回。後ろほど近く・大きく・短い
    for k, (t0, curve, d) in enumerate(OM_CALLS):
        add(buf, t0, whale_call(curve, d, far=1.0 - 0.25 * k, seed=k), 0.34 + 0.12 * k, pan=(-0.4, 0.3, -0.2, 0.0)[k])
        add(buf, t0, bell(93, 1.8, decay=4.0), 0.03 + 0.012 * k, pan=0.3 if k % 2 else -0.3)   # 輪の「ちん」
    # 泡の「ぽ」(だんだん増える)
    for k, (t0, m) in enumerate(OM_PLIPS):
        add(buf, t0, plip(m), 0.05 + 0.006 * k, pan=(-0.5, 0.4, -0.3, 0.5, -0.4, 0.3, -0.2, 0.2)[k])
    # 4.4 秒から空気の雑音がせり上がる。5.4 秒に低い一打 2 回
    n = np.diff(np.concatenate([[0], rng.standard_normal(len(t))]))
    air = n * np.clip((t - 4.4) / 1.5, 0, 1) ** 2 * 0.04
    buf[:, 0] += air * tailfade
    buf[:, 1] += np.roll(air, 41) * tailfade
    add(buf, 5.4, thump(45, 0.8), 0.30)
    add(buf, 5.75, thump(45, 0.8), 0.36)
    buf *= tailfade[:, None]
    buf = reverb(buf, 2.4, 0.34, seed=262)
    buf *= tailfade[:, None]
    return buf / np.max(np.abs(buf)) * 0.46


def add_bar(buf, base, bar):
    root, pad = CHORDS[bar]
    for k, m in enumerate(pad):
        add(buf, base - 0.2, pad_note(m, BAR + 1.2, bar * 5 + k), 0.16, pan=(-0.5, 0.5, -0.25, 0.25)[k])
    add(buf, base, pluck(root + 12, 1.6, 3.0), 0.08, pan=0.0)


def main_track():
    n_stream = int((INTRO_SEC + LOOP_SEC * 3 + 3.0) * SR)
    buf = np.zeros((n_stream, 2))
    # ---- 来た (1 小節): ひし形の輪 3 つに合わせた昇る光 + 低い一打 + 大きな呼び声 + 持続音 + 泡の昇り ----
    for k, t0 in enumerate(ARRIVE):
        add(buf, t0, rise(57 + 3 * k, 93 + 3 * k, 1.2 - 0.15 * k, decay=3.2), 0.14 - 0.03 * k, pan=(-0.3, 0.3, 0.0)[k])
        add(buf, t0, thump(45 + 2 * k, 0.9), 0.32 - 0.07 * k)
    t0, curve, d = ARR_CALL
    add(buf, t0, whale_call(curve, d, far=0.0, seed=3), 0.52, pan=-0.1)
    for k, m in enumerate([57, 64, 69, 72]):
        add(buf, 0.0, pad_note(m, INTRO_SEC + 1.0, 40 + k) * np.exp(-np.arange(int((INTRO_SEC + 1.0) * SR)) / SR * 0.3),
            0.22, pan=(-0.4, 0.4, -0.2, 0.2)[k])
    for k, (t1, m) in enumerate(ARR_PLIPS):
        add(buf, t1, plip(m), 0.10, pan=(-0.4, 0.4, -0.2, 0.2)[k])
        add(buf, t1, bell(m + 12, 1.6, decay=3.4), 0.04, pan=(0.3, -0.3, 0.2, -0.2)[k])
    # ---- ループ (4 小節 × 3 コピー。2 コピー目を取り出す) ----
    for c in range(3):
        base = INTRO_SEC + c * LOOP_SEC
        for b in range(LOOP_BARS):
            add_bar(buf, base + b * BAR, b)
        for i, (t1, curve, d) in enumerate(LOOP_CALLS):
            add(buf, base + t1, whale_call(curve, d, far=0.0, seed=i * 2), 0.42 - 0.04 * (i % 2),
                pan=(-0.2, 0.25, -0.15, 0.2, 0.0)[i])
            if i in (0, 2):
                add(buf, base + t1, thump(45 if i == 0 else 41, 0.9), 0.20)
        for k, (t1, m) in enumerate(LOOP_PLIPS):
            add(buf, base + t1, plip(m), 0.085, pan=(-0.5, 0.4, -0.3, 0.5, -0.4, 0.3)[k % 6])
            add(buf, base + t1, bell(m + 12, 1.6, decay=3.6), 0.035, pan=(0.3, -0.3)[k % 2])
    buf = reverb(buf, 2.8, 0.40, seed=2621)
    intro = buf[:int(INTRO_SEC * SR)]
    s0 = int((INTRO_SEC + LOOP_SEC) * SR)
    loop = buf[s0:s0 + int(LOOP_SEC * SR)]
    loop_next = buf[s0 + int(LOOP_SEC * SR):s0 + 2 * int(LOOP_SEC * SR)]
    out = np.concatenate([intro, loop])
    out = out / np.max(np.abs(out)) * 0.78
    ramp = np.minimum(1, np.arange(len(out)) / (0.004 * SR))
    out *= ramp[:, None]
    scale = 0.78 / np.max(np.abs(np.concatenate([intro, loop])))
    return out, loop * scale, loop_next * scale


if __name__ == '__main__':
    omen = omen_track()
    main, loop, loop_next = main_track()
    write_wav(os.path.join(OUT, 'whale_omen.wav'), omen)
    write_wav(os.path.join(OUT, 'whale_main.wav'), main)
    print('omen %.2f 秒 / main %.2f 秒' % (len(omen) / SR, len(main) / SR))
    if '--check' in sys.argv:
        print('最大: omen %.3f main %.3f' % (np.max(np.abs(omen)), np.max(np.abs(main))))
        print('先頭: omen %.5f main %.5f / 末尾: omen %.5f main %.5f' % (abs(omen[0, 0]), abs(main[0, 0]), abs(omen[-1, 0]), abs(main[-1, 0])))
        print('音域 (200Hz以下・200〜2kHz・2kHz以上) omen %s main %s' % (
            ['%.0f%%' % (100 * p) for p in band_power(omen)], ['%.0f%%' % (100 * p) for p in band_power(main)]))
        d = np.max(np.abs(loop[:4000] - loop_next[:4000]))
        print('ループ継ぎ目: 2 コピー目の頭と 3 コピー目の頭の最大差 %.6f' % d)
        j = abs(main[-1, 0] - main[int(INTRO_SEC * SR), 0])
        print('ループ継ぎ目の段差: 末尾と 3.2 秒の差 %.5f (前後の 1 サンプルの動き %.5f)' % (j, abs(main[-1, 0] - main[-2, 0])))
        r = lambda a, b: np.sqrt(np.mean(main[int(a * SR):int(b * SR)] ** 2))
        print('音量 (実効値): 来た 0〜2 秒 %.3f / 3.2〜6 秒 %.3f / 12〜16 秒 %.3f' % (r(0, 2), r(3.2, 6), r(12, 16)))
        ro = lambda a, b: np.sqrt(np.mean(omen[int(a * SR):int(b * SR)] ** 2))
        print('前兆の音量 (実効値): 0〜2 秒 %.3f / 2〜4 秒 %.3f / 4〜6 秒 %.3f' % (ro(0, 2), ro(2, 4), ro(4, 6)))
