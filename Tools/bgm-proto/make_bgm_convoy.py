"""商船団 (convoy) 用の BGM の試作 (Issue #266)。

2 曲を作る。make_bgm_planetsong.py と同じ作り方 (numpy だけで波形を作る。リバーブは scipy の FFT たたみこみ)。
  convoy_omen.wav ... 前兆の曲 (6 秒 + 余韻 1.2 秒、ループなし)。ふだんの曲から切り替わって鳴り始める。
  convoy_main.wav ... 来た〜通りかかる間の曲 (21.6 秒 = 来た 1 小節 2.4 秒 + ループ 8 小節 19.2 秒)。
                      ループ点は 2.4 秒 → 21.6 秒 (21.6 秒に来たら 2.4 秒に戻る。継ぎ目の段差なし)。
  convoy_deal.wav ... 取引成立の音 (約 1.2 秒)。店で品物を買った瞬間に 1 回だけ鳴らす。

曲の作りの狙い (商船団 = 品物を積んだ陽気な交易の船団が、航路を通りかかる。よいこと):
  - A のメジャー (A B C# D E F# G#)。I-vi-IV-V の素直な進行。港の行進のような 2 拍子の弾み
  - 汽笛: 低い A と E の 5 度をいっしょに鳴らす、真鍮のような持続音。前兆では遠く (小さくこもって)、来たときは近く 2 回
  - 航路の灯: 前兆で、画面の航路の灯がともる時刻にガラスのベルが 1 つずつ (A のペンタで昇る)
  - 本編: テンポ 100 (1 拍 0.6 秒、1 小節 2.4 秒)。撥弦のベース (根音と 5 度)、軽いキック (1・3 拍)、
          ブラシのスネア (2・4 拍)、シェイカー (8 分)、アコーディオンふうの和音、木琴ふうの旋律。
          4 小節目と 8 小節目の終わりに小さなコインの音 (交易)
  - 怪しい商船団 (D のフリジアン・暗い) と取りちがえないよう、明るく・速く・高めにした

時刻の一覧 (画面と同じ。Tools/design-mock-event-fx/index.html の CONVOY と揃える):
  前兆の汽笛 0.3 / 3.3 秒、航路の灯 OM_BEACONS (10 個)、来た 6.0 秒 (本編の 0 秒)
  来た: 汽笛 0.00 / 0.75 秒、ループ: 1 拍ごとに灯が流れる (0.6 秒)・小節の頭で船の灯が光る (2.4 秒ごと)
  旋律 MELODY の音の時刻に、画面ではコンテナ船から荷の粒が 1 つ昇る

使い方: python3 make_bgm_convoy.py --check  → このフォルダに wav を書き、数値の確認を出す。
ゲームには ogg にして使う:
  ffmpeg -i convoy_omen.wav -c:a libvorbis -q:a 2 convoy_omen.ogg   (main・deal も同じ)
モックには軽くするため、ひとつの音にまとめて (モノラル) 小さめに埋め込んでいる:
  ffmpeg -i convoy_main.wav -ac 1 -c:a libvorbis -q:a 0 mock_main.ogg
"""
import numpy as np, wave, os, sys
from scipy.signal import fftconvolve

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
BPM = 100
BEAT = 60 / BPM          # 0.6 秒
BAR = BEAT * 4           # 2.4 秒
OMEN_SEC = 6.0
OMEN_TAIL = 1.2
INTRO_SEC = BAR          # 来た 1 小節
LOOP_BARS = 8
LOOP_SEC = BAR * LOOP_BARS     # 19.2 秒
MAIN_SEC = INTRO_SEC + LOOP_SEC  # 21.6 秒
OM_HORNS = [(0.3, 1.6), (3.3, 1.5)]                                  # 前兆の遠い汽笛 (時刻, 長さ)
OM_BEACONS = [0.6, 1.5, 2.3, 3.0, 3.6, 4.1, 4.55, 4.95, 5.3, 5.6]     # 航路の灯 (画面と同じ)
OM_BELLS = [69, 71, 73, 76, 78, 81, 83, 85, 88, 90]                   # 灯ごとのベル (A のペンタで昇る)
ARRIVE_HORNS = [(0.0, 0.62), (0.75, 1.3)]                            # 来たときの汽笛 2 回
# 小節ごとの和音 (ベースの根音, 和音の音)
CHORDS = [
    (45, [57, 61, 64, 69]),   # A
    (42, [57, 61, 66, 69]),   # F#m
    (38, [57, 62, 66, 69]),   # D
    (40, [56, 59, 64, 68]),   # E
    (45, [57, 61, 64, 69]),   # A
    (42, [57, 61, 66, 69]),   # F#m
    (38, [57, 62, 66, 69]),   # D (後半 E)
    (45, [57, 61, 64, 69]),   # A
]
# 旋律 (拍, MIDI, 長さ[拍])。E5=76 C#5=73 A5=81 F#5=78 B5=83 C#6=85 G#5=80
MELODY_BEATS = [
    (0, 76, 1), (1, 73, .5), (1.5, 76, .5), (2, 81, 2),
    (4, 78, 1), (5, 76, .5), (5.5, 73, .5), (6, 69, 1.5), (7.5, 71, .5),
    (8, 73, 1), (9, 74, .5), (9.5, 76, .5), (10, 78, 1), (11, 76, 1),
    (12, 71, 1), (13, 73, .5), (13.5, 71, .5), (14, 68, 2),
    (16, 76, 1), (17, 73, .5), (17.5, 76, .5), (18, 81, 1), (19, 83, 1),
    (20, 85, 1.5), (21.5, 83, .5), (22, 81, 1), (23, 78, 1),
    (24, 78, 1), (25, 81, 1), (26, 80, 1), (27, 76, 1),
    (28, 81, 2), (30, 76, .5), (30.5, 78, .5), (31, 80, 1),
]
MELODY = [(b * BEAT, m, d * BEAT) for b, m, d in MELODY_BEATS]
COINS = [3 * BAR + 3.5 * BEAT, 7 * BAR + 3.5 * BEAT]   # コインの音 (ループ内の時刻)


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


def horn(m, dur, bright=1.0, attack=0.12, release=0.35, seed=0):
    """汽笛: 真鍮のような持続音。倍音を足し、高い倍音ほど弱く (bright が小さいほどこもる)。5 度上を少し重ねる。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for v, (dm, g) in enumerate(((0, 1.0), (7, 0.55))):
        f0 = freq(m + dm) * (1 + 0.0025 * np.sin(2 * np.pi * 4.6 * t + seed + v))
        ph = 2 * np.pi * np.cumsum(f0) / SR
        for k in range(1, 14):
            a = g / k ** (1.9 - 0.7 * bright) * (0.45 if k == 1 else 1.0)   # 基音は控えめ (スマホのスピーカー向け)
            if k * freq(m + dm) > 5000:
                break
            out += a * np.sin(k * ph + 0.3 * k)
    # 鳴り始めに少し音程が上がってから落ち着く (本物の汽笛のくせ)
    out *= env_ar(n, attack, release) * (0.85 + 0.15 * np.minimum(1, t / 0.25))
    return out / 4.0


def pluck(m, dur, decay=7.0, bright=0.3):
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + bright * np.sin(2 * ph) * np.exp(-t * 9) + 0.08 * np.sin(3 * ph) * np.exp(-t * 14)
    return s * np.minimum(1, t / 0.004) * np.exp(-t * decay)


def mallet(m, dur, decay=6.0):
    """木琴ふうの旋律: 基音 + 4 倍音 (すぐ消える)。"""
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + 0.35 * np.sin(4 * ph) * np.exp(-t * 22) + 0.12 * np.sin(10 * ph) * np.exp(-t * 40)
    return s * np.minimum(1, t / 0.002) * np.exp(-t * decay)


def bell(m, dur, decay=3.2):
    t = np.arange(int(dur * SR)) / SR
    ph = 2 * np.pi * freq(m) * t
    s = np.sin(ph) + 0.30 * np.sin(2.76 * ph) * np.exp(-t * 6) + 0.10 * np.sin(5.4 * ph) * np.exp(-t * 12)
    return s * np.minimum(1, t / 0.003) * np.exp(-t * decay)


def squeeze(m, dur, seed=0):
    """アコーディオンふうの和音の 1 音: 少しずれた 2 本ののこぎり波 (倍音を早めに丸める) + 息のようなゆれ。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for cents in (-6, 6):
        f0 = freq(m) * 2 ** (cents / 1200)
        ph = 2 * np.pi * f0 * t + seed
        for k in range(1, 9):
            out += np.sin(k * ph) / k ** 1.6
    out *= 1 + 0.08 * np.sin(2 * np.pi * 5.5 * t + seed)
    return out * env_ar(n, 0.04, 0.12) / 3.0


def kick(dur=0.32):
    t = np.arange(int(dur * SR)) / SR
    f = 55 * (1 + 2.2 * np.exp(-t * 30))
    ph = 2 * np.pi * np.cumsum(f) / SR
    return np.sin(ph) * np.minimum(1, t / 0.003) * np.exp(-t * 11)


def noise_hit(rng, dur, decay, hp=1, tone=0.0, tf=200):
    """ブラシ・シェイカー: 雑音を差分で高い音寄りにして減衰。tone で胴の音を少し足す。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    x = rng.standard_normal(n)
    for _ in range(hp):
        x = np.diff(np.concatenate([[0], x]))
    x = x / (2 ** hp) + tone * np.sin(2 * np.pi * tf * t)
    return x * np.minimum(1, t / 0.002) * np.exp(-t * decay)


def reverb(buf, sec=1.6, wet=0.26, seed=266):
    rng = np.random.default_rng(seed)
    n = int(sec * SR)
    t = np.arange(n) / SR
    out = buf * (1 - wet * 0.35)
    for ch in range(2):
        ir = rng.standard_normal(n) * np.exp(-t * 3.6)
        ir = np.convolve(ir, np.ones(5) / 5, mode='same')
        ir[0] = 0
        ir /= np.sqrt(np.sum(ir ** 2))
        out[:, ch] += fftconvolve(buf[:, ch], ir)[:len(buf)] * wet
    return out


def lowpass(x, k):
    """ゆるい低域通過 (移動平均)。遠くの音をこもらせる。"""
    return np.convolve(x, np.ones(k) / k, mode='same')


# ---------- 前兆の曲 ----------
def omen_track():
    total = OMEN_SEC + OMEN_TAIL
    buf = np.zeros((int(total * SR), 2))
    t = np.arange(len(buf)) / SR
    rng = np.random.default_rng(2661)
    tailfade = np.where(t > OMEN_SEC, np.clip(1 - (t - OMEN_SEC) / OMEN_TAIL, 0, 1), 1)
    # 遠い汽笛 2 回 (A2+E3)。1 回目は遠くこもって、2 回目は少し近い
    for k, (t0, d) in enumerate(OM_HORNS):
        h = horn(45, d, bright=0.2 + 0.25 * k, attack=0.35, release=0.6, seed=k)
        h = lowpass(h, 9 - 4 * k)
        add(buf, t0, h, 0.34 + 0.12 * k, pan=0.5 - 0.2 * k)   # 右 (航路の来る方) から
    # 航路の灯のベル (A のペンタで昇る。右から左へ、だんだん中央へ)
    for k, t0 in enumerate(OM_BEACONS):
        p = 0.6 - 1.2 * k / (len(OM_BEACONS) - 1)
        add(buf, t0, bell(OM_BELLS[k], 1.6, decay=3.8), 0.07 + 0.012 * k, pan=p)
        add(buf, t0, pluck(OM_BELLS[k] - 12, 0.6, 9.0), 0.04, pan=p)
    # 和音の持続 (A) がゆっくり大きくなる
    for k, m in enumerate([57, 64, 69, 73]):
        s = squeeze(m, total - 1.0 - 0.6 * k, seed=k) * np.minimum(1, np.arange(int((total - 1.0 - 0.6 * k) * SR)) / SR / 3.0)
        add(buf, 1.0 + 0.6 * k, s, 0.045, pan=(-0.4, 0.4, -0.2, 0.2)[k])
    # 3 秒からシェイカー (8 分) がせり上がる
    for i in range(int(3.0 / (BEAT / 2)), int(OMEN_SEC / (BEAT / 2))):
        t0 = i * BEAT / 2
        g = 0.02 + 0.05 * (t0 - 3.0) / 3.0
        add(buf, t0, noise_hit(rng, 0.09, 45, hp=2), g, pan=0.3 if i % 2 else -0.3)
    # 5.4 秒から入りの小さな太鼓 (16 分 3 つ) → 6.0 秒で本編の頭
    for k, t0 in enumerate([5.4, 5.55, 5.7, 5.85]):
        add(buf, t0, noise_hit(rng, 0.18, 20, hp=1, tone=0.6, tf=180 + 30 * k), 0.10 + 0.03 * k, pan=(-0.3, -0.1, 0.1, 0.3)[k])
    buf *= tailfade[:, None]
    buf = reverb(buf, 1.8, 0.30)
    buf *= tailfade[:, None]
    return buf / np.max(np.abs(buf)) * 0.46


# ---------- 本編の曲 ----------
def add_bar(buf, base, bar, gain=1.0):
    rng = np.random.default_rng(1000 + bar)   # 小節ごとに同じ雑音 (ループのどのコピーでも同じ音にして、継ぎ目をそろえる)
    root, pad = CHORDS[bar]
    split = bar == 6       # 7 小節目は後半を E に
    for b in range(4):
        t0 = base + b * BEAT
        r = root if not (split and b >= 2) else 40
        # ベース (1・3 拍は根音、2・4 拍は 5 度。8 分の裏で小さく)
        add(buf, t0, pluck(r + (7 if b % 2 else 0), 0.5, 8.0, 0.9), 0.20 * gain)
        add(buf, t0 + BEAT / 2, pluck(r + 12, 0.3, 12.0, 0.3), 0.10 * gain)
        # キック (1・3 拍)、ブラシ (2・4 拍)
        if b % 2 == 0:
            add(buf, t0, kick(), 0.20 * gain)
        else:
            add(buf, t0, noise_hit(rng, 0.22, 16, hp=1, tone=0.15, tf=210), 0.16 * gain, pan=0.15)
        # シェイカー (8 分)
        add(buf, t0, noise_hit(rng, 0.07, 55, hp=2), 0.05 * gain, pan=-0.35)
        add(buf, t0 + BEAT / 2, noise_hit(rng, 0.07, 55, hp=2), 0.075 * gain, pan=0.35)
        # アコーディオンふうの和音 (裏拍で弾む)
        chord = pad if not (split and b >= 2) else CHORDS[3][1]
        for k, m in enumerate(chord):
            add(buf, t0 + BEAT / 2, squeeze(m, BEAT * 0.42, seed=bar * 7 + k), 0.07 * gain, pan=(-0.45, 0.45, -0.2, 0.2)[k])


def add_melody(buf, base):
    for (t0, m, d) in MELODY:
        add(buf, base + t0, mallet(m, d + 0.6, 5.5), 0.30, pan=0.0)
        add(buf, base + t0, mallet(m + 12, 0.5, 9.0), 0.05, pan=0.3)
    for t0 in COINS:
        for k, m in enumerate((93, 98, 100)):
            add(buf, base + t0 + k * 0.07, bell(m, 0.5, decay=9.0), 0.06 - 0.012 * k, pan=0.4 - 0.4 * k)


def main_track():
    rng = np.random.default_rng(266)
    buf = np.zeros((int((INTRO_SEC + LOOP_SEC * 3 + 2.0) * SR), 2))
    # ---- 来た (1 小節): 汽笛 2 回 (近く・明るく) + キック + ベルの昇り ----
    for k, (t0, d) in enumerate(ARRIVE_HORNS):
        add(buf, t0, horn(57, d, bright=0.95, attack=0.05, release=0.18, seed=10 + k), 0.36, pan=0.15)
        add(buf, t0, horn(45, d, bright=0.6, attack=0.05, release=0.18, seed=12 + k), 0.30, pan=-0.15)
        add(buf, t0, kick(0.4), 0.24)
    for k, m in enumerate([69, 73, 76, 81, 85, 88]):
        add(buf, 1.2 + k * 0.1, bell(m, 1.4, decay=3.5), 0.07, pan=0.5 - 0.2 * k)
    for k, t0 in enumerate([1.8, 1.95, 2.1, 2.25]):
        add(buf, t0, noise_hit(rng, 0.18, 20, hp=1, tone=0.6, tf=180 + 30 * k), 0.12, pan=(-0.3, -0.1, 0.1, 0.3)[k])
    for k, m in enumerate([57, 61, 64, 69]):
        add(buf, 0.0, squeeze(m, 2.2, seed=40 + k) * np.exp(-np.arange(int(2.2 * SR)) / SR * 0.8), 0.06, pan=(-0.45, 0.45, -0.2, 0.2)[k])
    # ---- ループ (8 小節 × 3 コピー。2 コピー目を取り出す) ----
    for c in range(3):
        base = INTRO_SEC + c * LOOP_SEC
        for b in range(LOOP_BARS):
            add_bar(buf, base + b * BAR, b)
        add_melody(buf, base)
    buf = reverb(buf, 1.6, 0.26)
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
    """取引成立: 低い一打 → A5・E6 の 2 音 → コインの音 3 つ (だんだん高く)。明るい A の調。"""
    rng = np.random.default_rng(2662)
    buf = np.zeros((int(1.4 * SR), 2))
    add(buf, 0.0, kick(0.4), 0.5)
    add(buf, 0.0, horn(57, 0.35, bright=0.9, attack=0.02, release=0.15), 0.25)
    add(buf, 0.10, bell(81, 1.2, decay=4.0), 0.30, pan=-0.2)
    add(buf, 0.22, bell(88, 1.1, decay=4.0), 0.28, pan=0.2)
    for k, m in enumerate((93, 97, 100)):
        add(buf, 0.40 + k * 0.09, bell(m, 0.6, decay=8.0), 0.16 - 0.03 * k, pan=0.3 - 0.3 * k)
        add(buf, 0.40 + k * 0.09, noise_hit(rng, 0.05, 70, hp=2), 0.05)
    buf = reverb(buf, 1.0, 0.22)
    buf *= np.minimum(1, np.arange(len(buf))[::-1] / (0.2 * SR))[:, None]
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
        print('ループ継ぎ目の段差: 末尾と 2.4 秒の差 %.5f (前後の 1 サンプルの動き %.5f)' % (j, abs(main[-1, 0] - main[-2, 0])))
        r = lambda a, b: np.sqrt(np.mean(main[int(a * SR):int(b * SR)] ** 2))
        print('音量 (実効値): 来た 0〜2 秒 %.3f / 2.4〜7 秒 %.3f / 15〜21 秒 %.3f' % (r(0, 2), r(2.4, 7), r(15, 21.6)))
        ro = lambda a, b: np.sqrt(np.mean(omen[int(a * SR):int(b * SR)] ** 2))
        print('前兆の音量 (実効値): 0〜2 秒 %.3f / 2〜4 秒 %.3f / 4〜6 秒 %.3f' % (ro(0, 2), ro(2, 4), ro(4, 6)))
