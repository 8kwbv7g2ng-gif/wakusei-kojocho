"""古代の信号塔 (tower) 用の BGM の試作 (Issue #267)。

3 つ作る。make_bgm_planetsong.py と同じ作り方 (numpy で波形、リバーブは scipy。部品は make_bgm_planetsong.py から借りる)。
  tower_omen.wav ... 前兆の曲 (6 秒 + 余韻 1.2 秒、ループなし)。
  tower_main.wav ... 来た〜効いている間の曲 (12.5 秒 = 来た 1 小節 2.5 秒 + ループ 4 小節 10.0 秒)。ループ点 2.5 → 12.5 秒。
  tower_send.wav ... 信号を送った音 (1.8 秒)。エネルギーが 33% / 66% / 100% に届いた瞬間に 1 回ずつ。BGM の上に重ねて鳴らす。

曲の作りの狙い (古代の信号塔 = 眠っていた古い機械が目を覚まし、宇宙へ規則正しい信号を送る):
  - 音階: D のエオリア (D E F G A Bb C)。D と A の空虚 5 度の持続音 (古さ・石の重さ)
  - 信号: 高い短いビープ (A6) の「トン・ツー」(モールス信号ふう)。画面の塔のてっぺんの菱形が同じ時刻に光る (下の BEEPS)
  - 前兆: 持続音がゆっくり立ち上がり、ビープの間がつまっていく (遠くの塔が呼んでいる)。地の底の低い一打が 3 回
  - 来た: 塔の 10 段が下から 0.08 秒ずつ灯る音 (昇るクリック) → 0.9 秒に灯台に火が入る (ベル＋低い一打)
  - 本編: テンポ 96、1 小節 2.5 秒。Dm(add9) → B♭maj7 → C(add9) → Am7。金属のアルペジオ (FM のベル) が 8 分で刻む。
          各拍の頭に小さな低い脈。小節ごとにモールスの句が 1 つ

時刻の一覧 (画面と同じ数。Tools/design-mock-event-fx/index.html の TOWER と揃える):
  前兆のビープ OMEN_BEEPS、地の一打 OMEN_THUD、来た: 段 0.00〜0.72 (0.08 秒ごと)、火 0.90、ループのビープ BEEPS (ループの頭から)

使い方: python3 make_bgm_tower.py [--check] → wav を書く。モック用の ogg (軽くするため 1ch・32kHz):
  ffmpeg -i tower_omen.wav -ac 1 -ar 32000 -c:a libvorbis -q:a 0 tower_omen.ogg   (main・send も同じ)
"""
import numpy as np, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from make_bgm_planetsong import SR, freq, add, env_ar, bell, thump, reverb, write_wav, band_power

OUT = os.path.dirname(os.path.abspath(__file__))
BPM = 96
BEAT = 60 / BPM            # 0.625 秒
BAR = BEAT * 4             # 2.5 秒
E8 = BEAT / 2              # 0.3125 秒
OMEN_SEC, OMEN_TAIL = 6.0, 1.2
INTRO_SEC = BAR
LOOP_BARS = 4
LOOP_SEC = BAR * LOOP_BARS  # 10.0 秒
SEND_SEC = 1.8
DOT, DASH = 0.10, 0.30

OMEN_BEEPS = [0.8, 2.0, 3.0, 3.8, 4.4, 4.85, 5.2, 5.45, 5.65, 5.82]
OMEN_THUD = [1.5, 3.4, 4.9]
ARR_SEG = [k * 0.08 for k in range(10)]   # 塔の 10 段が灯る
ARR_FIRE = 0.9                            # 灯台に火が入る
# ループのビープ [ループの頭からの秒, 長さ]。小節ごとに句が 1 つ
BEEPS = [[0.0, DOT], [E8, DOT], [2 * E8, DASH],
         [BAR, DASH], [BAR + 2 * E8, DOT],
         [2 * BAR, DOT], [2 * BAR + E8, DOT], [2 * BAR + 2 * E8, DASH],
         [3 * BAR, DOT], [3 * BAR + E8, DOT], [3 * BAR + 2 * E8, DOT], [3 * BAR + 4 * E8, 0.6]]
CHORDS = [[50, 57, 64, 65], [46, 53, 62, 69], [48, 55, 64, 62], [45, 52, 60, 67]]  # Dm9 / B♭maj7 / C(add9) / Am7
ARP = [[62, 65, 69, 76, 74, 69, 65, 69], [58, 62, 65, 69, 74, 69, 65, 62],
       [60, 64, 67, 74, 72, 67, 64, 67], [57, 60, 64, 67, 72, 67, 64, 60]]


def beep(dur, m=93):
    """信号のビープ。サイン波を少しだけ歪ませた電子音。立ち上がり・消えは 5 ms (プチ音なし)。"""
    n = int((dur + 0.02) * SR)
    t = np.arange(n) / SR
    s = np.tanh(1.6 * np.sin(2 * np.pi * freq(m) * t)) * 0.7
    return s * env_ar(n, 0.005, 0.02)


def fmbell(m, dur, decay=5.0, idx=2.2):
    """金属のアルペジオ (FM。変調 3.5 倍で古い機械の鐘のような響き)。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m)
    mod = idx * np.exp(-t * 7) * np.sin(2 * np.pi * 3.5 * f * t)
    return np.sin(2 * np.pi * f * t + mod) * np.minimum(1, t / 0.003) * np.exp(-t * decay)


def drone(ms, dur, attack=1.5, release=1.0):
    """低い持続音 (空虚 5 度)。少しずらした 2 本で、ゆっくりうなる。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for m in ms:
        for cents in (-6, 6):
            f = freq(m) * 2 ** (cents / 1200)
            ph = 2 * np.pi * f * t
            out += np.sin(ph) + 0.35 * np.sin(2 * ph) + 0.15 * np.sin(3 * ph)
    return out / (len(ms) * 4) * env_ar(n, attack, release)


def click(m):
    """段が灯るクリック (短いベル)。"""
    return fmbell(m, 0.35, decay=14, idx=1.2)


def omen_track():
    total = OMEN_SEC + OMEN_TAIL
    buf = np.zeros((int(total * SR), 2))
    add(buf, 0.0, drone([50, 57], total, attack=4.5, release=OMEN_TAIL), 0.5)
    for k, t0 in enumerate(OMEN_BEEPS):
        add(buf, t0, beep(0.09), 0.10 + 0.012 * k, pan=0.15 * (-1) ** k)
    for k, t0 in enumerate(OMEN_THUD):
        add(buf, t0, thump(45, 1.0), 0.16 + 0.04 * k)
    for k, m in enumerate([62, 69, 74]):                    # 終わりに薄い鐘 (塔が目を覚ます)
        add(buf, 4.9 + 0.35 * k, fmbell(m, 2.0, decay=2.4, idx=1.6), 0.05 + 0.01 * k, pan=(-0.3, 0.3, 0)[k])
    buf = reverb(buf, 2.4, 0.42, seed=267)
    t = np.arange(len(buf)) / SR
    buf *= np.where(t > OMEN_SEC, np.clip(1 - (t - OMEN_SEC) / OMEN_TAIL, 0, 1), 1)[:, None]
    buf *= np.minimum(1, t / 0.004)[:, None]
    return buf / np.max(np.abs(buf)) * 0.5


def add_bar(buf, base, b):
    for k in range(4):                                       # 拍ごとの低い脈 (1 拍目は強く)
        add(buf, base + k * BEAT, thump(CHORDS[b][0], 0.4), 0.12 if k == 0 else 0.05)
    for k, m in enumerate(ARP[b]):                           # 8 分のアルペジオ
        add(buf, base + k * E8, fmbell(m, 0.9), 0.09, pan=0.35 if k % 2 else -0.35)
    for k, m in enumerate(CHORDS[b]):                        # 和音の持続 (やわらかい)
        add(buf, base, drone([m + 12 if m < 52 else m], BAR + 0.4, attack=0.25, release=0.5), 0.12, pan=(-0.4, 0.4, -0.2, 0.2)[k])


def main_track():
    buf = np.zeros((int((INTRO_SEC + LOOP_SEC * 3 + 3.0) * SR), 2))
    # ---- 来た: 段が下から灯る (昇るクリック) → 火が入る ----
    for k, t0 in enumerate(ARR_SEG):
        add(buf, t0, click(74 + [0, 2, 3, 5, 7, 8, 10, 12, 14, 15][k]), 0.07, pan=-0.4 + 0.08 * k)
    add(buf, ARR_FIRE, thump(45, 1.2), 0.22)
    for k, m in enumerate([62, 69, 74, 76, 81]):
        add(buf, ARR_FIRE + 0.02 * k, bell(m, 2.0, decay=2.2), 0.06, pan=(-0.4, 0.4, -0.2, 0.2, 0)[k])
    add(buf, 0.0, drone([50, 57], INTRO_SEC + 0.5, attack=0.6, release=0.4), 0.3)
    for t0, d in [[1.875, DOT], [2.1875, DASH]]:
        add(buf, t0, beep(d), 0.11)
    # ---- ループ (3 コピー。2 コピー目を取り出す) ----
    for c in range(3):
        base = INTRO_SEC + c * LOOP_SEC
        add(buf, base, drone([50, 57], LOOP_SEC + 1.0, attack=0.02, release=1.0), 0.22)
        for b in range(LOOP_BARS):
            add_bar(buf, base + b * BAR, b)
        for t0, d in BEEPS:
            add(buf, base + t0, beep(d), 0.11)
    buf = reverb(buf, 2.0, 0.34, seed=2670)
    intro = buf[:int(INTRO_SEC * SR)]
    s0 = int((INTRO_SEC + LOOP_SEC) * SR)
    n = int(LOOP_SEC * SR)
    loop, loop_next = buf[s0:s0 + n], buf[s0 + n:s0 + 2 * n]
    scale = 0.74 / np.max(np.abs(np.concatenate([intro, loop])))
    out = np.concatenate([intro, loop]) * scale
    out *= np.minimum(1, np.arange(len(out)) / (0.004 * SR))[:, None]
    return out, loop * scale, loop_next * scale


def send_track():
    buf = np.zeros((int(SEND_SEC * SR), 2))
    for k, t0 in enumerate([0.0, 0.07, 0.14]):              # 昇る 3 つのビープ
        add(buf, t0, beep(0.05, 88 + 5 * k), 0.13)
    add(buf, 0.24, thump(45, 1.0), 0.2)
    for k, m in enumerate([74, 81, 86, 88]):
        add(buf, 0.24 + 0.015 * k, fmbell(m, 1.5, decay=2.6, idx=1.8), 0.08, pan=(-0.4, 0.4, -0.2, 0.2)[k])
    buf = reverb(buf, 1.4, 0.35, seed=2671)
    t = np.arange(len(buf)) / SR
    buf *= np.minimum(1, t / 0.004)[:, None] * np.clip((SEND_SEC - t) / 0.3, 0, 1)[:, None]
    return buf / np.max(np.abs(buf)) * 0.6


if __name__ == '__main__':
    omen, (main, loop, loop_next), send = omen_track(), main_track(), send_track()
    for nm, b in (('omen', omen), ('main', main), ('send', send)):
        write_wav(os.path.join(OUT, 'tower_%s.wav' % nm), b)
    print('omen %.2f / main %.2f / send %.2f 秒' % (len(omen) / SR, len(main) / SR, len(send) / SR))
    if '--check' in sys.argv:
        print('最大: omen %.3f main %.3f send %.3f' % tuple(np.max(np.abs(x)) for x in (omen, main, send)))
        print('先頭と末尾: omen %.5f %.5f / send %.5f %.5f' % (abs(omen[0, 0]), abs(omen[-1, 0]), abs(send[0, 0]), abs(send[-1, 0])))
        for nm, b in (('omen', omen), ('main', main), ('send', send)):
            print('音域 (〜200Hz・200〜2k・2k〜) %s %s' % (nm, ['%.0f%%' % (100 * p) for p in band_power(b)]))
        print('ループ継ぎ目: 2 周目と 3 周目の頭の最大差 %.6f' % np.max(np.abs(loop[:4000] - loop_next[:4000])))
        print('末尾と 2.5 秒の差 %.5f (1 サンプルの動き %.5f)' % (abs(main[-1, 0] - main[int(INTRO_SEC * SR), 0]), abs(main[-1, 0] - main[-2, 0])))
