"""彗星接近の BGM の試作（Issue #232）。make_bgm2.py・make_bgm_blackmarket.py と同じ作り方（numpy で波形を合成して wav に書く）。

2 曲ぶん作る（どちらも 1 回だけ鳴らす。ループしない）：
  13-comet-approach.wav … 前兆 6 秒 + 前ぶれ 5 秒＝11 秒。彗星が近づき、すれちがい、札のカウントダウンまで
  14-comet-active.wav   … 効いている 30 秒。速い曲（176 bpm）。最後の 3 秒でうすくなって消える

使い方：python3 make_bgm_comet.py [出力フォルダ]（省略するとこのファイルと同じ所）。道具（音の部品）は make_bgm_blackmarket.py のものを使う

時刻の決まり（画面の演出と同じ数字。Tools/design-mock-comet/spec.md の「音」を参照）
  前兆 0〜6 秒。2.6 秒に画面の青緑のロックが入る（青いピッ ×2）。5.0 秒から頭のきざし。6.0 秒が「来た」の瞬間（彗星が左から入る）
  彗星は 6.0〜8.2 秒で画面を左から右へ横切る（すれちがいの風切り音もその間に左から右へ）
  前ぶれ 6〜11 秒。札の「はじまるまで」が 0:05 → 0:01 と変わる 7・8・9・10 秒に、小さな音が 1 つずつ（高くなっていく）
  11.0 秒が「効きはじめ」（14 の頭の一撃と同時）
  14 は 176 bpm（1 拍 0.34 秒）。速さの線は 0.17 秒ごと＝ 8 分音符ごとに 1 本。ハイハットを同じ時刻に置く
"""
import os, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_bgm_blackmarket as bm
from make_bgm_blackmarket import SR, add, lp, hp, bp, freq, riser, finish, drone, thump

rng = np.random.default_rng(232)
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(os.path.abspath(__file__))

OMEN, NOTICE, ACTIVE = 6.0, 5.0, 30.0        # 画面と同じ（前兆・前ぶれ・効いている）
CROSS = 2.2                                  # 彗星が横切る秒
BEAT = 0.34                                  # 176 bpm。8 分音符 0.17 秒＝速さの線の間隔
BAR = BEAT * 4

# ---------- 音の部品 ----------
def tt(d): return np.arange(int(d * SR)) / SR

def pluck(m, dur=0.5, bright=1.0):
    """ガラスのような短い弦音。サイン波に倍音を少し足して、すぐ消える。"""
    t = tt(dur); ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + 0.45 * bright * np.sin(2 * ph) * np.exp(-t * 14) + 0.22 * bright * np.sin(3 * ph) * np.exp(-t * 22)
    return s * np.exp(-t * 8) * (1 - np.exp(-t * 900))

def bell(m, dur=2.6, decay=1.3):
    """きらきらした鐘。ずれた倍音（2.76 倍・5.4 倍）がきらめきを作る。"""
    t = tt(dur); f = freq(m)
    s = np.sin(2 * np.pi * f * t) + 0.35 * np.sin(2 * np.pi * f * 2.76 * t) * np.exp(-t * 3) + 0.18 * np.sin(2 * np.pi * f * 5.4 * t) * np.exp(-t * 7)
    return s * np.exp(-t * decay) * (1 - np.exp(-t * 700))

def sweep(f0, f1, dur, shape=2.0):
    """サイン波の音程が f0 から f1 へなめらかに動く（指数）。"""
    t = tt(dur); f = f0 * (f1 / f0) ** (t / dur); ph = 2 * np.pi * np.cumsum(f) / SR
    return np.sin(ph)

def ping(f, dur=0.14):
    t = tt(dur); return np.sin(2 * np.pi * f * t) * np.exp(-t * 26) * (1 - np.exp(-t * 1200))

def bass(m, dur=0.3):
    t = tt(dur); f = freq(m); ph = 2 * np.pi * f * t
    s = np.sin(ph) + 0.35 * np.sin(2 * ph) + 0.15 * np.sin(3 * ph)
    return lp(s, 600) * np.exp(-t * 7) * (1 - np.exp(-t * 600))

def kick():
    return thump(0.22, 120, 48, 18) * 0.9

def clap():
    t = tt(0.16); n = bp(rng.standard_normal(len(t)), 1100, 3800)
    return n * np.exp(-t * 28) * (1 - np.exp(-t * 900)) * 1.2

def hat(open_=False):
    d = 0.16 if open_ else 0.05; t = tt(d)
    return hp(rng.standard_normal(len(t)), 7000) * np.exp(-t * (18 if open_ else 70)) * (1 - np.exp(-t * 1500))

def whoosh(buf, start, dur, f0, f1, pan0, pan1, gain):
    """風切り音：雑音の中心が f0 から f1 へ動きながら、左右の位置も pan0 から pan1 へ動く。"""
    N = int(dur * SR); noise = rng.standard_normal(N + SR); win = int(0.12 * SR); hop = win // 2
    out = np.zeros(N)
    for s0 in range(0, N - win, hop):
        u = s0 / N; fc = f0 * (f1 / f0) ** u
        seg = bp(noise[s0:s0 + win], max(80, fc * 0.6), min(fc * 1.5, SR / 2 - 200), 2) * np.hanning(win)
        out[s0:s0 + win] += seg
    t = np.arange(N) / SR; env = np.sin(np.pi * np.clip(t / dur, 0, 1)) ** 1.2
    out = out * env
    pan = np.linspace(pan0, pan1, N)
    l = np.sqrt((1 - pan) / 2) * np.sqrt(2); r = np.sqrt((1 + pan) / 2) * np.sqrt(2)
    i = int(round(start * SR)); n = min(N, len(buf) - i)
    buf[i:i + n, 0] += out[:n] * l[:n] * gain; buf[i:i + n, 1] += out[:n] * r[:n] * gain

# D リディアン（D E F# G# A B C#）。彗星は「よいもの」なので、長調のきらきらした響き
SCALE_HI = [86, 88, 90, 92, 93, 95, 97, 98]      # D6 E6 F#6 G#6 A6 B6 C#7 D7

# ---------- 曲 13：前兆 + 前ぶれ（11 秒・1 回だけ） ----------
def approach():
    L = OMEN + NOTICE; N = int(L * SR); buf = np.zeros((N, 2)); t = np.arange(N) / SR

    # 低い持続音（D2 と A2）。前兆は無音から 4 秒かけて立ち上がり、近づくほど太くなる
    env = np.minimum(1, t / 4.0) * (0.5 + 0.5 * np.clip(t / OMEN, 0, 1))
    add(buf, 0, drone(L, 38, 1.0, env), 0.040)
    add(buf, 0, drone(L, 45, 1.0, env * 0.6), 0.020, pan=0.1)

    # 星明かり：高い鐘の重なり（D6・A6・E7）を、ゆっくり震わせながら 6 秒かけて立ち上げる
    pad = np.zeros(N)
    for m in (86, 93, 100):
        f = freq(m); pad += np.sin(2 * np.pi * f * t) * (0.7 + 0.3 * np.sin(2 * np.pi * (0.35 + 0.1 * (m - 86) / 7) * t))
    add(buf, 0, pad * np.clip(t / OMEN, 0, 1) ** 1.6 * np.clip((L - t) / 1.0, 0, 1), 0.034, pan=0.0)

    # ふちから入る筋に合わせた、小さなきらめき（高い鐘）。間隔は 1.6 秒から 0.5 秒へ縮む＝画面の筋のくり返しと同じ向き
    tcur, k = 0.9, 0
    while tcur < OMEN - 0.2:
        u = tcur / OMEN; m = SCALE_HI[(k * 3) % len(SCALE_HI)]
        add(buf, tcur, bell(m, 1.6, 2.4), 0.022 + 0.040 * u, pan=(-0.7 if k % 2 else 0.7))
        tcur += 1.6 - 1.1 * u; k += 1

    # ざあっと上がっていく高い雑音（星屑が流れる感じ）
    add(buf, 0.8, riser(OMEN - 0.8, 600, 9000), 0.040)

    # 画面の青緑のロック：2.6 秒に入り、約 0.7 回/秒で明滅（画面と同じ 2.6・4.03・5.46 秒）。レーダーのようなピッ ×2
    for bt in (2.6, 4.03, 5.46):
        add(buf, bt, ping(1760), 0.045, pan=-0.5); add(buf, bt + 0.09, ping(2349), 0.035, pan=-0.5)

    # 5.0〜6.0 秒：頭のきざし。音程が上がっていく音と、近づく風切り音
    add(buf, 5.0, sweep(500, 2800, 1.0) * np.linspace(0, 1, int(1.0 * SR)) ** 2, 0.050, pan=-0.8)
    whoosh(buf, 4.6, 1.4, 700, 3200, -1.0, -0.6, 0.050)

    # 6.0 秒（来た）：画面の閃光・角ブラケット・走査線と同時。やわらかい低い一撃＋走査線の上昇音＋鐘の和音
    a0 = OMEN
    add(buf, a0, thump(1.2, 90, 50, 3.2), 0.26)
    add(buf, a0, sweep(500, 3200, 0.8) * np.linspace(1, 0, int(0.8 * SR)), 0.040, pan=0.0)         # 走査線
    for j, m in enumerate((74, 81, 88, 90)):                                                         # D5 A5 E6 F#6
        add(buf, a0 + 0.04 * j, bell(m, 3.2, 1.1), 0.075, pan=(-0.4 + 0.27 * j))
    # 彗星が左から右へ（6.0〜8.2 秒。x=−40 → 2560）。風切り音は左から右へ動き、音の高さは下がる
    whoosh(buf, a0 + 0.05, CROSS, 4200, 650, -1.0, 1.0, 0.16)
    # 尾からこぼれる粒＝高い小さな鐘が、横切るあいだ左から右へ
    for j in range(9):
        tp = a0 + 0.15 + j * 0.22; add(buf, tp, bell(SCALE_HI[(j * 2) % 8], 1.0, 3.2), 0.028, pan=-0.9 + 1.8 * j / 8)

    # 前ぶれ 6.5〜11 秒：上がっていくアルペジオ。間隔は 0.34 秒から 0.17 秒へ縮む（「速くなる」の予告）
    arp = [62, 66, 69, 74, 78, 81, 86, 88, 90, 93]
    tcur, k = 6.5, 0
    while tcur < L - 0.15:
        u = (tcur - 6.5) / (L - 6.5); m = arp[min(k, len(arp) - 1)]
        add(buf, tcur, pluck(m, 0.45), 0.09 + 0.06 * u, pan=(-0.3 if k % 2 else 0.3))
        tcur += 0.34 - 0.17 * u; k += 1

    # 札の「はじまるまで 0:05」が 0:04 → 0:01 と変わる秒（7・8・9・10 秒）。D6・E6・F#6・A6
    for sec, m in zip((7.0, 8.0, 9.0, 10.0), (86, 88, 90, 93)):
        add(buf, sec, ping(freq(m), 0.22), 0.060)
    # 8 秒から低い脈（キック）が入り、近づくほど強くなる
    for j in range(int((L - 8.0) / BEAT)):
        tk = 8.0 + j * BEAT; add(buf, tk, kick(), 0.05 + 0.10 * (tk - 8.0) / 3.0)
    # 最後の 1.5 秒：上昇する雑音。11.0 秒で切れて、14 の頭の一撃につながる
    add(buf, L - 1.5, riser(1.5, 800, 9500), 0.085)
    return finish(buf, 0.11, loop=False, echo=0.25, echo_sec=BEAT * 1.5)

# ---------- 曲 14：効いている（30 秒・1 回だけ） ----------
CHORDS = [  # 4 小節くり返し：D → E → Bm → A（D リディアン）。(根の音, アルペジオの音)
    (38, [62, 66, 69, 74]),
    (40, [64, 68, 71, 76]),
    (35, [62, 66, 71, 74]),
    (33, [61, 64, 69, 73]),
]
ARP_PATTERN = [0, 1, 2, 3, 2, 1, 2, 3]        # 8 分音符 8 つ（1 小節）
LEAD = [   # 2 小節の旋律（拍の位置, 音, 長さ）。小節 11〜18 で 2 回ずつ
    [(0, 90, 1), (1, 93, 1), (2, 95, 1), (3, 93, 1), (4, 92, 1), (5, 95, 1), (6, 92, 1), (7, 88, 1)],
    [(0, 90, 1), (1, 86, 1), (2, 90, 1), (3, 93, 1), (4, 97, 1), (5, 93, 1), (6, 90, 1), (7, 85, 1)],
]

def active():
    L = ACTIVE; N = int(L * SR); buf = np.zeros((N, 2)); t = np.arange(N) / SR
    nbar = int(L / BAR)                                    # 22 小節（29.92 秒）
    # 終わりの 3 秒でうすくなる（画面の速さの線も、残り 3 秒で間引かれる）
    out_env = np.clip((L - t) / 3.0, 0, 1) ** 1.2

    # 0 秒：効きはじめの一撃（画面の「窓を青白い帯が左から右へ走る」と同時）。低い一撃＋鐘の和音＋上昇音の解放
    add(buf, 0, thump(1.0, 100, 55, 4.0), 0.40)
    add(buf, 0, lp(rng.standard_normal(int(0.45 * SR)), 5000) * np.exp(-tt(0.45) * 10), 0.30)
    whoosh(buf, 0.0, 0.7, 5000, 900, -1.0, 1.0, 0.13)                                            # 窓を横切る帯
    for j, m in enumerate((74, 81, 86, 90, 93)):
        add(buf, 0.03 * j, bell(m, 3.0, 1.2), 0.060, pan=-0.5 + 0.25 * j)

    layer = np.zeros((N, 2))
    for b in range(nbar):
        t0 = b * BAR; root, tones = CHORDS[b % 4]; g = 1.0
        # アルペジオ（8 分音符。速さの線と同じ 0.17 秒ごと）
        gain_arp = 0.115 if b < 2 else 0.135
        for i, idx in enumerate(ARP_PATTERN):
            add(layer, t0 + i * BEAT / 2, pluck(tones[idx], 0.32), gain_arp, pan=(-0.35 if i % 2 else 0.35))
        # ベース（小節 3 から。根の音を 8 分で刻み、裏拍は 1 オクターブ上）
        if b >= 2:
            for i in range(8):
                m = root + (12 if i % 2 else 0)
                add(layer, t0 + i * BEAT / 2, bass(m + 12, 0.28), 0.085 if i % 2 == 0 else 0.055)
        # キック（拍ごと。小節 3〜18）・クラップ（2・4 拍。小節 5〜18）
        if 2 <= b < 18:
            for i in range(4): add(layer, t0 + i * BEAT, kick(), 0.17)
        if 4 <= b < 18:
            for i in (1, 3): add(layer, t0 + i * BEAT, clap(), 0.20)
        # ハイハット（8 分音符の裏。速さの線と同じ時刻）。小節 11 からは 16 分も足す
        if b >= 1:
            for i in range(8):
                if i % 2 == 1: add(layer, t0 + i * BEAT / 2, hat(open_=(i == 7)), 0.060 if i != 7 else 0.045, pan=0.2)
        if b >= 10 and b < 18:
            for i in range(8): add(layer, t0 + i * BEAT / 2 + BEAT / 4, hat(), 0.030, pan=-0.2)
        # 小節の頭の鐘（和音の最高音）
        if b % 2 == 0 and b >= 4: add(layer, t0, bell(tones[3] + 12, 2.2, 1.4), 0.060, pan=0.0)
    # 旋律（小節 11〜18。きらきらした鐘の音）
    for p in range(4):
        b0 = 10 + 2 * p; ph = LEAD[p % 2]
        for (bt, m, _) in ph:
            add(layer, b0 * BAR + bt * BEAT / 2, bell(m, 1.0, 3.0), 0.10, pan=(0.35 if bt % 2 else -0.35))
    # 小節 19〜22：打楽器が抜け、アルペジオと鐘だけが残って遠ざかる。最後の和音を長く響かせる
    add(layer, 18 * BAR, bell(74, 5.0, 0.8), 0.055, pan=-0.3); add(layer, 18 * BAR, bell(86, 5.0, 0.8), 0.045, pan=0.3)
    buf += layer
    buf *= out_env[:, None]
    return finish(buf, 0.11, loop=False, echo=0.30, echo_sec=BEAT * 0.75)

def write(name, buf):
    import wave
    pcm = (buf * 32767).astype('<i2')
    with wave.open(os.path.join(OUT, name), 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
    print(name, round(len(buf) / SR, 2), 's  peak', round(float(np.abs(buf).max()), 3), ' rms', round(float(np.sqrt((buf ** 2).mean())), 3))

if __name__ == '__main__':
    write('13-comet-approach.wav', approach())
    write('14-comet-active.wav', active())
