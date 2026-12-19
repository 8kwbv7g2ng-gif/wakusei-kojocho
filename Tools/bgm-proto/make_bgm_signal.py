"""信号受信 (signal) 用の BGM の試作 (Issue #261)。

4 曲を作る。譜面 (下の score_*) から numpy で合成して wav を書く。
  signal_omen.wav ... 前兆の曲 (6.0 秒 + 余韻 1.2 秒、ループなし)。雑音の中から規則正しい「ピッ」が近づいてくる
  signal_main.wav ... 来た〜効いている間〜解読中の曲 (10.0 秒 = 来た 1 小節 2.0 秒 + ループ 4 小節 8.0 秒)。
                      ループ点は 2.0 秒 → 10.0 秒 (10.0 秒に来たら 2.0 秒に戻る。ループの終わりにはみ出した音は頭に折り返して足すので段差なし)
  signal_win.wav  ... 3 つ解読したとき (2.4 秒・1 回だけ)。本編を 0.04 秒で切ってすぐ鳴らす
  signal_lose.wav ... 時間切れ (2.0 秒・1 回だけ)。本編を 0.3 秒で消して鳴らす

曲の作りの狙い (信号受信 = 遠い宇宙からの規則正しい信号を受けて、解読する。良いこと＝次のスキルショップのカード +2 枚):
  - 音: ビーコンの「ピッ・ピッ・ピー」(正弦波のモールス)、無線の雑音 (帯域を絞ったノイズ)、三角波の 8 分のアルペジオ、やわらかい和音
  - 前兆: ドラムなし。雑音がだんだん大きくなり、画面の「受信の脈」と同じ時刻にビーコンが鳴る (間が詰まる)。低い持続音が少しずつ近づく
  - 来た: 雑音が上から下へ抜ける (画面の矩形波の走査と同じ 0〜1.0 秒)、ロックオンの 4 音 (A5 C6 E6 A6)、1.0 秒に確認の「ピピッ」
  - 本編: テンポ 120、1 小節 2.0 秒。Am9 → Fmaj7 → Cmaj7 → G6 の 4 小節がループ。小節の頭にキック (画面の脈の帯と同じ時刻)。
          ビーコンの旋律はモールスのように点 0.1 秒・線 0.3 秒 (画面のビットの粒と同じ時刻。下の BEACON)
  - 解読中も同じ曲 (工場は動いているので、曲を変えると「止まった」感じになる)

時刻の一覧 (画面と同じ。Tools/design-mock-event-fx/index.html の SIG_ で始まる値と揃える):
  前兆の脈 1.6 / 3.0 / 4.0 / 4.7 / 5.2 / 5.6 秒、来た 6.0 秒 (本編の 0 秒)
  来た: 矩形波の走査 0.0〜1.0 秒、ロックオン 0.0 / 0.125 / 0.25 / 0.375 秒、確認 1.0 / 1.12 秒、ループは 2.0 秒から 2.0 秒ごと

モックはこの譜面を JSON で埋め込み、ブラウザの OfflineAudioContext で同じ部品 (正弦波・三角波・RBJ のフィルター) から作り直して鳴らす
(ogg を埋め込むより軽いため)。雑音の乱数だけはちがうが、譜面・音量・フィルターは同じ。
  python3 make_bgm_signal.py           → このフォルダに wav を書き、ogg にする (ffmpeg があれば)
  python3 make_bgm_signal.py --check   → 数値の確認も出す
  python3 make_bgm_signal.py --score   → モックに埋め込む譜面の JSON を出す
"""
import numpy as np, wave, os, sys, json, subprocess
from scipy.signal import lfilter

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
BPM = 120
BEAT = 60 / BPM          # 0.5 秒
BAR = BEAT * 4           # 2.0 秒
OMEN_SEC, OMEN_TAIL = 6.0, 1.2
INTRO_SEC = BAR
LOOP_SEC = BAR * 4       # 8.0 秒
MAIN_SEC = INTRO_SEC + LOOP_SEC   # 10.0 秒
WIN_SEC, LOSE_SEC = 2.4, 2.0
MASTER = 0.9

OM_PULSES = [1.6, 3.0, 4.0, 4.7, 5.2, 5.6]          # 前兆の受信の脈 (画面の脈と同じ)
LOCK = [(0.0, 81), (0.125, 84), (0.25, 88), (0.375, 93)]   # 来たときのロックオン (A5 C6 E6 A6)
CONFIRM = [1.0, 1.12]                                # 確認の「ピピッ」
# ビーコンの旋律 (ループ内の時刻, MIDI, 長さ)。点 0.1・線 0.3 秒。E6=88 G6=91 A6=93 D6=86 C6=84
BEACON = [
    (0.0, 88, .1), (0.25, 88, .1), (0.5, 88, .3), (1.25, 91, .1), (1.5, 88, .3),
    (2.0, 86, .3), (2.5, 88, .1), (2.75, 88, .1), (3.25, 93, .3),
    (4.0, 88, .1), (4.25, 88, .1), (4.5, 88, .3), (5.25, 91, .1), (5.5, 93, .3),
    (6.0, 91, .3), (6.5, 88, .1), (6.75, 86, .1), (7.0, 84, .5),
]
# 小節ごとの和音 (根音, 和音の 4 音)
CHORDS = [
    (45, [57, 60, 64, 71]),   # Am9
    (41, [53, 57, 60, 64]),   # Fmaj7
    (48, [55, 60, 64, 71]),   # Cmaj7
    (43, [55, 59, 62, 64]),   # G6
]
ARP = [0, 1, 2, 3, 2, 1, 2, 3]   # 8 分のアルペジオ (和音の何番目 +12)


# ---------------- 譜面 ----------------
# 1 つの音 = [時刻, 種類, 高さ(MIDI または Hz), 長さ, 音量, {追加}]
def ev(t, k, m, d, g, **kw):
    e = [round(t, 4), k, m, round(d, 4), g]
    if kw:
        e.append(kw)
    return e


def score_omen():
    s = [ev(0, 'stat', 2500, OMEN_SEC, [0.02, 0.085]),
         ev(OMEN_SEC, 'stat', 2500, OMEN_TAIL, [0.085, 0.0]),
         ev(0, 'pad', 45, OMEN_SEC, 0.10, a=3.0),
         ev(1.5, 'pad', 52, OMEN_SEC - 1.5, 0.07, a=3.0)]
    for t, m in [(0.6, 81), (2.2, 84), (3.5, 86)]:       # 遠くの合わない周波数 (小さく)
        s.append(ev(t, 'beep', m, 0.06, 0.035))
    for k, t in enumerate(OM_PULSES):
        s.append(ev(t, 'beep', 88, 0.07, round(0.10 + 0.025 * k, 3)))
        if k >= 2:
            s.append(ev(t + 0.12, 'beep', 88, 0.07, round(0.08 + 0.02 * k, 3)))
    s.append(ev(5.5, 'sweep', [600, 4200], 0.5, 0.10))   # 来る直前にせり上がる
    return s


def add_bar(s, base, ci):
    root, pad = CHORDS[ci]
    s.append(ev(base, 'kick', 0, 0.4, 0.42))
    s.append(ev(base + 1.0, 'kick', 0, 0.4, 0.30))
    s.append(ev(base, 'bass', root, 0.9, 0.24))
    s.append(ev(base + 1.5, 'bass', root, 0.4, 0.16))
    for m in pad:
        s.append(ev(base, 'pad', m, BAR - 0.3, 0.045, a=0.35))
    for i, idx in enumerate(ARP):
        s.append(ev(base + i * 0.25, 'tri', pad[idx] + 12, 0.22, 0.05))
    for k in range(4):
        s.append(ev(base + 0.25 + k * 0.5, 'hat', 0, 0.08, 0.035))


def score_main():
    s = [ev(0, 'stat', 2500, MAIN_SEC, [0.012, 0.012])]   # ずっと小さな雑音 (ループでも段差なし)
    # 来た 1 小節
    s.append(ev(0, 'sweep', [5000, 500], 1.0, 0.14))
    s.append(ev(0, 'kick', 0, 0.4, 0.45))
    s.append(ev(0, 'bass', 45, 1.6, 0.24))
    for m in CHORDS[0][1]:
        s.append(ev(0, 'pad', m, BAR - 0.3, 0.04, a=0.6))
    for t, m in LOCK:
        s.append(ev(t, 'beep', m, 0.09, 0.13))
    for t in CONFIRM:
        s.append(ev(t, 'beep', 93, 0.07, 0.12))
    # ループ 4 小節
    for b in range(4):
        add_bar(s, INTRO_SEC + b * BAR, b)
    for t, m, d in BEACON:
        s.append(ev(INTRO_SEC + t, 'beep', m, d, 0.10))
    return s


def score_win():
    s = [ev(0, 'kick', 0, 0.4, 0.45), ev(0, 'bass', 48, 1.2, 0.24)]
    for i, m in enumerate([81, 84, 88, 91, 93, 96]):
        s.append(ev(i * 0.09, 'beep', m, 0.11, 0.12))
    for m in [60, 64, 67, 72]:
        s.append(ev(0.3, 'pad', m, 1.3, 0.055, a=0.12))
    for i, m in enumerate([96, 100, 103]):
        s.append(ev(0.7 + i * 0.12, 'tri', m, 0.3, 0.05))
    return s


def score_lose():
    s = [ev(0, 'sweep', [4000, 500], 1.4, 0.22)]
    for t, m, d in [(0.0, 88, .1), (0.2, 86, .1), (0.45, 84, .35)]:
        s.append(ev(t, 'beep', m, d, 0.15))
    s.append(ev(0.1, 'pad', 45, 1.1, 0.12, a=0.2))
    s.append(ev(0.1, 'pad', 52, 1.1, 0.08, a=0.2))
    return s


SONGS = {
    'omen': (score_omen, OMEN_SEC + OMEN_TAIL, None),
    'main': (score_main, MAIN_SEC, (INTRO_SEC, MAIN_SEC)),
    'win': (score_win, WIN_SEC, None),
    'lose': (score_lose, LOSE_SEC, None),
}


# ---------------- 合成 (モックの JS と同じ部品) ----------------
def freq(m):
    return 440.0 * 2 ** ((m - 69) / 12)


def rbj(kind, f, q):
    """RBJ のフィルター係数 (Web Audio の BiquadFilterNode と同じ式)。"""
    w = 2 * np.pi * f / SR
    al = np.sin(w) / (2 * q)
    cw = np.cos(w)
    if kind == 'bandpass':   # 中心の山が 0 dB
        b = [al, 0, -al]
    else:                    # highpass
        b = [(1 + cw) / 2, -(1 + cw), (1 + cw) / 2]
    a = [1 + al, -2 * cw, 1 - al]
    return np.array(b) / a[0], np.array(a) / a[0]


def ramp(n, pts):
    """(秒, 値) の点を直線でつないだ包絡。"""
    t = np.arange(n) / SR
    xs, ys = zip(*pts)
    return np.interp(t, xs, ys)


def render(score, length, rng):
    n = int(round((length + 2.5) * SR))   # はみ出しの分 (ループは頭に折り返す)
    buf = np.zeros(n)

    def put(t, sig):
        i = int(round(t * SR))
        j = min(n, i + len(sig))
        if j > i:
            buf[i:j] += sig[:j - i]

    for e in score:
        t, k, m, d, g = e[:5]
        kw = e[5] if len(e) > 5 else {}
        if k == 'beep':
            L = int((d + 0.03) * SR)
            tt = np.arange(L) / SR
            env = ramp(L, [(0, 0), (0.004, g), (d, g), (d + 0.03, 0)])
            put(t, np.sin(2 * np.pi * freq(m) * tt) * env)
        elif k == 'tri':
            L = int(d * 2.5 * SR)
            tt = np.arange(L) / SR
            ph = (freq(m) * tt) % 1.0
            tri = 1 - 4 * np.abs(ph - 0.5)        # 位相 0 で -1。Web Audio の triangle と同じ向き
            tri = -tri
            env = np.where(tt < 0.005, g * tt / 0.005, g * np.exp(-(tt - 0.005) / (d / 3)))
            put(t, tri * env)
        elif k == 'pad':
            a = kw.get('a', 0.35)
            L = int((d + 0.6) * SR)
            tt = np.arange(L) / SR
            f = freq(m)
            sig = 0.5 * (np.sin(2 * np.pi * f * 2 ** (4 / 1200) * tt) + np.sin(2 * np.pi * f * 2 ** (-4 / 1200) * tt))
            env = ramp(L, [(0, 0), (min(a, d), g), (d, g), (d + 0.6, 0)])
            put(t, sig * env)
        elif k == 'bass':
            L = int((d + 1.0) * SR)
            tt = np.arange(L) / SR
            env = np.where(tt < 0.008, g * tt / 0.008, g * np.exp(-(tt - 0.008) / 0.35))
            put(t, np.sin(2 * np.pi * freq(m) * tt) * env)
        elif k == 'kick':
            L = int(0.6 * SR)
            tt = np.arange(L) / SR
            f = np.where(tt < 0.12, 110 * (42 / 110) ** (tt / 0.12), 42)
            ph = 2 * np.pi * np.cumsum(f) / SR
            put(t, np.sin(ph) * g * np.exp(-tt / 0.12))
        elif k == 'hat':
            L = int(0.2 * SR)
            tt = np.arange(L) / SR
            b, a = rbj('highpass', 7000, 0.7071)
            put(t, lfilter(b, a, rng.uniform(-1, 1, L)) * g * np.exp(-tt / 0.025))
        elif k == 'stat':
            L = int(d * SR)
            b, a = rbj('bandpass', m, 0.8)
            put(t, lfilter(b, a, rng.uniform(-1, 1, L)) * ramp(L, [(0, g[0]), (d, g[1])]))
        elif k == 'sweep':
            L = int(d * SR)
            noise = rng.uniform(-1, 1, L)
            out = np.zeros(L)
            zi = np.zeros(2)
            B = 64
            for i in range(0, L, B):
                f = m[0] * (m[1] / m[0]) ** (i / L)
                b, a = rbj('bandpass', f, 2.0)
                out[i:i + B], zi = lfilter(b, a, noise[i:i + B], zi=zi)
            put(t, out * ramp(L, [(0, 0), (d * 0.3, g), (d, 0)]))
    return buf


def make(name, rng):
    fn, length, loop = SONGS[name]
    buf = render(fn(), length, rng)
    n = int(round(length * SR))
    if loop:   # ループの終わりからはみ出した音を、ループの頭に足す (継ぎ目の段差なし)
        ls = int(round(loop[0] * SR))
        span = n - ls
        tail = buf[n:]
        for k in range(0, len(tail), span):
            seg = tail[k:k + span]
            buf[ls:ls + len(seg)] += seg
    return buf[:n] * MASTER


def write_wav(path, x):
    y = (np.clip(x, -1, 1) * 32767).astype('<i2')
    with wave.open(path, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(y.tobytes())


def band(x):
    X = np.abs(np.fft.rfft(x)) ** 2
    f = np.fft.rfftfreq(len(x), 1 / SR)
    tot = X.sum()
    return [round(100 * X[(f >= lo) & (f < hi)].sum() / tot) for lo, hi in [(0, 200), (200, 2000), (2000, SR)]]


if __name__ == '__main__':
    if '--score' in sys.argv:
        print(json.dumps({'master': MASTER, 'sr': SR,
                          'songs': {k: {'len': v[1], 'loop': v[2], 'ev': v[0]()} for k, v in SONGS.items()}},
                         separators=(',', ':'), ensure_ascii=False))
        sys.exit()
    rng = np.random.default_rng(261)
    for name in SONGS:
        x = make(name, rng)
        p = os.path.join(OUT, f'signal_{name}.wav')
        write_wav(p, x)
        try:
            subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', p, '-c:a', 'libvorbis', '-q:a', '2', p[:-4] + '.ogg'], check=True)
            os.remove(p)
        except Exception:
            pass
        if '--check' in sys.argv:
            msg = f'{name}: 長さ {len(x) / SR:.2f} 秒 最大 {np.abs(x).max():.2f} 平均 {np.sqrt((x ** 2).mean()):.3f} 先頭 {abs(x[0]):.3f} 末尾 {abs(x[-1]):.3f} 帯域 {band(x)}'
            if SONGS[name][2]:
                ls = int(INTRO_SEC * SR)
                msg += f' 継ぎ目の段差 {abs(x[-1] - x[ls - 1]):.4f}→次 {abs(x[ls] - x[-1]):.4f}'
            print(msg)
