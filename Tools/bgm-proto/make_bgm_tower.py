"""古代の信号塔 (tower) 用の BGM の試作 (Issue #267)。

3 つ作る。make_bgm_planetsong.py の部品 (声・撥弦・リバーブ) を借りる。電子音 (ピーというビープ) は使わない。
  tower_omen.wav ... 前兆の曲 (6 秒 + 余韻 1.2 秒、ループなし)。
  tower_main.wav ... 来た〜効いている間の曲 (20.0 秒 = 来た 1 小節 4.0 秒 + ループ 4 小節 16.0 秒)。ループ点 4.0 → 20.0 秒。
  tower_send.wav ... 信号を送った音 (2.4 秒)。エネルギーが 33% / 66% / 100% に届いた瞬間に 1 回ずつ。BGM の上に重ねて鳴らす。

曲の作りの狙い (古代の信号塔 = 太古の石の塔が目を覚まし、神秘の光を空へ送る):
  - 音階: D のドリア (D E F G A B C)。D と A の空虚 5 度の低い持続音 (石の重さ・古さ)
  - 声: 言葉のない「うー」「おー」「あー」の合唱 (神殿の聖歌)。ゆっくり重なって広がる
  - 打楽器: 大きな銅鑼・シンギングボウル (長い余韻、非整数倍音)、枠太鼓の低い一打 (鼓動)
  - 弦: 古代のリラ (やわらかい撥弦)。遅い上昇のアルペジオ
  - 空気: 風のような息の雑音 (ゆっくりふくらむ)
  - テンポ 60、1 小節 4.0 秒。Dm(add9) → C(add9) → B♭(add9) → Asus2 の 4 小節がループ

時刻の一覧 (画面と同じ数。Tools/design-mock-event-fx/index.html の TOWER と揃える):
  前兆: 灯台の光＝ボウルの音 OMEN_STRIKES、段が浮かぶ時刻＝リラの音 (0.7 + 0.5k 秒、10 回)、地の底の一打 OMEN_THUD
  来た: 段 0.00〜0.72 (0.08 秒ごと。リラの上昇)、火 0.90 (銅鑼＋合唱)
  ループ: 銅鑼 STRIKES (ループの頭からの秒)。灯台の光と同じ

使い方: python3 make_bgm_tower.py [--check] → wav を書く。モック用の ogg (軽くするため 1ch・32kHz):
  ffmpeg -i tower_omen.wav -ac 1 -ar 32000 -c:a libvorbis -q:a 0 tower_omen.ogg   (main・send も同じ)
"""
import numpy as np, os, sys
from scipy.signal import fftconvolve
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from make_bgm_planetsong import SR, freq, add, env_ar, pluck, thump, voice, reverb, write_wav, band_power

OUT = os.path.dirname(os.path.abspath(__file__))
BAR = 4.0
OMEN_SEC, OMEN_TAIL = 6.0, 1.2
INTRO_SEC = BAR
LOOP_BARS = 4
LOOP_SEC = BAR * LOOP_BARS  # 16.0 秒
SEND_SEC = 2.4

OMEN_STRIKES = [0.7, 2.2, 3.6, 4.8, 5.6]
OMEN_THUD = [1.5, 3.4, 4.9]
SEG_RUN = [50, 57, 62, 65, 69, 72, 74, 77, 81, 84]   # 段が灯る・浮かぶ時の上昇 (D ドリアの音)
ARR_FIRE = 0.9
STRIKES = [0, 4, 6, 8, 12, 14]                        # ループの頭からの秒。画面の灯台の光と同じ
CHORDS = [[62, 69, 74], [60, 67, 72], [58, 65, 70], [57, 64, 69]]     # 合唱 (Dm(add9) / C / B♭ / Asus2)
BASS = [38, 36, 34, 33]
ARP = [[62, 65, 69, 72], [60, 64, 67, 72], [58, 62, 65, 70], [57, 62, 64, 69]]
MELODY = [(0.0, 74, 3.2), (4.0, 72, 3.2), (8.0, 70, 3.2), (12.0, 69, 3.8)]  # 合唱の長い旋律 (「あー」)


def bowl(m, dur, decay=1.1, bright=1.0):
    """銅鑼・シンギングボウル。非整数倍音がゆっくり唸り、長く響く。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m)
    s = np.sin(2 * np.pi * f * t)
    s += 0.55 * bright * np.sin(2 * np.pi * f * 2.76 * t) * np.exp(-t * decay * 1.6)
    s += 0.32 * bright * np.sin(2 * np.pi * f * 5.40 * t) * np.exp(-t * decay * 2.4)
    s += 0.20 * np.sin(2 * np.pi * f * 1.004 * t) * np.exp(-t * decay * .7)    # 唸り (うなり)
    return s * np.minimum(1, t / 0.012) * np.exp(-t * decay * 0.6)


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


def breath(dur, seed=1):
    """風のような息 (雑音をなめらかにしてゆっくりふくらます)。"""
    n = int(dur * SR)
    rng = np.random.default_rng(seed)
    x = fftconvolve(rng.standard_normal(n), np.ones(90) / 90, mode='same')
    t = np.arange(n) / SR
    lfo = 0.6 + 0.4 * np.sin(2 * np.pi * t / 5.3 + seed)
    return x * lfo * env_ar(n, 1.2, 1.2) * 3.0


def lyre(m, dur=2.0, decay=2.4):
    return pluck(m, dur, decay)


def choir(ms, t0, dur, buf, gain=0.22, vowel='o', attack=1.0, release=1.2, seed=0):
    for k, m in enumerate(ms):
        v = voice(m, dur, vowel if k % 2 == 0 else 'u', attack=attack, release=release, seed=seed + k)
        add(buf, t0, v, gain, pan=(-0.5, 0.5, 0.0, -0.25, 0.25)[k % 5])


def omen_track():
    total = OMEN_SEC + OMEN_TAIL
    buf = np.zeros((int(total * SR), 2))
    t = np.arange(len(buf)) / SR
    add(buf, 0.0, drone([50, 57], total, attack=4.5, release=OMEN_TAIL), 0.5)
    add(buf, 0.0, breath(total, 1), 0.10)
    choir([62], 0.5, 6.0, buf, 0.20, 'u', attack=2.4, release=1.4, seed=1)
    choir([69], 2.0, 4.6, buf, 0.20, 'u', attack=2.0, release=1.4, seed=3)
    choir([74, 81], 3.6, 3.4, buf, 0.18, 'o', attack=1.6, release=1.4, seed=5)
    for k, t0 in enumerate([0.7 + 0.5 * i for i in range(10)]):          # 段が浮かぶたびに昇るリラ
        add(buf, t0, lyre(SEG_RUN[k], 1.8, 2.6), 0.05 + 0.006 * k, pan=0.4 * (-1) ** k)
    for k, t0 in enumerate(OMEN_STRIKES):                               # 灯台の光 = ボウル
        add(buf, t0, bowl(62 if k < 4 else 69, 3.0, 1.0), 0.07 + 0.02 * k, pan=0.0)
    for k, t0 in enumerate(OMEN_THUD):                                  # 地の底の枠太鼓
        add(buf, t0, thump(43, 1.0), 0.16 + 0.04 * k)
    buf = reverb(buf, 2.6, 0.45, seed=267)
    buf *= np.where(t > OMEN_SEC, np.clip(1 - (t - OMEN_SEC) / OMEN_TAIL, 0, 1), 1)[:, None]
    buf *= np.minimum(1, t / 0.004)[:, None]
    return buf / np.max(np.abs(buf)) * 0.5


def add_bar(buf, base, b):
    add(buf, base, drone([BASS[b] + 12, BASS[b] + 19], BAR + 0.6, attack=0.4, release=0.8), 0.20)
    choir(CHORDS[b], base, BAR + 1.0, buf, 0.14, 'o', attack=1.2, release=1.4, seed=10 + b * 3)
    for k, m in enumerate(ARP[b]):                                      # 遅い上昇のアルペジオ (1 拍 = 1 音)
        add(buf, base + k * 1.0, lyre(m + 12 if k == 3 else m, 2.2, 2.2), 0.07, pan=0.45 if k % 2 else -0.45)
    add(buf, base, thump(43, 0.9), 0.14)                                # 枠太鼓の鼓動 (1 拍目と 3 拍目)
    add(buf, base + 2.0, thump(40, 0.8), 0.07)


def main_track():
    buf = np.zeros((int((INTRO_SEC + LOOP_SEC * 3 + 3.0) * SR), 2))
    # ---- 来た: 段が下から灯る (リラが昇る) → 0.9 秒に火が入る (銅鑼 + 合唱の大きな和音) ----
    for k in range(10):
        add(buf, 0.08 * k, lyre(SEG_RUN[k], 1.6, 3.0), 0.06, pan=-0.4 + 0.08 * k)
    add(buf, 0.0, drone([50, 57], INTRO_SEC + 0.5, attack=0.5, release=0.5), 0.35)
    add(buf, ARR_FIRE, bowl(50, 4.0, 0.7), 0.24)
    add(buf, ARR_FIRE, bowl(62, 3.2, 0.9, 0.6), 0.10, pan=0.3)
    add(buf, ARR_FIRE, thump(38, 1.4), 0.30)
    choir([50, 57, 62, 66, 69, 74], ARR_FIRE - 0.1, INTRO_SEC + 0.4, buf, 0.22, 'a', attack=0.3, release=1.5, seed=40)
    # ---- ループ (3 コピー。2 コピー目を取り出す) ----
    for c in range(3):
        base = INTRO_SEC + c * LOOP_SEC
        add(buf, base, breath(LOOP_SEC + 1.0, 2), 0.07)
        for b in range(LOOP_BARS):
            add_bar(buf, base + b * BAR, b)
        for t0, m, d in MELODY:                                          # 合唱の長い旋律
            v = voice(m, d + 0.8, 'a', attack=0.8, release=1.0, seed=int(t0) + 70)
            add(buf, base + t0, v, 0.17, pan=0.0)
        for t0 in STRIKES:                                               # 銅鑼 (小節の頭) とボウル (3 拍目)
            big = t0 % 4 == 0
            add(buf, base + t0, bowl(50 if big else 62, 3.6, 0.9), 0.15 if big else 0.08)
    buf = reverb(buf, 2.4, 0.40, seed=2670)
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
    for k, m in enumerate([62, 69, 74, 81]):                             # 昇るリラ
        add(buf, 0.07 * k, lyre(m, 1.4, 3.0), 0.09, pan=-0.3 + 0.2 * k)
    add(buf, 0.30, bowl(50, 2.2, 1.0), 0.22)
    add(buf, 0.30, thump(40, 1.0), 0.22)
    choir([62, 69, 74, 78], 0.2, 2.0, buf, 0.18, 'a', attack=0.15, release=0.9, seed=90)
    buf = reverb(buf, 1.6, 0.38, seed=2671)
    t = np.arange(len(buf)) / SR
    buf *= np.minimum(1, t / 0.004)[:, None] * np.clip((SEND_SEC - t) / 0.4, 0, 1)[:, None]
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
        print('末尾と 4.0 秒の差 %.5f (1 サンプルの動き %.5f)' % (abs(main[-1, 0] - main[int(INTRO_SEC * SR), 0]), abs(main[-1, 0] - main[-2, 0])))
