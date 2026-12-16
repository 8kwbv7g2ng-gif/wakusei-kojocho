"""流星群 (meteor) 用の BGM の試作 (Issue #233)。

2 曲を作る。make_bgm_shadyfleet.py と同じ作り方 (numpy だけで波形を作る)。
  meteor_omen.wav ... 前兆の曲 (6 秒 + 余韻 1.2 秒、ループしない)。ふだんの曲から切り替わって鳴り始める。
  meteor_main.wav ... 流星群のあいだの曲 (10 小節 = 30.0 秒、ループしない)。イベントの 30 秒にぴったり合わせてある。

曲の作りの狙い (流星群 = 良いことが起きる。マージ倍率 +1):
  - G のリディアン風 (G A B C# D E F#)。長調の明るさに #4 の「きらっ」を足す。不穏にはしない (闇市・商船団の逆)
  - 前兆: ドラムなし。高いきらめきの重なりがだんだん増え、はぐれ星の時刻に合わせて音階を上るベルが 8 つ鳴る
  - 来た (0.00・0.35・0.70 秒): 画面の流れ星の 3 波に合わせた、下へ流れる光の音 + 和音 + やわらかい低い一打
  - 本編: テンポ 80、1 小節 3.0 秒。G → D/F# → Em7 → Cmaj7(#11) の 4 小節を 2 周し、
          9 小節目で C に寄り道、10 小節目で G に帰って光が消えていく (25 秒からは画面の流れ星もまばらになる)
  - 名残の 1 本 (29.4 秒) に合わせて、最後の下降音を 1 つだけ鳴らす

時刻の一覧 (画面と同じ式。Tools/design-mock-meteor/index.html の OM・BURST・ACT と揃える):
  前兆のはぐれ星 0.9 / 2.1 / 3.1 / 3.9 / 4.5 / 5.0 / 5.4 / 5.7 秒、来た 6.0 秒 (本編の 0 秒)、名残 本編 29.4 秒

使い方: python3 make_bgm_meteor.py  → このフォルダに wav を書く。ゲームやモックには ogg にして使う:
  ffmpeg -i meteor_main.wav -c:a libvorbis -q:a 2 meteor_main.ogg
"""
import numpy as np, wave, os

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
rng = np.random.default_rng(233)
BPM = 80
BEAT = 60 / BPM          # 0.75 秒
BAR = BEAT * 4           # 3.0 秒
OMEN_SEC = 6.0
OMEN_TAIL = 1.2          # 前兆の余韻 (本編の頭に重ねる)
MAIN_BARS = 10
MAIN_SEC = BAR * MAIN_BARS   # 30.0 秒
STRAYS = [0.9, 2.1, 3.1, 3.9, 4.5, 5.0, 5.4, 5.7]   # 前兆のはぐれ星 (画面と同じ時刻)
WAVES = [0.0, 0.35, 0.70]                             # 来たときの 3 波
FAREWELL = 29.4                                       # 名残の 1 本


def freq(m):
    return 440 * 2 ** ((m - 69) / 12)


def add(buf, start, sig, gain=1.0, pan=0.0):
    i = int(start * SR)
    n = min(len(sig), len(buf) - i)
    if n <= 0 or i < 0:
        return
    l = np.sqrt((1 - pan) / 2) * np.sqrt(2)
    r = np.sqrt((1 + pan) / 2) * np.sqrt(2)
    buf[i:i + n, 0] += sig[:n] * gain * l
    buf[i:i + n, 1] += sig[:n] * gain * r


def tone(m, dur, kind='sine', attack=0.01, decay=None, detune=0.0, vib=0.0):
    t = np.arange(int(dur * SR)) / SR
    f = freq(m) * (2 ** (detune / 1200))
    ph = 2 * np.pi * f * t
    if vib:
        ph = ph + vib * np.sin(2 * np.pi * 5.2 * t) * np.minimum(1, t / 0.4)
    if kind == 'sine':
        s = np.sin(ph)
    elif kind == 'tri':      # やわらかいパッド用
        s = (np.sin(ph) + np.sin(3 * ph) / -9 + np.sin(5 * ph) / 25) * 1.1
    elif kind == 'pluck':    # 明るい撥弦 (きらきらしたアルペジオ)
        s = np.sin(ph) + 0.35 * np.sin(2 * ph) * np.exp(-t * 9) + 0.10 * np.sin(3 * ph) * np.exp(-t * 14)
    elif kind == 'bell':     # ガラスのベル。非整数倍音で金属っぽさを少し
        s = np.sin(ph) + 0.30 * np.sin(2.76 * ph) * np.exp(-t * 6) + 0.12 * np.sin(5.4 * ph) * np.exp(-t * 12)
    elif kind == 'glass':    # 旋律用。丸くて少しふるえる
        s = np.sin(ph) + 0.22 * np.sin(2 * ph) + 0.06 * np.sin(3 * ph)
    env = np.minimum(1, t / max(attack, 1e-4))
    if decay:
        env *= np.exp(-t * decay)
    else:
        rel = min(0.25, dur * 0.4)
        env *= np.where(t > dur - rel, np.maximum(0, (dur - t) / rel), 1)
    return s * env


def kick(dur=0.35, base=70, top=40):
    t = np.arange(int(dur * SR)) / SR
    f = base * np.exp(-t * 14) + top
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 9)


def shaker(dur=0.05):
    t = np.arange(int(dur * SR)) / SR
    s = np.diff(np.concatenate([[0], rng.standard_normal(len(t))]))
    return s * np.exp(-t * 60) * 0.5


def snap(dur=0.12):
    t = np.arange(int(dur * SR)) / SR
    s = np.diff(np.concatenate([[0], rng.standard_normal(len(t))])) * np.exp(-t * 40)
    return (s + 0.4 * np.sin(2 * np.pi * 190 * t) * np.exp(-t * 50)) * 0.5


def fall(m_from, m_to, dur, decay=4.0, partial=0.3):
    """流れ星の音: 高い所から下へ滑り降りる光 (ピッチが指数的に下がる)。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m_from) * (freq(m_to) / freq(m_from)) ** (t / dur)
    ph = 2 * np.pi * np.cumsum(f) / SR
    s = np.sin(ph) + partial * np.sin(2 * ph)
    env = np.minimum(1, t / 0.004) * np.exp(-t * decay)
    return s * env


def lowpass(x, k):
    return np.convolve(x, np.ones(k) / k, mode='same')


def finish(buf, peak, echo=0.0, echo_sec=0.5, n_echo=3):
    if echo > 0:
        out = buf.copy()
        for k in range(1, n_echo + 1):
            sh = int(echo_sec * k * SR)
            z = np.zeros_like(buf)
            z[sh:] = buf[:-sh]
            # 反響は左右を入れ替えて広がりを出す
            out += z[:, ::-1] * (echo ** k)
        buf = out
    return buf / np.max(np.abs(buf)) * peak


# ---- 音階: G リディアン風。MIDI 番号 ----
G2, G3, G4, G5 = 43, 55, 67, 79
CH = {      # 小節ごとの和音 (低い根音, 和音の音, きらきら用の音)
    'G':   (43, [55, 59, 62, 66], [67, 71, 74, 78, 79, 83]),          # Gmaj7
    'D/F#': (42, [54, 57, 62, 66], [66, 69, 74, 78, 81, 86]),         # D/F#
    'Em7': (40, [52, 59, 62, 67], [64, 67, 71, 74, 76, 79]),          # Em7
    'C':   (48, [55, 60, 64, 66], [67, 71, 72, 76, 78, 79]),          # Cmaj7(#11)
}
PROG = ['G', 'D/F#', 'Em7', 'C', 'G', 'D/F#', 'Em7', 'C', 'C', 'G']


def omen_track():
    total = OMEN_SEC + OMEN_TAIL
    buf = np.zeros((int(total * SR), 2))
    t = np.arange(len(buf)) / SR
    # 低い G の持続音: 1 秒から無音から立ち上がる (暖かい。うなりではない)
    grow = np.clip(t / OMEN_SEC, 0, 1) ** 1.5
    pedal = np.sin(2 * np.pi * freq(G2) * t) * 0.5 + np.sin(2 * np.pi * freq(G3) * t) * 0.18
    pedal *= np.clip((t - 0.6) / 2.4, 0, 1) * (0.05 + 0.10 * grow)
    pedal *= np.where(t > OMEN_SEC, np.clip(1 - (t - OMEN_SEC) / OMEN_TAIL, 0, 1), 1)
    buf[:, 0] += pedal; buf[:, 1] += pedal
    # きらめきの層: 高い和音の音が、ゆっくりした震えで出たり消えたりする。近づくほど層が増える
    layers = [(86, 0.0), (90, 0.9), (93, 1.8), (81, 2.7), (98, 3.6), (95, 4.5)]
    for k, (m, t0) in enumerate(layers):
        env = np.clip((t - t0) / 1.6, 0, 1) * np.where(t > OMEN_SEC, np.clip(1 - (t - OMEN_SEC) / OMEN_TAIL, 0, 1), 1)
        rate = 0.9 + 0.35 * k + 2.0 * grow   # 近づくほど速くまたたく
        tw = 0.5 + 0.5 * np.sin(2 * np.pi * rate * t + k * 1.7)
        sh = np.sin(2 * np.pi * freq(m) * t) * env * (tw ** 2) * (0.022 + 0.022 * grow)
        pan = -0.7 + 0.28 * k
        buf[:, 0] += sh * np.sqrt((1 - pan) / 2) * 1.4
        buf[:, 1] += sh * np.sqrt((1 + pan) / 2) * 1.4
    # はぐれ星に合わせたベル: 音階を上っていく (G リディアンの音。だんだん高く・大きく)
    scale = [86, 88, 90, 93, 95, 98, 100, 102]   # D6 E6 F#6 A6 B6 D7 E7 F#7
    for i, (ts, m) in enumerate(zip(STRAYS, scale)):
        pan = 0.6 - 0.17 * i
        add(buf, ts, tone(m, 1.4, 'bell', attack=0.002, decay=4.2), 0.09 + 0.015 * i, pan=pan)
        add(buf, ts, fall(m + 12, m + 5, 0.35, decay=9, partial=0.0), 0.012 + 0.003 * i, pan=pan)  # 筋の「すっ」
    # 小さな粒: 1 秒に 2 つ → 8 つへ。星が瞬く感じ
    for _ in range(46):
        p = (rng.random() ** 0.6) * (OMEN_SEC - 0.3)
        m = int(rng.choice([91, 93, 95, 98, 100]))
        add(buf, p, tone(m, 0.5, 'bell', attack=0.002, decay=9), 0.022 + 0.022 * (p / OMEN_SEC), pan=rng.uniform(-0.9, 0.9))
    # 最後の 1.4 秒: 空気が集まる (明るい雑音がせり上がる + 和音が下から上がってくる)
    n = int(1.6 * SR)
    ns = rng.standard_normal(n)
    ns = ns - lowpass(ns, 24) * 0.6                       # 高域を残す
    env = np.linspace(0, 1, n) ** 2.4
    add(buf, 4.4, ns * env, 0.045)
    for j, m in enumerate([55, 59, 62, 66, 67]):         # G の和音が 1 つずつ重なって上がる (G3 B3 D4 F#4 G4)
        add(buf, 4.2 + 0.28 * j, tone(m, 1.9 - 0.28 * j + OMEN_TAIL - 1.2 + 0.0, 'tri', attack=0.6), 0.050,
            pan=-0.4 + 0.2 * j)
    out = finish(buf, 0.46, echo=0.30, echo_sec=BEAT * 0.75)
    # 余韻の最後 0.6 秒でなめらかに消す (本編の頭に重ねたとき、継ぎ目で音が途切れないように)
    tt = np.arange(len(out)) / SR
    out *= np.clip((total - tt) / 0.6, 0, 1)[:, None]
    return out


def main_track():
    buf = np.zeros((int(MAIN_SEC * SR), 2))
    # ---- 来た: 3 波 (画面の流れ星 12 本 = 3・5・4)。どれも下へ流れる光 + 1 波目は和音と低い一打 ----
    add(buf, 0.0, kick(0.9, 60, 34), 0.36)
    for j, m in enumerate([67, 71, 74, 78, 83]):
        add(buf, 0.0, tone(m, 3.2, 'bell', attack=0.003, decay=1.3), 0.075, pan=-0.4 + 0.2 * j)
    waves = [(104, 76, 1.5, 0.30, -0.3), (101, 72, 1.2, 0.24, 0.3), (98, 69, 1.0, 0.20, 0.0)]
    for tw, (a, b, d, g, p) in zip(WAVES, waves):
        add(buf, tw, fall(a, b, d, decay=2.6), g, pan=p)
        add(buf, tw + 0.04, fall(a - 7, b - 7, d, decay=3.0), g * 0.6, pan=-p)
    for tw in WAVES[1:]:
        add(buf, tw, kick(0.35, 90, 48), 0.14)
    # ---- 本編 ----
    for b in range(MAIN_BARS):
        b0 = b * BAR
        root, pad, spark = CH[PROG[b]]
        last = b == MAIN_BARS - 1
        quiet = b >= 8                     # 9・10 小節目は音数を減らす (25 秒からは流れ星もまばら)
        # ベース: 1 拍目と 3 拍目の裏 (やわらかい)
        if not last:
            add(buf, b0, tone(root + 12, BEAT * 1.8, 'sine', attack=0.02), 0.20)
            add(buf, b0 + BEAT * 2.5, tone(root + 12, BEAT * 1.2, 'sine', attack=0.02), 0.13)
        else:
            add(buf, b0, tone(root + 12, BAR * 0.9, 'sine', attack=0.02, decay=1.1), 0.20)
        # パッド: 小節ごとにゆっくり立ち上がる丸い音
        pd = BAR * (0.95 if not last else 1.0)
        for j, m in enumerate(pad):
            for d in (-6, 6):
                add(buf, b0, tone(m, pd, 'tri', attack=0.7, detune=d, decay=(0.9 if last else None)), 0.045,
                    pan=(j - 1.5) * 0.3 + d * 0.02)
        # 打楽器: やわらかいキック (1・3 拍)、2・4 拍の小さなスナップ、裏拍のシェイカー。9 小節目からなし
        if not quiet:
            add(buf, b0, kick(0.32, 62, 38), 0.18 if b else 0.0)
            add(buf, b0 + BEAT * 2, kick(0.30, 58, 38), 0.13)
            for bt in (1, 3):
                add(buf, b0 + BEAT * bt, snap(), 0.07)
            for i in range(8):
                add(buf, b0 + BEAT * i / 2 + BEAT / 4 * (i % 2 == 1) * 0, shaker(), 0.026 + 0.012 * (i % 2),
                    pan=0.4 if i % 2 else -0.4)
        # きらきらのアルペジオ (8 分音符。右へ左へ。最初の 2 小節は来たときの音を邪魔しないよう控えめ)
        if not last:
            order = [0, 2, 4, 3, 5, 3, 4, 2] if b % 2 == 0 else [1, 3, 5, 4, 2, 4, 5, 3]
            g_arp = (0.04 if b < 2 else 0.085) if not quiet else 0.04
            for i, k in enumerate(order):
                if quiet and i % 2 == 1:
                    continue
                add(buf, b0 + i * BEAT / 2, tone(spark[k % len(spark)], 0.7, 'pluck', attack=0.003, decay=7.0), g_arp,
                    pan=0.5 if i % 2 == 0 else -0.5)
        # 旋律 (3 小節目から。願いごとのように上へ。ガラスの音)
        mel = MELODY.get(b)
        if mel:
            for (beat, m, ln) in mel:
                add(buf, b0 + beat * BEAT, tone(m, BEAT * ln, 'glass', attack=0.015, vib=0.5 if ln > 1.5 else 0.0), 0.12, pan=0.15)
                add(buf, b0 + beat * BEAT, tone(m + 12, BEAT * ln, 'bell', attack=0.004, decay=3.0), 0.020, pan=-0.3)
    # 空気の流れ: 小節の頭ごとに小さな「ひゅ」(流れ星が通る) を、画面のばらつきに近い間隔で。7〜24 秒
    for ts in [7.2, 9.6, 12.15, 14.4, 17.0, 19.3, 21.8, 23.9]:
        a = 96 + int(rng.integers(0, 6))
        add(buf, ts, fall(a, a - 14, 0.8, decay=5.0, partial=0.0), 0.040, pan=rng.uniform(-0.8, 0.8))
    # 名残の 1 本 (29.4 秒): ゆっくり長く下りる最後の光
    add(buf, FAREWELL - 0.05, fall(98, 67, 1.6, decay=1.9, partial=0.15), 0.12, pan=0.0)
    # 最後の和音の上に 1 つだけ高い音 (G6): 光が消える前の小さな瞬き
    add(buf, 27.4, tone(91, 2.5, 'bell', attack=0.003, decay=2.0), 0.050, pan=0.3)
    out = finish(buf, 0.78, echo=0.34, echo_sec=BEAT * 0.75)
    # 最後の 2.4 秒でなめらかに消える (30.0 秒で 0)
    tt = np.arange(len(out)) / SR
    out *= np.clip((MAIN_SEC - tt) / 2.4, 0, 1)[:, None] ** 1.2
    return out


# 旋律: 小節番号 → [(拍の位置, MIDI, 長さ(拍))]。2 小節で 1 フレーズ。高い所から降りてきて、また上る
MELODY = {
    2: [(0.0, 74, 1.5), (1.5, 78, 0.5), (2.0, 79, 2.0)],                    # D5 F#5 G5
    3: [(0.0, 83, 1.5), (1.5, 81, 0.5), (2.0, 79, 1.0), (3.0, 78, 1.0)],    # B5 A5 G5 F#5
    4: [(0.0, 79, 1.5), (1.5, 83, 0.5), (2.0, 86, 2.0)],                    # G5 B5 D6
    5: [(0.0, 90, 1.5), (1.5, 88, 0.5), (2.0, 86, 2.0)],                    # F#6 E6 D6
    6: [(0.0, 76, 1.0), (1.0, 79, 1.0), (2.0, 83, 2.0)],                    # E5 G5 B5
    7: [(0.0, 86, 1.5), (1.5, 83, 0.5), (2.0, 81, 2.0)],                    # D6 B5 A5
    8: [(0.0, 79, 2.0), (2.0, 83, 2.0)],                                     # G5 B5
    9: [(0.0, 86, 4.0)],                                                      # D6 (伸ばして消える)
}


def write(name, buf):
    pcm = (np.clip(buf, -1, 1) * 32767).astype('<i2')
    with wave.open(os.path.join(OUT, name), 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(pcm.tobytes())


if __name__ == '__main__':
    o = omen_track()
    m = main_track()
    write('meteor_omen.wav', o)
    write('meteor_main.wav', m)
    print('omen %.2f 秒 / main %.2f 秒' % (len(o) / SR, len(m) / SR))
