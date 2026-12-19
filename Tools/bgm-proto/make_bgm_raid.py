"""宇宙海賊団襲来 (raid) 用の BGM の試作 (Issue #243)。

2 曲を作る。make_bgm_planetsong.py と同じ作り方 (numpy だけで波形を作る。リバーブは scipy の FFT たたみこみ)。
  raid_omen.wav ... 前兆の曲 (8.0 秒 + 余韻 1.2 秒、ループなし)。Core の前ぶれ (Notice) 8 秒と同じ長さ。
  raid_main.wav ... 来た〜ミニゲーム中の曲 (14.4 秒 = 来た 1 小節 1.6 秒 + ループ 8 小節 12.8 秒)。
                    ループ点は 1.6 秒 → 14.4 秒 (14.4 秒に来たら 1.6 秒に戻る。継ぎ目の段差なし)。

曲の作りの狙い (海賊団が来る = 警戒 → 迎撃。ミニゲームは 10 秒の短い戦い):
  - 前兆: ドラムなし。低いうなり (半音ずつ上がる) の上に、レーダーの「ピッ」(画面の赤い光点と同じ時刻) が 6 回。
          間をつめて鳴る低い一打 (脈) が 8 回。5.5 秒から明るい空気の雑音がせり上がり、8.0 秒で息をのむように止む
  - 来た (0.00〜0.72 秒): 画面の赤い筋 6 本に合わせた、高い所から滑り落ちる「ヒュッ」+ 低い一打。1.6 秒の頭で強い一打
  - 本編: テンポ 150、1 小節 1.6 秒。A のマイナー (Am → Am → F → G | Am → Am → F → E)。
          8 分の低音、キック・スネア・ハット、16 分の四角い音のアルペジオ。後半 4 小節は和音の刺し (スタブ) が加わる
          ミニゲームは 10 秒なので、1 回のループの中で終わる (長く聞かせない。ループは念のため)

時刻の一覧 (画面と同じ式。Tools/design-mock-event-fx/index.html の RAID と揃える):
  前兆の光点 (ピッ) 1.6 / 2.9 / 4.0 / 5.0 / 5.9 / 6.7 秒、前兆の脈 4.0 / 5.0 / 5.9 / 6.4 / 6.9 / 7.3 / 7.6 / 7.85 秒
  来た 8.0 秒 (本編の 0 秒): 赤い筋 0.00 / 0.14 / 0.27 / 0.41 / 0.56 / 0.72 秒、ミニゲームの枠が開く 1.6 秒 (ループの頭)

使い方: python3 make_bgm_raid.py  → このフォルダに wav を書く (--check で数値の確認も出す)。
ゲームやモックには ogg にして使う:
  ffmpeg -i raid_omen.wav -c:a libvorbis -q:a 2 raid_omen.ogg
  ffmpeg -i raid_main.wav -c:a libvorbis -q:a 2 raid_main.ogg
"""
import numpy as np, wave, os, sys
from scipy.signal import fftconvolve, lfilter

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
BPM = 150
BEAT = 60 / BPM          # 0.4 秒
BAR = BEAT * 4           # 1.6 秒
OMEN_SEC = 8.0
OMEN_TAIL = 1.2
INTRO_SEC = BAR          # 来た 1 小節 (1 回だけ)
LOOP_BARS = 8
LOOP_SEC = BAR * LOOP_BARS   # 12.8 秒
MAIN_SEC = INTRO_SEC + LOOP_SEC  # 14.4 秒
OM_PINGS = [1.6, 2.9, 4.0, 5.0, 5.9, 6.7]                       # 前兆の光点 (画面と同じ時刻)
OM_PULSES = [4.0, 5.0, 5.9, 6.4, 6.9, 7.3, 7.6, 7.85]           # 前兆の脈 (間がつまる)
ARRIVE = [0.0, 0.14, 0.27, 0.41, 0.56, 0.72]                    # 来たときの赤い筋 6 本
PING_PAN = [0.5, -0.3, 0.2, -0.5, 0.35, -0.15]
# 小節ごとの根音 (MIDI) と和音の音 (刺し用)
CHORDS = [
    (45, [57, 60, 64]),  # Am
    (45, [57, 60, 64]),  # Am
    (41, [57, 60, 65]),  # F
    (43, [55, 59, 62]),  # G
    (45, [57, 60, 64]),  # Am
    (45, [57, 60, 64]),  # Am
    (41, [57, 60, 65]),  # F
    (40, [56, 59, 64]),  # E (ループの頭の Am へ戻る緊張)
]
ARP = [0, 7, 12, 7, 0, 7, 12, 15, 0, 7, 12, 7, 15, 12, 7, 3]    # 16 分のアルペジオ (根音からの半音)
RNG = np.random.default_rng(243)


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


def lp(x, fc):
    """1 次のローパス。"""
    a = np.exp(-2 * np.pi * fc / SR)
    return lfilter([1 - a], [1, -a], x)


def hp(x, fc):
    return x - lp(x, fc)


def kick(dur=0.32, low=52, high=170):
    t = np.arange(int(dur * SR)) / SR
    f = low + (high - low) * np.exp(-t * 28)
    ph = 2 * np.pi * np.cumsum(f) / SR
    return (np.sin(ph) + 0.3 * np.sin(2 * ph)) * np.minimum(1, t / 0.002) * np.exp(-t * 11)


def thump(dur=0.7, low=55):
    """前兆の脈。音程が少し下がる丸い低い音。低音は控えめ (スマホのスピーカー向け)。"""
    t = np.arange(int(dur * SR)) / SR
    f = low * (1 + 0.6 * np.exp(-t * 18))
    ph = 2 * np.pi * np.cumsum(f) / SR
    return (np.sin(ph) + 0.35 * np.sin(2 * ph)) * np.minimum(1, t / 0.006) * np.exp(-t * 6.5)


def snare(dur=0.22):
    t = np.arange(int(dur * SR)) / SR
    n = hp(RNG.standard_normal(len(t)), 1200)
    tone = np.sin(2 * np.pi * 190 * t) * np.exp(-t * 30)
    return (0.8 * n * np.exp(-t * 20) + 0.5 * tone) * np.minimum(1, t / 0.001)


def hat(dur=0.06, open_=False):
    d = 0.18 if open_ else dur
    t = np.arange(int(d * SR)) / SR
    n = hp(RNG.standard_normal(len(t)), 6000)
    return n * np.exp(-t * (16 if open_ else 70))


def bass(m, dur):
    """低音: のこぎり波 (A の 2 オクターブ上に倍音を多めに。小さなスピーカーでも聞こえる)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    f = freq(m)
    s = np.zeros(n)
    for k in range(1, 9):
        s += np.sin(2 * np.pi * f * k * t) / k
    s = lp(s, 900)
    return s * np.minimum(1, t / 0.004) * np.exp(-t * 7) * 0.9


def square(m, dur, decay=14.0, duty=0.5):
    """四角い音の撥弦 (アルペジオ・光点)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    ph = (freq(m) * t) % 1.0
    s = np.where(ph < duty, 1.0, -1.0)
    s = lp(s, 3200)
    return s * np.minimum(1, t / 0.002) * np.exp(-t * decay)


def stab(ms, dur=0.3):
    """和音の刺し (少しずらした 2 本ののこぎり波)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for m in ms:
        for c in (-8, 8):
            f = freq(m) * 2 ** (c / 1200)
            out += 2 * ((f * t) % 1.0) - 1
    out = lp(out, 2200)
    return out * np.minimum(1, t / 0.003) * np.exp(-t * 11) / (len(ms) * 2)


def zap(f0, f1, dur, decay=7.0):
    """来たときの「ヒュッ」: 高い所から滑り落ちる音 + 雑音の頭。赤い筋が右から左へ走る向き。"""
    t = np.arange(int(dur * SR)) / SR
    f = f0 * (f1 / f0) ** (t / dur)
    ph = 2 * np.pi * np.cumsum(f) / SR
    s = np.sin(ph) + 0.4 * np.sign(np.sin(ph))
    n = hp(RNG.standard_normal(len(t)), 2500) * np.exp(-t * 30)
    return (0.6 * s + 0.5 * n) * np.minimum(1, t / 0.004) * np.exp(-t * decay)


def crash(dur=1.0):
    t = np.arange(int(dur * SR)) / SR
    n = hp(RNG.standard_normal(len(t)), 3000)
    return n * np.exp(-t * 5.5) * np.minimum(1, t / 0.002)


def riser(dur, bright_from=0.0):
    """せり上がる空気の雑音。後ろへいくほど明るく (高い成分が増える) 大きくなる。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    x = RNG.standard_normal(n)
    d = np.concatenate([[0], np.diff(x)])
    w = np.clip(t / dur, 0, 1) ** 1.5
    y = (1 - w) * lp(x, 700) * 2.5 + w * d * 0.8
    return y * (np.clip(t / dur, 0, 1) ** 2.2)


def reverb(buf, sec=1.1, wet=0.16):
    n = int(sec * SR)
    t = np.arange(n) / SR
    ir = RNG.standard_normal((n, 2)) * np.exp(-t * (5.0 / sec))[:, None]
    ir[:, 0] = lp(ir[:, 0], 5000)
    ir[:, 1] = lp(ir[:, 1], 5000)
    ir /= np.sqrt((ir ** 2).sum(axis=0, keepdims=True))
    out = buf.copy()
    for ch in range(2):
        out[:, ch] += wet * fftconvolve(buf[:, ch], ir[:, ch])[:len(buf)]
    return out


def write_wav(path, buf, peak):
    m = np.abs(buf).max()
    buf = buf / m * peak
    pcm = (np.clip(buf, -1, 1) * 32767).astype('<i2')
    with wave.open(path, 'wb') as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    return buf


def make_omen():
    total = OMEN_SEC + OMEN_TAIL
    buf = np.zeros((int(total * SR), 2))
    n = len(buf)
    t = np.arange(n) / SR
    # 低いうなり: A2 と E3 のずらした 2 本ののこぎり波。半音ずつ上がり (緊張)、だんだん大きくなる。8.0 秒で息をのんで消える
    glide = 1 + (2 ** (1 / 12) - 1) * np.clip(t / OMEN_SEC, 0, 1)
    drone = np.zeros(n)
    for base, g in ((110.0, 1.0), (164.8, 0.5), (220.0, 0.25)):
        for c in (-7, 7):
            f = base * glide * 2 ** (c / 1200)
            ph = np.cumsum(f) / SR
            drone += g * (2 * (ph % 1.0) - 1)
    drone = lp(drone, 520)
    amp = (0.18 + 0.82 * np.clip(t / OMEN_SEC, 0, 1) ** 1.6) * np.where(t > OMEN_SEC, np.exp(-(t - OMEN_SEC) * 3.0), 1)
    amp *= np.minimum(1, t / 0.6)
    buf[:, 0] += drone * amp * 0.10
    buf[:, 1] += drone * amp * 0.10
    # レーダーの光点: 高い「ピッ」+ エコー (0.28 秒後・小さく)
    for k, tm in enumerate(OM_PINGS):
        s = square(93 + (k % 3), 0.16, decay=22.0, duty=0.25) * 0.5
        add(buf, tm, s, 0.80, PING_PAN[k])
        add(buf, tm + 0.28, s, 0.26, -PING_PAN[k])
    # 脈: 間がつまる低い一打 (だんだん強く)
    for k, tm in enumerate(OM_PULSES):
        add(buf, tm, thump(0.7, 62 + 1.2 * k), 0.26 + 0.04 * k, 0)
    # せり上がる空気 (5.5 秒から 8.0 秒)
    r = riser(2.5)
    add(buf, 5.5, r, 0.34, 0)
    # 8.0 秒で息をのむ: 小さな高い一音 (ピッ) のあと、静けさ
    add(buf, 7.96, square(105, 0.3, decay=9.0, duty=0.25), 0.18, 0)
    buf = reverb(buf, 1.2, 0.14)
    return write_wav(os.path.join(OUT, 'raid_omen.wav'), buf, 0.50)


def make_main():
    ext = 0.8   # ループ頭へ折り返す余韻のぶん
    buf = np.zeros((int((MAIN_SEC + ext) * SR), 2))
    # 来た 1 小節 (0〜1.6 秒): 赤い筋 6 本 (滑り落ちる音) と低い一打。1.6 秒の頭 (ループの頭) へつながる強い一打
    for k, tm in enumerate(ARRIVE):
        add(buf, tm, zap(3200 - 140 * k, 380, 0.5, 6.0), 0.50, [0.6, -0.5, 0.35, -0.3, 0.15, -0.1][k])
    add(buf, 0.0, kick(0.5, 45, 140), 0.8, 0)
    add(buf, 0.003, crash(0.9), 0.22, 0)
    add(buf, 1.2, riser(0.4), 0.30, 0)
    for k in range(4):                    # 1.2〜1.6 秒の 16 分の駆け上がり (ループへ入る合図)
        add(buf, 1.2 + k * 0.1, square(69 + 4 * k, 0.12, 16.0), 0.30, 0)
    # ループ (1.6 秒から 8 小節)
    for b in range(LOOP_BARS):
        b0 = INTRO_SEC + b * BAR
        root, chord = CHORDS[b]
        for e in range(8):                # 8 分の低音 (拍の頭は長め、裏はオクターブ上)
            m = root + (12 if e % 4 == 3 else 0)
            add(buf, b0 + e * 0.2, bass(m, 0.22), 0.34, 0)
        for beat in (0, 2):
            add(buf, b0 + beat * BEAT, kick(), 0.62, 0)
        add(buf, b0 + 3.5 * BEAT, kick(0.2, 60, 140), 0.45, 0) if b % 2 == 1 else None
        for beat in (1, 3):
            add(buf, b0 + beat * BEAT, snare(), 0.55, 0.05)
        for e in range(8):
            add(buf, b0 + e * 0.2 + 0.1, hat(open_=(e == 7)), 0.24 if e % 2 else 0.17, 0.3 if e % 2 else -0.3)
        for s in range(16):               # 16 分のアルペジオ (四角い音。左右にゆらす)
            m = root + 24 + ARP[s] % 24
            add(buf, b0 + s * 0.1, square(m, 0.11, 18.0), 0.30, 0.4 * np.sin(s * 0.9))
        if b >= 4:                        # 後半 4 小節: 和音の刺し (2 拍目の裏と 4 拍目の裏)
            for off in (1.5 * BEAT, 3.5 * BEAT):
                add(buf, b0 + off, stab(chord, 0.3), 0.42, 0)
    buf = reverb(buf, 0.9, 0.12)
    # ループの継ぎ目: 14.4 秒より後ろへはみ出した余韻を、ループの頭 (1.6 秒) へ折り返す。そのあと 14.4 秒で切る
    nf = int(MAIN_SEC * SR)
    ni = int(INTRO_SEC * SR)
    tail = buf[nf:]
    buf[ni:ni + len(tail)] += tail
    buf = buf[:nf]
    buf[:int(0.004 * SR)] *= np.linspace(0, 1, int(0.004 * SR))[:, None]   # 先頭のぷつ音よけ
    return write_wav(os.path.join(OUT, 'raid_main.wav'), buf, 0.78)


def band(buf):
    m = buf.mean(axis=1)
    sp = np.abs(np.fft.rfft(m)) ** 2
    fr = np.fft.rfftfreq(len(m), 1 / SR)
    tot = sp.sum()
    return [sp[(fr >= a) & (fr < b)].sum() / tot * 100 for a, b in ((0, 200), (200, 2000), (2000, 30000))]


if __name__ == '__main__':
    o = make_omen()
    m = make_main()
    if '--check' in sys.argv:
        print('omen: 長さ %.2f 秒 最大 %.2f 帯域(〜200/200〜2k/2k〜) %s' % (len(o) / SR, np.abs(o).max(), ['%.0f%%' % x for x in band(o)]))
        print('      先頭 %.4f 末尾 %.4f' % (np.abs(o[:20]).max(), np.abs(o[-20:]).max()))
        print('main: 長さ %.2f 秒 最大 %.2f 帯域 %s' % (len(m) / SR, np.abs(m).max(), ['%.0f%%' % x for x in band(m)]))
        ni = int(INTRO_SEC * SR)
        print('      先頭 %.4f 末尾 %.4f / ループ点の段差 (末尾と頭の次の値) %.4f' % (np.abs(m[:20]).max(), np.abs(m[-20:]).max(), np.abs(m[-1] - m[ni]).max()))
