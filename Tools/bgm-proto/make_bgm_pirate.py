"""海賊の落とし物 (pirate) 用の BGM の試作 (Issue #260)。

3 つ作る。make_bgm_planetsong.py と同じ作り方 (numpy だけで波形を作る。リバーブは scipy の FFT たたみこみ)。
  pirate_omen.wav ... 前兆の曲 (6 秒 + 余韻 1.2 秒、ループなし)。ふだんの曲から切り替わって鳴り始める。
  pirate_main.wav ... 来た〜宝箱の力が効いている間の曲 (12.0 秒 = 来た 2 小節 2.4 秒 + ループ 8 小節 9.6 秒)。
                      ループ点は 2.4 秒 → 12.0 秒 (12.0 秒に来たら 2.4 秒に戻る。継ぎ目の段差なし)。
  pirate_open.wav ... 宝箱が開いたときの短い音 (1.6 秒。ミニゲームで蓋が開いた瞬間に 1 回)。

曲の作りの狙い (海賊の落とし物 = 海賊船が宝箱を落としていった。よいこと):
  - 舟歌ふうの 6/8 拍子 (ジグ)。1 小節 = 付点四分 2 つ = 1.2 秒 (付点四分 = 100)。D のドリア (D E F G A B C)
  - 楽器: アコーディオンふうのリード (のこぎり波 2 本を少しずらし、ふいごのゆれ)、はじく低音、
          太鼓 (ボーラン) のような低い一打を 1・4 拍目、小さなシェイカー、船の鐘
  - 前兆: リズムなし。低い持続音と波の音、船体のきしみ。遠くの口笛が旋律の頭を切れ切れに吹き、
          画面の脈 (角ブラケットの点滅) と同じ時刻に遠くの船の鐘が鳴る。だんだん近づく
  - 来た (0.00 秒): 船が頭上を通る低い風の音 → 0.55 秒から落ちる音 (下がる笛) → 1.15 秒に着地の一打と金貨の音
  - 本編: Dm → C → Dm → Am → Dm → C → F → A の 8 小節がループ。旋律はモックの MELODY と同じ表

時刻の一覧 (画面と同じ。Tools/design-mock-event-fx/index.html の PIRATE と揃える):
  前兆の脈 2.0 / 3.4 / 4.4 / 5.1 / 5.6 秒、前兆の口笛 1.2 / 2.6 / 3.8 / 4.9 秒、来た 6.0 秒 (本編の 0 秒)
  来た: 船が通る 0.15〜1.05 秒、宝箱が落ちる 0.55〜1.15 秒、着地 1.15 秒
  ループ: 2.4 秒から、1 小節 1.2 秒 × 8

使い方: python3 make_bgm_pirate.py  → このフォルダに wav を書く (--check で数値の確認も出す)。
ゲームやモックには ogg にして使う:
  ffmpeg -i pirate_omen.wav -c:a libvorbis -q:a 2 pirate_omen.ogg   (open・main も同じ)
"""
import numpy as np, wave, os, sys
from scipy.signal import fftconvolve, butter, sosfilt

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
BAR = 1.2                 # 6/8 の 1 小節
EIGHTH = BAR / 6          # 0.2 秒
OMEN_SEC = 6.0
OMEN_TAIL = 1.2
INTRO_BARS = 2
INTRO_SEC = BAR * INTRO_BARS      # 2.4 秒
LOOP_BARS = 8
LOOP_SEC = BAR * LOOP_BARS        # 9.6 秒
MAIN_SEC = INTRO_SEC + LOOP_SEC   # 12.0 秒
OM_PULSES = [2.0, 3.4, 4.4, 5.1, 5.6]
OM_NOTES = [(1.2, 69), (2.6, 74), (3.8, 76), (4.9, 77)]   # A4 D5 E5 F5
SHIP = (0.15, 1.05)
DROP = (0.55, 1.15)
LAND = 1.15
# 本編の旋律 (8 小節。1 小節 = 8 分音符 6 つ。(MIDI, 長さ=8 分音符の数))。モックの MELODY と同じ
MELODY = [
    [(69, 1), (74, 1), (74, 1), (76, 1), (77, 1), (76, 1)],   # Dm
    [(74, 1), (72, 1), (69, 1), (67, 1), (69, 1), (72, 1)],   # C
    [(74, 1), (76, 1), (77, 1), (81, 2), (79, 1)],            # Dm
    [(77, 1), (76, 1), (74, 1), (76, 3)],                     # Am
    [(69, 1), (74, 1), (77, 1), (81, 1), (77, 1), (74, 1)],   # Dm
    [(72, 1), (76, 1), (79, 1), (84, 1), (79, 1), (76, 1)],   # C
    [(77, 1), (79, 1), (81, 1), (82, 1), (81, 1), (79, 1)],   # F
    [(76, 1), (73, 1), (69, 1), (74, 3)],                     # A
]
# 小節ごとの和音 (低音の根音, 5 度, 和音の 3 音)
CHORDS = [
    (38, 45, [62, 65, 69]),   # Dm
    (36, 43, [60, 64, 67]),   # C
    (38, 45, [62, 65, 69]),   # Dm
    (33, 40, [60, 64, 69]),   # Am
    (38, 45, [62, 65, 69]),   # Dm
    (36, 43, [60, 64, 67]),   # C
    (41, 48, [60, 65, 69]),   # F
    (33, 40, [61, 64, 69]),   # A
]

rng = np.random.default_rng(260)


def hz(m):
    return 440.0 * 2 ** ((m - 69) / 12)


def buf(sec):
    return np.zeros((int(sec * SR) + 1, 2))


def add(out, t0, sig, pan=0.0, gain=1.0):
    i = int(round(t0 * SR))
    if i >= len(out):
        return
    if i < 0:
        sig = sig[-i:]
        i = 0
    n = min(len(sig), len(out) - i)
    l = np.cos((pan + 1) * np.pi / 4)
    r = np.sin((pan + 1) * np.pi / 4)
    out[i:i + n, 0] += sig[:n] * l * gain
    out[i:i + n, 1] += sig[:n] * r * gain


def env(n, a, d, s=1.0, r=None):
    """a 秒で立ち上がり、d 秒で s へ。r があれば最後の r 秒で 0 へ。"""
    t = np.arange(n) / SR
    e = np.where(t < a, t / max(a, 1e-4), s + (1 - s) * np.exp(-(t - a) / max(d, 1e-4)))
    if r:
        k = int(r * SR)
        if k > 0 and k < n:
            e[-k:] *= np.linspace(1, 0, k)
    return e


def lp(x, f, order=2):
    sos = butter(order, f / (SR / 2), btype='low', output='sos')
    return sosfilt(sos, x)


def bp(x, lo, hi, order=2):
    sos = butter(order, [lo / (SR / 2), hi / (SR / 2)], btype='band', output='sos')
    return sosfilt(sos, x)


def saw(f, n, ph=0.0):
    t = np.arange(n) / SR
    return 2 * ((f * t + ph) % 1.0) - 1


def reed(m, sec, vel=1.0, chord=False):
    """アコーディオンふうのリード。のこぎり波 2 本 (±7 セント) + 1 オクターブ下を少し。ふいごのゆれ 5.5Hz。"""
    n = int(sec * SR)
    f = hz(m)
    x = saw(f * 2 ** (7 / 1200), n) + saw(f * 2 ** (-7 / 1200), n, 0.31)
    if not chord:
        x += 0.35 * saw(f / 2, n, 0.12)
    t = np.arange(n) / SR
    x *= 1 + 0.12 * np.sin(2 * np.pi * 5.5 * t)
    x = lp(x, 2400 if not chord else 1800)
    return x * env(n, 0.018, 0.25, 0.75, 0.05) * vel * 0.16


def pluck(m, sec, vel=1.0):
    """はじく低音 (カープラス・ストロングを短く)。"""
    n = int(sec * SR)
    p = max(2, int(SR / hz(m)))
    y = np.zeros(n)
    y[:p] = rng.uniform(-1, 1, p)
    for i in range(p, n):
        y[i] = 0.996 * 0.5 * (y[i - p] + y[i - p + 1 if i - p + 1 < i else i - p])
    y = lp(y, 900)
    return y * env(n, 0.003, 0.5, 0.0) * vel * 0.9


def drum(vel=1.0):
    """ボーランふうの低い一打。"""
    n = int(0.35 * SR)
    t = np.arange(n) / SR
    f = 95 * np.exp(-t * 9) + 58
    x = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 11)
    x += lp(rng.normal(0, 1, n), 700) * np.exp(-t * 40) * 0.3
    return x * vel * 0.55


def shaker(vel=1.0):
    n = int(0.08 * SR)
    t = np.arange(n) / SR
    x = bp(rng.normal(0, 1, n), 5000, 11000) * np.exp(-t * 60)
    return x * vel * 0.06


def bell(m, vel=1.0, sec=2.6):
    """船の鐘 (倍音をずらした金属の音)。"""
    n = int(sec * SR)
    t = np.arange(n) / SR
    f = hz(m)
    x = np.zeros(n)
    for k, a, d in [(1.0, 1.0, 1.6), (2.02, 0.55, 2.4), (2.76, 0.35, 3.2), (4.07, 0.22, 4.5), (5.43, 0.12, 6.0)]:
        x += a * np.sin(2 * np.pi * f * k * t) * np.exp(-t * d)
    return x * env(n, 0.002, 1.0, 1.0) * vel * 0.18


def glock(m, vel=1.0, sec=0.9):
    n = int(sec * SR)
    t = np.arange(n) / SR
    f = hz(m)
    x = np.sin(2 * np.pi * f * t) * np.exp(-t * 5) + 0.3 * np.sin(2 * np.pi * f * 4.0 * t) * np.exp(-t * 14)
    return x * vel * 0.16


def whistle(m, sec, vel=1.0):
    """遠くの口笛 (正弦 + 息の雑音、少しビブラート)。"""
    n = int(sec * SR)
    t = np.arange(n) / SR
    f = hz(m) * (1 + 0.006 * np.sin(2 * np.pi * 5.2 * t) * np.clip(t / 0.25, 0, 1))
    x = np.sin(2 * np.pi * np.cumsum(f) / SR)
    x += 0.12 * bp(rng.normal(0, 1, n), hz(m) * 0.8, hz(m) * 1.6)
    return x * env(n, 0.06, 0.4, 0.7, min(0.25, sec * 0.4)) * vel * 0.12


def noise_swell(sec, lo, hi, period, depth, gain):
    n = int(sec * SR)
    t = np.arange(n) / SR
    x = bp(rng.normal(0, 1, n), lo, hi)
    return x * (1 - depth + depth * (0.5 + 0.5 * np.sin(2 * np.pi * t / period - np.pi / 2))) * gain


def creak(sec, gain):
    """船体のきしみ (鋸歯の小さな周期の音を帯域で切る)。"""
    n = int(sec * SR)
    t = np.arange(n) / SR
    f = 38 + 10 * np.sin(2 * np.pi * t / 1.7)
    x = saw(1, n) * 0
    ph = np.cumsum(f) / SR
    x = ((ph % 1.0) < 0.08).astype(float) - 0.08
    x = bp(x, 260, 1400)
    e = np.clip(np.sin(2 * np.pi * t / 2.3) * 1.4 - 0.3, 0, 1)
    return x * e * gain


def reverb(x, sec=1.6, mix=0.22):
    n = int(sec * SR)
    t = np.arange(n) / SR
    ir_l = rng.normal(0, 1, n) * np.exp(-t * 4.0)
    ir_r = rng.normal(0, 1, n) * np.exp(-t * 4.0)
    ir_l[0] = ir_r[0] = 0
    ir_l /= np.sqrt(np.sum(ir_l ** 2))
    ir_r /= np.sqrt(np.sum(ir_r ** 2))
    wl = fftconvolve(x[:, 0], ir_l)[:len(x)]
    wr = fftconvolve(x[:, 1], ir_r)[:len(x)]
    y = x.copy()
    y[:, 0] = x[:, 0] * (1 - mix) + wl * mix
    y[:, 1] = x[:, 1] * (1 - mix) + wr * mix
    return y


# ---------------- 前兆 ----------------
def make_omen():
    total = OMEN_SEC + OMEN_TAIL
    out = buf(total)
    n = int(total * SR)
    t = np.arange(n) / SR
    grow = np.clip(t / OMEN_SEC, 0, 1) ** 1.3
    fade = np.clip((total - t) / OMEN_TAIL, 0, 1)
    drone = (np.sin(2 * np.pi * hz(38) * t) + 0.5 * np.sin(2 * np.pi * hz(45) * t) + 0.18 * np.sin(2 * np.pi * hz(50) * t))
    drone = lp(drone, 400) * (0.05 + 0.10 * grow) * fade
    add(out, 0, drone)
    add(out, 0, noise_swell(total, 200, 1200, 2.2, 0.8, 0.10) * (0.6 + 0.4 * grow) * fade, pan=-0.2)
    add(out, 0, noise_swell(total, 300, 1800, 3.1, 0.8, 0.07) * (0.6 + 0.4 * grow) * fade, pan=0.3)
    add(out, 0, creak(total, 0.18) * (0.4 + 0.6 * grow) * fade, pan=0.5)
    for k, t0 in enumerate(OM_PULSES):
        add(out, t0, bell(81, 0.35 + 0.13 * k, 2.2), pan=0.35 - 0.1 * k)
        add(out, t0, drum(0.25 + 0.08 * k))
    for k, (t0, m) in enumerate(OM_NOTES):
        add(out, t0, whistle(m, 0.9, 0.55 + 0.15 * k), pan=-0.3 + 0.15 * k)
    # 来る直前の小さなせり上がり (5.4 → 6.0 秒)
    k = int(0.6 * SR)
    add(out, 5.4, noise_swell(0.6, 900, 5000, 99, 0, 0.06) * np.linspace(0, 1, k + 1)[:int(0.6 * SR)])
    return reverb(out, 1.8, 0.3)


# ---------------- 本編 ----------------
def bar_notes(out, t0, b, intro=False):
    global rng
    rng = np.random.default_rng(1000 + (b % 8) + (100 if intro else 0))   # 同じ小節は毎周同じ音 (ループの継ぎ目をそろえる)
    root, fifth, tri = CHORDS[b % 8]
    # 低音 (1・4 拍目) と和音 (3・6 拍目)。ボーラン 1・4、シェイカーは 8 分
    add(out, t0, pluck(root, 0.6, 1.0), pan=-0.05)
    add(out, t0 + 3 * EIGHTH, pluck(fifth, 0.6, 0.85), pan=-0.05)
    for e in (2, 5):
        for m in tri:
            add(out, t0 + e * EIGHTH, reed(m, EIGHTH * 0.9, 0.42, chord=True), pan=0.25)
    add(out, t0, drum(1.0))
    add(out, t0 + 3 * EIGHTH, drum(0.7))
    for e in range(6):
        add(out, t0 + e * EIGHTH, shaker(0.9 if e in (0, 3) else 0.55), pan=0.4)
    if intro:
        return
    tt = t0
    for m, ln in MELODY[b % 8]:
        add(out, tt, reed(m, ln * EIGHTH * 0.92, 1.0), pan=-0.15)
        tt += ln * EIGHTH


def make_main():
    # 来た 2 小節 + ループ 3 周ぶんを作り、2 周目をループとして切り出す (ループの頭に前の周の余韻が入るので継ぎ目が切れない)
    total = INTRO_SEC + LOOP_SEC * 3 + 2.0
    out = buf(total)
    # 来た: 船が通る風 → 落ちる笛 → 着地の一打と金貨
    n = int((SHIP[1] - SHIP[0] + 0.6) * SR)
    tt = np.arange(n) / SR
    wind = bp(rng.normal(0, 1, n), 150, 900) * np.sin(np.pi * np.clip(tt / (SHIP[1] - SHIP[0] + 0.6), 0, 1)) ** 2
    add(out, SHIP[0], wind * 0.5, pan=0.0)
    n = int((DROP[1] - DROP[0]) * SR)
    tt = np.arange(n) / SR
    f = hz(93) * (1 - 0.55 * (tt / (DROP[1] - DROP[0])) ** 2)
    fall = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.linspace(0.2, 1, n) * 0.07
    add(out, DROP[0], fall, pan=0.1)
    add(out, LAND, drum(1.3))
    add(out, LAND, bell(74, 0.7, 2.4), pan=0.0)
    for k, m in enumerate([86, 89, 93, 98]):
        add(out, LAND + 0.05 + k * 0.06, glock(m, 0.8), pan=-0.3 + 0.2 * k)
    # 来た 2 小節: 低音と和音だけ (旋律なし)。2 小節目の終わりに口笛で旋律の頭を予告
    for b in range(INTRO_BARS):
        bar_notes(out, b * BAR, 0 if b == 0 else 7, intro=True)
    add(out, INTRO_SEC - 2 * EIGHTH, whistle(69, 0.35, 0.8), pan=-0.3)
    # ループ 3 周
    for k in range(3):
        for b in range(LOOP_BARS):
            t0 = INTRO_SEC + k * LOOP_SEC + b * BAR
            bar_notes(out, t0, b)
            if b == 0:
                add(out, t0, bell(74, 0.45, 2.0), pan=0.3)
    out = reverb(out, 1.4, 0.2)
    a = int(round(INTRO_SEC * SR))
    L = int(round(LOOP_SEC * SR))
    intro = out[:a]
    loop = out[a + L:a + 2 * L]
    return np.concatenate([intro, loop]), out, a, L


def make_open():
    out = buf(1.6)
    add(out, 0.0, drum(0.9))
    n = int(0.12 * SR)
    t = np.arange(n) / SR
    add(out, 0.0, lp(rng.normal(0, 1, n), 1200) * np.exp(-t * 30) * 0.4)   # 蓋の音
    for k, m in enumerate([74, 77, 81, 86, 89, 93]):
        add(out, 0.06 + k * 0.055, glock(m, 0.9, 1.2), pan=-0.4 + 0.16 * k)
    add(out, 0.06, bell(86, 0.5, 1.5))
    for k, m in enumerate([62, 65, 69]):
        add(out, 0.06, reed(m, 0.7, 0.5, chord=True), pan=0.2)
    return reverb(out, 1.2, 0.25)


def norm(x, peak):
    m = np.max(np.abs(x))
    return x * (peak / m) if m > 0 else x


def write(name, x):
    x = np.clip(x, -1, 1)
    p = os.path.join(OUT, name)
    with wave.open(p, 'wb') as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((x * 32767).astype('<i2').tobytes())
    return p


def bands(x):
    m = x.mean(axis=1)
    F = np.abs(np.fft.rfft(m)) ** 2
    f = np.fft.rfftfreq(len(m), 1 / SR)
    tot = F.sum()
    return [F[f < 200].sum() / tot, F[(f >= 200) & (f < 2000)].sum() / tot, F[f >= 2000].sum() / tot]


if __name__ == '__main__':
    omen = norm(make_omen(), 0.5)
    main, full, a, L = make_main()
    s = 0.8 / np.max(np.abs(main))
    main *= s
    full *= s
    opn = norm(make_open(), 0.7)
    # 頭と終わりを 0 付近に (前兆の頭・終わり、開けた音の終わり)
    k = int(0.01 * SR)
    omen[:k] *= np.linspace(0, 1, k)[:, None]
    omen[-k:] *= np.linspace(1, 0, k)[:, None]
    opn[-k:] *= np.linspace(1, 0, k)[:, None]
    opn[:k // 2] *= np.linspace(0, 1, k // 2)[:, None]
    main[:k] *= np.linspace(0, 1, k)[:, None]
    write('pirate_omen.wav', omen)
    write('pirate_main.wav', main)
    write('pirate_open.wav', opn)
    if '--check' in sys.argv:
        # 継ぎ目: ループの終わり → ループの頭 は、作った長い波形の 2 周目の終わり → 3 周目の頭と同じ
        print('loop2 head vs loop3 head diff:', float(np.max(np.abs(full[a + L:a + L + 2000] - full[a + 2 * L:a + 2 * L + 2000]))))
        print('seam step (end -> loop start):', float(abs(main[a] - main[-1]).max()), 'vs neighbour step', float(abs(main[a + 1] - main[a]).max()))
        for nm, x in [('omen', omen), ('main', main), ('open', opn)]:
            b = bands(x)
            print(nm, 'len %.2f' % (len(x) / SR), 'peak %.2f' % np.max(np.abs(x)), 'head %.4f' % np.max(np.abs(x[:20])),
                  'tail %.4f' % np.max(np.abs(x[-20:])), 'bands <200 %.0f%% 200-2k %.0f%% >2k %.0f%%' % tuple(v * 100 for v in b))
