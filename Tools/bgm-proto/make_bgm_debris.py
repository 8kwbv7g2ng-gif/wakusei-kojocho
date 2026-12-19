"""宇宙ゴミ (debris) 用の BGM の試作 (Issue #242)。

2 曲を作る。make_bgm_meteor.py と同じ作り方 (numpy と scipy だけで波形を作る)。
  debris_omen.wav ... 前兆の曲 (6 秒 + 余韻 1.2 秒、ループしない)。ふだんの曲から切り替わって鳴り始める。
  debris_main.wav ... 宇宙ゴミのあいだの曲 (8 小節 = 30.0 秒、ループしない)。イベントの 30 秒にぴったり合わせてある。
                      掃除ロボで 25 / 20 秒に縮むときは、ゲーム側が終わりの 1.2 秒で消す (曲を縮めない)。

曲の作りの狙い (宇宙ゴミ = 困ること。空きマスがゴミで使えない。ただし脅しすぎず、「片付ける」遊びが続く):
  - A のマイナーに、半音上 (B♭) の影を少しだけ。冷たく、ゆっくり、すかすか。ドラムは低い一打だけ
  - 前兆: 低いうなりが 6 秒かけて育ち、画面の「脈」(左から右へ横切る縦の筋) の時刻に、金属の小さな音が右へ流れていく。間がつまる
  - 来た (0 秒): 画面の赤の入場 (閃光・角ブラケット・走査線 0.8 秒) に合わせた、低い一打 + 半音でぶつかる警告音 + 下へ流れる走査の音
  - 本編: テンポ 64、1 小節 3.75 秒。Am → Fmaj7 → Dm7 → E7(♭9) を 2 周し、7 小節目で B♭maj7、8 小節目で Am に帰って消える。
          金属の「かん」(画面の破片が当たる)の時刻は 20 個。左から右へ音の位置が動く (破片が左から右へ流れるのと同じ)
          旋律は 14 音のガラスの音。後半は少しだけ明るい音域へ上がる (片付けが進むほど軽くなる)

時刻の一覧 (画面と同じ式。Tools/design-mock-event-fx/index.html の DB_PULSES・DB_CLINKS と揃える):
  前兆の脈 2.0 / 3.4 / 4.4 / 5.1 / 5.6 秒、来た 6.0 秒 (本編の 0 秒)、本編の「かん」は CLINKS の 20 個

使い方: python3 make_bgm_debris.py  → このフォルダに wav を書き、数値の確認を出す。ゲームやモックには ogg にして使う:
  ffmpeg -i debris_omen.wav -ar 32000 -c:a libvorbis -q:a 0 debris_omen.ogg
  ffmpeg -i debris_main.wav -ar 32000 -c:a libvorbis -q:a 0 debris_main.ogg
"""
import numpy as np, wave, os
from scipy import signal

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
rng = np.random.default_rng(242)
BPM = 64
BEAT = 60 / BPM          # 0.9375 秒
BAR = BEAT * 4           # 3.75 秒
OMEN_SEC = 6.0
OMEN_TAIL = 1.2          # 前兆の余韻 (本編の頭に重ねる)
MAIN_BARS = 8
MAIN_SEC = BAR * MAIN_BARS   # 30.0 秒
PULSES = [2.0, 3.4, 4.4, 5.1, 5.6]                    # 前兆の脈 (画面と同じ時刻)
CLINKS = [1.2, 2.9, 4.1, 5.6, 6.3, 8.0, 9.4, 10.1, 11.8, 13.0,
          14.6, 15.3, 16.9, 18.2, 19.7, 21.0, 22.6, 24.1, 25.8, 28.2]   # 本編の「かん」(画面と同じ時刻)
CLINK_NOTES = [88, 84, 81, 79, 76, 84, 88, 81, 79, 76, 84, 81, 88, 79, 76, 84, 81, 88, 79, 69]


def freq(m):
    return 440 * 2 ** ((m - 69) / 12)


def add(buf, start, sig, gain=1.0, pan=0.0):
    i = int(start * SR)
    n = min(len(sig), len(buf) - i)
    if n <= 0 or i < 0:
        return
    l = np.sqrt((1 - pan) / 2) * np.sqrt(2)
    r = np.sqrt((1 + pan) / 2) * np.sqrt(2)
    buf[i:i + n, 0] += sig[:n] * gain * l
    buf[i:i + n, 1] += sig[:n] * gain * r


def lp(x, fc, order=2):
    b, a = signal.butter(order, fc / (SR / 2), 'low')
    return signal.lfilter(b, a, x)


def hp(x, fc, order=2):
    b, a = signal.butter(order, fc / (SR / 2), 'high')
    return signal.lfilter(b, a, x)


def bp(x, f0, f1, order=2):
    b, a = signal.butter(order, [f0 / (SR / 2), f1 / (SR / 2)], 'band')
    return signal.lfilter(b, a, x)


def env(n, attack, release, curve=2.0):
    e = np.ones(n)
    a = int(attack * SR)
    r = int(release * SR)
    if a > 0:
        e[:min(a, n)] = (np.arange(min(a, n)) / a) ** curve
    if r > 0:
        r = min(r, n)
        e[n - r:] *= (np.arange(r)[::-1] / r) ** curve
    return e


def pad_note(m, dur, gain=1.0):
    """ゆっくり立ち上がる冷たい音 (三角波 2 本をわずかにずらして重ね、高域を落とす)。"""
    t = np.arange(int(dur * SR)) / SR
    s = 0
    for d in (-5, 4):
        f = freq(m) * 2 ** (d / 1200)
        s = s + signal.sawtooth(2 * np.pi * f * t, 0.5)
    s = lp(s, 1100 if m < 55 else 1800)
    return s * env(len(t), 1.0, 0.9) * gain * 0.5


def drone(dur, m=33, gain=0.2, swell=None):
    t = np.arange(int(dur * SR)) / SR
    lfo = 0.75 + 0.25 * np.sin(2 * np.pi * 0.15 * t)
    s = np.sin(2 * np.pi * freq(m) * t) + 0.35 * np.sin(2 * np.pi * freq(m + 12) * t)
    s = s * lfo
    if swell:
        s = s * ((t / dur) ** swell)
    return s * gain


def thud(gain=1.0, dur=0.7):
    t = np.arange(int(dur * SR)) / SR
    f = 42 + 60 * np.exp(-t * 14)
    ph = 2 * np.pi * np.cumsum(f) / SR
    return np.sin(ph) * np.exp(-t * 6.5) * gain


def clink(m, dur=1.4, gain=1.0):
    """金属の小さな「かん」。そろわない倍音 (1, 2.76, 5.4, 8.93) をすぐ減らす。"""
    t = np.arange(int(dur * SR)) / SR
    f0 = freq(m)
    s = np.zeros_like(t)
    for k, (r, a, d) in enumerate([(1, 1.0, 3.2), (2.76, 0.55, 5.5), (5.4, 0.3, 9.0), (8.93, 0.16, 14.0)]):
        s += a * np.sin(2 * np.pi * f0 * r * t + k) * np.exp(-t * d)
    s *= np.minimum(1, t / 0.002)
    return s * gain


def glass(m, dur=1.6, gain=1.0):
    """旋律のガラスの音 (正弦 + 3 倍音 + 小さな息)。"""
    t = np.arange(int(dur * SR)) / SR
    f0 = freq(m)
    s = np.sin(2 * np.pi * f0 * t) + 0.25 * np.sin(2 * np.pi * f0 * 3 * t) * np.exp(-t * 3)
    s *= np.exp(-t * 1.9) * np.minimum(1, t / 0.012)
    return s * gain


def noise_sweep(dur, f0, f1, gain=1.0, pan0=0.0, pan1=0.0, buf=None, start=0.0):
    """帯域をずらしながら通るノイズ。pan0 → pan1 へ位置も動かす (buf に書き込む)。"""
    n = int(dur * SR)
    x = rng.standard_normal(n)
    out = np.zeros(n)
    steps = 12
    seg = n // steps
    for k in range(steps):
        fc = f0 * (f1 / f0) ** ((k + 0.5) / steps)
        a, b = int(k * seg), int((k + 1) * seg if k < steps - 1 else n)
        y = bp(x[a:b], max(80, fc * 0.7), min(SR / 2 - 100, fc * 1.4))
        out[a:b] = y
    out *= env(n, dur * 0.35, dur * 0.4, 1.5) * gain
    # 位置を連続で動かす
    pan = np.linspace(pan0, pan1, n)
    l = out * np.sqrt((1 - pan) / 2) * np.sqrt(2)
    r = out * np.sqrt((1 + pan) / 2) * np.sqrt(2)
    i = int(start * SR)
    m = min(n, len(buf) - i)
    buf[i:i + m, 0] += l[:m]
    buf[i:i + m, 1] += r[:m]


def reverb(buf, wet=0.22, sec=1.9):
    n = int(sec * SR)
    t = np.arange(n) / SR
    ir = rng.standard_normal((n, 2)) * np.exp(-t * 2.6)[:, None]
    ir = np.stack([lp(ir[:, 0], 3500), lp(ir[:, 1], 3500)], axis=1)
    ir /= np.sqrt((ir ** 2).sum(0, keepdims=True)) + 1e-9
    out = np.zeros_like(buf)
    for c in range(2):
        out[:, c] = signal.fftconvolve(buf[:, c], ir[:, c])[:len(buf)]
    return buf * (1 - wet * 0.5) + out * wet


def finish(buf, peak):
    buf = np.tanh(buf * 1.1)
    m = np.abs(buf).max()
    return buf * (peak / m)


def save(name, buf):
    pcm = (np.clip(buf, -1, 1) * 32767).astype('<i2')
    path = os.path.join(OUT, name)
    with wave.open(path, 'wb') as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    return path


# ---------------- 前兆 ----------------
def make_omen():
    total = OMEN_SEC + OMEN_TAIL
    buf = np.zeros((int(total * SR), 2))
    d = drone(total, 33, 0.24, swell=1.4)
    d *= env(len(d), 0.01, OMEN_TAIL + 0.3, 1.5)
    add(buf, 0, d)
    # うなり (低い帯域のノイズ。6 秒かけて育つ)
    n = int(OMEN_SEC * SR)
    rum = lp(rng.standard_normal(n), 420) * ((np.arange(n) / n) ** 2) * 1.0
    add(buf, 0, rum * env(n, 0.01, 0.3))
    # 脈: 低い小さな一打 + 左から右へ流れる金属の音 (だんだん高く)
    for k, t0 in enumerate(PULSES):
        add(buf, t0, thud(0.16 + 0.04 * k, 0.5))
        for j in range(3):   # 左から右へ 3 つ (だんだん下がる)
            add(buf, t0 + 0.12 * j, clink([81, 84, 88, 91, 93][k] - 3 * j, 1.2, 0.09 + 0.015 * k),
                pan=-0.8 + 0.8 * j)
    # 冷たい和音 (2.4 秒から。Am。中音域をうっすら足す)
    for k, m in enumerate((57, 60, 64, 69)):
        add(buf, 2.4, pad_note(m, OMEN_SEC - 2.4 + OMEN_TAIL, 0.28), pan=(k - 1.5) * 0.3)
    # 近づく風 (4.2 秒から。左から右へ)
    noise_sweep(1.8, 500, 3000, 0.11, -0.9, 0.9, buf, 4.2)
    buf = reverb(buf, 0.2)
    buf = finish(buf, 0.46)
    fade = int(0.3 * SR)   # 終わりも 0 に近づける
    buf[-fade:] *= (np.arange(fade)[::-1] / fade)[:, None]
    # 先頭は 0 から立ち上げる (つなぎの段差を無くす)
    ramp = np.minimum(1, np.arange(len(buf)) / (0.05 * SR))[:, None]
    return buf * ramp


# ---------------- 本編 ----------------
CHORDS = [
    [45, 52, 57, 60, 64],   # Am
    [41, 48, 57, 60, 64],   # Fmaj7
    [38, 50, 57, 60, 65],   # Dm7
    [40, 47, 52, 56, 62],   # E7(♭9) (G# と F の影)
    [45, 52, 57, 60, 64],   # Am
    [41, 48, 57, 60, 64],   # Fmaj7
    [46, 53, 57, 62, 65],   # B♭maj7 (半音上の影)
    [45, 52, 57, 64, 69],   # Am (帰る)
]
# 旋律 (小節の番号, 拍, MIDI, 長さ)。後半は少し高く明るくなる
MELODY = [
    (1, 0, 76, 1.8), (1, 2, 72, 1.8),
    (2, 0, 74, 1.8), (2, 2, 69, 1.8),
    (3, 0, 76, 1.2), (3, 1, 77, 1.2), (3, 3, 76, 1.6),
    (4, 0, 81, 1.8), (4, 2, 76, 1.8),
    (5, 0, 84, 1.2), (5, 1.5, 81, 1.2), (5, 3, 79, 1.6),
    (6, 0, 77, 1.8), (6, 2, 76, 2.4),
]


def make_main():
    buf = np.zeros((int(MAIN_SEC * SR), 2))
    # 低いうなり (全体)
    add(buf, 0, drone(MAIN_SEC, 33, 0.22) * env(int(MAIN_SEC * SR), 0.5, 1.4))
    # 和音
    for b, ch in enumerate(CHORDS):
        for k, m in enumerate(ch):
            add(buf, b * BAR - 0.3 * (b > 0), pad_note(m, BAR + 1.3, 0.55), pan=(k - 2) * 0.18)
    # 来た 0 秒: 低い一打 + 半音でぶつかる警告音 + 下へ流れる走査の音
    add(buf, 0, thud(0.9, 0.9))
    for m, g in ((57, 0.10), (58, 0.08)):
        t = np.arange(int(0.8 * SR)) / SR
        add(buf, 0, np.sin(2 * np.pi * freq(m) * t) * np.exp(-t * 3.5) * g * np.minimum(1, t / 0.01))
    noise_sweep(0.8, 3500, 500, 0.12, 0.0, 0.0, buf, 0.0)
    # 小節の頭の低い一打 (だんだん弱く)
    for b in range(1, MAIN_BARS):
        add(buf, b * BAR, thud(0.34 - 0.03 * b, 0.7))
    # 拍の小さな刻み (3 拍目)
    for b in range(MAIN_BARS):
        t = np.arange(int(0.12 * SR)) / SR
        tick = hp(rng.standard_normal(len(t)), 5000) * np.exp(-t * 60) * 0.05
        add(buf, b * BAR + 2 * BEAT, tick, pan=0.2)
    # 旋律
    for b, beat, m, dur in MELODY:
        add(buf, b * BAR + beat * BEAT, glass(m, dur + 0.4, 0.34), pan=-0.2 + 0.4 * (b / 6))
    # 破片の「かん」(左から右へ。画面の破片と同じ向き)
    for i, (t0, m) in enumerate(zip(CLINKS, CLINK_NOTES)):
        add(buf, t0, clink(m, 1.4, 0.16 if i < len(CLINKS) - 1 else 0.2), pan=-0.75 + 1.5 * (t0 / MAIN_SEC))
    # 風 (2 小節ごとに左から右へ。破片の流れ)
    for k in range(4):
        noise_sweep(3.2, 600, 2600, 0.05, -0.8, 0.8, buf, 0.8 + k * 2 * BAR)
    buf = reverb(buf, 0.24)
    buf = finish(buf, 0.74)
    # 終わりは 1.2 秒で静かに消える (ゲーム側が先に切るときも同じ長さで消す)
    n = len(buf)
    fade = int(1.2 * SR)
    buf[n - fade:] *= (np.arange(fade)[::-1] / fade)[:, None] ** 1.5
    ramp = np.minimum(1, np.arange(n) / (0.004 * SR))[:, None]
    return buf * ramp


def bands(buf):
    m = buf.mean(1)
    f = np.abs(np.fft.rfft(m)) ** 2
    fr = np.fft.rfftfreq(len(m), 1 / SR)
    tot = f.sum()
    return [f[(fr >= a) & (fr < b)].sum() / tot * 100 for a, b in ((0, 200), (200, 2000), (2000, 30000))]


if __name__ == '__main__':
    for name, buf in (('debris_omen', make_omen()), ('debris_main', make_main())):
        p = save(name + '.wav', buf)
        b = bands(buf)
        print(f'{name}: {len(buf) / SR:.2f}s  peak {np.abs(buf).max():.2f}  '
              f'start {np.abs(buf[:20]).max():.4f}  end {np.abs(buf[-20:]).max():.4f}  '
              f'bands <200/200-2k/2k+ = {b[0]:.0f}/{b[1]:.0f}/{b[2]:.0f}%  -> {p}')
