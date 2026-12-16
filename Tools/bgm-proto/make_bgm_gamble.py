"""宇宙人の賭博師の BGM の試作（Issue #248）。make_bgm_blackmarket.py と同じ作り方（numpy で波形を合成して wav に書く）。

狙い：ヒリヒリする、張りつめた賭場の曲。
  - D の半音（D と E♭）のぶつかりと、A♭（増四度）。解決しないまま回り続ける
  - 120 bpm。心臓のようなキック（1 秒に 1 回）と、時計の針の「カチ・コッ」（キックの裏拍）が交互に鳴る
  - ひずんだ短いベースのくり返し（シンコペーション）。ハットは小さく、細かく
  - 高い弦を、半音でぶつけて速く震わせる（ざらつく＝ヒリヒリ）。ガラスのような鐘が、トライトーンでとびはねる短い歌
  - 札が出ている 20 秒は、画面の「のこり 0:20」の秒読みと同じ秒に針が鳴る。最後の 5 秒は針が高くなり、ざあっと上がる

5 曲ぶん作る（時刻は Tools/design-mock-gamble-coin/spec.md の「音（BGM）」と同じ数字）：
  21-gamble-notice.wav ... 来たとき 〜 札が出ているあいだ。20 秒、1 回だけ（ループしない）
  22-gamble-bet.wav    ... 賭けているあいだ（話を聞いてから、投げるまで）。16 秒のループ（継ぎ目なし）
  23-gamble-toss.wav   ... 投げている間。3.4 秒、1 回だけ。ドラムロールが速く大きくなる。着地で切って、下の 2 つのどちらかに替える
  24-gamble-win.wav    ... 当たり。3.2 秒
  25-gamble-lose.wav   ... はずれ。3.2 秒

使い方：python3 make_bgm_gamble.py [出力フォルダ]（省略するとこのファイルと同じ所）。ゲームやモックには mp3 か ogg にして使う：
  ffmpeg -i 22-gamble-bet.wav -c:a libmp3lame -b:a 64k 22-gamble-bet.mp3
"""
import numpy as np, wave, os, sys
from scipy.signal import butter, lfilter

SR = 44100
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(os.path.abspath(__file__))
rng = np.random.default_rng(248)

BPM = 120
BEAT = 60 / BPM          # 0.5 秒
BAR = BEAT * 4           # 2.0 秒
EIGHTH = BEAT / 2        # 0.25 秒
SIXTEENTH = BEAT / 4     # 0.125 秒
NOTICE = 20.0            # 札が出ている秒数（LineSpecial の gamble）


# ---------- 道具 ----------
def freq(m): return 440 * 2 ** ((m - 69) / 12)
def q(f, L): return round(f * L) / L        # ループの長さ L 秒に整数周期で収まる周波数

def lp(x, fc, order=2):
    b, a = butter(order, fc / (SR / 2), 'low'); return lfilter(b, a, x)
def hp(x, fc, order=2):
    b, a = butter(order, fc / (SR / 2), 'high'); return lfilter(b, a, x)
def lpp(x, fc, order=2):
    """ループ用の周期フィルタ：3 周ぶん並べてフィルタをかけ、まん中の 1 周だけ取る。"""
    n = len(x); return lp(np.tile(x, 3), fc, order)[n:2 * n]
def bp(x, lo, hi, order=2):
    b, a = butter(order, [lo / (SR / 2), hi / (SR / 2)], 'band'); return lfilter(b, a, x)

def add(buf, start, sig, gain=1.0, pan=0.0, wrap=False):
    N = len(buf); i = int(round(start * SR)); n = len(sig)
    l = np.sqrt((1 - pan) / 2) * np.sqrt(2); r = np.sqrt((1 + pan) / 2) * np.sqrt(2)
    if wrap:
        i %= N
        n1 = min(n, N - i)
        buf[i:i + n1, 0] += sig[:n1] * gain * l; buf[i:i + n1, 1] += sig[:n1] * gain * r
        if n > n1:
            n2 = min(n - n1, N)
            buf[:n2, 0] += sig[n1:n1 + n2] * gain * l; buf[:n2, 1] += sig[n1:n1 + n2] * gain * r
        return
    n = min(n, N - i)
    if n <= 0: return
    buf[i:i + n, 0] += sig[:n] * gain * l; buf[i:i + n, 1] += sig[:n] * gain * r

def saw(f, t, k=8, p=1.3): return sum(np.sin(2 * np.pi * f * h * t) / h ** p for h in range(1, k + 1))
def noise(n): return rng.standard_normal(n)


# ---------- 楽器 ----------
def thump(dur=0.32, f0=84, f1=40, decay=10):
    """心臓のようなキック。"""
    t = np.arange(int(dur * SR)) / SR; f = f1 + (f0 - f1) * np.exp(-t * 28); ph = np.cumsum(f) / SR
    s = np.sin(2 * np.pi * ph) * np.exp(-t * decay) * (1 - np.exp(-t * 300))
    return s + lp(noise(len(t)), 700) * np.exp(-t * 45) * 0.55 + np.sin(2 * np.pi * 190 * t) * np.exp(-t * 26) * 0.25

def pluck_bass(m, dur=0.24):
    """ひずんだ短いベース。頭だけ明るく、すぐこもる。"""
    t = np.arange(int(dur * SR)) / SR; f = freq(m)
    s = saw(f, t, 10, 1.0) * 0.7 + np.sin(2 * np.pi * f * t) * 0.9
    body = lp(s, 380) * 0.8 + lp(s, 1900) * np.exp(-t * 20) * 0.9
    env = np.exp(-t * 8.5) * (1 - np.exp(-t * 500))
    return np.tanh(body * env * 1.6) * 0.8

def tick(hi=False):
    """時計の針（カチ・コッ）。木の小さな打音。"""
    dur = 0.09; t = np.arange(int(dur * SR)) / SR; f = 2300 if hi else 1550
    return (np.sin(2 * np.pi * f * t) * np.exp(-t * 80) * 0.8 + hp(noise(len(t)), 2800) * np.exp(-t * 170) * 0.55) * (1 - np.exp(-t * 2000))

def hat(open_=False):
    dur = 0.16 if open_ else 0.045; t = np.arange(int(dur * SR)) / SR
    return hp(noise(len(t)), 7000) * np.exp(-t * (24 if open_ else 110)) * (1 - np.exp(-t * 1500))

def rim(dur=0.07):
    t = np.arange(int(dur * SR)) / SR
    return (np.sin(2 * np.pi * 1250 * t) * 0.6 + bp(noise(len(t)), 1800, 6000) * 0.7) * np.exp(-t * 60) * (1 - np.exp(-t * 1500))

def snare_roll(dur, r0, r1, g0, g1, lo=1500, hi=7000):
    """ドラムロール。叩く間隔がだんだん短く、音がだんだん大きくなる。"""
    N = int(dur * SR); out = np.zeros(N); t = 0.0; k = 0
    while t < dur:
        u = t / dur; rate = r0 + (r1 - r0) * u
        n = int(0.035 * SR); g = g0 + (g1 - g0) * u ** 1.5
        s = bp(noise(n), lo, hi) * np.exp(-np.arange(n) / SR * 70) * (1 - np.exp(-np.arange(n) / SR * 2500)) * g * (0.85 + 0.3 * (k % 2))
        i = int(t * SR); m = min(n, N - i)
        if m > 0: out[i:i + m] += s[:m]
        t += 1.0 / rate; k += 1
    return out

def sizzle(L, notes, env, trem, cutoff=3200, loop=False, detune=6):
    """高い弦を半音でぶつけて、速く震わせる。ぶつかりのうなり（35 Hz ほど）がざらざらする＝ヒリヒリ。"""
    t = np.arange(int(L * SR)) / SR; out = np.zeros_like(t)
    for m in notes:
        f = freq(m)
        for d in (-1, 1):
            out += saw(q(f, L) + d * 1.0 / L, t, 6, 1.3) if loop else saw(f * 2 ** (d * detune / 1200), t, 6, 1.3)
    out = lpp(out, cutoff) if loop else lp(out, cutoff)
    ph = 2 * np.pi * np.cumsum(np.broadcast_to(trem, t.shape)) / SR
    return out * (0.55 + 0.45 * np.sin(ph)) * env

def pad(L, notes, env, loop=False, cutoff=1100):
    """低い弦のかたまり（半音でぶつかる）。"""
    t = np.arange(int(L * SR)) / SR; out = np.zeros_like(t)
    for m in notes:
        f = freq(m)
        for d in (-1, 1):
            out += saw(q(f, L) + d * 1.0 / L, t, 6, 1.5) if loop else saw(f * 2 ** (d * 7 / 1200), t, 6, 1.5)
    return (lpp(out, cutoff) if loop else lp(out, cutoff)) * env

def drone(L, m, env, loop=False):
    t = np.arange(int(L * SR)) / SR; f = freq(m)
    if loop: f = q(f, L); s = saw(f - 1.0 / L, t) + saw(f + 1.0 / L, t)
    else: s = saw(f * 2 ** (-4 / 1200), t) + saw(f * 2 ** (4 / 1200), t)
    return (lpp(s, 700) if loop else lp(s, 700)) * env

def bell(m, dur=2.0, bright=1.0):
    """ガラスのような鐘（FM）。少し冷たく、短く響く。"""
    t = np.arange(int(dur * SR)) / SR; f = freq(m)
    mod = np.sin(2 * np.pi * f * 3.5 * t) * np.exp(-t * 7) * 2.2 * bright
    return np.sin(2 * np.pi * f * t + mod) * np.exp(-t * 3.2) * (1 - np.exp(-t * 900))

def stab(notes, dur=0.3, cut=2600):
    """短いブラスのひとかたまり（ガッ）。"""
    t = np.arange(int(dur * SR)) / SR; out = np.zeros_like(t)
    for m in notes:
        f = freq(m)
        for d in (-1, 1): out += saw(f * 2 ** (d * 9 / 1200), t, 9, 1.1)
    bright = lp(out, cut); dull = lp(out, 700)
    e = np.exp(-t * 14)
    return (dull * 0.6 + bright * e * 0.8) * np.exp(-t * 9) * (1 - np.exp(-t * 400))

def coin(m=100, dur=0.5):
    t = np.arange(int(dur * SR)) / SR; f = freq(m)
    return (np.sin(2 * np.pi * f * t) + 0.5 * np.sin(2 * np.pi * f * 1.51 * t) + 0.25 * np.sin(2 * np.pi * f * 2.3 * t)) * np.exp(-t * 11) * (1 - np.exp(-t * 800))

def flick(dur=0.07):
    """カードをはじく音（シュッ）。"""
    t = np.arange(int(dur * SR)) / SR
    return bp(noise(len(t)), 2500, 9000) * np.exp(-t * 55) * (1 - np.exp(-t * 900))

def whoosh(dur, f0, f1, shape=2.0):
    """ざあっと上がる（f1 > f0）か下がる（f1 < f0）雑音。"""
    N = int(dur * SR); out = np.zeros(N); n = noise(N + SR); win = int(0.12 * SR); hop = win // 2
    for s0 in range(0, N - win, hop):
        fc = f0 * (f1 / f0) ** (s0 / N)
        out[s0:s0 + win] += bp(n[s0:s0 + win], max(80, fc * 0.6), min(SR / 2 - 100, fc * 1.4), 2) * np.hanning(win)
    t = np.arange(N) / SR
    return out * (np.clip(t / dur, 0, 1) ** shape if f1 > f0 else np.clip(1 - t / dur, 0, 1) ** 1.2)

def crackles(buf, L, density, gain, wrap=False, seed=9):
    r = np.random.default_rng(seed); t = 0.0
    while t < L:
        t += r.exponential(1 / max(density(t) if callable(density) else density, 0.05))
        if t >= L: break
        n = int(r.uniform(0.001, 0.004) * SR); s = r.standard_normal(n) * np.hanning(n)
        add(buf, t, s, gain * r.uniform(0.4, 1.0), pan=r.uniform(-0.8, 0.8), wrap=wrap)

def finish(buf, rms=0.11, loop=False, echo=0.0, echo_sec=0.5, fade_out=0.25, lim=0.8):
    if echo > 0:
        for k in range(1, 4):
            sh = np.roll(buf, int(echo_sec * k * SR), axis=0)
            if not loop: sh[:int(echo_sec * k * SR)] = 0
            buf = buf + sh * (echo ** k)
    buf = buf - buf.mean(axis=0)
    buf = buf * (rms / np.sqrt((buf ** 2).mean()))
    buf = np.tanh(buf / lim) * lim
    if loop:
        # 継ぎ目のぷつ音を防ぐ：最後の 6 ミリ秒で、頭の最初の値へなめらかにつなぐ
        k = int(0.006 * SR); w = np.linspace(0, 1, k)[:, None]
        buf[-k:] = buf[-k:] * (1 - w) + buf[0] * w
    if not loop:
        if fade_out > 0:
            fade = int(fade_out * SR); buf[-fade:] *= np.linspace(1, 0, fade)[:, None]
        fi = int(0.01 * SR); buf[:fi] *= np.linspace(0, 1, fi)[:, None]
    return buf


# ---------- ベースの形（8 分音符 8 つ = 1 小節。None は休み） ----------
D2, Eb2, G2, Ab2 = 38, 39, 43, 44
P1 = [D2, None, D2, D2, None, D2, Eb2, D2]
P2 = [D2, None, D2, D2, None, D2, Ab2, G2]
P3 = [D2, None, D2, None, Eb2, None, D2, None]
P4 = [D2, D2, D2, D2, Eb2, Eb2, Ab2, Ab2]          # ループの頭へ向かう駆け上がり
BASS_BARS = [P1, P2, P1, P2, P1, P2, P3, P4]

def bass_bar(buf, bar_t, pat, gain, wrap=False):
    for i, m in enumerate(pat):
        if m is None: continue
        add(buf, bar_t + i * EIGHTH, pluck_bass(m), gain * (1.0 if i == 0 else 0.78 if i % 2 == 0 else 0.62), wrap=wrap)

def hats(buf, t0, t1, gain, wrap=False, seed=3):
    r = np.random.default_rng(seed); vel = [0.5, 0.18, 0.34, 0.2]
    k = 0; t = t0
    while t < t1 - 1e-6:
        v = vel[k % 4] * r.uniform(0.8, 1.15)
        add(buf, t, hat(open_=(k % 16 == 14)), gain * v, pan=(0.25 if k % 2 else -0.25), wrap=wrap)
        t += SIXTEENTH; k += 1

def heart_and_clock(buf, t0, t1, kick_gain, tick_gain, wrap=False, hi_from=None):
    """キック（1 秒に 1 回＝ 0、1、2 …秒）と時計の針（その裏拍＝ 0.5、1.5 …秒。カチとコッが交互）。"""
    t = t0; k = 0
    while t < t1 - 1e-6:
        add(buf, t, thump(), kick_gain, wrap=wrap)
        add(buf, t + 0.27, thump(0.24, 70, 38, 13), kick_gain * 0.45, wrap=wrap)
        add(buf, t + BEAT, tick(hi=(k % 2 == 0)), tick_gain, pan=(-0.3 if k % 2 == 0 else 0.3), wrap=wrap)
        t += 1.0; k += 1


# ---------- 曲 22：賭けているあいだ（16 秒ループ） ----------
def bet():
    L = 16.0; N = int(L * SR); buf = np.zeros((N, 2)); t = np.arange(N) / SR
    lfo = 0.72 + 0.28 * np.sin(2 * np.pi * t / 8.0)
    add(buf, 0, drone(L, 38, lfo, loop=True), 0.12)
    add(buf, 0, pad(L, [50, 51], lfo, loop=True), 0.075, pan=0.1)                       # D3・E♭3（半音のぶつかり）
    add(buf, 0, pad(L, [56, 62], 0.5 + 0.5 * np.sin(2 * np.pi * t / 16.0 + 0.8), loop=True, cutoff=1500), 0.045, pan=-0.2)   # A♭3・D4（増四度）

    # ヒリヒリする高い弦：D5・E♭5（半音）を 12 Hz で震わせる。小節 4 から大きく
    ramp = 0.35 + 0.65 * np.clip((t - 8.0) / 6.0, 0, 1)
    add(buf, 0, sizzle(L, [74, 75], ramp * (0.7 + 0.3 * np.sin(2 * np.pi * t / 4.0)), 12.0, loop=True), 0.055, pan=0.15)
    add(buf, 0, sizzle(L, [80, 81], np.clip((t - 10.0) / 4.0, 0, 1) * (t < 15.0), 10.0, loop=True, cutoff=4200), 0.030, pan=-0.2)

    # ベース・キック・針・ハット
    for b, pat in enumerate(BASS_BARS): bass_bar(buf, b * BAR, pat, 0.34, wrap=True)
    heart_and_clock(buf, 0, L, 0.30, 0.17, wrap=True)
    hats(buf, 0, L, 0.052, wrap=True)
    for b in range(8): add(buf, b * BAR + 1.5, rim(), 0.10 if b % 2 else 0.065, pan=0.4, wrap=True)   # 4 拍目のリム

    # ブラスの一撃（D3・A♭3・C4 ＝ D7♭5）：小節 2・4・6・8 の 3 拍目の裏
    for b in (1, 3, 5, 7): add(buf, b * BAR + 1.25, stab([50, 56, 60]), 0.10, pan=(-0.3 if b % 4 == 1 else 0.3), wrap=True)

    # 鐘の短い歌（トライトーンで跳ねて、解決しない）：小節 3・4・7・8
    M1 = [(0.0, 74), (0.75, 80), (1.0, 75), (1.5, 74)]
    M2 = [(0.0, 74), (0.5, 75), (1.0, 74), (1.5, 68)]
    for b, mot, g in [(2, M1, 0.085), (3, M2, 0.09), (6, M1, 0.11), (7, M2, 0.12)]:
        for (ot, m) in mot:
            add(buf, b * BAR + ot, bell(m, 2.2, 1.0 + 0.3 * (b >= 6)), g, pan=(0.4 if m % 2 else -0.4), wrap=True)

    # ループの頭へ向かうドラムロール（最後の 2 秒）
    roll = snare_roll(2.0, 8, 22, 0.05, 0.42)
    add(buf, 14.0, roll, 0.5, wrap=True)

    # コインの音と、ラジオのようなノイズ
    for ct, cm in [(3.1, 100), (6.6, 104), (9.2, 98), (12.8, 106)]:
        add(buf, ct, coin(cm), 0.040, pan=(-0.5 if cm % 2 else 0.5), wrap=True)
    crackles(buf, L, 3.0, 0.035, wrap=True)
    return finish(buf, 0.115, loop=True, echo=0.26, echo_sec=EIGHTH * 3)


# ---------- 曲 21：来たとき〜札が出ているあいだ（20 秒・1 回だけ） ----------
def notice():
    L = NOTICE; N = int(L * SR); buf = np.zeros((N, 2)); t = np.arange(N) / SR
    env = np.minimum(1, t / 2.5) * (0.6 + 0.4 * t / L)
    add(buf, 0, drone(L, 38, env), 0.13)
    add(buf, 0, pad(L, [50, 51], np.clip((t - 1.0) / 4.0, 0, 1) * (0.5 + 0.5 * t / L)), 0.075, pan=0.1)

    # 0 秒：来た。画面の「角ブラケット」の高い音（1.1 秒の掃き）、走査線の下がる雑音（0.8 秒）、低い一撃、カードを配る音（0.04 秒ずつ 12 枚）
    add(buf, 0, thump(1.4, 66, 30, 2.6), 0.85)
    sw = np.sin(2 * np.pi * np.cumsum(1300 + 1300 * np.clip(t[:int(1.1 * SR)] / 0.5, 0, 1)) / SR) * np.exp(-t[:int(1.1 * SR)] * 3.2)
    add(buf, 0, sw, 0.040, pan=0.0)
    add(buf, 0, whoosh(0.8, 5200, 400), 0.12)
    for i in range(12):
        add(buf, 0.04 * i + 0.05, flick(), 0.16, pan=-0.6 + 1.2 * i / 11)
    add(buf, 0.15, bell(74, 2.4, 1.2), 0.08, pan=-0.3); add(buf, 0.18, bell(80, 2.4, 1.2), 0.07, pan=0.3)   # D5 と A♭5（トライトーン）

    # 秒読み：画面の「のこり」の秒と同じ時刻（0、1、…、19 秒）に針。キックは偶数秒（ふだんの曲と同じ向き）
    for k in range(int(L)):
        last5 = k >= 15
        add(buf, k, tick(hi=(k % 2 == 0)) if not last5 else tick(hi=True), 0.20 if not last5 else 0.30, pan=(-0.3 if k % 2 == 0 else 0.3))
        if k > 0: add(buf, k + 0.5, thump(0.24, 70, 38, 13), 0.18 + (0.18 if last5 else 0))      # 針の裏拍に小さい鼓動
        if last5: add(buf, k, thump(), 0.36)
    # ベース（小節 3＝ 4 秒から）。ハット（小節 4＝ 6 秒から）
    for b in range(2, 10): bass_bar(buf, b * BAR, BASS_BARS[b % 8], 0.30 * min(1, 0.55 + 0.1 * (b - 2)))
    hats(buf, 6.0, L, 0.045, seed=5)
    # 高い弦（小節 5＝ 8 秒から。だんだん大きく）
    add(buf, 0, sizzle(L, [74, 75], np.clip((t - 8.0) / 8.0, 0, 1) * (0.5 + 0.5 * t / L), np.interp(t, [8, L], [9, 15]), loop=False), 0.060, pan=0.15)
    add(buf, 0, sizzle(L, [80, 81], np.clip((t - 13.0) / 5.0, 0, 1), 11.0, cutoff=4200), 0.032, pan=-0.2)
    # 鐘の短い歌（小節 6＝ 10 秒から）と、ブラスの一撃
    M1 = [(0.0, 74), (0.75, 80), (1.0, 75), (1.5, 74)]
    M2 = [(0.0, 74), (0.5, 75), (1.0, 74), (1.5, 68)]
    for b, mot in [(5, M1), (6, M2), (7, M1)]:
        for (ot, m) in mot: add(buf, b * BAR + ot, bell(m, 2.2, 1.1), 0.095, pan=(0.4 if m % 2 else -0.4))
    for b in (6, 8): add(buf, b * BAR + 1.25, stab([50, 56, 60]), 0.11)
    # 残り 5 秒：ドラムロールとざあっという上昇
    add(buf, 15.0, snare_roll(5.0, 6, 26, 0.04, 0.5), 0.5)
    add(buf, 14.0, whoosh(6.0, 500, 6500, 2.2), 0.075)
    crackles(buf, L, lambda tt: 1.5 + 6.0 * (tt / L) ** 1.5, 0.035)
    return finish(buf, 0.115, loop=False, echo=0.26, echo_sec=EIGHTH * 3, fade_out=0.3)


# ---------- 曲 23：投げている間（3.4 秒・1 回だけ。着地で切る） ----------
def toss():
    L = 3.4; N = int(L * SR); buf = np.zeros((N, 2)); t = np.arange(N) / SR
    up = np.clip(t / L, 0, 1)
    add(buf, 0, drone(L, 38, 0.4 + 0.6 * up), 0.16)
    # 鼓動（間隔が 0.5 秒 → 0.28 秒に縮む）
    tt = 0.0
    while tt < L - 0.2:
        g = 0.18 + 0.30 * (tt / L)
        add(buf, tt, thump(0.28, 80, 40, 11), g); add(buf, tt + 0.16, thump(0.2, 70, 38, 14), g * 0.45)
        tt += 0.5 - 0.22 * (tt / L)
    # ドラムロール（8 → 30 回/秒、音量は 0.05 → 0.55）
    add(buf, 0, snare_roll(L, 8, 30, 0.05, 0.55), 0.55)
    # 高い弦：D5・E♭5・A♭5。震えが 9 → 15 Hz、だんだん明るく
    add(buf, 0, sizzle(L, [74, 75, 80], (0.1 + 0.9 * up ** 1.4), 9.0 + 6.0 * up, cutoff=3800), 0.075, pan=0.1)
    add(buf, 0, whoosh(L, 700, 7000, 2.0), 0.07)
    return finish(buf, 0.12, loop=False, fade_out=0.0, lim=0.85)


# ---------- 曲 24：当たり（3.2 秒） ----------
def win():
    L = 3.2; N = int(L * SR); buf = np.zeros((N, 2)); t = np.arange(N) / SR
    add(buf, 0, thump(0.9, 74, 34, 4.5), 0.75)
    add(buf, 0.0, lp(noise(int(0.4 * SR)), 1800) * np.exp(-np.arange(int(0.4 * SR)) / SR * 12), 0.22)
    # 金の上がり：D5・F♯5・A5・D6・F♯6（D のメジャーに明るくほどける）
    for i, m in enumerate([74, 78, 81, 86, 90]):
        add(buf, 0.04 + 0.075 * i, bell(m, 2.6, 1.1), 0.16, pan=-0.5 + 0.25 * i)
    # ブラスの和音 D3・A3・D4・F♯4（1 秒でふくらんで消える）
    t2 = np.arange(int(2.2 * SR)) / SR
    chord = sum(saw(freq(m) * 2 ** (d * 8 / 1200), t2, 8, 1.2) for m in (50, 57, 62, 66) for d in (-1, 1))
    add(buf, 0.02, lp(chord, 2400) * np.minimum(1, t2 / 0.05) * np.exp(-t2 * 1.6), 0.06)
    # コインの雨（2 秒ぶん）
    r = np.random.default_rng(24)
    for i in range(22):
        add(buf, 0.15 + i * 0.075 + r.uniform(0, 0.04), coin(int(r.integers(94, 110)), 0.4), 0.075 * (1 - i / 34), pan=r.uniform(-0.7, 0.7))
    add(buf, 0.0, whoosh(0.6, 3000, 9000, 0.6) * 0.5, 0.08)
    return finish(buf, 0.12, loop=False, fade_out=0.5, lim=0.9)


# ---------- 曲 25：はずれ（3.2 秒） ----------
def lose():
    L = 3.2; N = int(L * SR); buf = np.zeros((N, 2)); t = np.arange(N) / SR
    add(buf, 0, thump(1.2, 58, 26, 3.0), 0.9)
    add(buf, 0.0, lp(noise(int(0.5 * SR)), 600) * np.exp(-np.arange(int(0.5 * SR)) / SR * 9), 0.30)
    # 下がるブラス（D3 から A♭2 へすべる）
    n = int(1.4 * SR); tt = np.arange(n) / SR; f = freq(50) * 2 ** (-6 * np.clip(tt / 1.0, 0, 1) / 12); ph = np.cumsum(f) / SR
    sl = sum(np.sin(2 * np.pi * ph * h) / h for h in range(1, 9)) + sum(np.sin(2 * np.pi * ph * 1.006 * h) / h for h in range(1, 9))
    add(buf, 0.05, lp(sl, 900) * np.exp(-tt * 1.8) * np.minimum(1, tt / 0.04), 0.13)
    # 下がるオルゴール（E♭5 → D5 → A♭4。音程が少し狂う）
    for i, (m, dt) in enumerate([(75, 0.3), (74, 0.75), (68, 1.3)]):
        n2 = int(2.0 * SR); t3 = np.arange(n2) / SR
        f2 = freq(m) * 2 ** ((-30 - 14 * i + 18 * np.sin(2 * np.pi * 1.1 * t3)) / 1200); ph2 = 2 * np.pi * np.cumsum(f2) / SR
        s = (np.sin(ph2) + 0.4 * np.sin(2 * ph2) * np.exp(-t3 * 5)) * np.exp(-t3 * 2.2) * (1 - np.exp(-t3 * 600))
        add(buf, dt, s, 0.16, pan=(-0.3 if i % 2 else 0.3))
    # ゆっくりの針（カチ・コッ）と、まだ消えない半音のうなり
    add(buf, 1.6, tick(True), 0.18, pan=-0.3); add(buf, 2.4, tick(False), 0.16, pan=0.3)
    add(buf, 0.3, pad(2.8, [50, 51], np.exp(-np.arange(int(2.8 * SR)) / SR * 0.9)), 0.07)
    return finish(buf, 0.115, loop=False, fade_out=0.6, lim=0.85)


def write(name, buf):
    pcm = (buf * 32767).astype('<i2')
    with wave.open(os.path.join(OUT, name), 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
    print(name, round(len(buf) / SR, 2), 's  peak', round(float(np.abs(buf).max()), 3), ' rms', round(float(np.sqrt((buf ** 2).mean())), 3))


if __name__ == '__main__':
    write('21-gamble-notice.wav', notice())
    write('22-gamble-bet.wav', bet())
    write('23-gamble-toss.wav', toss())
    write('24-gamble-win.wav', win())
    write('25-gamble-lose.wav', lose())
