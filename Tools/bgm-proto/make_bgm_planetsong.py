"""惑星の歌 (song) 用の BGM の試作 (Issue #264)。

2 曲を作る。make_bgm_meteor.py と同じ作り方 (numpy だけで波形を作る。リバーブは scipy の FFT たたみこみ)。
  planetsong_omen.wav ... 前兆の曲 (6 秒 + 余韻 1.2 秒、ループなし)。ふだんの曲から切り替わって鳴り始める。
  planetsong_main.wav ... 来た〜効いている間の曲 (16.0 秒 = 来た 1 小節 3.2 秒 + ループ 4 小節 12.8 秒)。
                          ループ点は 3.2 秒 → 16.0 秒 (16.0 秒に来たら 3.2 秒に戻る。継ぎ目の段差なし)。

曲の作りの狙い (惑星の歌 = 惑星が歌っている。良いことが起きる＝次のスキルショップが全部レア):
  - 声: 言葉のない「あー」「うー」の合唱 (母音のフォルマントを足し合わせた声。ゆらぎ・厚み入り)。惑星が口ずさむ感じ
  - 音階: D のペンタトニック (D E F# A B)。半音がなく、どこを鳴らしても濁らない。子守歌のようにやさしい
  - 前兆: ドラムなし。遠くで口ずさむ「うー」が旋律の頭 (D5 F#5 A5 B5) を切れ切れに歌い、間をつめて鳴る心臓のような低い一打 (脈) が
          5 回。画面の山形の波と同じ時刻。4.4 秒から明るい空気の雑音がせり上がる
  - 来た (0.00・0.45・0.90 秒): 画面の山形の波 3 本に合わせた、下から上へ昇る光の音 + 合唱の和音 + 低い一打
  - 本編: テンポ 75、1 小節 3.2 秒。D(add9) → Bm7 → G(maj7) → Asus4 の 4 小節がループ。
          合唱が旋律を歌い、ガラスの音が重なる。ゆるいハープのアルペジオ。各小節の頭に低い一打 (画面の山形の波と同じ)。
          旋律は小節ごとに 12 音で、画面の下から昇る金の粒と同じ時刻 (下の MELODY)

時刻の一覧 (画面と同じ式。Tools/design-mock-event-fx/index.html の SONG と揃える):
  前兆の脈 2.0 / 3.4 / 4.4 / 5.1 / 5.6 秒、前兆の旋律 1.2 / 2.6 / 3.8 / 4.9 秒、来た 6.0 秒 (本編の 0 秒)
  来た: 山形の波 0.00 / 0.45 / 0.90 秒、ループ: 山形の波は 3.2 秒ごと (3.2・6.4・9.6・12.8…。ループの頭と同じ)

使い方: python3 make_bgm_planetsong.py  → このフォルダに wav を書く (--check で数値の確認も出す)。
ゲームやモックには ogg にして使う:
  ffmpeg -i planetsong_omen.wav -c:a libvorbis -q:a 2 planetsong_omen.ogg
  ffmpeg -i planetsong_main.wav -c:a libvorbis -q:a 2 planetsong_main.ogg
"""
import numpy as np, wave, os, sys
from scipy.signal import fftconvolve

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
BPM = 75
BEAT = 60 / BPM          # 0.8 秒
BAR = BEAT * 4           # 3.2 秒
OMEN_SEC = 6.0
OMEN_TAIL = 1.2          # 前兆の余韻 (本編の頭に重ねる)
INTRO_SEC = BAR          # 来た 1 小節 (1 回だけ)
LOOP_BARS = 4
LOOP_SEC = BAR * LOOP_BARS   # 12.8 秒
MAIN_SEC = INTRO_SEC + LOOP_SEC  # 16.0 秒
OM_PULSES = [2.0, 3.4, 4.4, 5.1, 5.6]                  # 前兆の脈 (画面の山形の波と同じ時刻)
OM_NOTES = [(1.2, 74), (2.6, 78), (3.8, 81), (4.9, 83)]   # 前兆の旋律 (時刻, MIDI)
ARRIVE = [0.0, 0.45, 0.90]                              # 来たときの山形の波 3 本
# 本編の旋律 (ループ内の時刻, MIDI, 長さ)。D5=74 F#5=78 A5=81 B5=83 E5=76 D6=86
MELODY = [
    (0.0, 74, 0.8), (0.8, 78, 0.8), (1.6, 81, 1.4),
    (3.2, 83, 0.8), (4.0, 81, 0.8), (4.8, 78, 1.4),
    (6.4, 76, 0.8), (7.2, 78, 0.8), (8.0, 81, 0.8), (8.8, 83, 0.8),
    (9.6, 86, 1.4), (11.2, 81, 1.4),
]
# 小節ごとの和音 (低い根音, 合唱の音, アルペジオの音)
CHORDS = [
    (38, [50, 57, 64, 66], [62, 69, 74, 76, 78, 76, 74, 69]),   # D(add9)
    (35, [54, 57, 62, 66], [59, 66, 69, 74, 78, 74, 69, 66]),   # Bm7
    (43, [50, 59, 62, 66], [55, 62, 67, 71, 74, 78, 74, 71]),   # Gmaj7
    (45, [52, 57, 62, 64], [57, 64, 69, 74, 76, 74, 69, 64]),   # Asus4
]
VOWEL = {      # 母音のフォルマント (中心 Hz, 幅 Hz, 強さ)
    'a': [(800, 90, 1.0), (1150, 100, 0.5), (2900, 140, 0.14)],
    'o': [(450, 70, 1.0), (800, 90, 0.4), (2830, 120, 0.08)],
    'u': [(325, 60, 1.0), (700, 80, 0.28), (2700, 120, 0.04)],
}


def freq(m):
    return 440 * 2 ** ((m - 69) / 12)


def add(buf, start, sig, gain=1.0, pan=0.0):
    i = int(round(start * SR))
    n = min(len(sig), len(buf) - i)
    if n <= 0 or i < 0:
        return
    l = np.sqrt((1 - pan) / 2) * np.sqrt(2)
    r = np.sqrt((1 + pan) / 2) * np.sqrt(2)
    buf[i:i + n, 0] += sig[:n] * gain * l
    buf[i:i + n, 1] += sig[:n] * gain * r


def env_ar(n, attack, release):
    t = np.arange(n) / SR
    dur = n / SR
    e = np.minimum(1, t / max(attack, 1e-4))
    e *= np.where(t > dur - release, np.maximum(0, (dur - t) / max(release, 1e-4)), 1)
    return e


def voice(m, dur, vowel='a', attack=0.25, release=0.5, vib=0.004, seed=0):
    """合唱の声。基音の整数倍の音に、母音のフォルマントの山を掛けて足し合わせる。3 人ぶん少しずらして重ねる (厚み)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    fm = VOWEL[vowel]
    for v, cents in enumerate((-9.0, 0.0, 9.0)):
        f0 = freq(m) * 2 ** (cents / 1200)
        vibr = 1 + vib * np.sin(2 * np.pi * (5.0 + 0.4 * v) * t + seed * 1.7 + v * 2.1) * np.minimum(1, t / 0.5)
        ph = 2 * np.pi * np.cumsum(f0 * vibr) / SR
        kmax = int(min(4200, SR / 2 - 200) // f0)
        for k in range(1, kmax + 1):
            fk = k * f0
            a = sum(g * np.exp(-0.5 * ((fk - F) / B) ** 2) for F, B, g in fm) + 0.02
            a /= k ** 0.5
            if a < 0.004:
                continue
            out += a * np.sin(k * ph + v * 0.9)
    out *= env_ar(n, attack, release)
    return out / 6.0


def pluck(m, dur, decay=7.0):
    """ハープ・ガラスの撥弦。やわらかく短い。"""
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + 0.30 * np.sin(2 * ph) * np.exp(-t * 9) + 0.08 * np.sin(3 * ph) * np.exp(-t * 14)
    return s * np.minimum(1, t / 0.004) * np.exp(-t * decay)


def bell(m, dur, decay=3.2):
    """ガラスのベル。非整数倍音を少し。"""
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + 0.30 * np.sin(2.76 * ph) * np.exp(-t * 6) + 0.10 * np.sin(5.4 * ph) * np.exp(-t * 12)
    return s * np.minimum(1, t / 0.003) * np.exp(-t * decay)


def thump(m, dur=0.7):
    """惑星の脈 (心臓のような低い一打)。音程が少し下がる丸い音。低音は控えめ (スマホのスピーカー向け)。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m) * (1 + 0.5 * np.exp(-t * 18))
    ph = 2 * np.pi * np.cumsum(f) / SR
    return (np.sin(ph) + 0.25 * np.sin(2 * ph)) * np.minimum(1, t / 0.006) * np.exp(-t * 6.5)


def rise(m_from, m_to, dur, decay=3.5, partial=0.3):
    """昇る光の音: 低い所から上へ滑り上がる (ピッチが指数的に上がる)。画面の山形の波が上へ広がるのと同じ向き。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m_from) * (freq(m_to) / freq(m_from)) ** (t / dur)
    ph = 2 * np.pi * np.cumsum(f) / SR
    s = np.sin(ph) + partial * np.sin(2 * ph)
    return s * np.minimum(1, t / 0.01) * np.exp(-t * decay)


def reverb(buf, sec=2.2, wet=0.38, seed=264):
    """空気の広がり。減衰する雑音を逆の左右で作り、たたみこむ (高い音ほど早く消える)。"""
    rng = np.random.default_rng(seed)
    n = int(sec * SR)
    t = np.arange(n) / SR
    out = buf * (1 - wet * 0.35)
    for ch in range(2):
        ir = rng.standard_normal(n) * np.exp(-t * 3.0)
        k = 1
        lp = np.cumsum(ir) / np.arange(1, n + 1)  # ゆるい低域通過 (高域を丸める)
        ir = 0.6 * ir * np.exp(-t * 2.5) + 0.4 * (ir - lp * 0.0)
        ir = np.convolve(ir, np.ones(5) / 5, mode='same')
        ir[0] = 0
        ir /= np.sqrt(np.sum(ir ** 2))
        wetc = fftconvolve(buf[:, ch], ir)[:len(buf)]
        out[:, ch] += wetc * wet
    return out


# ---------- 前兆の曲 ----------
def omen_track():
    total = OMEN_SEC + OMEN_TAIL
    buf = np.zeros((int(total * SR), 2))
    t = np.arange(len(buf)) / SR
    rng = np.random.default_rng(2641)
    tailfade = np.where(t > OMEN_SEC, np.clip(1 - (t - OMEN_SEC) / OMEN_TAIL, 0, 1), 1)
    # 遠くの合唱の持続音 (うー)。D の和音が下から 1 音ずつ重なって、だんだん大きくなる
    for k, (m, t0) in enumerate([(50, 0.4), (57, 1.2), (66, 2.4), (62, 3.6)]):
        v = voice(m, OMEN_SEC - t0 + OMEN_TAIL, 'u', attack=1.6, release=OMEN_TAIL, seed=k)
        add(buf, t0, v, 0.20 + 0.03 * k, pan=(-0.4, 0.4, -0.2, 0.2)[k])
    # 切れ切れに口ずさむ旋律の頭 (D5 F#5 A5 B5)。だんだん近づいて、はっきりする
    for k, (t0, m) in enumerate(OM_NOTES):
        d = 1.5 if k < 3 else 1.0
        v = voice(m, d + 0.4, 'u' if k < 2 else 'o', attack=0.35 - 0.05 * k, release=0.6, seed=10 + k)
        add(buf, t0, v, 0.30 + 0.07 * k, pan=(0.25, -0.25, 0.2, -0.15)[k])
        add(buf, t0, bell(m + 12, 2.0, decay=3.6), 0.05 + 0.02 * k, pan=(0.3, -0.3, 0.3, -0.2)[k])
    # 惑星の脈 (5 回。間がつまる)。画面の山形の波と同じ時刻
    for k, t0 in enumerate(OM_PULSES):
        add(buf, t0, thump(50 if k < 3 else 52, 0.7), 0.22 + 0.06 * k)
        add(buf, t0, bell(86, 1.6, decay=4.5), 0.04 + 0.015 * k, pan=0.25 if k % 2 else -0.25)
    # 4.4 秒から明るい空気の雑音がせり上がる (前兆の盛り上がり)
    n = np.diff(np.concatenate([[0], rng.standard_normal(len(t))]))
    air = n * np.clip((t - 4.4) / 1.5, 0, 1) ** 2 * 0.045
    buf[:, 0] += air * tailfade
    buf[:, 1] += np.roll(air, 37) * tailfade
    # 5.4 秒から D の和音 (ガラス) が下から上がる
    for k, (m, t0) in enumerate([(62, 5.2), (69, 5.35), (74, 5.5), (78, 5.65), (81, 5.8)]):
        add(buf, t0, bell(m, 1.8, decay=3.0), 0.08, pan=(-0.3, 0.3, -0.2, 0.2, 0.0)[k])
    buf *= tailfade[:, None]
    buf = reverb(buf, 2.0, 0.30)
    buf *= tailfade[:, None]
    return buf / np.max(np.abs(buf)) * 0.46


# ---------- 本編の曲 ----------
def add_bar(buf, base, bar, gain=1.0):
    """1 小節ぶん (和音の合唱・低い一打・アルペジオ) を base 秒に足す。"""
    root, pad, arp = CHORDS[bar]
    # 低い一打 (小節の頭)。画面の山形の波と同じ
    add(buf, base, thump(root + 12, 0.8), 0.24 * gain)
    # 合唱の持続音 (あー / うー)。小節をまたいでやさしくつなぐ
    for k, m in enumerate(pad):
        v = voice(m, BAR + 0.7, 'o' if k % 2 == 0 else 'u', attack=0.5, release=0.9, seed=bar * 5 + k)
        add(buf, base - 0.1, v, 0.22 * gain, pan=(-0.5, 0.5, -0.25, 0.25)[k])
    # ゆるいハープのアルペジオ (8 分音符。左右へ)
    for k, m in enumerate(arp):
        add(buf, base + k * BEAT / 2, pluck(m, 1.1, 6.5), 0.075 * gain, pan=0.5 if k % 2 else -0.5)


def add_melody(buf, base):
    for (t0, m, d) in MELODY:
        v = voice(m, d + 0.5, 'a', attack=0.18, release=0.45, vib=0.006, seed=int(t0 * 10))
        add(buf, base + t0, v, 0.34, pan=0.0)
        add(buf, base + t0, bell(m + 12, 1.8, decay=3.4), 0.045, pan=0.35 if int(t0 / 0.8) % 2 else -0.35)
        add(buf, base + t0, pluck(m, 0.9, 6.0), 0.07, pan=-0.2)


def main_track():
    n_stream = int((INTRO_SEC + LOOP_SEC * 3 + 3.0) * SR)
    buf = np.zeros((n_stream, 2))
    # ---- 来た (1 小節): 山形の波 3 本に合わせた昇る光 + 合唱の和音 + 低い一打 + ハープの昇り ----
    for k, t0 in enumerate(ARRIVE):
        add(buf, t0, rise(62 + 3 * k, 98 + 3 * k, 1.3 - 0.15 * k, decay=3.2), 0.16 - 0.03 * k, pan=(-0.3, 0.3, 0.0)[k])
        add(buf, t0, rise(62 + 3 * k + 0.15, 98 + 3 * k + 0.15, 1.3 - 0.15 * k, decay=3.2), 0.07, pan=(0.3, -0.3, 0.0)[k])
        add(buf, t0, thump(50 + 2 * k, 0.9), 0.34 - 0.08 * k)
    for k, m in enumerate([50, 57, 62, 66, 69]):
        v = voice(m, INTRO_SEC + 0.3, 'a' if k % 2 == 0 else 'o', attack=0.05, release=0.30, seed=70 + k)
        add(buf, 0.0, v * np.exp(-np.arange(len(v)) / SR * 0.55), 0.30, pan=(-0.5, 0.5, -0.25, 0.25, 0.0)[k])
    for k, m in enumerate([74, 78, 81, 86, 88]):
        add(buf, 0.0 + k * 0.03, bell(m, 2.4, decay=2.6), 0.06, pan=(-0.4, 0.4, -0.2, 0.2, 0.0)[k])
    for k, m in enumerate([62, 69, 74, 78, 81, 86, 81, 78]):         # 昇るハープ (1.2 秒から)
        add(buf, 1.2 + k * 0.22, pluck(m, 1.1, 6.0), 0.08, pan=0.5 if k % 2 else -0.5)
    # ---- ループ (4 小節 × 3 コピー。2 コピー目を取り出す = 前のコピーの余韻が頭にかかる) ----
    for c in range(3):
        base = INTRO_SEC + c * LOOP_SEC
        for b in range(LOOP_BARS):
            add_bar(buf, base + b * BAR, b)
        add_melody(buf, base)
    buf = reverb(buf, 2.2, 0.38)
    intro = buf[:int(INTRO_SEC * SR)]
    s0 = int((INTRO_SEC + LOOP_SEC) * SR)
    loop = buf[s0:s0 + int(LOOP_SEC * SR)]
    loop_next = buf[s0 + int(LOOP_SEC * SR):s0 + 2 * int(LOOP_SEC * SR)]   # 継ぎ目の確認用 (3 コピー目)
    out = np.concatenate([intro, loop])
    # 来た瞬間がいちばん大きく、そのあと本編。最大 0.78
    out = out / np.max(np.abs(out)) * 0.78
    # 頭の無音を 4 ms の立ち上がりにして、プチ音を防ぐ。末尾 (= ループの継ぎ目) はそのまま (続きの音につながる)
    ramp = np.minimum(1, np.arange(len(out)) / (0.004 * SR))
    out *= ramp[:, None]
    scale = 0.78 / np.max(np.abs(np.concatenate([intro, loop])))
    return out, loop * scale, loop_next * scale


def write_wav(path, buf):
    d = (np.clip(buf, -1, 1) * 32767).astype('<i2')
    with wave.open(path, 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(d.tobytes())


def band_power(x):
    m = x.mean(axis=1)
    sp = np.abs(np.fft.rfft(m)) ** 2
    fr = np.fft.rfftfreq(len(m), 1 / SR)
    tot = sp.sum()
    return [sp[(fr >= a) & (fr < b)].sum() / tot for a, b in ((0, 200), (200, 2000), (2000, 30000))]


if __name__ == '__main__':
    omen = omen_track()
    main, loop, loop_next = main_track()
    write_wav(os.path.join(OUT, 'planetsong_omen.wav'), omen)
    write_wav(os.path.join(OUT, 'planetsong_main.wav'), main)
    print('omen %.2f 秒 / main %.2f 秒' % (len(omen) / SR, len(main) / SR))
    if '--check' in sys.argv:
        print('最大: omen %.3f main %.3f' % (np.max(np.abs(omen)), np.max(np.abs(main))))
        print('先頭: omen %.5f main %.5f / 末尾: omen %.5f main %.5f' % (abs(omen[0, 0]), abs(main[0, 0]), abs(omen[-1, 0]), abs(main[-1, 0])))
        print('音域 (200Hz以下・200〜2kHz・2kHz以上) omen %s main %s' % (
            ['%.0f%%' % (100 * p) for p in band_power(omen)], ['%.0f%%' % (100 * p) for p in band_power(main)]))
        # ループの継ぎ目: 2 コピー目の終わりの続き (= 3 コピー目の頭) が、ループの頭と同じか
        d = np.max(np.abs(loop[:4000] - loop_next[:4000]))
        print('ループ継ぎ目: 2 コピー目の頭と 3 コピー目の頭の最大差 %.6f (0 に近いほど、つながっている)' % d)
        j = abs(main[-1, 0] - main[int(INTRO_SEC * SR), 0])
        print('ループ継ぎ目の段差: 末尾と 3.2 秒の差 %.5f (前後の 1 サンプルの動き %.5f)' % (j, abs(main[-1, 0] - main[-2, 0])))
        r = lambda a, b: np.sqrt(np.mean(main[int(a * SR):int(b * SR)] ** 2))
        print('音量 (実効値): 来た 0〜2 秒 %.3f / 3.2〜6 秒 %.3f / 12〜16 秒 %.3f' % (r(0, 2), r(3.2, 6), r(12, 16)))
        ro = lambda a, b: np.sqrt(np.mean(omen[int(a * SR):int(b * SR)] ** 2))
        print('前兆の音量 (実効値): 0〜2 秒 %.3f / 2〜4 秒 %.3f / 4〜6 秒 %.3f' % (ro(0, 2), ro(2, 4), ro(4, 6)))
