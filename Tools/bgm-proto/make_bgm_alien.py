"""怪しい宇宙人 (shady) 用の BGM の試作 (Issue #270)。

2 曲を作る。make_bgm_planetsong.py と同じ作り方 (numpy だけで波形を作る。リバーブは scipy の FFT たたみこみ)。
  alien_omen.wav ... 前兆の曲 (3.333 秒 = 1 小節 + 余韻 1.0 秒、ループなし)。ふだんの曲から切り替わって鳴り始める。
  alien_main.wav ... 来た〜待っている〜店〜去るまでの曲 (30.0 秒 = 来た 1 小節 3.333 秒 + ループ 8 小節 26.667 秒)。
                     ループ点は 3.333 秒 → 30.0 秒 (30.0 秒に来たら 3.333 秒に戻る。継ぎ目の段差なし)。

曲の作りの狙い (怪しい宇宙人 = 「いい話があるんだが…」とささやく、うさんくさい行商):
  - テンポ 72 (1 拍 0.8333 秒・1 小節 3.333 秒)。調は A のフリジア (A と B♭ の半音) + 和声的短音階 (G♯)。
    和音は Am | B♭ | Am | B♭ | Dm | B♭ | E | E (8 小節)。B♭ の和音のとき A の音が半音でぶつかる = 落ち着かない
  - 低い持続音は A と E♭ (三全音)。ゆっくり脈打つ (0.15Hz)
  - 和音は音程をずらした鋸歯波 3 本 (テープのようにゆれる)。ベースは 3+3+2 のずれた刻み
  - 旋律はオルゴール。音ごとに最大 14 セントずらして「少し外れて」聞こえる。1 小節 4 音
  - 針の音 (カチッ)。前兆ではだんだん速くなる

画面との時刻の対応 (Tools/design-mock-event-fx/index.html の ALIEN と揃える):
  前兆: 信号の輪が 0.417 / 1.250 / 2.083 秒 (= 拍の裏) に広がる。そのとき信号音の鈴 (A5・B♭5・A5)。
        3.0 秒に鼓動 1 つ。来た (本編の 0 秒) は 3.333 秒 = 曲の頭
  来た: 0.417 / 0.833 秒に目がひらく → 「ヒヒ」の 2 音 (短い下がり音 2 つ)
  本編: 旋律の 1 音ごとに、看板の 5 つの四角のどれかが光る (下の MELODY と同じ表)

使い方: python3 make_bgm_alien.py  → このフォルダに wav を書く (--check で数値の確認も出す)。
モックには ogg にして使う:
  ffmpeg -i alien_omen.wav -c:a libvorbis -q:a 2 alien_omen.ogg
  ffmpeg -i alien_main.wav -c:a libvorbis -q:a 2 alien_main.ogg
"""
import numpy as np, wave, os, sys
from scipy.signal import fftconvolve, butter, lfilter

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
BPM = 72
BEAT = 60 / BPM          # 0.8333 秒
BAR = BEAT * 4           # 3.3333 秒
OMEN_SEC = BAR           # 前兆 1 小節
OMEN_TAIL = 1.0          # 前兆の余韻 (本編の頭に重ねる)
INTRO_SEC = BAR          # 来た 1 小節 (1 回だけ)
LOOP_BARS = 8
LOOP_SEC = BAR * LOOP_BARS   # 26.667 秒
MAIN_SEC = INTRO_SEC + LOOP_SEC  # 30.0 秒
OM_RINGS = [BEAT * 0.5, BEAT * 1.5, BEAT * 2.5]    # 前兆の信号の輪 (画面と同じ時刻)。信号音の鈴 A5・B♭5・A5
OM_BELLS = [81, 82, 81]
OM_BEAT_AT = 3.0                                    # 前兆の鼓動
HIHI = [BEAT * 0.5, BEAT * 1.0]                     # 来たときの「ヒヒ」(目がひらく時刻)
# 和音 (ベースの音, 和音の音 3 つ, 低い持続音は A1・E♭2 で共通)
CHORDS = [
    (33, [57, 60, 64]),   # Am
    (34, [58, 62, 65]),   # B♭
    (33, [57, 60, 64]),   # Am
    (34, [58, 62, 65]),   # B♭
    (38, [62, 65, 69]),   # Dm
    (34, [58, 62, 65]),   # B♭
    (40, [59, 64, 68]),   # E (G♯ = 和声的短音階)
    (40, [59, 64, 68]),   # E
]
# 旋律 (小節ごとに 4 つの拍 = MIDI)。E5=76 F5=77 G♯5=80 A5=81 B♭5=82 B5=83 D6=86 E6=88 D5=74
MELODY_BARS = [
    [76, 81, 80, 81], [77, 82, 81, 82], [76, 81, 80, 81], [77, 82, 86, 82],
    [74, 77, 81, 77], [77, 82, 81, 82], [80, 83, 88, 83], [88, 86, 83, 80],
]
# 音ごとのずらし (セント)。ずらしが少しずつ違うので、同じ音でも毎回すこし外れる
DETUNE = [9, -12, 14, -6, -10, 11, -14, 7]
# 看板の 5 つの四角のどれが光るか = 音の高さの段 (低い → 高い)。画面の LAMP と揃える
def lamp_of(m):
    return {74: 0, 76: 0, 77: 1, 80: 2, 81: 2, 82: 3, 83: 3, 86: 4, 88: 4}[m]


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


def lp(sig, fc, order=2):
    b, a = butter(order, fc / (SR / 2), btype='low')
    return lfilter(b, a, sig)


def hp(sig, fc, order=2):
    b, a = butter(order, fc / (SR / 2), btype='high')
    return lfilter(b, a, sig)


def env_ar(n, attack, release):
    t = np.arange(n) / SR
    dur = n / SR
    e = np.minimum(1, t / max(attack, 1e-4))
    e *= np.where(t > dur - release, np.maximum(0, (dur - t) / max(release, 1e-4)), 1)
    return e


def saw_pad(m, dur, seed=0, attack=0.35, release=0.8):
    """音程をずらした鋸歯波 3 本 (-13・0・+11 セント) + ゆっくりした音程のゆれ = 古いテープのような和音。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for v, cents in enumerate((-13.0, 0.0, 11.0)):
        wob = 1 + 0.0035 * np.sin(2 * np.pi * (0.23 + 0.07 * v) * t + seed * 1.3 + v * 2.0)
        f = freq(m) * 2 ** (cents / 1200) * wob
        ph = np.cumsum(f) / SR
        out += 2 * (ph % 1.0) - 1
    out = lp(out, 1250 + 200 * (seed % 3)) / 3.0
    return out * env_ar(n, attack, release)


def drone(total_sec):
    """低い持続音 A1 と E♭2 (三全音)。0.15Hz で脈打つ (ループの長さに整数回おさまる)。"""
    n = int(total_sec * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for m, g in ((33, 1.0), (39, 0.75)):
        # 周波数をループの長さに整数回おさまる値にそろえる (継ぎ目で位相がずれない。0.4 セント未満の差)
        f = round(freq(m) * LOOP_SEC) / LOOP_SEC
        ph = 2 * np.pi * f * t
        s = np.sin(ph) + 0.35 * np.sin(2 * ph) + 0.12 * np.sin(3 * ph)
        out += g * s
    trem = 0.72 + 0.28 * np.sin(2 * np.pi * 0.15 * t)
    return out * trem


def musicbox(m, cents, dur=1.6):
    """オルゴール。短い立ち上がりと長めの余韻。非整数倍音を少し (金属の櫛の音)。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m) * 2 ** (cents / 1200)
    ph = 2 * np.pi * f * t
    s = (np.sin(ph) + 0.42 * np.sin(2.01 * ph) * np.exp(-t * 7) + 0.20 * np.sin(3.99 * ph) * np.exp(-t * 11)
         + 0.10 * np.sin(5.43 * ph) * np.exp(-t * 16))
    return s * np.minimum(1, t / 0.002) * np.exp(-t * 3.4)


def bell(m, dur=1.6, decay=3.0):
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + 0.30 * np.sin(2.76 * ph) * np.exp(-t * 6) + 0.10 * np.sin(5.4 * ph) * np.exp(-t * 12)
    return s * np.minimum(1, t / 0.003) * np.exp(-t * decay)


def bass(m, dur=0.7):
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m + 12) * t
    s = np.sin(ph) + 0.30 * np.sin(2 * ph) + 0.10 * np.sin(3 * ph)
    return s * np.minimum(1, t / 0.006) * np.exp(-t * 5.5)


def thump(m, dur=0.7):
    t = np.arange(int(dur * SR)) / SR
    f = freq(m) * (1 + 0.5 * np.exp(-t * 18))
    ph = 2 * np.pi * np.cumsum(f) / SR
    return (np.sin(ph) + 0.25 * np.sin(2 * ph)) * np.minimum(1, t / 0.006) * np.exp(-t * 6.5)


def tick(seed, dur=0.05):
    """針の音 (カチッ)。高い雑音の短い一打。"""
    rng = np.random.default_rng(seed)
    n = int(dur * SR)
    t = np.arange(n) / SR
    x = hp(rng.standard_normal(n), 2800) * np.exp(-t * 90)
    return x * 0.8


def blip(m0, m1, dur=0.16):
    """「ヒヒ」の 1 音: 短く下がる声のような音 (鋸歯の高域をなまらせたもの)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    f = freq(m0) * (freq(m1) / freq(m0)) ** (t / dur)
    ph = np.cumsum(f) / SR
    s = lp(2 * (ph % 1.0) - 1, 3200) + 0.4 * np.sin(2 * np.pi * ph)
    return s * np.minimum(1, t / 0.006) * np.exp(-t * 11)


def riser(dur, seed=1):
    """せり上がる雑音 (高域がだんだん明るくなる)。"""
    rng = np.random.default_rng(seed)
    n = int(dur * SR)
    x = hp(rng.standard_normal(n), 1800)
    t = np.arange(n) / SR
    return x * (t / dur) ** 2.2 * 0.5


def reverb(buf, sec=1.9, wet=0.30, seed=270):
    rng = np.random.default_rng(seed)
    n = int(sec * SR)
    t = np.arange(n) / SR
    out = buf * (1 - wet * 0.35)
    for ch in range(2):
        ir = rng.standard_normal(n) * np.exp(-t * 3.4)
        ir = np.convolve(ir, np.ones(5) / 5, mode='same')
        ir[0] = 0
        ir /= np.sqrt(np.sum(ir ** 2))
        out[:, ch] += fftconvolve(buf[:, ch], ir)[:len(buf)] * wet
    return out


# ---------- 前兆の曲 ----------
def omen_track():
    n = int((OMEN_SEC + OMEN_TAIL) * SR)
    buf = np.zeros((n, 2))
    # 低い持続音 (小さく始まって大きくなる)
    d = drone(OMEN_SEC + OMEN_TAIL)[:n]
    fade = np.minimum(1, np.arange(n) / SR / 2.4) ** 1.6
    d = d * fade
    buf[:, 0] += d * 0.09
    buf[:, 1] += d * 0.09
    # 針の音 (だんだん速くなる。間 0.50 秒 → 0.10 秒)
    t, gap, k = 0.25, 0.50, 0
    while t < OMEN_SEC - 0.1:
        add(buf, t, tick(k), 0.10 + 0.14 * (t / OMEN_SEC), pan=0.5 if k % 2 else -0.5)
        t += gap
        gap = max(0.10, gap * 0.86)
        k += 1
    # 信号音の鈴 3 つ (画面の信号の輪と同じ時刻)
    for k, (t0, m) in enumerate(zip(OM_RINGS, OM_BELLS)):
        add(buf, t0, bell(m, 1.8, 2.6), 0.20, pan=(-0.4, 0.4, 0.0)[k])
        add(buf, t0, bell(m - 12, 1.8, 2.6), 0.07, pan=(-0.4, 0.4, 0.0)[k])
    # せり上がる雑音と鼓動
    add(buf, 1.6, riser(1.4), 0.22)
    add(buf, OM_BEAT_AT, thump(36, 0.7), 0.34)
    buf = reverb(buf, 1.9, 0.30)
    out = buf / np.max(np.abs(buf)) * 0.50
    ramp = np.minimum(1, np.arange(len(out)) / (0.004 * SR))
    out *= ramp[:, None]
    return out


# ---------- 本編の曲 ----------
def add_bar(buf, base, bar, gain=1.0):
    root, pad = CHORDS[bar]
    # 和音 (小節をまたいでつなぐ)
    for k, m in enumerate(pad):
        add(buf, base - 0.15, saw_pad(m, BAR + 0.9, seed=bar * 3 + k), 0.20 * gain, pan=(-0.5, 0.0, 0.5)[k])
    # ベース 3+3+2 (8 分音符の 0・3・6 つ目)
    for k, e in enumerate((0, 3, 6)):
        add(buf, base + e * BEAT / 2, bass(root, 0.75 if k < 2 else 0.5), (0.26, 0.20, 0.17)[k] * gain)
    # 針の音 (4 分音符ごと。表と裏で少し強さを変える)
    for k in range(8):
        add(buf, base + k * BEAT / 2, tick(bar * 8 + k + 100), (0.07 if k % 2 == 0 else 0.04) * gain, pan=0.4 if k % 2 else -0.4)


def add_melody(buf, base):
    for b, notes in enumerate(MELODY_BARS):
        for k, m in enumerate(notes):
            cents = DETUNE[(b + 3 * k) % len(DETUNE)]
            t0 = base + b * BAR + k * BEAT
            add(buf, t0, musicbox(m, cents), 0.17, pan=(-0.3, 0.3, -0.15, 0.15)[k])


def main_track():
    n_stream = int((INTRO_SEC + LOOP_SEC * 3 + 3.0) * SR)
    buf = np.zeros((n_stream, 2))
    d = drone(n_stream / SR)[:n_stream]
    # 低い持続音は本編の頭から (来た瞬間は前兆の持続音がつながっている)
    buf[:, 0] += d * 0.08
    buf[:, 1] += d * 0.08
    # ---- 来た (1 小節): Am の和音 + 低い一打 + 「ヒヒ」の 2 音 (目がひらく時刻) ----
    add_bar(buf, 0.0, 0)
    add(buf, 0.0, thump(33, 0.9), 0.36)
    add(buf, HIHI[0], blip(88, 85), 0.20, pan=-0.2)
    add(buf, HIHI[1], blip(84, 80), 0.20, pan=0.2)
    for k, m in enumerate([76, 81, 80, 81]):                         # 来た小節のオルゴール (本編 1 小節目と同じ旋律)
        add(buf, k * BEAT, musicbox(m, DETUNE[(3 * k) % len(DETUNE)]), 0.15, pan=(-0.3, 0.3, -0.15, 0.15)[k])
    # ---- ループ (8 小節 × 3 コピー。2 コピー目を取り出す = 前のコピーの余韻が頭にかかる) ----
    for c in range(3):
        base = INTRO_SEC + c * LOOP_SEC
        for b in range(LOOP_BARS):
            add_bar(buf, base + b * BAR, b)
        add_melody(buf, base)
    buf = reverb(buf, 1.9, 0.30)
    intro = buf[:int(INTRO_SEC * SR)]
    s0 = int((INTRO_SEC + LOOP_SEC) * SR)
    loop = buf[s0:s0 + int(LOOP_SEC * SR)]
    loop_next = buf[s0 + int(LOOP_SEC * SR):s0 + 2 * int(LOOP_SEC * SR)]
    out = np.concatenate([intro, loop])
    scale = 0.70 / np.max(np.abs(out))
    out = out * scale
    ramp = np.minimum(1, np.arange(len(out)) / (0.004 * SR))
    out *= ramp[:, None]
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
    write_wav(os.path.join(OUT, 'alien_omen.wav'), omen)
    write_wav(os.path.join(OUT, 'alien_main.wav'), main)
    print('omen %.2f 秒 / main %.2f 秒' % (len(omen) / SR, len(main) / SR))
    if '--check' in sys.argv:
        print('最大: omen %.3f main %.3f' % (np.max(np.abs(omen)), np.max(np.abs(main))))
        print('先頭: omen %.5f main %.5f / 末尾: omen %.5f main %.5f' % (abs(omen[0, 0]), abs(main[0, 0]), abs(omen[-1, 0]), abs(main[-1, 0])))
        print('音域 (200Hz以下・200〜2kHz・2kHz以上) omen %s main %s' % (
            ['%.0f%%' % (100 * p) for p in band_power(omen)], ['%.0f%%' % (100 * p) for p in band_power(main)]))
        d = np.max(np.abs(loop[:4000] - loop_next[:4000]))
        print('ループ継ぎ目: 2 コピー目の頭と 3 コピー目の頭の最大差 %.6f (0 に近いほど、つながっている)' % d)
        j = abs(main[-1, 0] - main[int(INTRO_SEC * SR), 0])
        print('ループ継ぎ目の段差: 末尾と %.3f 秒の差 %.5f (前後の 1 サンプルの動き %.5f)' % (INTRO_SEC, j, abs(main[-1, 0] - main[-2, 0])))
        r = lambda a, b: np.sqrt(np.mean(main[int(a * SR):int(b * SR)] ** 2))
        print('音量 (実効値): 来た 0〜2 秒 %.3f / 3.3〜6 秒 %.3f / 20〜24 秒 %.3f' % (r(0, 2), r(3.3, 6), r(20, 24)))
        ro = lambda a, b: np.sqrt(np.mean(omen[int(a * SR):int(b * SR)] ** 2))
        print('前兆の音量 (実効値): 0〜1.1 秒 %.3f / 1.1〜2.2 秒 %.3f / 2.2〜3.3 秒 %.3f' % (ro(0, 1.1), ro(1.1, 2.2), ro(2.2, 3.3)))
