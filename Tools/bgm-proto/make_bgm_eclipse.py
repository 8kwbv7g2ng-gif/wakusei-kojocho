"""日食 (eclipse) 用の BGM の試作 (Issue #234)。

2 曲を作る (make_bgm_comet.py・make_bgm_planetsong.py と同じ作り方: numpy だけで波形を作る。リバーブは scipy の FFT たたみこみ)。
  eclipse_approach.wav ... 前兆 (6 秒) + 前ぶれ (5 秒) = 11.0 秒、1 回だけ。前兆の頭で今の BGM から切り替わって鳴り始める。
  eclipse_active.wav   ... 効いている間の 40.0 秒 + 余韻 1.6 秒 = 41.6 秒、1 回だけ。効きはじめ (皆既) の頭から。

曲の作りの狙い (日食 = 空が暗くなり、月が太陽に重なり、皆既で金のコロナが脈打つ。出荷の売値 ×1.5):
  - 彗星 (速い・明るい) や惑星の歌 (合唱) と聞き分けがつくよう、声も 4 つ打ちも使わない。
    低い持続音 (ドローン)・ゆっくりの弦ふうの音・ホルンふうの音・ゴング・ガラスの鐘だけで、「静かに暗くなって、息をのんで、金色にひらく」
  - 音階: D リディア (D E F# G# A B C#)。G# が「金色の浮遊感」を作る。テンポ 75 (1 拍 0.8 秒)。コロナの脈 1.6 秒 = 2 拍
  - 前兆: 低い D と A の持続音が 6 秒かけてせり上がる。空気の雑音は逆に細くなっていく (鳥が静まる)。
          2.6 秒 ロックの鐘 2 つ、4.0 秒 低いゴング (空が目に見えて暗くなる)、5.0 秒 月が太陽にふれる (初接触) 小さな鐘。
  - 前ぶれ (6.0〜11.0 秒): 6.0 秒の「来た」にゴングと弦の上昇。月が太陽に重なっていくあいだ、弦の細かいふるえが少しずつ速く高くなる。
          影の筋 (8.5〜10.5 秒) で心臓の脈がつまり、10.6 秒から 0.4 秒だけ音が引く (息をのむ)。ここで切れて、皆既の曲に入る
  - 効いている (皆既): 0 秒に大きく開く和音 (Dmaj9#11)・ゴング・ガラスの鐘のきらめき。
          以降 4 小節 (Dmaj9#11 → Bm9 → Gmaj9#11 → A6/9) を 3 周。1.6 秒ごとにコロナの脈の鐘 (画面のコロナの脈と同じ時刻)。
          ホルンふうの音が小節の頭で根音と 5 度をのばし、ガラスの音が旋律をゆっくり歌う。2 小節ごとにきらめきの昇り (売値が上がる)。
          最後の 3 秒 (37〜40 秒) は画面のコロナが縮むのと同じ時刻にうすくなり、鐘ひとつと余韻で終わる

時刻の一覧 (画面と同じ式。Tools/design-mock-eclipse-fx/index.html の TL と揃える):
  前兆 0 秒 / ロック 2.6 秒 / 暗さが目立つ 4.0 秒 / 初接触 5.0 秒 / 来た 6.0 秒 / 影の筋 8.5〜10.5 秒 / 息をのむ 10.6 秒 / 皆既 11.0 秒 (= 効いている 0 秒)
  効いている: コロナの脈 1.6 秒ごと (1.6, 3.2 …) / 終わりの 3 秒 37.0 秒 から

使い方: python3 make_bgm_eclipse.py [出力フォルダ]  → wav を書く (--check で数値の確認も出す)。出力フォルダを省くと /tmp。
モックには mp3 (80 kbps) にして使う:
  ffmpeg -i eclipse_approach.wav -b:a 80k 15-eclipse-approach.mp3
  ffmpeg -i eclipse_active.wav   -b:a 80k 16-eclipse-active.mp3
曲番号 15・16 は仮 (決めるのはマックス。13・14 が彗星、21〜25 が賭博師)。
作った側 (Claude) は音を聞けない。波形と数値だけで確認している。耳での確認はマックスにお願いしたい。
"""
import numpy as np, wave, os, sys
from scipy.signal import fftconvolve, butter, lfilter

SR = 44100
BPM = 75
BEAT = 60 / BPM          # 0.8 秒
BAR = BEAT * 4           # 3.2 秒
PULSE = BEAT * 2         # 1.6 秒 (画面のコロナの脈)
OMEN_SEC, NOTICE_SEC = 6.0, 5.0
APPROACH_SEC = OMEN_SEC + NOTICE_SEC          # 11.0
ACTIVE_SEC = 40.0
ACTIVE_TAIL = 1.6                             # 余韻 (画面の「終わり」の 1.6 秒ぶん)
THIN_FROM = 37.0                              # 終わりの 3 秒
LOCKS = [2.6, 2.9]                            # ロックの鐘
FIRST_CONTACT = 5.0
BANDS = (8.5, 10.5)                           # 影の筋 (皆既の直前)
HUSH = 10.6                                   # 息をのむ

# 本編の和音 (低い根音, 持続音 4 つ, アルペジオの音)。D リディア
CHORDS = [
    (38, [50, 57, 61, 66], [62, 66, 69, 73, 74, 73, 69, 66]),   # Dmaj9(#11)  D F# A C# E G#…
    (35, [47, 54, 61, 64], [59, 66, 69, 73, 76, 73, 69, 66]),   # Bm9
    (43, [55, 59, 62, 66], [55, 62, 66, 71, 74, 71, 66, 62]),   # Gmaj9(#11)
    (45, [52, 57, 61, 64], [57, 64, 69, 73, 76, 73, 69, 64]),   # A6/9
]
# 旋律 (小節内の拍の位置 [拍], MIDI, 拍数)。ゆっくり。4 小節ぶん
MELODY = [
    [(0, 78, 3), (3, 81, 1)],        # F#5 A5
    [(0, 83, 2), (2, 81, 2)],        # B5 A5
    [(0, 78, 2), (2, 74, 2)],        # F#5 D5
    [(0, 76, 2), (2, 73, 2)],        # E5 C#5
]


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


def pad(m, dur, attack=0.9, release=1.2, bright=1500.0, seed=0):
    """ゆっくりの弦ふうの持続音。少しずつずらした 3 つののこぎり波 (高い倍音ほど弱い)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for v, cents in enumerate((-8.0, 0.0, 8.0)):
        f0 = freq(m) * 2 ** (cents / 1200)
        ph = 2 * np.pi * f0 * t + v * 1.3 + seed
        kmax = int(min(3600, SR / 2 - 200) // f0)
        for k in range(1, kmax + 1):
            a = (1.0 / k) * np.exp(-((k * f0) / bright) ** 2)
            if a < 0.003:
                break
            out += a * np.sin(k * ph)
    out *= env_ar(n, attack, release)
    return out / 3.5


def horn(m, dur, attack=0.45, release=0.9):
    """ホルンふうの音。500〜1200Hz あたりの倍音を強めた、ゆっくり立ち上がる音。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    f0 = freq(m)
    vib = 1 + 0.0035 * np.sin(2 * np.pi * 5.2 * t) * np.minimum(1, t / 0.8)
    ph = 2 * np.pi * np.cumsum(f0 * vib) / SR
    out = np.zeros(n)
    kmax = int(min(3000, SR / 2 - 200) // f0)
    for k in range(1, kmax + 1):
        fk = k * f0
        a = (np.exp(-0.5 * ((fk - 700) / 420) ** 2) + 0.25 * np.exp(-0.5 * ((fk - 1500) / 600) ** 2) + 0.04) / k ** 0.35
        out += a * np.sin(k * ph)
    out *= env_ar(n, attack, release)
    return out / 4.5


def glass(m, dur, decay=3.0):
    """ガラスの鐘。非整数倍音を少し。"""
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + 0.30 * np.sin(2.76 * ph) * np.exp(-t * 6) + 0.10 * np.sin(5.4 * ph) * np.exp(-t * 12)
    return s * np.minimum(1, t / 0.003) * np.exp(-t * decay)


def gong(m, dur, decay=1.1):
    """ゴング。非整数の倍音を重ね、頭がゆるく立ち上がる (日食のゆっくりした重さ)。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m)
    s = np.zeros_like(t)
    for r, a, d in ((1.0, 1.0, 1.0), (1.51, 0.55, 1.4), (2.32, 0.42, 1.9), (3.18, 0.28, 2.6), (4.25, 0.18, 3.4)):
        s += a * np.sin(2 * np.pi * f * r * t + 0.4 * np.sin(2 * np.pi * 3.1 * t)) * np.exp(-t * decay * d)
    return s * np.minimum(1, t / 0.04) / 2.0


def thump(m, dur=0.7):
    """心臓のような低い一打。音程が少し下がる丸い音。低音は控えめ (スマホのスピーカー向け)。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m) * (1 + 0.5 * np.exp(-t * 18))
    ph = 2 * np.pi * np.cumsum(f) / SR
    return (np.sin(ph) + 0.25 * np.sin(2 * ph)) * np.minimum(1, t / 0.006) * np.exp(-t * 6.5)


def pluck(m, dur, decay=7.0):
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + 0.30 * np.sin(2 * ph) * np.exp(-t * 9) + 0.08 * np.sin(3 * ph) * np.exp(-t * 14)
    return s * np.minimum(1, t / 0.004) * np.exp(-t * decay)


def band_noise(n, lo, hi, seed):
    """帯域をしぼった雑音 (空気・風)。"""
    rng = np.random.default_rng(seed)
    b, a = butter(2, [lo / (SR / 2), hi / (SR / 2)], btype='band')
    x = lfilter(b, a, rng.standard_normal(n))
    return x / (np.max(np.abs(x)) + 1e-9)


def reverb(buf, sec=2.4, wet=0.38, seed=234):
    rng = np.random.default_rng(seed)
    n = int(sec * SR)
    t = np.arange(n) / SR
    out = buf * (1 - wet * 0.35)
    for ch in range(2):
        ir = rng.standard_normal(n) * np.exp(-t * 2.8)
        ir = np.convolve(ir, np.ones(5) / 5, mode='same')
        ir[0] = 0
        ir /= np.sqrt(np.sum(ir ** 2))
        out[:, ch] += fftconvolve(buf[:, ch], ir)[:len(buf)] * wet
    return out


# ---------- 前兆 + 前ぶれ (11.0 秒) ----------
def approach_track():
    buf = np.zeros((int((APPROACH_SEC + 0.0) * SR), 2))
    t = np.arange(len(buf)) / SR
    # 低い持続音 (D3 + A3 + D4)。6 秒かけてせり上がり、来た (6.0 秒) のあともそのまま続く
    for k, (m, t0, g) in enumerate([(50, 0.0, 0.26), (57, 0.6, 0.22), (62, 1.8, 0.18)]):
        v = pad(m, APPROACH_SEC - t0 - 0.1, attack=4.0 - 0.8 * k, release=0.4, bright=900.0, seed=k)
        add(buf, t0, v, g, pan=(-0.2, 0.2, 0.0)[k])
    # 空気の雑音: 前兆の頭だけ薄く鳴って、暗くなるにつれ細く消える (鳥が静まる)
    air = band_noise(len(t), 1800, 6500, 2341) * np.clip(1 - t / 4.6, 0, 1) ** 1.5 * 0.05
    buf[:, 0] += air
    buf[:, 1] += np.roll(air, 41)
    # ロックの鐘 2 つ (2.6 秒・2.9 秒)。画面の金のブラケットが入る時刻
    for k, t0 in enumerate(LOCKS):
        add(buf, t0, glass(81 if k == 0 else 88, 2.2, decay=3.4), 0.10, pan=(-0.3, 0.3)[k])
    # 4.0 秒 低いゴング (空が目に見えて暗くなる)
    add(buf, 4.0, gong(50, 4.0, decay=0.9), 0.26)
    # 5.0 秒 初接触: 月が太陽にふれる。小さな鐘
    add(buf, FIRST_CONTACT, glass(93, 1.8, decay=3.6), 0.09, pan=0.3)
    add(buf, FIRST_CONTACT, thump(50, 0.9), 0.20)
    # 6.0 秒 来た: ゴングと、上へのびる弦
    add(buf, OMEN_SEC, gong(55, 4.5, decay=0.8), 0.30)
    for k, (m, t0) in enumerate([(62, 6.0), (66, 6.35), (69, 6.7), (73, 7.05), (74, 7.4)]):
        add(buf, t0, pad(m, APPROACH_SEC - t0 - 0.1, attack=1.2, release=0.4, bright=1700.0, seed=10 + k), 0.12, pan=(-0.4, 0.4, -0.2, 0.2, 0.0)[k])
    # 6.0〜11.0: 弦の細かいふるえ (高い音の持続に、だんだん速くなる揺れ)。月が重なっていく
    n = int((APPROACH_SEC - 6.0) * SR)
    tt = np.arange(n) / SR
    trem_rate = 5.0 + 6.0 * (tt / (APPROACH_SEC - 6.0)) ** 1.5
    trem = 0.5 + 0.5 * np.sin(2 * np.pi * np.cumsum(trem_rate) / SR)
    ph = 2 * np.pi * np.cumsum(freq(86) * (1 + 0.04 * (tt / 5.0))) / SR
    sh = (np.sin(ph) + 0.4 * np.sin(2 * ph)) * trem * np.minimum(1, tt / 1.5) * (0.02 + 0.05 * (tt / 5.0))
    add(buf, 6.0, sh, 1.0, pan=0.0)
    # 影の筋 (8.5〜10.5 秒): 心臓の脈が間をつめる
    ts = 8.5
    gap = 0.9
    k = 0
    while ts < BANDS[1] + 0.01:
        add(buf, ts, thump(50, 0.8), 0.20 + 0.04 * k)
        ts += gap
        gap = max(0.38, gap * 0.82)
        k += 1
    # 息をのむ: 10.6 秒から 0.4 秒で全体がしぼむ (皆既の曲の頭の大きさを際立たせる)
    hush = np.where(t > HUSH, np.clip(1 - (t - HUSH) / 0.4, 0.12, 1), 1.0)
    buf *= hush[:, None]
    buf = reverb(buf, 2.2, 0.30)
    buf *= hush[:, None]
    return buf / np.max(np.abs(buf)) * 0.56


# ---------- 効いている 40 秒 (皆既) ----------
def active_track():
    total = ACTIVE_SEC + ACTIVE_TAIL
    buf = np.zeros((int(total * SR), 2))
    t = np.arange(len(buf)) / SR
    # 0 秒: 皆既。大きく開く和音 + ゴング + 鐘のきらめき
    add(buf, 0.0, gong(50, 6.0, decay=0.7), 0.36)
    add(buf, 0.0, gong(62, 5.0, decay=0.9), 0.20, pan=0.25)
    add(buf, 0.0, thump(50, 1.0), 0.26)
    for k, m in enumerate([74, 78, 81, 85, 88, 93]):
        add(buf, 0.04 + k * 0.07, glass(m, 3.0, decay=2.4), 0.09, pan=(-0.5, 0.5, -0.3, 0.3, -0.1, 0.1)[k])
    # 4 小節 x 3 周 (12 小節 = 38.4 秒)。1.6 秒の余韻が最後につく
    for bar in range(12):
        c = bar % 4
        base = bar * BAR
        root, pads, arp = CHORDS[c]
        # 持続音 (ゆっくりの弦)。小節をまたいでつなぐ
        for k, m in enumerate(pads):
            add(buf, base - 0.1 if bar else 0.0, pad(m, BAR + 0.9, attack=0.8, release=1.1, bright=1500.0, seed=bar * 7 + k), 0.20, pan=(-0.5, 0.5, -0.25, 0.25)[k])
        # ホルン: 小節の頭で根音と 5 度 (低い音は控えめ)
        add(buf, base, horn(root + 12, BAR + 0.3), 0.22, pan=-0.1)
        add(buf, base + 0.02, horn(root + 19, BAR), 0.12, pan=0.15)
        # 2 小節ごとのきらめきの昇り (売値が上がる)
        if bar % 2 == 1:
            for k, m in enumerate(arp):
                add(buf, base + 0.4 + k * 0.2, pluck(m + 12, 1.0, 6.5), 0.055, pan=0.5 if k % 2 else -0.5)
        # 旋律 (ガラス + ゆるい弦)。3 周目は 1 オクターブ上の鐘を足して少し明るく
        for (b0, m, beats) in MELODY[c]:
            t0 = base + b0 * BEAT
            d = beats * BEAT
            add(buf, t0, horn(m - 12 + 12, d + 0.3, attack=0.25, release=0.5), 0.12, pan=0.05)
            add(buf, t0, glass(m + 12, 2.4, decay=2.6), 0.07, pan=0.3 if b0 % 2 else -0.3)
            if bar >= 8:
                add(buf, t0, glass(m + 24, 2.0, decay=3.2), 0.035, pan=-0.2)
    # コロナの脈の鐘 (1.6 秒ごと。画面のコロナが脈打つ時刻)。1.6, 3.2 … 36.8 秒 (終わりの 3 秒は別)
    k = 1
    while k * PULSE < THIN_FROM:
        tp = k * PULSE
        m = [93, 90, 86, 90][k % 4]
        add(buf, tp, glass(m, 1.4, decay=4.2), 0.05, pan=0.35 if k % 2 else -0.35)
        k += 1
    # 最後の 3 秒 (37〜40 秒): 画面のコロナが縮むのと同じ時刻にうすくなり、鐘ひとつで終わる
    add(buf, 38.4, glass(86, 3.2, decay=2.0), 0.10, pan=0.0)
    thin = np.where(t > THIN_FROM, np.clip(1 - (t - THIN_FROM) / (ACTIVE_SEC + 0.8 - THIN_FROM), 0.0, 1) ** 1.4, 1.0)
    buf *= thin[:, None]
    buf = reverb(buf, 2.4, 0.36)
    # 余韻: 40 秒のあと 1.6 秒で消える
    tail = np.where(t > ACTIVE_SEC, np.clip(1 - (t - ACTIVE_SEC) / ACTIVE_TAIL, 0, 1), 1.0)
    buf *= tail[:, None]
    out = buf / np.max(np.abs(buf)) * 0.66
    ramp = np.minimum(1, np.arange(len(out)) / (0.004 * SR))
    return out * ramp[:, None]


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


def rms(x, a, b):
    return float(np.sqrt(np.mean(x[int(a * SR):int(b * SR)] ** 2)))


if __name__ == '__main__':
    args = [a for a in sys.argv[1:] if not a.startswith('--')]
    out_dir = args[0] if args else '/tmp'
    os.makedirs(out_dir, exist_ok=True)
    ap = approach_track()
    ac = active_track()
    write_wav(os.path.join(out_dir, 'eclipse_approach.wav'), ap)
    write_wav(os.path.join(out_dir, 'eclipse_active.wav'), ac)
    print('approach %.2f 秒 / active %.2f 秒' % (len(ap) / SR, len(ac) / SR))
    if '--check' in sys.argv:
        print('最大: approach %.3f active %.3f' % (np.max(np.abs(ap)), np.max(np.abs(ac))))
        print('先頭: approach %.5f active %.5f / 末尾: approach %.5f active %.5f' % (abs(ap[0, 0]), abs(ac[0, 0]), abs(ap[-1, 0]), abs(ac[-1, 0])))
        print('音域 (200Hz以下・200〜2kHz・2kHz以上) approach %s active %s' % (
            ['%.0f%%' % (100 * p) for p in band_power(ap)], ['%.0f%%' % (100 * p) for p in band_power(ac)]))
        print('approach 音量 (実効値) 秒ごと: ' + ' '.join('%.2f' % rms(ap, s, s + 1) for s in range(11)))
        print('active 音量 (実効値) 0〜2 / 2〜10 / 10〜20 / 20〜30 / 30〜37 / 37〜40: ' + ' '.join(
            '%.3f' % rms(ac, a, b) for a, b in ((0, 2), (2, 10), (10, 20), (20, 30), (30, 37), (37, 40))))
