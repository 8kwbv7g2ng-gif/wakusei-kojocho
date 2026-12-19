"""結晶の雨 (crystal) 用の BGM の試作 (Issue #263)。

2 曲を作る。make_bgm_planetsong.py と同じ作り方 (numpy だけで波形を作る。リバーブは scipy の FFT たたみこみ)。
  crystalrain_omen.wav ... 前兆の曲 (5 秒 + 余韻 1 秒、ループなし)。ふだんの曲から切り替わって鳴り始める。
  crystalrain_main.wav ... 来た〜効いている間〜ミニゲームの曲 (12.5 秒 = 来た 1 小節 2.5 秒 + ループ 4 小節 10.0 秒)。
                           ループ点は 2.5 秒 → 12.5 秒 (12.5 秒に来たら 2.5 秒に戻る。継ぎ目の段差なし)。

曲の作りの狙い (結晶の雨 = 空から光る結晶がぱらぱら降る。よいこと＝集めると Cr):
  - 音: ガラスの粒の音 (倍音がずれた短い「ちん」)。雨粒が屋根に当たるように、16 分の格子の上にまばらに落ちる
  - 音階: A のペンタトニック (A B C# E F#)。どの粒がどこで鳴っても濁らない
  - 前兆: 遠くの高い空気の音 (しゃー) がふくらみ、ガラスの粒が 1 つずつ、間をつめて 5 回 (画面の「さきぶれの粒」と同じ時刻)
  - 来た (0 秒): 上から下へ転がり落ちるガラスの粒 16 個 (画面の最初のどしゃ降り) + 低い鐘 1 つ (金の大きな結晶が落ちた所)
  - 本編: テンポ 96、1 小節 2.5 秒。Amaj9 → F#m9 → Dmaj7 → E6sus の 4 小節がループ。やわらかい和音の帯の上に、
          ガラスの粒の雨 (決まった乱数で毎回同じ並び)。各小節の頭に低い鐘 = 画面で金の大きな結晶が床に着く時刻

時刻の一覧 (画面と同じ数。Tools/design-mock-event-fx/index.html の CRY と揃える):
  前兆のさきぶれの粒 2.2 / 3.2 / 3.9 / 4.4 / 4.75 秒、来た 5.0 秒 (本編の 0 秒)
  金の大きな結晶が着く: 来た 0.55 秒、ループでは各小節の頭 (2.5・5.0・7.5・10.0…)

使い方: python3 make_bgm_crystalrain.py  → このフォルダに wav を書く (--check で数値の確認も出す)。
ゲームやモックには ogg にして使う (モックは軽くするため 1ch・32kHz):
  ffmpeg -i crystalrain_omen.wav -ac 1 -ar 32000 -c:a libvorbis -q:a 0 crystalrain_omen.ogg
  ffmpeg -i crystalrain_main.wav -ac 1 -ar 32000 -c:a libvorbis -q:a 0 crystalrain_main.ogg
"""
import numpy as np, wave, os, sys
from scipy.signal import fftconvolve

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
BPM = 96
BEAT = 60 / BPM          # 0.625 秒
BAR = BEAT * 4           # 2.5 秒
STEP = BEAT / 4          # 16 分 0.15625 秒
OMEN_SEC = 5.0
OMEN_TAIL = 1.0
INTRO_SEC = BAR
LOOP_BARS = 4
LOOP_SEC = BAR * LOOP_BARS   # 10.0 秒
MAIN_SEC = INTRO_SEC + LOOP_SEC
OM_DROPS = [(2.2, 88), (3.2, 90), (3.9, 93), (4.4, 95), (4.75, 97)]   # 前兆のさきぶれの粒 (時刻, MIDI) E6 F#6 A6 B6 C#7
GOLD_ARRIVE = 0.55                                                  # 来たときの金の結晶が着く時刻
PENTA = [69, 71, 73, 76, 78, 81, 83, 85, 88, 90, 93]               # A4〜A6 のペンタ
CHORDS = [  # (低い根音, 和音の帯の音)
    (45, [57, 61, 64, 68, 71]),   # Amaj9
    (42, [54, 57, 61, 64, 68]),   # F#m9
    (38, [50, 57, 62, 66, 69]),   # Dmaj7
    (40, [52, 57, 59, 64, 66]),   # E6sus
]


def hz(m):
    return 440.0 * 2 ** ((m - 69) / 12)


def glass(m, dur=1.4, amp=0.3):
    """ガラスの粒: 倍音がずれた部分音を、高いほど早く減衰させて足す。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    f = hz(m)
    y = np.zeros(n)
    for ratio, a, dec in [(1, 1.0, 2.6), (2.76, 0.45, 5.0), (5.40, 0.22, 9.0), (8.93, 0.10, 14.0)]:
        if f * ratio < SR / 2.2:
            y += a * np.sin(2 * np.pi * f * ratio * t) * np.exp(-dec * t)
    att = np.minimum(1, t / 0.002)
    return amp * y * att


def bell(m, dur=2.4, amp=0.35):
    n = int(dur * SR)
    t = np.arange(n) / SR
    f = hz(m)
    y = (np.sin(2 * np.pi * f * t) * np.exp(-1.6 * t) + 0.5 * np.sin(2 * np.pi * f * 2.01 * t) * np.exp(-2.4 * t)
         + 0.25 * np.sin(2 * np.pi * f * 3.0 * t) * np.exp(-3.5 * t))
    thump = np.sin(2 * np.pi * (60 + 40 * np.exp(-25 * t)) * t) * np.exp(-9 * t) * 0.7
    return amp * (y + thump) * np.minimum(1, t / 0.003)


def pad(ms, dur, amp=0.05, att=0.6, rel=0.8):
    n = int(dur * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)
    for m in ms:
        for det in (-0.06, 0.06):
            f = hz(m + det)
            for h, a in [(1, 1.0), (2, 0.35), (3, 0.12)]:
                y += a * np.sin(2 * np.pi * f * h * t + m)
    env = np.minimum(1, t / att) * np.minimum(1, (dur - t) / rel).clip(0, 1)
    return amp * y * env / len(ms)


def bass(m, dur, amp=0.12):
    n = int(dur * SR)
    t = np.arange(n) / SR
    f = hz(m)
    y = np.sin(2 * np.pi * f * t) + 0.2 * np.sin(4 * np.pi * f * t)
    env = np.minimum(1, t / 0.02) * np.exp(-0.6 * t) * np.minimum(1, (dur - t) / 0.3).clip(0, 1)
    return amp * y * env


def air(dur, amp, rise=True, seed=1):
    """高い空気の音 (しゃー)。白い雑音の高い帯だけ残す。"""
    rng = np.random.default_rng(seed)
    n = int(dur * SR)
    x = rng.standard_normal(n)
    X = np.fft.rfft(x)
    fr = np.fft.rfftfreq(n, 1 / SR)
    X *= np.exp(-((fr - 7000) / 3500) ** 2)
    y = np.fft.irfft(X, n)
    y /= np.max(np.abs(y)) + 1e-9
    t = np.arange(n) / SR
    env = (t / dur) ** 1.6 if rise else np.exp(-3 * t)
    return amp * y * env


def add(buf, sig, at):
    i = int(round(at * SR))
    if i >= len(buf):
        return
    j = min(len(buf), i + len(sig))
    buf[i:j] += sig[:j - i]


def reverb(x, sec=1.6, wet=0.28, seed=7):
    rng = np.random.default_rng(seed)
    n = int(sec * SR)
    t = np.arange(n) / SR
    ir = rng.standard_normal(n) * np.exp(-4.2 * t / sec)
    ir /= np.sqrt(np.sum(ir ** 2))
    w = fftconvolve(x, ir)[:len(x)]
    return x * (1 - wet) + w * wet


def rain_pattern(seed=263):
    """ループ 4 小節ぶんのガラスの粒 (16 分の格子。決まった乱数で毎回同じ)。"""
    rng = np.random.default_rng(seed)
    notes = []
    for bar in range(LOOP_BARS):
        tones = set(m % 12 for m in CHORDS[bar][1])
        for s in range(16):
            p = 0.42 if s % 4 else 0.62
            if rng.random() < p:
                cand = [m for m in PENTA if (m % 12) in tones or rng.random() < 0.3]
                m = int(rng.choice(cand))
                v = 0.10 + 0.12 * rng.random()
                notes.append((bar * BAR + s * STEP + rng.uniform(-0.006, 0.006), m, v))
    return notes


def render_omen():
    total = OMEN_SEC + OMEN_TAIL
    b = np.zeros(int(total * SR))
    add(b, air(OMEN_SEC + 0.3, 0.07, rise=True), 0.0)
    add(b, pad([57, 64, 69, 73], OMEN_SEC + 0.6, amp=0.035, att=2.4, rel=1.0), 0.6)
    add(b, bass(45, OMEN_SEC, amp=0.05), 1.0)
    for i, (t0, m) in enumerate(OM_DROPS):
        add(b, glass(m, 1.6, 0.18 + 0.03 * i), t0)
        add(b, glass(m - 12, 1.2, 0.06), t0 + 0.012)
    # 来る直前の、上へふくらむ粒の連なり
    for k in range(6):
        add(b, glass(PENTA[4 + k], 0.6, 0.05 + 0.015 * k), 4.85 + k * 0.025)
    b = reverb(b, 2.0, 0.35)
    t = np.arange(len(b)) / SR
    b *= np.minimum(1, (total - t) / 0.6).clip(0, 1)
    b *= np.minimum(1, t / 0.15)
    return b


def render_intro():
    b = np.zeros(int((INTRO_SEC + 2.0) * SR))
    add(b, air(0.8, 0.10, rise=False, seed=3), 0.0)
    casc = PENTA[::-1] + PENTA[-3::-1][:5]
    for k in range(16):
        add(b, glass(casc[k % len(casc)] + (12 if k < 4 else 0), 1.0, 0.16 - 0.005 * k), 0.02 + k * 0.055)
    add(b, bell(57, 2.4, 0.40), GOLD_ARRIVE)
    add(b, pad(CHORDS[0][1], INTRO_SEC + 0.4, amp=0.05, att=0.4, rel=0.6), 0.0)
    add(b, bass(CHORDS[0][0], INTRO_SEC, amp=0.12), 0.0)
    b = reverb(b, 1.6, 0.28)
    out = b[:int(INTRO_SEC * SR)].copy()
    t = np.arange(len(out)) / SR
    out *= np.minimum(1, (INTRO_SEC - t) / 0.35).clip(0, 1)   # 来た 1 小節の余韻はループの頭までに消す (継ぎ目に残さない)
    return out


def render_loop():
    tail = 3.0
    b = np.zeros(int((LOOP_SEC + tail) * SR))
    for bar in range(LOOP_BARS):
        root, ch = CHORDS[bar]
        add(b, pad(ch, BAR + 0.5, amp=0.05, att=0.4, rel=0.6), bar * BAR)
        add(b, bass(root, BAR, amp=0.12), bar * BAR)
        add(b, bell(root + 24 if root < 43 else root + 12, 2.0, 0.22), bar * BAR)   # 小節の頭の鐘 = 金の結晶が着く
    for t0, m, v in rain_pattern():
        add(b, glass(m, 1.2, v), max(0, t0))
    b = reverb(b, 1.6, 0.28)
    n = int(LOOP_SEC * SR)
    loop = b[:n].copy()
    loop[:len(b) - n] += b[n:]          # ループの終わりからはみ出た余韻を頭に重ねる (継ぎ目の段差なし)
    return loop


def norm(x, peak):
    return x * (peak / (np.max(np.abs(x)) + 1e-9))


def write(path, x):
    y = np.clip(x, -1, 1)
    with wave.open(path, 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((y * 32767).astype('<i2').tobytes())


def main():
    omen = norm(render_omen(), 0.50)
    intro, loop = render_intro(), render_loop()
    main_ = np.concatenate([intro, loop])
    main_ = norm(main_, 0.80)
    write(os.path.join(OUT, 'crystalrain_omen.wav'), omen)
    write(os.path.join(OUT, 'crystalrain_main.wav'), main_)
    if '--check' in sys.argv:
        L = int(LOOP_SEC * SR)
        i0 = int(INTRO_SEC * SR)
        seam = abs(main_[-1] - main_[i0]) if len(main_) > i0 else 0
        print('omen %.2fs  main %.2fs  loop %.2f→%.2f' % (len(omen) / SR, len(main_) / SR, INTRO_SEC, MAIN_SEC))
        print('peak omen %.2f main %.2f  seam step %.4f (next-sample diff typical %.4f)' % (
            np.max(np.abs(omen)), np.max(np.abs(main_)), seam, np.mean(np.abs(np.diff(main_[i0:i0 + 2000])))))
        print('head/tail omen %.4f / %.4f' % (abs(omen[0]), abs(omen[-1])))
        for name, x in (('omen', omen), ('main', main_)):
            X = np.abs(np.fft.rfft(x)) ** 2
            f = np.fft.rfftfreq(len(x), 1 / SR)
            tot = X.sum()
            print(name, 'band <200 %.0f%% 200-2k %.0f%% >2k %.0f%%' % tuple(100 * X[m].sum() / tot for m in (f < 200, (f >= 200) & (f < 2000), f >= 2000)))


if __name__ == '__main__':
    main()
