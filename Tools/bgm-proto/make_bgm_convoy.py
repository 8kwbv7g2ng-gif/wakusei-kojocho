"""商船団 (convoy) 用の BGM の試作 (Issue #266。第 2 版＝「かっこいい」方向に作り直し)。

3 つ作る。make_bgm_planetsong.py と同じ作り方 (numpy だけで波形を作る。リバーブは scipy の FFT たたみこみ)。
  convoy_omen.wav ... 前兆の曲 (6 秒 + 余韻 1.2 秒、ループなし)。ふだんの曲から切り替わって鳴り始める。
  convoy_main.wav ... 来た〜通りかかる間の曲 (18.0 秒 = 来た 1 小節 2.0 秒 + ループ 8 小節 16.0 秒)。
                      ループ点は 2.0 秒 → 18.0 秒 (18.0 秒に来たら 2.0 秒に戻る。継ぎ目の段差なし)。
  convoy_deal.wav ... 取引成立の音 (約 1.5 秒)。店で品物を買った瞬間に 1 回だけ鳴らす。

曲の狙い (商船団 = 荷を満載した大船団が、重い汽笛とともに航路を押し通る。よいこと。第 1 版の「港の行進」より、疾走感とド迫力):
  - A マイナー、テンポ 120 (1 拍 0.5 秒・1 小節 2.0 秒)。Am → F → C → G → Am → F → G → E の 8 小節
  - 四つ打ちのキック・スネア＋クラップ・8 分裏のハット・16 分の細かいハット。ベース／パッド／アルペジオはキックに合わせて
    「ぐっ」と凹む (サイドチェイン)。これで押し出される感じが出る
  - リード: のこぎり波 3 本を少しずらして重ねた太い音。ディレイ付き。1〜4 小節は低めの主題、5〜8 小節は高く激しく
  - ブラスのスタブ (和音の短い一打) を裏拍に。8 小節目の終わりにスネアのフィル
  - 前兆: 遠い汽笛 → 航路の灯のベル → 3.5 秒からスネアのロールがだんだん細かく → 上がっていくライザー → 5.9 秒で一瞬だけ引いて、
          6.0 秒の本編の頭で爆発 (画面の白いフラッシュと同じ時刻)
  - 来た (0.00・0.75 秒): 汽笛 2 回 (画面の衝撃波と同じ時刻) + クラッシュ + 低い爆発音 + キック。1 秒からスネアのフィルで本編へ
  - 怪しい商船団 (D のフリジアン・BPM 90・暗い) とは調・テンポ・音色が全部ちがう

時刻の一覧 (画面と同じ。Tools/design-mock-event-fx/index.html の CV と揃える):
  前兆の汽笛 0.3 / 3.3 秒、航路の灯 OM_BEACONS (10 個)、来た 6.0 秒 (本編の 0 秒)
  来た: 汽笛 0.00 / 0.75 秒。ループ: 1 拍 (0.5 秒) ごとにキック＝画面の灯が流れる・小節の頭 (2.0 秒ごと) で船の灯が光る
  旋律 MELODY_BEATS の音の時刻に、画面ではコンテナ船から荷の粒が 1 つ昇る (--js で JS の配列を出す)

使い方: python3 make_bgm_convoy.py --check  → このフォルダに wav を書き、数値の確認を出す。
ゲームには ogg にして使う:
  ffmpeg -i convoy_omen.wav -c:a libvorbis -q:a 2 convoy_omen.ogg   (main・deal も同じ)
モックには軽くするため、モノラル・22kHz で埋め込んでいる:
  ffmpeg -i convoy_main.wav -ac 1 -ar 22050 -c:a libvorbis -q:a 0 mock_main.ogg
"""
import numpy as np, wave, os, sys
from scipy.signal import fftconvolve

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
BPM = 120
BEAT = 60 / BPM          # 0.5 秒
BAR = BEAT * 4           # 2.0 秒
OMEN_SEC = 6.0
OMEN_TAIL = 1.2
INTRO_SEC = BAR          # 来た 1 小節
LOOP_BARS = 8
LOOP_SEC = BAR * LOOP_BARS     # 16.0 秒
MAIN_SEC = INTRO_SEC + LOOP_SEC  # 18.0 秒
OM_HORNS = [(0.3, 1.6), (3.3, 1.5)]                                  # 前兆の遠い汽笛 (時刻, 長さ)
OM_BEACONS = [0.6, 1.5, 2.3, 3.0, 3.6, 4.1, 4.55, 4.95, 5.3, 5.6]     # 航路の灯 (画面と同じ)
OM_BELLS = [69, 71, 73, 76, 78, 81, 83, 85, 88, 90]
ARRIVE_HORNS = [(0.0, 0.62), (0.75, 1.3)]                            # 来たときの汽笛 2 回
# 小節ごとの和音 (ベースの音, 和音の音)。Am F C G Am F G E
CHORDS = [
    (45, [57, 60, 64]), (41, [53, 57, 60]), (48, [55, 60, 64]), (43, [55, 59, 62]),
    (45, [57, 60, 64]), (41, [53, 57, 60]), (43, [55, 59, 62]), (40, [56, 59, 62, 64]),
]
# リードの旋律 (拍, MIDI, 長さ[拍])。1〜4 小節 = 低めの主題、5〜8 小節 = 高く激しい繰り返し
MELODY_BEATS = [
    (0, 76, 1), (1, 74, .5), (1.5, 72, .5), (2, 76, 1), (3, 79, 1),
    (4, 77, 1.5), (5.5, 76, .5), (6, 72, 1), (7, 69, 1),
    (8, 79, 1), (9, 76, .5), (9.5, 79, .5), (10, 84, 1.5), (11.5, 83, .5),
    (12, 74, .5), (12.5, 79, .5), (13, 83, 1.5), (14.5, 81, .5), (15, 79, 1),
    (16, 81, 1), (17, 84, .5), (17.5, 81, .5), (18, 76, 1), (19, 81, 1),
    (20, 84, 1.5), (21.5, 81, .5), (22, 77, 1), (23, 81, 1),
    (24, 83, 1), (25, 79, .5), (25.5, 83, .5), (26, 86, 1.5), (27.5, 83, .5),
    (28, 83, 1), (29, 80, .5), (29.5, 83, .5), (30, 88, 1.5), (31.5, 86, .5),
]
MELODY = [(b * BEAT, m, d * BEAT) for b, m, d in MELODY_BEATS]


def freq(m):
    return 440 * 2 ** ((m - 69) / 12)


def new(sec):
    return np.zeros((int(sec * SR), 2))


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


# ---------- 音色 ----------
def saw(m, dur, fc=3000, dets=(-10, 0, 10), vib=0.0, attack=0.005, release=0.06):
    """のこぎり波 (倍音を fc まで足し合わせる)。dets の分だけ少しずらして重ねて太くする。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for v, c in enumerate(dets):
        f0 = freq(m) * 2 ** (c / 1200)
        vibr = 1 + vib * np.sin(2 * np.pi * 5.5 * t + v) * np.minimum(1, t / 0.15)
        ph = 2 * np.pi * np.cumsum(f0 * vibr) / SR
        K = int(max(1, min(fc / f0, 26)))
        for k in range(1, K + 1):
            out += np.sin(k * ph + v * 1.3) / k
    return out * env_ar(n, attack, release) / len(dets)


def horn(m, dur, bright=1.0, attack=0.12, release=0.35, seed=0):
    """汽笛: 真鍮のような持続音。5 度上を少し重ねる。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for v, (dm, g) in enumerate(((0, 1.0), (7, 0.55))):
        f0 = freq(m + dm) * (1 + 0.0025 * np.sin(2 * np.pi * 4.6 * t + seed + v))
        ph = 2 * np.pi * np.cumsum(f0) / SR
        for k in range(1, 14):
            a = g / k ** (1.9 - 0.7 * bright) * (0.45 if k == 1 else 1.0)
            if k * freq(m + dm) > 5000:
                break
            out += a * np.sin(k * ph + 0.3 * k)
    out *= env_ar(n, attack, release) * (0.85 + 0.15 * np.minimum(1, t / 0.25))
    return out / 4.0


def pluck(m, dur, decay=7.0, bright=0.3):
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + bright * np.sin(2 * ph) * np.exp(-t * 9) + 0.08 * np.sin(3 * ph) * np.exp(-t * 14)
    return s * np.minimum(1, t / 0.004) * np.exp(-t * decay)


def bell(m, dur, decay=3.2):
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + 0.30 * np.sin(2.76 * ph) * np.exp(-t * 6) + 0.10 * np.sin(5.4 * ph) * np.exp(-t * 12)
    return s * np.minimum(1, t / 0.003) * np.exp(-t * decay)


def kick(dur=0.34):
    t = np.arange(int(dur * SR)) / SR
    f = 46 + 130 * np.exp(-t * 38)
    ph = 2 * np.pi * np.cumsum(f) / SR
    click = np.sin(2 * np.pi * 1800 * t) * np.exp(-t * 300) * 0.4
    return (np.sin(ph) * np.exp(-t * 9) + click) * np.minimum(1, t / 0.0015)


def boom(dur=1.5):
    """低い爆発音 (来た・取引成立の瞬間)。"""
    t = np.arange(int(dur * SR)) / SR
    f = 34 + 60 * np.exp(-t * 6)
    ph = 2 * np.pi * np.cumsum(f) / SR
    return np.sin(ph) * np.exp(-t * 2.4) * np.minimum(1, t / 0.004)


def noise(rng, n, hp=1):
    x = rng.standard_normal(n)
    for _ in range(hp):
        x = np.diff(np.concatenate([[0], x]))
    return x / (2 ** hp)


def snare(rng, dur=0.26):
    n = int(dur * SR)
    t = np.arange(n) / SR
    body = np.sin(2 * np.pi * 190 * t * (1 + 0.35 * np.exp(-t * 40))) * np.exp(-t * 24) * 0.7
    return (noise(rng, n, 1) * 1.6 * np.exp(-t * 16) + body) * np.minimum(1, t / 0.001)


def clap(rng):
    n = int(0.3 * SR)
    t = np.arange(n) / SR
    x = noise(rng, n, 1) * 1.4
    e = sum(np.exp(-np.maximum(0, t - d) * 60) * (t >= d) for d in (0, 0.011, 0.022)) * 0.5 + np.exp(-t * 17) * 0.5 * (t > 0.03)
    return x * e


def hat(rng, dur, decay):
    n = int(dur * SR)
    t = np.arange(n) / SR
    return noise(rng, n, 2) * np.exp(-t * decay) * np.minimum(1, t / 0.0008) * 1.5


def crash(rng, dur=2.4):
    n = int(dur * SR)
    t = np.arange(n) / SR
    return noise(rng, n, 2) * np.exp(-t * 1.7) * np.minimum(1, t / 0.002) * 1.4


def riser(rng, dur, f0=250):
    """上がっていくライザー: 雑音がだんだん大きく + 滑り上がる音。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    u = t / dur
    nz = noise(rng, n, 1) * 1.2 * u ** 2.2
    f = f0 * (9 ** u)
    sw = np.sin(2 * np.pi * np.cumsum(f) / SR) * 0.35 * u ** 2
    return nz + sw


def tail(buf, sec=1.5, wet=0.22, seed=266):
    """リバーブの尾だけを返す (元の音に足して使う)。"""
    rng = np.random.default_rng(seed)
    n = int(sec * SR)
    t = np.arange(n) / SR
    out = np.zeros_like(buf)
    for ch in range(2):
        ir = rng.standard_normal(n) * np.exp(-t * 3.6)
        ir = np.convolve(ir, np.ones(5) / 5, mode='same')
        ir[0] = 0
        ir /= np.sqrt(np.sum(ir ** 2))
        out[:, ch] = fftconvolve(buf[:, ch], ir)[:len(buf)] * wet
    return out


def shifted(buf, sec):
    k = int(sec * SR)
    o = np.zeros_like(buf)
    o[k:] = buf[:-k]
    return o


def pump(n, depth, tau=0.11, from_sec=0.0):
    """サイドチェイン: 1 拍の頭で音が凹み、すぐ戻る。"""
    t = np.arange(n) / SR
    e = 1 - depth * np.exp(-(t % BEAT) / tau)
    e[t < from_sec] = 1
    return e[:, None]


def master(buf, drive=1.35):
    return np.tanh(buf * drive)


# ---------- 前兆の曲 ----------
def omen_track():
    total = OMEN_SEC + OMEN_TAIL
    buf = new(total)
    t = np.arange(len(buf)) / SR
    rng = np.random.default_rng(2661)
    # 遠い汽笛 2 回 (A2+E3)。1 回目は遠くこもって、2 回目は少し近い
    for k, (t0, d) in enumerate(OM_HORNS):
        h = horn(45, d, bright=0.25 + 0.3 * k, attack=0.3, release=0.6, seed=k)
        w = 9 - 4 * k
        h = np.convolve(h, np.ones(w) / w, mode='same')
        add(buf, t0, h, 0.36 + 0.14 * k, pan=0.5 - 0.2 * k)
        add(buf, t0, boom(1.0), 0.10 + 0.08 * k)
    # 航路の灯のベル (A のペンタで昇る) + 小さな低い一打
    for k, t0 in enumerate(OM_BEACONS):
        p = 0.6 - 1.2 * k / (len(OM_BEACONS) - 1)
        add(buf, t0, bell(OM_BELLS[k], 1.4, decay=4.0), 0.08 + 0.012 * k, pan=p)
        add(buf, t0, pluck(OM_BELLS[k] - 12, 0.5, 10.0), 0.05, pan=p)
        add(buf, t0, boom(0.5), 0.05 + 0.012 * k)
    # 低いうなり (A の持続のこぎり波) がだんだん大きく
    n_p = int((total - 1.2) * SR)
    pad = saw(33, total - 1.2, fc=700, dets=(-8, 0, 8), attack=2.5, release=0.8)
    pad = pad[:n_p] * (np.arange(len(pad[:n_p])) / n_p) ** 1.5
    add(buf, 1.2, pad, 0.20)
    # スネアのロール (3.5 秒から。間隔がだんだん縮む)
    ts, step, g = 3.5, 0.25, 0.06
    while ts < 5.95:
        add(buf, ts, snare(rng, 0.18), g, pan=0.0)
        ts += step
        g = min(0.26, g + 0.012)
        if ts > 4.5:
            step = 0.125
        if ts > 5.5:
            step = 0.0625
    # 4.5 秒からキック (だんだん強く)
    for k, t0 in enumerate([4.5, 5.0, 5.5, 5.75]):
        add(buf, t0, kick(), 0.22 + 0.07 * k)
    # ハット (3 秒から 8 分、5 秒から 16 分)
    h = 3.0
    while h < 5.95:
        add(buf, h, hat(rng, 0.06, 60), 0.06 + 0.05 * (h - 3.0) / 3.0, pan=0.3 if int(h * 8) % 2 else -0.3)
        h += 0.25 if h < 5.0 else 0.125
    # ライザー (2.8 秒から 6.0 秒へ)
    add(buf, 2.8, riser(rng, 3.2), 0.30)
    # 5.9 秒で一瞬だけ引く (本編の頭の爆発を目立たせる)
    dip = 1 - 0.7 * np.clip(1 - np.abs(t - 5.95) / 0.07, 0, 1) * (t > 5.88)
    buf *= dip[:, None]
    tailfade = np.where(t > OMEN_SEC, np.clip(1 - (t - OMEN_SEC) / OMEN_TAIL, 0, 1), 1)
    buf *= tailfade[:, None]
    buf = buf + tail(buf, 1.6, 0.25)
    buf *= tailfade[:, None]
    m = master(buf, 1.2)
    return m / np.max(np.abs(m)) * 0.46


# ---------- 本編の曲 ----------
def add_bar(S, base, bar):
    """1 小節ぶんの伴奏 (ドラム・ベース・パッド・スタブ・アルペジオ)。S は stems の dict。"""
    rng = np.random.default_rng(1000 + bar)
    bass, tri = CHORDS[bar]
    last = bar == 7
    # ドラム
    for b in range(4):
        t0 = base + b * BEAT
        add(S['dr'], t0, kick(), 0.40)
        if b % 2 == 1:
            add(S['dr'], t0, snare(rng), 0.30, pan=0.05)
            add(S['dr'], t0, clap(rng), 0.16, pan=-0.1)
        add(S['dr'], t0 + BEAT / 2, hat(rng, 0.28, 11), 0.050, pan=0.3)      # 裏拍の開いたハット
        for q in (0, 2):                                                   # 16 分の細かいハット (弱く)
            add(S['dr'], t0 + q * BEAT / 4, hat(rng, 0.05, 70), 0.026, pan=-0.25)
    if bar % 4 == 3 and not last:
        add(S['dr'], base + 3.75 * BEAT, kick(), 0.30)
    if last:   # 8 小節目の終わりのフィル (スネア 16 分・だんだん強く)
        for q in range(4):
            add(S['dr'], base + (3 + q / 4) * BEAT, snare(rng, 0.14), 0.12 + 0.07 * q)
    # ベース (8 分。1 拍目と 3 拍目の頭は根音、あいだは 1 オクターブ上)
    pat = [0, 12, 0, 12, 0, 12, 7, 12]
    for k, o in enumerate(pat):
        add(S['bs'], base + k * BEAT / 2, saw(bass + o, 0.22, fc=1300, dets=(0,), attack=0.004, release=0.05), 0.26)
    for b in range(4):
        t = np.arange(int(0.5 * SR)) / SR
        add(S['bs'], base + b * BEAT, np.sin(2 * np.pi * freq(bass) * t) * np.exp(-t * 3.5), 0.20)
    # パッド (のこぎり 3 本の和音。小節をまたいでつなぐ)
    for k, m in enumerate(tri):
        add(S['pd'], base - 0.05, saw(m, BAR + 0.15, fc=1400, attack=0.1, release=0.25), 0.070, pan=(-0.5, 0.0, 0.5, 0.2)[k % 4])
    # ブラスのスタブ (裏拍。5〜8 小節は強く)
    st_g = 0.10 if bar < 4 else 0.14
    for tb in (0.5, 1.5, 2.5, 3.5):
        for m in tri:
            sig = saw(m + 12, 0.2, fc=2600, dets=(-7, 7), attack=0.004, release=0.08)
            sig *= np.exp(-np.arange(len(sig)) / SR * 8)
            add(S['st'], base + tb * BEAT, sig, st_g / len(tri) * 2, pan=0.0)
    # アルペジオ (16 分。弱い)
    tones = [tri[0] + 12, tri[1] + 12, tri[2] + 12, tri[0] + 24]
    for k in range(16):
        m = tones[[0, 1, 2, 3, 2, 1, 2, 1][k % 8]]
        add(S['ar'], base + k * BEAT / 4, pluck(m, 0.22, 16.0, 0.6), 0.052, pan=0.55 if k % 2 else -0.55)


def add_melody(S, base):
    for (t0, m, d) in MELODY:
        hi = t0 >= BAR * 4
        add(S['ld'], base + t0, saw(m, d + 0.06, fc=3600 if hi else 3000, vib=0.004, attack=0.006, release=0.07), 0.22 if hi else 0.20)
        if hi:
            add(S['ld'], base + t0, saw(m - 12, d + 0.06, fc=1500, dets=(0,), attack=0.006, release=0.07), 0.07)


def main_track():
    n_total = INTRO_SEC + LOOP_SEC * 3 + 2.0
    S = {k: new(n_total) for k in ('dr', 'bs', 'pd', 'st', 'ar', 'ld', 'fx')}
    rng = np.random.default_rng(266)
    # ---- 来た (1 小節) ----
    for k, (t0, d) in enumerate(ARRIVE_HORNS):
        add(S['fx'], t0, horn(57, d, bright=0.95, attack=0.04, release=0.18, seed=10 + k), 0.38, pan=0.15)
        add(S['fx'], t0, horn(45, d, bright=0.6, attack=0.04, release=0.18, seed=12 + k), 0.32, pan=-0.15)
        for m in (45, 52, 57):    # A のパワーコード (のこぎり) で厚く
            add(S['fx'], t0, saw(m, min(d, 0.9), fc=2200, attack=0.01, release=0.25), 0.13)
        add(S['dr'], t0, kick(0.4), 0.62)
    add(S['fx'], 0.0, crash(rng, 2.0), 0.20)
    add(S['fx'], 0.0, boom(1.6), 0.45)
    for q, t0 in enumerate([1.0, 1.25, 1.5, 1.625, 1.75, 1.8125, 1.875, 1.9375]):   # スネアのフィルで本編へ
        add(S['dr'], t0, snare(rng, 0.14), 0.10 + 0.045 * q)
    for k, m in enumerate([69, 73, 76, 81, 85, 88]):
        add(S['fx'], 0.5 + k * 0.1, bell(m, 1.2, decay=3.6), 0.06, pan=0.5 - 0.2 * k)
    # ---- ループ (8 小節 × 3 コピー。2 コピー目を取り出す) ----
    for c in range(3):
        base = INTRO_SEC + c * LOOP_SEC
        for b in range(LOOP_BARS):
            add_bar(S, base + b * BAR, b)
        add_melody(S, base)
        add(S['dr'], base, crash(np.random.default_rng(77), 2.2), 0.13)         # ループの頭のクラッシュ
    n = len(S['dr'])
    ld = S['ld'] + shifted(S['ld'], 0.375) * 0.32 + shifted(S['ld'], 0.75) * 0.14   # ディレイ (付点 8 分)
    body = (S['dr'] + S['bs'] * pump(n, 0.55, from_sec=INTRO_SEC) + S['pd'] * pump(n, 0.80, from_sec=INTRO_SEC)
            + S['ar'] * pump(n, 0.40, from_sec=INTRO_SEC) + S['st'] + ld + S['fx'])
    wet = S['pd'] * pump(n, 0.80, from_sec=INTRO_SEC) * 0.8 + ld * 0.8 + S['st'] * 0.8 + S['fx'] * 0.5
    buf = master(body + tail(wet, 1.6, 0.35), 1.4)
    intro = buf[:int(INTRO_SEC * SR)]
    s0 = int((INTRO_SEC + LOOP_SEC) * SR)
    L = int(LOOP_SEC * SR)
    loop = buf[s0:s0 + L]
    loop_next = buf[s0 + L:s0 + 2 * L]
    out = np.concatenate([intro, loop])
    scale = 0.78 / np.max(np.abs(out))
    out = out * scale
    out *= np.minimum(1, np.arange(len(out)) / (0.004 * SR))[:, None]
    return out, loop * scale, loop_next * scale


def deal_track():
    """取引成立: 低い爆発音 + A のブラスの一打 + ベル 2 音 + コイン 3 つ (だんだん高く)。"""
    rng = np.random.default_rng(2662)
    buf = new(1.5)
    add(buf, 0.0, boom(1.2), 0.60)
    add(buf, 0.0, kick(0.4), 0.45)
    add(buf, 0.0, crash(rng, 1.0), 0.10)
    for m in (57, 64, 69):
        add(buf, 0.0, saw(m, 0.5, fc=2800, attack=0.004, release=0.2), 0.14)
    add(buf, 0.10, bell(81, 1.2, decay=4.0), 0.26, pan=-0.2)
    add(buf, 0.22, bell(88, 1.1, decay=4.0), 0.24, pan=0.2)
    for k, m in enumerate((93, 97, 100)):
        add(buf, 0.40 + k * 0.09, bell(m, 0.6, decay=8.0), 0.15 - 0.03 * k, pan=0.3 - 0.3 * k)
    buf = buf + tail(buf, 1.0, 0.22)
    buf *= np.minimum(1, np.arange(len(buf))[::-1] / (0.2 * SR))[:, None]
    buf = master(buf, 1.3)
    return buf / np.max(np.abs(buf)) * 0.7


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
    if '--js' in sys.argv:
        print('var CV_MEL=[' + ','.join(('%g' % b) for b, _, _ in MELODY_BEATS) + '];')
        sys.exit(0)
    omen = omen_track()
    main, loop, loop_next = main_track()
    deal = deal_track()
    write_wav(os.path.join(OUT, 'convoy_omen.wav'), omen)
    write_wav(os.path.join(OUT, 'convoy_main.wav'), main)
    write_wav(os.path.join(OUT, 'convoy_deal.wav'), deal)
    print('omen %.2f 秒 / main %.2f 秒 / deal %.2f 秒' % (len(omen) / SR, len(main) / SR, len(deal) / SR))
    if '--check' in sys.argv:
        print('最大: omen %.3f main %.3f deal %.3f' % (np.max(np.abs(omen)), np.max(np.abs(main)), np.max(np.abs(deal))))
        print('先頭: omen %.5f main %.5f / 末尾: omen %.5f deal %.5f' % (abs(omen[0, 0]), abs(main[0, 0]), abs(omen[-1, 0]), abs(deal[-1, 0])))
        print('音域 (200Hz以下・200〜2kHz・2kHz以上) omen %s main %s' % (
            ['%.0f%%' % (100 * p) for p in band_power(omen)], ['%.0f%%' % (100 * p) for p in band_power(main)]))
        d = np.max(np.abs(loop[:4000] - loop_next[:4000]))
        print('ループ継ぎ目: 2 コピー目の頭と 3 コピー目の頭の最大差 %.6f' % d)
        j = abs(main[-1, 0] - main[int(INTRO_SEC * SR), 0])
        print('ループ継ぎ目の段差: 末尾と 2.0 秒の差 %.5f (前後の 1 サンプルの動き %.5f)' % (j, abs(main[-1, 0] - main[-2, 0])))
        r = lambda a, b: np.sqrt(np.mean(main[int(a * SR):int(b * SR)] ** 2))
        print('音量 (実効値): 来た 0〜2 秒 %.3f / 2〜6 秒 %.3f / 12〜18 秒 %.3f' % (r(0, 2), r(2, 6), r(12, 18)))
        ro = lambda a, b: np.sqrt(np.mean(omen[int(a * SR):int(b * SR)] ** 2))
        print('前兆の音量 (実効値): 0〜2 秒 %.3f / 2〜4 秒 %.3f / 4〜6 秒 %.3f' % (ro(0, 2), ro(2, 4), ro(4, 6)))
