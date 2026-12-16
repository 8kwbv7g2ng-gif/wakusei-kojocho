"""闇市の BGM の試作（Issue #271）。make_bgm2.py と同じ作り方（numpy で波形を合成して wav に書く）。

2 曲ぶん作る：
  11-blackmarket-approach.wav … 前兆 6 秒 + 前ぶれ 24 秒＝30 秒。1 回だけ鳴らす（ループしない）
  12-blackmarket-shop.wav     … 店の中。16 秒のループ（継ぎ目なし）

使い方：python3 make_bgm_blackmarket.py [出力フォルダ]（省略するとこのファイルと同じ所）

時刻の決まり（画面の演出と同じ数字。Tools/design-mock-blackmarket-fx/spec.md の「音」を参照）
  前兆 0〜6 秒、前ぶれ（札が出ている間）6〜30 秒。6.0 秒が「来た」の瞬間（赤い閃光と同時に低い一撃）
  照明のちらつき（前兆）：FLICKER の時刻。画面の暗転と同じ
  心音（ドクン・ドクッ）：3.0 秒から。間隔は 1.5 秒から 0.028 秒ずつ短くなる（下限 0.74 秒）。画面の鼓動と同じ式
"""
import numpy as np, wave, os, sys
from scipy.signal import butter, lfilter

SR = 44100
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(os.path.abspath(__file__))
rng = np.random.default_rng(271)

# ---------- 画面と共通の時刻 ----------
OMEN = 6.0                                   # 前兆の長さ（秒）
NOTICE = 24.0                                # 前ぶれの長さ（秒）
FLICKER = [0.9, 1.05, 2.6, 3.9, 4.0, 4.9, 5.3]   # 照明のちらつき（前兆）
HB_START, HB_I0, HB_SLOPE, HB_MIN = 3.0, 1.5, 0.028, 0.74
SHOP_HB = 1.6                                # 店の中の心音の間隔（秒）

def heartbeat_times(end):
    """心音（ドクンの頭）の時刻。画面側の hbSince() と同じ式。"""
    out, t = [], HB_START
    while t < end:
        out.append(t)
        t += max(HB_MIN, HB_I0 - HB_SLOPE * (t - HB_START))
    return out

# ---------- 道具 ----------
def freq(m): return 440 * 2 ** ((m - 69) / 12)
def q(f, L): return round(f * L) / L        # ループの長さ L 秒に整数周期で収まる周波数（継ぎ目で途切れない）

def lp(x, fc, order=2):
    b, a = butter(order, fc / (SR / 2), 'low'); return lfilter(b, a, x)
def hp(x, fc, order=2):
    b, a = butter(order, fc / (SR / 2), 'high'); return lfilter(b, a, x)
def lpp(x, fc, order=2):
    """ループ用の周期フィルタ：3 周ぶん並べてフィルタをかけ、まん中の 1 周だけ取る（頭と終わりに立ち上がりの段差が出ない）。"""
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

def drone(L, m, gain, env, loop=False):
    """低い持続音。のこぎり波 2 本を少しずらして重ね、ゆっくりうなる。"""
    t = np.arange(int(L * SR)) / SR; f = freq(m)
    if loop: f = q(f, L); d = 1.0 / L; s = saw(f - d, t) + saw(f + d, t)   # ずれは 1 周期ぶん＝ゆっくりした位相のうなり
    else: s = saw(f * 2 ** (-4 / 1200), t) + saw(f * 2 ** (4 / 1200), t)
    return (lpp(s, 700) if loop else lp(s, 700)) * env

def cluster(L, notes, env, trem=0.0, loop=False, cutoff=1100):
    """半音でぶつかる持続音（弦のかたまり）。trem は震わせる速さ（Hz）。"""
    t = np.arange(int(L * SR)) / SR; out = np.zeros_like(t)
    for j, m in enumerate(notes):
        f = freq(m)
        for d in (-1, 1):
            if loop: out += saw(q(f, L) + d * (1.0 / L), t, 6, 1.5)
            else: out += saw(f * 2 ** (d * 7 / 1200), t, 6, 1.5)
    out = lpp(out, cutoff) if loop else lp(out, cutoff)
    if np.ndim(trem) or trem:
        ph = 2 * np.pi * np.cumsum(np.broadcast_to(trem, t.shape)) / SR
        out = out * (0.65 + 0.35 * np.sin(ph))
    return out * env

def thump(dur=0.32, f0=84, f1=40, decay=10):
    t = np.arange(int(dur * SR)) / SR; f = f1 + (f0 - f1) * np.exp(-t * 28); ph = np.cumsum(f) / SR
    s = np.sin(2 * np.pi * ph) * np.exp(-t * decay) * (1 - np.exp(-t * 300))
    return s + lp(rng.standard_normal(len(t)), 700) * np.exp(-t * 45) * 0.55 + np.sin(2 * np.pi * 190 * t) * np.exp(-t * 26) * 0.25

def heartbeat(buf, times, gain_fn, wrap=False):
    for k, tt in enumerate(times):
        g = gain_fn(tt)
        add(buf, tt, thump(), g, wrap=wrap)                       # ドクン
        add(buf, tt + 0.27, thump(0.24, 70, 38, 13), g * 0.6, wrap=wrap)   # ドクッ

def flick(dur=0.1):
    """蛍光灯が落ちかけるときの音（うなり＋パチッ）。"""
    t = np.arange(int(dur * SR)) / SR
    click = hp(rng.standard_normal(len(t)), 1500) * np.exp(-t * 120) * 0.9
    return (np.sin(2 * np.pi * 100 * t) * 0.5 + np.sin(2 * np.pi * 200 * t) * 0.25) * np.exp(-t * 38) + click

def musicbox(m, dur, warp=1.0):
    """ゆがんだオルゴール。少し低めで、音程がゆっくり揺れる。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m) * 2 ** ((-22 + 14 * warp * np.sin(2 * np.pi * 0.7 * t)) / 1200); ph = 2 * np.pi * np.cumsum(f) / SR
    s = np.sin(ph) + 0.4 * np.sin(2.0 * ph) * np.exp(-t * 5) + 0.18 * np.sin(3.01 * ph) * np.exp(-t * 9)
    return s * np.exp(-t * 2.0) * (1 - np.exp(-t * 600))

def clang(m, dur=2.6):
    """鈍い金属の響き（来た瞬間。ずらした 2 音＝不協和）。"""
    t = np.arange(int(dur * SR)) / SR; f = freq(m)
    return (np.sin(2 * np.pi * f * t) + 0.55 * np.sin(2 * np.pi * f * 2.76 * t) * np.exp(-t * 3) + 0.3 * np.sin(2 * np.pi * f * 5.4 * t) * np.exp(-t * 7)) * np.exp(-t * 1.6)

def coin(m=100, dur=0.5):
    t = np.arange(int(dur * SR)) / SR; f = freq(m)
    return (np.sin(2 * np.pi * f * t) + 0.5 * np.sin(2 * np.pi * f * 1.51 * t)) * np.exp(-t * 11) * (1 - np.exp(-t * 800))

def riser(dur, f0, f1):
    """ざあっと上がっていく雑音（逆回しのシンバルのような）。"""
    N = int(dur * SR); noise = rng.standard_normal(N + SR); out = np.zeros(N)
    win = int(0.25 * SR); hop = win // 2; k = 0
    for s0 in range(0, N - win, hop):
        fc = f0 * (f1 / f0) ** (s0 / N)
        seg = hp(noise[s0:s0 + win], min(fc, SR / 2 - 100), 2) * np.hanning(win)
        out[s0:s0 + win] += seg
    t = np.arange(N) / SR
    return out * (t / dur) ** 2

def whisper(L, loop=False, seed=5):
    """人の声のような、息のようなささやき（母音の山を 2 つ重ねた雑音）。周期的に作るのでループでも継ぎ目なし。"""
    r = np.random.default_rng(seed); N = int(L * SR)
    def shaped(lo, hi):
        spec = np.zeros(N // 2 + 1, complex); fr = np.fft.rfftfreq(N, 1 / SR)
        m = (fr > lo) & (fr < hi); spec[m] = np.exp(2j * np.pi * r.random(m.sum()))
        return np.fft.irfft(spec, N)
    voice = shaped(550, 900) + 0.7 * shaped(1500, 2400)
    env = np.fft.irfft(np.where(np.fft.rfftfreq(N, 1 / SR) < 5, np.exp(2j * np.pi * r.random(N // 2 + 1)), 0), N)   # 5 Hz 以下のゆるい強弱
    env = np.clip(env / (np.std(env) + 1e-9), 0, None) ** 1.6
    return voice / (np.std(voice) + 1e-9) * env * 0.5

def crackles(buf, L, density_fn, gain, wrap=False, seed=9):
    """ラジオのノイズのような、ぱちぱちという小さな雑音。"""
    r = np.random.default_rng(seed); t = 0.0
    while t < L:
        d = density_fn(t); t += r.exponential(1 / max(d, 0.05))
        if t >= L: break
        n = int(r.uniform(0.001, 0.004) * SR); s = r.standard_normal(n) * np.hanning(n)
        add(buf, t, s, gain * r.uniform(0.4, 1.0), pan=r.uniform(-0.8, 0.8), wrap=wrap)

def finish(buf, rms=0.11, loop=False, echo=0.0, echo_sec=0.5):
    if echo > 0:
        for k in range(1, 4):
            sh = np.roll(buf, int(echo_sec * k * SR), axis=0)
            if not loop: sh[:int(echo_sec * k * SR)] = 0
            buf = buf + sh * (echo ** k)
    buf = buf - buf.mean(axis=0)
    buf = buf * (rms / np.sqrt((buf ** 2).mean()))
    buf = np.tanh(buf / 0.8) * 0.8                      # 一撃のときだけ大きくなりすぎないように丸める
    if not loop:
        fade = int(0.25 * SR); buf[-fade:] *= np.linspace(1, 0, fade)[:, None]
        fi = int(0.05 * SR); buf[:fi] *= np.linspace(0, 1, fi)[:, None]
    return buf

# ---------- 曲 1：前兆 + 前ぶれ（30 秒・1 回だけ） ----------
def approach():
    L = OMEN + NOTICE; N = int(L * SR); buf = np.zeros((N, 2)); t = np.arange(N) / SR
    beat = 0.75; bar = beat * 4                           # 80 bpm。前ぶれの 24 秒＝8 小節
    A0 = OMEN                                              # 前ぶれの始まり（＝来た瞬間）

    # 低い持続音（D2）と、そのトライトーン（A♭2）。前兆は無音から 4 秒かけて立ち上がり、近づくほど太くなる
    env = np.minimum(1, t / 4.0) * (0.55 + 0.45 * t / L)
    add(buf, 0, drone(L, 38, 1.0, env), 0.13)
    add(buf, 0, drone(L, 44, 1.0, env * np.clip((t - OMEN) / 6, 0, 1)), 0.06, pan=0.1)

    # 耳鳴りのような高い音（3150 Hz）。前兆のあいだだけ、少しずつ大きく。来た瞬間に切る
    tin = np.sin(2 * np.pi * 3150 * t) * np.clip((t - 1.5) / 4.5, 0, 1) ** 2 * (t < OMEN)
    add(buf, 0, tin, 0.028, pan=-0.2)

    # 照明のちらつき（画面の暗転と同時）
    for i, ft in enumerate(FLICKER):
        add(buf, ft, flick(), 0.22 + 0.04 * (i % 3), pan=(-0.6 if i % 2 else 0.6))

    # 心音：間隔がだんだん短くなる。音量は近づくほど上がる
    heartbeat(buf, heartbeat_times(L - 0.4), lambda tt: 0.10 + 0.34 * min(1, tt / L))

    # 来る前のざあっという上昇（3.8〜6.0 秒）と、来た瞬間の低い一撃 + 不協和の金属音
    rs = riser(OMEN - 3.8, 300, 5200); add(buf, 3.8, rs, 0.09)
    add(buf, A0, thump(1.8, 62, 28, 2.2), 0.95)
    add(buf, A0, lp(rng.standard_normal(int(0.5 * SR)), 900) * np.exp(-np.arange(int(0.5 * SR)) / SR * 9), 0.30)
    add(buf, A0, clang(74), 0.060, pan=-0.3); add(buf, A0 + 0.03, clang(80), 0.050, pan=0.3)    # D5 と A♭5

    # 前ぶれ：弦のかたまり（D3・E♭3・A♭3）。小節 4 から G♭3 も足して、ぶつかりを強くする
    envc = np.clip((t - A0 + 1) / 3.0, 0, 1) * (0.5 + 0.5 * np.clip((t - A0) / NOTICE, 0, 1))
    add(buf, 0, cluster(L, [50, 51, 56], envc, trem=0.18), 0.095, pan=0.0)
    add(buf, 0, cluster(L, [57, 62, 66], envc * np.clip((t - A0 - 3 * bar) / (2 * bar), 0, 1), trem=0.3, cutoff=1800), 0.075, pan=0.2)

    # オルゴール（A0 の 1 小節あとから）。2 小節の短い歌を A・B・A・B' と繰り返す。B は D の根に対してトライトーン（A♭）で終わる＝解決しない
    PA = [(0, 74), (1.5, 75), (2, 74), (3, 72), (4, 70), (6, 69)]
    PB = [(0, 74), (1.5, 75), (2, 74), (3, 72), (4, 70), (6, 68)]
    for ph_i, (ph_notes, b0, g) in enumerate([(PA, 1, 0.14), (PB, 3, 0.16), (PA, 5, 0.19), (PB, 7, 0.22)]):
        for (bt, m) in ph_notes:
            if A0 + (b0 - 1) * bar + bt * beat + 0.3 > L: continue
            pn = -0.35 if (bt * 2) % 2 else 0.35
            add(buf, A0 + (b0 - 1) * bar + bt * beat, musicbox(m, 2.4, 1 + 0.4 * ph_i), g, pan=pn)
            if ph_i >= 2: add(buf, A0 + (b0 - 1) * bar + bt * beat, musicbox(m - 12, 2.4, 1.2), g * 0.7, pan=-pn)   # 近づくと 1 オクターブ下も重なる
    # 目の前（残り 6 秒＝小節 6 から）：D3 の震える弦と、ざあっという雑音がふくらむ
    ramp = np.clip((t - (A0 + 18)) / 6, 0, 1)
    tr = np.interp(t, [A0 + 18, L], [5, 10])
    add(buf, 0, cluster(L, [50, 56], ramp ** 1.3, trem=tr, cutoff=2200), 0.12, pan=-0.1)
    add(buf, A0 + 18, riser(6.0, 500, 6500), 0.060)

    # ささやき（人の声のような息）を、前ぶれの間だけうっすら。ラジオのノイズは近づくほど増える
    wh = whisper(L, seed=5) * np.clip((t - A0) / 6, 0, 1)
    add(buf, 0, wh, 0.05, pan=0.0)
    crackles(buf, L, lambda tt: 1.0 + 9.0 * (tt / L) ** 1.5, 0.045)
    return finish(buf, 0.11, loop=False, echo=0.30, echo_sec=beat * 0.75)

# ---------- 曲 2：店の中（16 秒ループ） ----------
def shop():
    L = 16.0; N = int(L * SR); buf = np.zeros((N, 2)); t = np.arange(N) / SR
    beat = 1.0; bar = 4.0                                 # 60 bpm。4 小節
    lfo = 0.75 + 0.25 * np.sin(2 * np.pi * t / 8.0)       # 8 秒周期（16 秒に 2 回）
    add(buf, 0, drone(L, 38, 1.0, lfo, loop=True), 0.13)
    add(buf, 0, drone(L, 44, 1.0, lfo, loop=True), 0.06, pan=0.1)
    add(buf, 0, cluster(L, [50, 51, 56], lfo, trem=1 / 8.0, loop=True), 0.085)
    add(buf, 0, cluster(L, [57, 62, 66], 0.6 + 0.4 * np.sin(2 * np.pi * t / 16.0 + 1.0), trem=0.25, loop=True, cutoff=1800), 0.060, pan=0.2)

    # 心音：落ち着いた間隔（1.6 秒）。ドクンの音量は一定
    heartbeat(buf, [k * SHOP_HB for k in range(int(L / SHOP_HB))], lambda tt: 0.20, wrap=True)

    # オルゴール：A と B を 8 秒ずつ。Bの終わりがトライトーン＝解決しないままループの頭へ戻る
    PA = [(0, 74), (1.5, 75), (2, 74), (3, 72), (4, 70), (6, 69)]
    PB = [(0, 74), (1.5, 75), (2, 74), (3, 72), (4, 70), (6, 68)]
    for off, notes, g in [(0.0, PA, 0.17), (8.0, PB, 0.18)]:
        for (bt, m) in notes:
            add(buf, off + bt * beat, musicbox(m, 3.0, 1.0), g, pan=(-0.35 if (bt * 2) % 2 else 0.35), wrap=True)

    # 店のざわめき（ささやき）と、ときどき鳴るコイン、ラジオのノイズ
    add(buf, 0, whisper(L, loop=True, seed=7), 0.06)
    for ct, cm in [(2.3, 100), (5.1, 104), (7.7, 98), (11.9, 106), (13.4, 100)]:
        add(buf, ct, coin(cm), 0.040, pan=(-0.5 if cm % 2 else 0.5), wrap=True)
    crackles(buf, L, lambda tt: 2.5, 0.040, wrap=True)
    return finish(buf, 0.11, loop=True, echo=0.28, echo_sec=0.75)

def write(name, buf):
    pcm = (buf * 32767).astype('<i2')
    with wave.open(os.path.join(OUT, name), 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
    print(name, round(len(buf) / SR, 1), 's  peak', round(float(np.abs(buf).max()), 3), ' rms', round(float(np.sqrt((buf ** 2).mean())), 3))

if __name__ == '__main__':
    write('11-blackmarket-approach.wav', approach())
    write('12-blackmarket-shop.wav', shop())
