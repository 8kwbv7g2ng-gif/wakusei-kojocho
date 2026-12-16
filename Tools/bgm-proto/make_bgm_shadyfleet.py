"""怪しい商船団 (shadyfleet) 用の BGM の試作 (Issue #269)。

2 曲を作る。make_bgm.py / make_bgm2.py と同じ作り方 (numpy だけで波形を作る)。
  shadyfleet_omen.wav ... 前兆の曲 (9 秒、ループしない)。通常の曲から切り替わって鳴り始める。
  shadyfleet_main.wav ... 商船団が止まっているあいだの曲 (8 小節、ループする)。

曲の作りの狙い (怪しい船団 = 灯りを消して近づく密売船):
  - D のフリジアン (D E♭ F G A B♭ C)。D と A♭ の増四度をベルで1回だけ鳴らして「怪しい」感じにする
  - 低いサブベースと、こもったキック。ハットは裏拍だけで小さく、無線のノイズ (パチパチ) を常に薄く
  - 旋律は短い 5 音のこもった撥弦を、付点 8 分のエコーで跳ね返す (近くにいるのに見えない感じ)
  - 2 小節おきにソナーの「ピン」(船団の灯りの合図と同じ間隔)
取引成立の音 shadyfleet_deal.wav (約 1 秒) は「品物を見る」で買った瞬間に 1 回だけ鳴らす。
前兆はドラムなし。低いうなり + ピンの間隔が縮む + 心拍 + 最後の 2 秒のノイズのせり上がり。
前兆の終わり (8.0 秒) で main の頭が入る。前兆の最後の 1 秒は main の頭に重ねる (尾を残す)。

使い方: python3 make_bgm_shadyfleet.py  → このフォルダに wav を書く。ゲームやモックには ogg にして使う:
  ffmpeg -i shadyfleet_main.wav -c:a libvorbis -q:a 2 shadyfleet_main.ogg
"""
import numpy as np, wave, os

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
rng = np.random.default_rng(269)
BPM = 90
BEAT = 60 / BPM          # 0.6667 秒
BAR = BEAT * 4           # 2.6667 秒
OMEN_SEC = 9.0           # 8.0 秒 (3 小節) + 尾 1 秒


def freq(m):
    return 440 * 2 ** ((m - 69) / 12)


def add(buf, start, sig, gain=1.0, pan=0.0):
    i = int(start * SR)
    n = min(len(sig), len(buf) - i)
    if n <= 0:
        return
    l = np.sqrt((1 - pan) / 2) * np.sqrt(2)
    r = np.sqrt((1 + pan) / 2) * np.sqrt(2)
    buf[i:i + n, 0] += sig[:n] * gain * l
    buf[i:i + n, 1] += sig[:n] * gain * r


def tone(m, dur, kind='sine', attack=0.01, decay=None, detune=0.0):
    t = np.arange(int(dur * SR)) / SR
    f = freq(m) * (2 ** (detune / 1200))
    if kind == 'sine':
        s = np.sin(2 * np.pi * f * t)
    elif kind == 'saw':   # 倍音を 5 つまでにして丸める (暗い音色)
        s = sum(np.sin(2 * np.pi * f * k * t) / (k ** 1.3) for k in range(1, 6))
    elif kind == 'pluck':  # こもった撥弦
        s = np.sin(2 * np.pi * f * t) + 0.45 * np.sin(2 * np.pi * f * 2 * t) * np.exp(-t * 10) + 0.12 * np.sin(2 * np.pi * f * 3 * t) * np.exp(-t * 16)
    elif kind == 'bell':
        s = np.sin(2 * np.pi * f * t) + 0.4 * np.sin(2 * np.pi * f * 2.76 * t) * np.exp(-t * 6) + 0.15 * np.sin(2 * np.pi * f * 5.4 * t) * np.exp(-t * 12)
    elif kind == 'ping':   # ソナー
        s = np.sin(2 * np.pi * f * t)
    env = np.minimum(1, t / max(attack, 1e-4))
    if decay:
        env *= np.exp(-t * decay)
    else:
        rel = min(0.2, dur * 0.4)
        env *= np.where(t > dur - rel, np.maximum(0, (dur - t) / rel), 1)
    return s * env


def kick(dur=0.3, base=90):
    t = np.arange(int(dur * SR)) / SR
    f = base * np.exp(-t * 16) + 38
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 11)


def hat(dur=0.04):
    t = np.arange(int(dur * SR)) / SR
    s = np.diff(np.concatenate([[0], rng.standard_normal(len(t))]))
    return s * np.exp(-t * 55) * 0.5


def click(dur=0.004):  # 無線のパチッという音
    t = np.arange(int(dur * SR)) / SR
    return rng.standard_normal(len(t)) * np.exp(-t * 900)


def lowpass(x, k):
    return np.convolve(x, np.ones(k) / k, mode='same')


def finish(buf, peak, echo=0.0, echo_sec=0.5, wrap=True):
    if echo > 0:
        for k in range(1, 4):
            sh = int(echo_sec * k * SR)
            if wrap:   # 先頭に回り込ませる (ループのつなぎ目を消す)
                buf = buf + np.roll(buf, sh, axis=0) * (echo ** k)
            else:
                z = np.zeros_like(buf); z[sh:] = buf[:-sh]; buf = buf + z * (echo ** k)
    return buf / np.max(np.abs(buf)) * peak


def crackle(buf, seconds, density, gain):
    n = int(seconds * density)
    for _ in range(n):
        add(buf, rng.random() * (seconds - 0.01), click() * rng.random(), gain, pan=rng.uniform(-0.8, 0.8))


def main_track():
    roots = [38, 38, 34, 34, 38, 38, 39, 33]            # D D B♭ B♭ D D E♭ A (最後の A は D に戻るための引っぱり)
    chords = [[50, 53, 57], [50, 53, 57], [46, 50, 53], [46, 50, 53],
              [50, 53, 57], [50, 53, 57], [51, 55, 58], [57, 61, 64]]
    # 旋律 (8 分音符 8 コマ、None は休み)。2 小節ごとに同じ形で、最後だけ変える
    motif_a = [62, None, 65, None, 63, 62, None, None]
    motif_b = [None, 65, None, 67, None, 65, 63, None]
    motif_c = [62, None, 65, None, 69, None, 68, None]   # 68 = A♭ (D から増四度)
    buf = np.zeros((int(BAR * 8 * SR), 2))
    for b in range(8):
        b0 = b * BAR
        root = roots[b]
        # 低いうなり
        add(buf, b0, tone(root, BEAT * 1.6, 'sine', attack=0.02), 0.34)
        add(buf, b0 + BEAT * 2.5, tone(root, BEAT * 1.2, 'sine', attack=0.02), 0.26)
        add(buf, b0, tone(root + 12, BAR, 'sine', attack=0.2), 0.05)
        # パッド (弦のこもった和音)
        for j, m in enumerate(chords[b]):
            for d in (-7, 7):
                add(buf, b0, tone(m, BAR, 'saw', attack=0.9, detune=d), 0.017, pan=(j - 1) * 0.35 + d * 0.02)
        # キック (1 拍目と 3 拍目の半拍あと)
        add(buf, b0, kick(0.32, 80), 0.46)
        add(buf, b0 + BEAT * 2.5, kick(0.28, 75), 0.30)
        # ハット (裏拍だけ、2 小節に 1 回少し増える)
        for i in range(4):
            add(buf, b0 + BEAT * (i + 0.5), hat(0.04), 0.05 + 0.02 * (b % 2), pan=0.3 if i % 2 else -0.3)
        # 旋律
        motif = [motif_a, motif_b, motif_a, motif_c][b // 2] if b < 6 else (motif_b if b == 6 else motif_c)
        for i, m in enumerate(motif):
            if m is not None:
                add(buf, b0 + i * BEAT / 2, tone(m, BEAT * 0.5, 'pluck', attack=0.004, decay=7), 0.085, pan=0.25)
        # ベル (怪しい一撃は 6 小節目の 3 拍目だけ)
        if b == 5:
            add(buf, b0 + BEAT * 2, tone(80, 1.6, 'bell', attack=0.003, decay=3), 0.05, pan=-0.35)
        if b in (1, 3, 7):
            add(buf, b0 + BEAT * 3.5, tone(86, 1.2, 'bell', attack=0.003, decay=4), 0.028, pan=-0.4)
        # ソナー (2 小節に 1 回、ピンと 1 つの反響)
        if b % 2 == 0:
            add(buf, b0 + BEAT * 1.0, tone(93, 1.8, 'ping', attack=0.002, decay=4.5), 0.04, pan=0.55)
    crackle(buf, BAR * 8, 11, 0.03)
    return finish(buf, 0.8, echo=0.32, echo_sec=BEAT * 0.75)


def omen_track():
    buf = np.zeros((int(OMEN_SEC * SR), 2))
    t = np.arange(len(buf)) / SR
    # うなり: だんだん近づく (D2 + 少しずれた D2 でうねりを作る)
    grow = np.clip(t / 8.0, 0, 1) ** 1.6
    drone = (np.sin(2 * np.pi * freq(38) * t) * 0.5 + np.sin(2 * np.pi * freq(38) * 1.006 * t) * 0.4
             + np.sin(2 * np.pi * freq(50) * t) * 0.12 * grow)
    tail = np.where(t > 8.2, np.clip((9.0 - t) / 0.8, 0, 1), 1)
    drone *= (0.05 + 0.30 * grow) * tail * np.minimum(1, t / 0.8)
    trem = 0.75 + 0.25 * np.sin(2 * np.pi * (1.5 + 2.5 * grow) * t)   # 近づくほど速く震える
    drone *= trem
    buf[:, 0] += drone; buf[:, 1] += drone
    # ソナー: 間隔がだんだん縮む。音は一定、反響を長く
    pings = [0.7, 3.2, 5.0, 6.3, 7.2, 7.8]
    for i, p in enumerate(pings):
        add(buf, p, tone(93, 1.8, 'ping', attack=0.002, decay=4.0), 0.05 + 0.012 * i, pan=-0.4 + 0.16 * i)
    # 心拍: 3 小節目 (5.33 秒) から、だんだん強く
    for i in range(5):
        tb = 5.333 + i * BEAT
        add(buf, tb, kick(0.3, 70), 0.10 + 0.08 * i)
    # 無線のノイズ: 近づくほど増える
    for _ in range(int(60 * 1.0)):
        p = rng.random() ** 0.5 * 8.0   # 後ろの方が多い
        add(buf, p, click() * rng.random(), 0.02 + 0.03 * (p / 8.0), pan=rng.uniform(-0.8, 0.8))
    # せり上がり (最後の 2 秒): ノイズをだんだん明るく
    n = int(2.0 * SR)
    ns = rng.standard_normal(n)
    ns = ns - lowpass(ns, 40) * (1 - np.linspace(0, 1, n))   # 高い音を増やしていく
    env = np.linspace(0, 1, n) ** 2.2
    add(buf, 6.0, ns * env, 0.05)
    out = finish(buf, 0.62, echo=0.28, echo_sec=BEAT * 0.75, wrap=False)
    return out


def deal_track():
    """取引成立の音 (約 1 秒)。低い一打 (握手) → D5・A5 の 2 音のベル → 小さなコインの金属音 3 つ。商船団の曲と同じ D の調。"""
    buf = np.zeros((int(1.1 * SR), 2))
    add(buf, 0.0, kick(0.25, 70), 0.55)
    add(buf, 0.06, tone(74, 0.9, 'bell', attack=0.002, decay=5.0), 0.30, pan=-0.15)
    add(buf, 0.20, tone(81, 0.9, 'bell', attack=0.002, decay=5.0), 0.30, pan=0.15)
    for i, m in enumerate((93, 98, 101)):   # チャリ、チャリ、チャリ (だんだん高く・小さく)
        t = np.arange(int(0.12 * SR)) / SR
        f = freq(m)
        add(buf, 0.34 + i * 0.07, (np.sin(2 * np.pi * f * t) + 0.6 * np.sin(2 * np.pi * f * 1.51 * t)) * np.exp(-t * 28), 0.07 - 0.015 * i, pan=0.3 - 0.3 * i)
    return finish(buf, 0.7, echo=0.25, echo_sec=0.12, wrap=False)


def write(name, buf):
    pcm = (np.clip(buf, -1, 1) * 32767).astype('<i2')
    with wave.open(os.path.join(OUT, name), 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(pcm.tobytes())


if __name__ == '__main__':
    m = main_track()
    o = omen_track()
    write('shadyfleet_main.wav', m)
    write('shadyfleet_omen.wav', o)
    write('shadyfleet_deal.wav', deal_track())
    print('main %.2f 秒 / omen %.2f 秒' % (len(m) / SR, len(o) / SR))
