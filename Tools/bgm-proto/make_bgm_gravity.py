"""重力異常 (gravity) 用の BGM の試作 (Issue #236)。

2 曲を作る。make_bgm_planetsong.py / make_bgm_meteor.py と同じ作り方 (numpy だけで波形を作る。リバーブは scipy の FFT たたみこみ)。
  gravity_omen.wav ... 前兆の曲 (5.0 秒 + 余韻 1.2 秒、ループなし)。前兆 (= 今の Notice の 5 秒) の頭から鳴る。
  gravity_main.wav ... 来た〜効いている間の曲 (30.0 秒、ループなし。イベントの Active と同じ長さ)。

重力異常らしさの足し方 (2 回目の作り直し):
  - 重力のうなり: 低い根音が小節の頭の「ずん」で戻り、次の頭まで 1.1 半音ぶん垂れていく。2 本がゆっくりうなる
  - 引き込み: 小節の頭の 1.4 秒前から逆再生のような雑音がふくらみ、頭でぷつりと切れる (重さへ吸い込まれる)
  - こもり: 小節の頭から次の頭へ向けて音が暗くつぶれ、頭で一気にひらく
  - 垂れるガラス: おもりの 4 音は、鳴ったあとで少し下へ垂れる

曲の作りの狙い (重力異常 = 工場が重くなる。全工程の速さ −30%。悪いことが起きるが、30 秒で元に戻る):
  - 音域: D の低い音。D・Eb・F・G・A・Bb・C (フリジアン寄り) で、半音の「重さ」を出す。ただし低音だけだとスマホのスピーカーで
          鳴らないので、低い脈には 2・3 倍音を足している (音程が下がっていく丸い一打)
  - 前兆: ドラムなし。低い持続音 (D と A) がだんだん大きくなり、画面の「ずん」の 5 回 (間がつまる) に低い一打が鳴る。
          3.0 秒から音程が下へ沈んでいく筋 (画面の下の赤が深くなる) と、低い風。5.0 秒で切れて本編の頭へ
  - 来た (0.00・0.25・0.50 秒): 画面の「∨」の筋 3 本に合わせた、高い所から下へ落ちる音 + 大きな低い一打 + 低い雑音の衝撃 + 暗い和音
  - 本編: テンポ 64、1 小節 3.75 秒の 8 小節 (= 30.0 秒)。小節の頭に低い一打 (画面の「沈み」と同じ時刻)。
          和音は D → D → Bb → Bb → C → C → D → D の暗いパッド。「おもり」のように下りる 4 音のガラス (小節ごと)。
          最後の 1.2 秒 (28.8 秒〜) は重さが抜けて、音が上へ昇って消える (画面の「沈み」が戻る時刻と同じ)

時刻の一覧 (画面と同じ式。Tools/design-mock-gravity/index.html の GRAV と揃える):
  前兆の脈 1.6 / 2.8 / 3.7 / 4.3 / 4.7 秒、前兆の沈む筋 3.0〜5.0 秒、来た 5.0 秒 (本編の 0 秒)
  来た: 「∨」の筋 0.00 / 0.25 / 0.50 秒、小節の頭 = 3.75 秒ごと (0・3.75・7.5・…・26.25)、戻り 28.8 秒〜30.0 秒

使い方: python3 make_bgm_gravity.py  → このフォルダに wav を書く (--check で数値の確認も出す)。
ゲームやモックには ogg にして使う:
  ffmpeg -i gravity_omen.wav -c:a libvorbis -q:a 2 gravity_omen.ogg
  ffmpeg -i gravity_main.wav -c:a libvorbis -q:a 2 gravity_main.ogg
"""
import numpy as np, wave, os, sys
from scipy.signal import fftconvolve, lfilter, butter

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
BPM = 64
BEAT = 60 / BPM            # 0.9375 秒
BAR = BEAT * 4             # 3.75 秒
NBAR = 8
MAIN_SEC = BAR * NBAR      # 30.0 秒
OMEN_SEC = 5.0
OMEN_TAIL = 1.2            # 前兆の余韻 (本編の頭に重ねる)
OM_PULSES = [1.6, 2.8, 3.7, 4.3, 4.7]      # 前兆の脈 (画面の「ずん」と同じ時刻)
ARRIVE = [0.0, 0.25, 0.50]                 # 来たときの「∨」の筋 3 本
RELEASE = 28.8                             # 重さが抜けはじめる時刻 (画面の沈みが戻る)
# 小節ごとの和音 (低い根音, パッドの音)
CH_D = (38, [38, 45, 50, 53])      # D  (D A D F)
CH_B = (34, [34, 41, 46, 50])      # Bb (Bb F Bb D)
CH_C = (36, [36, 43, 48, 51])      # C  (C G C Eb)
CHORDS = [CH_D, CH_D, CH_B, CH_B, CH_C, CH_C, CH_D, CH_D]
IMPACTS = ['weight', 'crate', 'beam', 'rock', 'weight', 'crate', 'beam', 'rock']   # 画面の重い物と同じ順 (小節 0 は来たの大きな重り)
# 「おもり」の下りる 4 音 (小節の頭からの秒, MIDI)。偶数小節 = 長め・奇数小節 = Eb の寄り道
MOTIF_A = [(BEAT * 1.0, 69), (BEAT * 2.0, 67), (BEAT * 2.5, 65), (BEAT * 3.0, 62)]
MOTIF_B = [(BEAT * 1.0, 67), (BEAT * 2.0, 65), (BEAT * 2.5, 63), (BEAT * 3.0, 62)]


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


def pad(m, dur, attack=0.6, release=1.0, bright=0.62, seed=0):
    """暗いパッド。3 人ぶん少しずらした (±8 セント) のこぎり波ふうの倍音。高い倍音ほど急に小さい (こもった音)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for v, cents in enumerate((-8.0, 0.0, 8.0)):
        f0 = freq(m) * 2 ** (cents / 1200)
        vib = 1 + 0.0025 * np.sin(2 * np.pi * (0.35 + 0.07 * v) * t + seed * 1.3 + v * 2.0)
        ph = 2 * np.pi * np.cumsum(f0 * vib) / SR
        for k in range(1, 9):
            out += np.sin(k * ph + v) * bright ** (k - 1) / k ** 0.8
    return out * env_ar(n, attack, release) / 5.0


def boom(f0, f1, dur, decay=6.0, k=14.0):
    """音程が下がる丸い一打 (重い脈)。2・3 倍音を足して、スマホのスピーカーでも聞こえるようにする。"""
    t = np.arange(int(dur * SR)) / SR
    f = f1 + (f0 - f1) * np.exp(-t * k)
    ph = 2 * np.pi * np.cumsum(f) / SR
    s = 0.7 * np.sin(ph) + 0.8 * np.sin(2 * ph) * np.exp(-t * 3) + 0.5 * np.sin(3 * ph) * np.exp(-t * 6)
    return s * np.minimum(1, t / 0.004) * np.exp(-t * decay)


def noise(n, seed):
    return np.random.default_rng(seed).standard_normal(n)


def lowpass(x, fc, order=2):
    b, a = butter(order, fc / (SR / 2), btype='low')
    return lfilter(b, a, x)


def highpass(x, fc, order=2):
    b, a = butter(order, fc / (SR / 2), btype='high')
    return lfilter(b, a, x)


def bandpass(x, lo, hi, order=2):
    b, a = butter(order, [lo / (SR / 2), hi / (SR / 2)], btype='band')
    return lfilter(b, a, x)


def crash(dur, fc, decay, seed):
    """低い雑音の衝撃 (落ちた重い物の音)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    return lowpass(noise(n, seed), fc) * np.exp(-t * decay) * np.minimum(1, t / 0.003)


def fall(f_from, f_to, dur, decay=3.0, partial=0.35):
    """落ちる音: 高い所から下へ滑り降りる (ピッチが指数的に下がる)。画面の「∨」の筋が下へ落ちるのと同じ向き。"""
    t = np.arange(int(dur * SR)) / SR
    f = f_from * (f_to / f_from) ** (t / dur)
    ph = 2 * np.pi * np.cumsum(f) / SR
    s = np.sin(ph) + partial * np.sin(2 * ph) + 0.15 * np.sin(3 * ph)
    return s * np.minimum(1, t / 0.006) * np.exp(-t * decay)


def rise(m_from, m_to, dur, decay=2.4, partial=0.3):
    """戻りの音: 低い所から上へ昇る。重さが抜けていく。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m_from) * (freq(m_to) / freq(m_from)) ** (t / dur)
    ph = 2 * np.pi * np.cumsum(f) / SR
    s = np.sin(ph) + partial * np.sin(2 * ph)
    return s * np.minimum(1, t / 0.02) * np.exp(-t * decay)


def glass(m, dur, decay=3.4):
    """おもりのガラス (低めのベル)。非整数倍音で少し不穏。"""
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + 0.34 * np.sin(2.76 * ph) * np.exp(-t * 5) + 0.12 * np.sin(5.4 * ph) * np.exp(-t * 11)
    return s * np.minimum(1, t / 0.003) * np.exp(-t * decay)



def sub_drone(dur, roots, sag=1.1, gain_dip=0.45, seed=0):
    """重力のうなり: 低い根音が、小節の頭の「ずん」で元の高さに戻り、次の頭まで sag 半音ぶんだけ垂れていく。
    少しずらした 2 本でゆっくりうなる (うなり = 重さが揺れる)。2〜4 倍音を強くして、スマホのスピーカーでも聞こえるようにする。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    bar = np.minimum((t // BAR).astype(int), len(roots) - 1)
    tau = t - (t // BAR) * BAR
    f0 = np.array([freq(r) for r in roots])[bar]
    f = f0 * 2 ** (-(sag * (tau / BAR) ** 1.4) / 12)
    out = np.zeros(n)
    for det, g in ((1.0, 1.0), (1.011, 0.8)):
        ph = 2 * np.pi * np.cumsum(f * det) / SR
        out += g * (0.30 * np.sin(ph) + 0.70 * np.sin(2 * ph) + 0.8 * np.sin(3 * ph) + 0.6 * np.sin(4 * ph) + 0.5 * np.sin(5 * ph) + 0.35 * np.sin(6 * ph))
    swell = (1 - gain_dip) + gain_dip * (1 - np.exp(-tau * 2.0))        # 頭で引っこみ、次の頭へ向けてふくらむ
    return out * swell / 3.0


def pull(dur, seed):
    """引き込み: 逆再生のような雑音のふくらみ。だんだん明るく・大きくなり、「ずん」の直前でぷつりと切れる (重さへ吸い込まれる)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    u = t / dur
    nz = noise(n, seed)
    lo = bandpass(nz, 110, 500) * u ** 2.2 * 0.6
    mid = bandpass(nz, 500, 2600) * u ** 2.6 * 1.3
    hi = highpass(nz, 3000) * u ** 5.0
    s = lo + 0.8 * mid + 0.35 * hi
    return s * np.minimum(1, (dur - t) / 0.006)


def glass_sag(m, dur, drop=0.9, decay=3.4):
    """垂れるガラス: 鳴った音が、重さで少し下へ垂れていく (おもりの音)。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m) * 2 ** (-(drop * (1 - np.exp(-t * 2.2))) / 12)
    ph = 2 * np.pi * np.cumsum(f) / SR
    s = np.sin(ph) + 0.34 * np.sin(2.76 * ph) * np.exp(-t * 5) + 0.12 * np.sin(5.4 * ph) * np.exp(-t * 11)
    return s * np.minimum(1, t / 0.003) * np.exp(-t * decay)


def sink_filter(buf, starts, length, fc=520, depth=0.88):
    """こもり: 小節の頭から次の頭へ向けて、音がだんだん暗くこもっていく (重さにつぶされる)。頭で一気にひらく。"""
    lp = np.stack([lowpass(buf[:, 0], fc, 2), lowpass(buf[:, 1], fc, 2)], axis=1)
    t = np.arange(len(buf)) / SR
    w = np.zeros(len(buf))
    for b0 in starts:
        tau = t - b0
        m = (tau > 0.35) & (tau < length)
        w[m] = depth * ease_np((tau[m] - 0.35) / (length - 0.35 - 0.2))
    return buf * (1 - w[:, None]) + lp * w[:, None]


def ease_np(u):
    u = np.clip(u, 0, 1)
    return u * u * (3 - 2 * u)



def ring(partials, dur, decays, seed=0):
    """金属の鳴り: 整数でない倍音をいくつか重ねる (重り・鉄骨がぶつかった音)。"""
    t = np.arange(int(dur * SR)) / SR
    out = np.zeros(len(t))
    for (f, g), dc in zip(partials, decays):
        out += g * np.sin(2 * np.pi * f * t + seed) * np.exp(-t * dc)
    return out * np.minimum(1, t / 0.002)


def put(x, sig, i=0):
    m = min(len(sig), len(x) - i)
    if m > 0:
        x[i:i + m] += sig[:m]


def impact(kind, scale=1.0, seed=0):
    """物が落ちて着地した音 (画面の重い物と同じ時刻・同じ種類)。
    weight=低い鐘のような金属音 / crate=木の鈍い音 / beam=長く鳴る金属音 / rock=砕ける音"""
    if kind == 'weight':
        n = int(1.6 * SR)
        x = ring([(118, 1.0), (233, 0.6), (371, 0.45), (690, 0.25)], 1.6, [2.4, 3.2, 4.5, 7.0], seed)
        put(x, 0.9 * boom(95, 38, 1.0, decay=4.5))
        x[:int(0.25 * SR)] += bandpass(noise(int(0.25 * SR), seed + 1), 300, 3500) * np.exp(-np.arange(int(0.25 * SR)) / SR * 18) * 0.7
    elif kind == 'crate':
        n = int(0.9 * SR)
        x = np.zeros(n)
        put(x, 0.9 * boom(150, 62, 0.5, decay=9.0))
        x[:int(0.35 * SR)] += bandpass(noise(int(0.35 * SR), seed + 2), 160, 1100) * np.exp(-np.arange(int(0.35 * SR)) / SR * 14) * 1.2
        for k, d in enumerate((0.11, 0.19)):                    # 板のきしみ (小さな 2 回)
            i = int(d * SR)
            m = int(0.09 * SR)
            x[i:i + m] += bandpass(noise(m, seed + 3 + k), 500, 2200) * np.exp(-np.arange(m) / SR * 40) * 0.4
    elif kind == 'beam':
        n = int(2.2 * SR)
        x = ring([(262, 1.0), (703, 0.7), (1312, 0.45), (2050, 0.28), (3180, 0.15)], 2.2, [1.7, 2.2, 3.0, 4.4, 7.0], seed)
        x[:int(0.12 * SR)] += highpass(noise(int(0.12 * SR), seed + 4), 1500) * np.exp(-np.arange(int(0.12 * SR)) / SR * 40) * 0.8
        put(x, 0.8 * boom(110, 48, 0.8, decay=6.0))
    else:  # rock
        n = int(1.2 * SR)
        x = np.zeros(n)
        put(x, 1.0 * boom(120, 46, 0.7, decay=7.0))
        for k, d in enumerate((0.0, 0.05, 0.09, 0.15, 0.22, 0.31)):      # 砕ける小さな音
            i = int(d * SR)
            m = int(0.12 * SR)
            x[i:i + m] += lowpass(noise(m, seed + 10 + k), 3500 - 350 * k) * np.exp(-np.arange(m) / SR * (22 + 6 * k)) * (0.9 - 0.1 * k)
    return x * scale


def reverb(buf, sec=1.8, wet=0.28, seed=236):
    """暗い広がり。減衰する雑音を左右別に作り、たたみこむ (高い音ほど早く消える)。"""
    rng = np.random.default_rng(seed)
    n = int(sec * SR)
    t = np.arange(n) / SR
    out = buf * (1 - wet * 0.35)
    for ch in range(2):
        ir = rng.standard_normal(n) * np.exp(-t * 3.4)
        ir = lowpass(ir, 2600)
        ir[0] = 0
        ir /= np.sqrt(np.sum(ir ** 2))
        out[:, ch] += fftconvolve(buf[:, ch], ir)[:len(buf)] * wet
    return out


# ---------- 前兆の曲 ----------
def omen_track():
    total = OMEN_SEC + OMEN_TAIL
    buf = np.zeros((int(total * SR), 2))
    t = np.arange(len(buf)) / SR
    tailfade = np.where(t > OMEN_SEC, np.clip(1 - (t - OMEN_SEC) / OMEN_TAIL, 0, 1), 1)
    # 低い持続音 (D と A)。0 秒から静かに立ち上がり、だんだん大きくなる (画面の下の赤が深くなる)
    for k, (m, t0, g) in enumerate([(38, 0.0, 0.04), (50, 0.0, 0.20), (57, 0.8, 0.16), (62, 1.8, 0.13), (65, 2.8, 0.11)]):
        add(buf, t0, pad(m, OMEN_SEC - t0 + OMEN_TAIL, attack=2.2, release=OMEN_TAIL, bright=0.74, seed=k), g, pan=(0.0, -0.2, 0.2, -0.3, 0.3)[k])
    # 惑星の脈ではなく「重さの脈」(5 回。間がつまる)。画面の「ずん」と同じ時刻。だんだん強くなる
    for k, t0 in enumerate(OM_PULSES):
        add(buf, t0, boom(90 - 3 * k, 46, 0.75, decay=5.5), 0.13 + 0.04 * k)
        add(buf, t0, highpass(noise(int(0.12 * SR), 50 + k), 2500) * np.exp(-np.arange(int(0.12 * SR)) / SR * 38), 0.07 + 0.02 * k, pan=0.3 if k % 2 else -0.3)  # 砂ぼこりの小さな粒
    for k, (t0, sc) in enumerate([(3.7, 0.7), (4.3, 0.85), (4.7, 1.0)]):      # 前兆の最後に落ちる小さな岩 (画面と同じ時刻)
        add(buf, t0, impact('rock', 1.0, seed=60 + k), 0.10 * sc, pan=(-0.3, 0.3, 0.0)[k])
    # 3.0〜5.0 秒: 音程が下へ沈んでいく筋 (低い風と合わせて、5.0 秒で切れる。切れた所が「来た」の衝撃)
    n = int(2.0 * SR)
    tt = np.arange(n) / SR
    f = 520 * (95 / 520) ** (tt / 2.0)
    ph = 2 * np.pi * np.cumsum(f) / SR
    sweep = (np.sin(ph) + 0.4 * np.sin(2 * ph)) * (0.55 + 0.45 * np.sin(2 * np.pi * 7.5 * tt)) * np.clip(tt / 1.4, 0, 1) ** 2
    add(buf, 3.0, sweep, 0.15)
    wind = bandpass(noise(int(2.6 * SR), 7), 120, 700) * np.clip(np.arange(int(2.6 * SR)) / SR / 1.8, 0, 1) ** 2
    add(buf, 2.4, wind * np.minimum(1, (2.6 - np.arange(len(wind)) / SR) / 0.4), 0.30)
    # 重力のうなり: 3.0 秒から垂れはじめる低い音 (垂れる幅がだんだん大きくなる)。画面の下の赤が深くなるのと同じ向き
    nd = int(OMEN_SEC * SR)
    td = np.arange(nd) / SR
    fd = freq(38) * 2 ** (-(2.2 * (td / OMEN_SEC) ** 2.2) / 12)
    phd = 2 * np.pi * np.cumsum(fd) / SR
    drone = 0.3 * np.sin(phd) + 0.7 * np.sin(2 * phd) + 0.8 * np.sin(3 * phd) + 0.6 * np.sin(4 * phd) + 0.4 * np.sin(5 * phd)
    drone2 = 0.8 * (np.sin(2 * phd * 1.011) + 0.7 * np.sin(3 * phd * 1.011))
    add(buf, 0.0, (drone + drone2) * np.clip(td / 2.0, 0, 1) ** 1.6 / 3.0 * np.minimum(1, (OMEN_SEC - td) / 0.05), 0.18)
    # 引き込み: 「ずん」の直前ごとに、雑音がふくらんで切れる (だんだん長く・強く)
    for k, t0 in enumerate(OM_PULSES):
        d = 0.55 + 0.1 * k
        add(buf, t0 - d, pull(d, 70 + k), 0.06 + 0.025 * k, pan=0.0)
    add(buf, 2.6, pull(2.4, 79), 0.16)           # 来る直前 (5.0 秒でぷつりと切れる)
    buf *= tailfade[:, None]
    buf = reverb(buf, 1.6, 0.24)
    buf *= tailfade[:, None]
    return buf / np.max(np.abs(buf)) * 0.46


# ---------- 本編の曲 ----------
def add_bar(buf, base, bar):
    root, notes = CHORDS[bar]
    # 小節の頭の低い一打 (画面の「沈み」と同じ時刻)。3 拍目に小さな一打
    add(buf, base, boom(100, 44, 0.95, decay=5.0), 0.40)
    add(buf, base + BEAT * 2, boom(80, 46, 0.6, decay=7.0), 0.11)
    # 画面の重い物が着地した音 (小節ごとに 重り・箱・鉄骨・岩 の順)
    add(buf, base, impact(IMPACTS[bar], 1.0, seed=bar * 13), (0.20, 0.30, 0.18, 0.26, 0.20, 0.30, 0.18, 0.26)[bar], pan=(0.0, 0.2, -0.2, 0.15, 0.0, 0.2, -0.2, 0.15)[bar])
    # 暗いパッド (小節をまたいでつなぐ)
    add(buf, base - 0.15, pad(root, BAR + 0.9, attack=0.7, release=1.1, bright=0.6, seed=bar), 0.07)
    for k, m in enumerate(notes):
        add(buf, base - 0.15, pad(m + 12, BAR + 0.9, attack=0.7, release=1.1, bright=0.74 - 0.03 * k, seed=bar * 7 + k), (0.26, 0.20, 0.15, 0.12)[k], pan=(-0.25, 0.25, -0.4, 0.4)[k])
    # 砂ぼこりの小さな粒 (小節の頭と 3 拍目)
    for j, off in enumerate((0.05, BEAT * 2 + 0.05)):
        n = int(0.22 * SR)
        add(buf, base + off, bandpass(noise(n, 300 + bar * 2 + j), 1800, 5200) * np.exp(-np.arange(n) / SR * 18), 0.09, pan=0.4 if j else -0.4)
    # おもりの下りる 4 音 (ガラス + 短い撥弦)。最初の小節は 来た の衝撃があるので入れない
    if bar >= 1:
        motif = MOTIF_A if bar % 2 == 0 else MOTIF_B
        for k, (off, m) in enumerate(motif):
            if base + off > RELEASE:      # 重さが抜けはじめたら、旋律は止める
                continue
            add(buf, base + off, glass_sag(m + 12, 1.8, drop=0.9 + 0.2 * k, decay=3.2), 0.12, pan=(0.25, -0.25, 0.2, -0.2)[k])
            add(buf, base + off, glass(m, 1.2, decay=5.0), 0.08, pan=0.0)


def main_track():
    n_stream = int((MAIN_SEC + 3.0) * SR)
    buf = np.zeros((n_stream, 2))
    # ---- 来た (0〜3.75 秒): 「∨」の筋 3 本に合わせた落ちる音 + 大きな低い一打 + 低い雑音の衝撃 + 暗い和音 ----
    for k, t0 in enumerate(ARRIVE):
        add(buf, t0, fall(900 - 90 * k, 170, 0.95 - 0.1 * k, decay=3.0), 0.15 - 0.03 * k, pan=(-0.3, 0.3, 0.0)[k])
        add(buf, t0, fall(905 - 90 * k, 172, 0.95 - 0.1 * k, decay=3.0), 0.06, pan=(0.3, -0.3, 0.0)[k])
    add(buf, 0.0, boom(150, 36, 1.9, decay=2.8, k=10.0), 0.56)
    add(buf, 0.0, impact('weight', 1.0, seed=5), 0.42)                  # 来た: 大きな重りの着地
    add(buf, 0.02, ring([(74, 1.0), (151, 0.7), (247, 0.5), (470, 0.3)], 2.6, [1.3, 1.8, 2.6, 4.0]), 0.20)
    add(buf, 0.0, crash(2.2, 1500, 2.6, 11), 0.40)
    add(buf, 0.0, crash(0.5, 5200, 9.0, 12) * 0.5, 0.08, pan=0.2)
    for k, m in enumerate([50, 57, 62, 63, 69]):             # D A D Eb A (Eb が重さ)。1 オクターブ上げて、スマホでも聞こえるように
        add(buf, 0.0, pad(m, BAR + 0.9, attack=0.05, release=1.2, bright=0.76, seed=90 + k) * np.exp(-np.arange(int((BAR + 0.9) * SR)) / SR * 0.5), 0.30, pan=(-0.4, 0.4, -0.2, 0.2, 0.0)[k])
    # ---- 小節 (8 小節。1 小節目の頭の一打は上の衝撃が兼ねるので、重ねない) ----
    for b in range(NBAR):
        if b == 0:
            root, notes = CHORDS[0]
            add(buf, BEAT * 2, boom(80, 46, 0.6, decay=7.0), 0.11)
            add(buf, BAR - 0.15, pad(root, BAR + 0.9, attack=0.7, release=1.1, bright=0.6, seed=0), 0.07)
            for k, m in enumerate(notes):
                add(buf, BAR - 0.15, pad(m + 12, BAR + 0.9, attack=0.7, release=1.1, bright=0.74 - 0.03 * k, seed=k), (0.26, 0.20, 0.15, 0.12)[k], pan=(-0.25, 0.25, -0.4, 0.4)[k])
            continue
        add_bar(buf, b * BAR, b)
    # ---- 戻り (28.8〜30.0 秒): 重さが抜けて、音が上へ昇って消える ----
    add(buf, RELEASE, rise(50, 86, 1.2, decay=2.0), 0.15)
    add(buf, RELEASE + 0.02, rise(50.2, 86.2, 1.2, decay=2.0), 0.06, pan=0.3)
    for k, m in enumerate([74, 81, 86, 89]):
        add(buf, RELEASE + 0.6 + 0.07 * k, glass(m, 1.5, decay=3.4), 0.05, pan=(-0.3, 0.3, -0.15, 0.15)[k])
    # ---- 重力のうなり (30 秒つづく低い音。小節の頭に戻り、次の頭まで垂れる) ----
    roots = [CHORDS[b][0] - 12 for b in range(NBAR)] + [CHORDS[-1][0] - 12]
    dr = sub_drone(MAIN_SEC + 3.0, roots)
    dr *= np.where(np.arange(len(dr)) / SR > RELEASE, np.clip(1 - (np.arange(len(dr)) / SR - RELEASE) / 1.2, 0, 1), 1)
    add(buf, 0.0, dr, 0.20)
    # ---- 引き込み (小節の頭の 1.4 秒前から。2 小節目〜 8 小節目の頭へ吸い込まれる) ----
    for b in range(1, NBAR):
        add(buf, b * BAR - 1.4, pull(1.4, 400 + b), 0.20, pan=(-0.3, 0.3)[b % 2])
    # ---- こもり (小節の頭から次の頭へ向けて暗くつぶれる。頭で一気にひらく) ----
    buf = sink_filter(buf, [b * BAR for b in range(NBAR)], BAR)
    buf = reverb(buf, 1.8, 0.26)
    out = buf[:int(MAIN_SEC * SR)].copy()
    # 戻りに入ったら、パッドと一打の余韻を 28.8〜30.0 秒でなめらかに消す (30.0 秒で無音)
    t = np.arange(len(out)) / SR
    out *= np.where(t > RELEASE, np.clip(1 - (t - RELEASE) / (MAIN_SEC - RELEASE), 0, 1) ** 0.6, 1)[:, None]
    out = out / np.max(np.abs(out)) * 0.78
    ramp = np.minimum(1, np.arange(len(out)) / (0.004 * SR))     # 頭のプチ音を防ぐ (4 ms)
    out *= ramp[:, None]
    return out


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
    main = main_track()
    write_wav(os.path.join(OUT, 'gravity_omen.wav'), omen)
    write_wav(os.path.join(OUT, 'gravity_main.wav'), main)
    print('omen %.2f 秒 / main %.2f 秒' % (len(omen) / SR, len(main) / SR))
    if '--check' in sys.argv:
        print('最大: omen %.3f main %.3f' % (np.max(np.abs(omen)), np.max(np.abs(main))))
        print('先頭: omen %.5f main %.5f / 末尾: omen %.5f main %.5f' % (abs(omen[0, 0]), abs(main[0, 0]), abs(omen[-1, 0]), abs(main[-1, 0])))
        print('音域 (200Hz以下・200〜2kHz・2kHz以上) omen %s main %s' % (
            ['%.0f%%' % (100 * p) for p in band_power(omen)], ['%.0f%%' % (100 * p) for p in band_power(main)]))
        r = lambda a, b: np.sqrt(np.mean(main[int(a * SR):int(b * SR)] ** 2))
        print('音量 (実効値): 来た 0〜2 秒 %.3f / 4〜10 秒 %.3f / 15〜25 秒 %.3f / 28.8〜30 秒 %.3f' % (r(0, 2), r(4, 10), r(15, 25), r(28.8, 30)))
        ro = lambda a, b: np.sqrt(np.mean(omen[int(a * SR):int(b * SR)] ** 2))
        print('前兆の音量 (実効値): 0〜2 秒 %.3f / 2〜4 秒 %.3f / 4〜5 秒 %.3f' % (ro(0, 2), ro(2, 4), ro(4, 5)))
        # 小節の頭 (画面の「沈み」と同じ時刻) の一打が、その前 0.3 秒よりはっきり大きいか
        for k in (1, 4, 7):
            h = np.sqrt(np.mean(main[int(k * BAR * SR):int((k * BAR + 0.15) * SR)] ** 2))
            p = np.sqrt(np.mean(main[int((k * BAR - 0.45) * SR):int((k * BAR - 0.3) * SR)] ** 2))
            print('小節 %d の頭 (%.2f 秒) の音量 %.3f / 前 %.3f' % (k + 1, k * BAR, h, p))
