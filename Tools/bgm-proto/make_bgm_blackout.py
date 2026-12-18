"""停電 (blackout) 用の BGM の試作 (Issue #237)。

3 曲を作る。make_bgm_planetsong.py と同じ作り方 (numpy と scipy だけで波形を作る)。
  blackout_omen.wav    ... 前兆の曲 (6 秒 + 余韻 1 秒、ループなし)。ふだんの曲から切り替わって鳴り始める。
  blackout_main.wav    ... 来た〜効いている間の曲 (20.0 秒、ループなし。停電の長さと同じ)。早く復旧したら 0.4 秒で消す。
  blackout_restore.wav ... 復旧の音 (2.0 秒)。電気が戻った瞬間に鳴らす (自然に復旧したときも同じ)。

曲の作りの狙い (停電 = 電気が落ちる。悪いこと＝工場が止まる):
  - 低い唸りを避ける: スマホのスピーカーは低音が出ないので、電源の唸り (ハム) は 60 Hz の本体を控えめにして、
    240・300・360 Hz の倍音を主役にする。持続音も A3 (220 Hz) 以上
  - 前兆: 唸りがだんだん大きくなり、電圧が落ち込む 6 回 (SAGS)。落ち込みの間隔が詰まる (1.3 → 1.0 → 0.7 → 0.5 → 0.4 秒)。
          落ち込みごとに唸りが途切れて「ジッ」と鳴り、3.6 秒から警告の高い音が上がっていく。画面の暗転と同じ時刻
  - 来た: 画面が 3 回「ブツッ」と暗くなる (POWER_DOWN) のに合わせた低い一打と、落ちていく音 (1.3 秒で 480 → 70 Hz)
  - 効いている間: 暗がりの持続音 (A の 5 度。A3・E4) と、非常灯の脈 (2 秒周期) に合わせた小さな 2 音の警報 (LAMP_PEAKS)、
                  まばらな電気のぱちぱち (CRACKLE)。10 秒から雑音がせり上がり、最後の 1 秒で消える
  - 不安な感じ (追加): 前兆と本編の和音を、半音でぶつかる 2 本（A と B♭）と三全音（E♭）にして、震えながら入る。
  - 照明のびりびり (追加): 安定器の 100 Hz の倍音と 2〜6.5 kHz の雑音が 50 Hz で細かく途切れる音。前兆では 0.8 秒から強まり、
                  落ち込みで途切れる。本編では非常灯の明るさ（2 秒周期）に合わせて強弱し、ぱちぱちの前後で途切れる
  - 復旧: 継電器の「ガコン」、120 → 620 Hz に昇る音、明るい和音 (A の長三和音。ベルの音) と、安定した唸り

時刻の一覧 (画面と同じ式。Tools/design-mock-blackout/index.html の BO と揃える):
  前兆の落ち込み 1.8 / 3.1 / 4.1 / 4.8 / 5.3 / 5.7 秒、来た (本編の 0 秒)
  来た: ブツッ 0.00 / 0.22 / 0.42 秒
  非常灯の山 2.2 / 4.2 / 6.2 … 18.2 秒 (周期 2 秒。山の時刻に警報)
  復旧: 0 秒に「ガコン」、0.55 / 0.65 / 0.75 / 0.90 秒に和音

使い方: python3 make_bgm_blackout.py  → このフォルダに wav を書く (--check で数値の確認も出す)。
モックには mp3 にして埋め込み、ゲームには ogg にして使う:
  ffmpeg -i blackout_omen.wav -c:a libmp3lame -b:a 64k blackout_omen.mp3
  ffmpeg -i blackout_omen.wav -c:a libvorbis -q:a 2 blackout_omen.ogg
"""
import numpy as np, wave, os, sys
from scipy.signal import butter, lfilter, fftconvolve

SR = 44100
OUT = os.path.dirname(os.path.abspath(__file__))
OMEN_SEC = 6.0
OMEN_TAIL = 1.0
MAIN_SEC = 20.0
RESTORE_SEC = 2.0
SAGS = [1.8, 3.1, 4.1, 4.8, 5.3, 5.7]          # 前兆の電圧の落ち込み
POWER_DOWN = [0.00, 0.22, 0.42]                # 来たときの「ブツッ」
LAMP_PEAKS = [2.2 + 2.0 * k for k in range(9)]  # 非常灯の山 (周期 2 秒)
CRACKLE = [2.9, 5.3, 5.6, 8.8, 12.4, 12.7, 15.9, 18.3]  # 電気のぱちぱち (まばら)
CHIME = [(0.55, 69), (0.65, 73), (0.75, 76), (0.90, 81)]  # 復旧の和音 (A4 C#5 E5 A5)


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


def band(x, lo, hi, order=2):
    b, a = butter(order, [lo / (SR / 2), hi / (SR / 2)], btype='band')
    return lfilter(b, a, x)


def lowpass(x, fc, order=2):
    b, a = butter(order, fc / (SR / 2), btype='low')
    return lfilter(b, a, x)


def hum(dur, f0=60.0, level=1.0, wobble=0.0, seed=0):
    """電源の唸り。60・120・180 Hz は小さく、240・300・360 Hz (4〜6 倍音) を主役にする (スマホのスピーカー向け)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    rng = np.random.default_rng(seed)
    drift = 1 + wobble * np.sin(2 * np.pi * 0.7 * t + rng.uniform(0, 6))
    ph = 2 * np.pi * np.cumsum(f0 * drift) / SR
    s = (0.06 * np.sin(ph) + 0.30 * np.sin(2 * ph) + 0.45 * np.sin(3 * ph) + 0.80 * np.sin(4 * ph) + 0.85 * np.sin(5 * ph)
         + 0.70 * np.sin(6 * ph) + 0.50 * np.sin(7 * ph) + 0.30 * np.sin(8 * ph))
    s += 0.05 * band(rng.standard_normal(n), 300, 900)
    return s * level / 3.0


def zap(dur=0.07, seed=0):
    """「ジッ」。高めの雑音の短い束 (電気のぱちぱち)。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    rng = np.random.default_rng(seed)
    s = band(rng.standard_normal(n), 1800, 6500)
    gate = (np.sin(2 * np.pi * 140 * t) > -0.2).astype(float)  # 細かく途切れる
    return s * gate * np.exp(-t * 28) * np.minimum(1, t / 0.0015)


def buzz(dur, seed=0, flutter=1.0):
    """照明の「びりびり」。安定器の唸り (100 Hz の倍音) に、細かく途切れる高い雑音を重ねる。
    スマホのスピーカーで聞こえるように 600 Hz〜6 kHz が中心。音量は 100 Hz の倍の速さで脈打つ + ふらつき。"""
    n = int(dur * SR)
    t = np.arange(n) / SR
    rng = np.random.default_rng(seed)
    ph = 2 * np.pi * 100 * t
    tone = sum(np.sin(k * ph + rng.uniform(0, 6)) / (k ** 0.5) for k in range(6, 22, 2))   # 600〜2100 Hz の倍音 (のこぎり状)
    hiss = band(rng.standard_normal(n), 2200, 6500)
    gate = (np.sin(2 * np.pi * 50 * t + 3 * np.sin(2 * np.pi * 3.1 * t)) > -0.1).astype(float)   # 50 Hz で細かく途切れる
    flick = np.clip(0.55 + 0.45 * np.sin(2 * np.pi * 9.3 * t + 2 * np.sin(2 * np.pi * 1.7 * t)), 0, 1) ** (1 + flutter)
    return (0.45 * tone / 3.0 + 0.55 * hiss) * gate * flick


def bursts(n, starts, length=0.6, offset=0.0, gain=1.0):
    """「びりびり」を出す時刻の窓 (立ち上がり 0.05 秒・立ち下がり 0.25 秒)。窓の外は無音。offset は buzz を置く開始時刻。"""
    t = np.arange(n) / SR + offset
    e = np.zeros(n)
    for b in starts:
        d = t - b
        w = np.where((d >= 0) & (d < length), np.minimum(1, d / 0.05) * np.clip((length - d) / 0.25, 0, 1), 0)
        e = np.maximum(e, w)
    return e * gain


def thud(m=52, dur=0.45, decay=11.0):
    """継電器の「ガコン」。低い一打 + 硬い音の頭。低音は控えめ (中の倍音を足す)。"""
    t = np.arange(int(dur * SR)) / SR
    f = freq(m) * (1 + 1.2 * np.exp(-t * 40))
    ph = 2 * np.pi * np.cumsum(f) / SR
    s = np.sin(ph) + 0.55 * np.sin(2 * ph) + 0.3 * np.sin(3 * ph)
    rng = np.random.default_rng(int(m))
    click = band(rng.standard_normal(len(t)), 900, 3200) * np.exp(-t * 90)
    return (s * np.exp(-t * decay) + 0.8 * click) * np.minimum(1, t / 0.002)


def sweep(f_from, f_to, dur, decay=0.0, harm=0.35, tri=False):
    """周波数が指数的に動く音 (落ちる／昇る)。"""
    t = np.arange(int(dur * SR)) / SR
    f = f_from * (f_to / f_from) ** (t / dur)
    ph = 2 * np.pi * np.cumsum(f) / SR
    if tri:
        s = (2 / np.pi) * np.arcsin(np.sin(ph))
    else:
        s = np.sin(ph) + harm * np.sin(2 * ph) + harm * 0.4 * np.sin(3 * ph)
    return s * np.minimum(1, t / 0.01) * np.exp(-t * decay)


def beep(f, dur=0.16, decay=14.0):
    t = np.arange(int(dur * SR)) / SR
    s = np.sin(2 * np.pi * f * t) + 0.25 * np.sin(4 * np.pi * f * t)
    return s * np.minimum(1, t / 0.004) * np.exp(-t * decay)


def bell(m, dur=1.2, decay=3.6):
    t = np.arange(int(dur * SR)) / SR
    f0 = freq(m)
    s = np.sin(2 * np.pi * f0 * t) + 0.5 * np.sin(2 * np.pi * f0 * 2.01 * t) * np.exp(-t * 4) + 0.25 * np.sin(2 * np.pi * f0 * 3.97 * t) * np.exp(-t * 7)
    return s * np.minimum(1, t / 0.004) * np.exp(-t * decay)


def reverb(buf, sec=1.0, wet=0.22, seed=237):
    """短い残響 (暗い部屋)。減衰する雑音をたたみこむ。"""
    rng = np.random.default_rng(seed)
    n = int(sec * SR)
    t = np.arange(n) / SR
    out = buf * (1 - wet * 0.3)
    for ch in range(2):
        ir = rng.standard_normal(n) * np.exp(-t * 5.0)
        ir = lowpass(ir, 3500)
        ir[0] = 0
        ir /= np.sqrt(np.sum(ir ** 2))
        out[:, ch] += fftconvolve(buf[:, ch], ir)[:len(buf)] * wet
    return out


def env_dips(n, dips, depth=0.85, width=0.16):
    """唸りの音量が落ち込む時刻の列から、音量の掛け算の曲線 (1 → 落ち込み → 戻る) を作る。"""
    t = np.arange(n) / SR
    e = np.ones(n)
    for d in dips:
        e *= 1 - depth * np.exp(-0.5 * ((t - d) / (width * 0.5)) ** 2)
    return e


# ---------- 前兆の曲 ----------
def omen_track():
    total = OMEN_SEC + OMEN_TAIL
    n = int(total * SR)
    t = np.arange(n) / SR
    buf = np.zeros((n, 2))
    # 唸り: 0 → 5.8 秒でだんだん大きく。落ち込みで途切れる。来たあと (6 秒〜) は余韻で消える
    ramp = 0.04 + 0.30 * np.clip(t / 5.8, 0, 1) ** 1.4
    tail = np.where(t > OMEN_SEC, np.clip(1 - (t - OMEN_SEC) / OMEN_TAIL, 0, 1), 1)
    h = hum(total, wobble=0.004, seed=1) * ramp * env_dips(n, SAGS) * tail
    add(buf, 0, h, 1.0, pan=0.0)
    # 落ち込みごとの「ジッ」と、落ち込んだ瞬間の低い音程の落ち
    for k, d in enumerate(SAGS):
        add(buf, d - 0.02, zap(0.07 + 0.02 * k, seed=k), 0.20 + 0.03 * k, pan=(-0.3, 0.3)[k % 2])
        add(buf, d - 0.02, sweep(300, 150, 0.18, decay=9.0), 0.08, pan=0.0)
    # 警告の高い音: 3.6 秒から昇っていく (だんだん近づく感じ)
    w = sweep(330, 660, OMEN_SEC - 3.6, tri=True, decay=-0.0)
    w *= np.linspace(0.0, 1.0, len(w)) ** 1.5 * np.where(np.sin(2 * np.pi * 7 * np.arange(len(w)) / SR) > -0.6, 1, 0.3)
    add(buf, 3.6, w, 0.07, pan=0.0)
    # 不安な和音: 半音ぶつかる 2 本 (A4=440 と B♭4) と 三全音 (E♭5) が、だんだん大きく・震えながら入る
    for m, g, pan in ((69, 0.075, -0.3), (70.05, 0.07, 0.3), (75, 0.04, 0.0)):
        tt = np.arange(int(total * SR)) / SR
        f = freq(m)
        v = np.sin(2 * np.pi * f * tt) + 0.4 * np.sin(4 * np.pi * f * tt)
        v *= (0.15 + 0.85 * np.clip(tt / 5.5, 0, 1) ** 1.6) * env_dips(len(tt), SAGS, depth=0.7) * tail
        v *= 0.75 + 0.25 * np.sin(2 * np.pi * (3.5 + 0.6 * tt) * tt)    # 震え (だんだん速く)
        add(buf, 0, v, g, pan=pan)
    # 照明のびりびり（回数を減らした）: 1.8・4.1・5.3 秒の落ち込みの直後だけ、短く。だんだん強く
    bz = buzz(total - 0.8, seed=41, flutter=1.0)
    bz *= bursts(len(bz), [1.8, 4.1, 5.3], 0.6, offset=0.8) * (0.5 + 0.5 * np.clip((np.arange(len(bz)) / SR + 0.8) / 5.5, 0, 1))
    add(buf, 0.8, bz, 0.50, pan=0.15)
    # 5.0 秒から、画面の「ベルトの四角」ではなく、盤の流れが止まりかける印: 小さな低い脈 2 回
    for t0 in (5.0, 5.45):
        add(buf, t0, thud(60, 0.3, 14.0), 0.10)
    buf = reverb(buf, 0.9, 0.18)
    out = buf / np.max(np.abs(buf)) * 0.62
    out *= np.minimum(1, np.arange(n) / (0.004 * SR))[:, None]
    out *= np.where(t > total - 0.05, np.clip((total - t) / 0.05, 0, 1), 1)[:, None]
    return out


# ---------- 本編 (来た〜効いている間 20 秒) ----------
def main_track():
    n = int(MAIN_SEC * SR)
    t = np.arange(n) / SR
    buf = np.zeros((n, 2))
    rng = np.random.default_rng(2371)
    # ブツッ ×3 (画面が真っ暗になる瞬間)
    for k, t0 in enumerate(POWER_DOWN):
        add(buf, t0, thud(56 + 3 * k, 0.4, 12.0), 0.85 - 0.12 * k)
        add(buf, t0, zap(0.09, seed=10 + k), 0.45)
    # 落ちていく音 (0.42 秒から 1.3 秒。320 → 40 Hz。中の倍音が聞こえるので、低音が出ないスマホでも落ちるのが分かる)
    add(buf, 0.42, sweep(480, 70, 1.3, decay=2.2, harm=0.9), 0.55)
    # 暗がりの持続音: A の 5 度 (A3 = 220 Hz と E4 = 329.6 Hz)、わずかにずらした 2 本でゆっくりうなる。1.0 秒から入る
    for m, g, pan in ((57, 0.12, -0.25), (58.03, 0.11, 0.25), (63, 0.07, 0.0), (69.04, 0.045, 0.2), (94, 0.012, 0.3)):
        d = MAIN_SEC - 1.0
        tt = np.arange(int(d * SR)) / SR
        f = freq(m)
        s = np.sin(2 * np.pi * f * tt) + 0.35 * np.sin(4 * np.pi * f * tt)
        s *= np.minimum(1, tt / 1.6) * np.where(tt > d - 1.0, np.clip((d - tt) / 1.0, 0, 1), 1)
        s *= 0.8 + 0.2 * np.sin(2 * np.pi * 0.23 * tt + m)
        add(buf, 1.0, s, g, pan=pan)
    # 薄い電源の唸り (落ちたあとも少し残る = 非常電源)。120 Hz 以上だけ、小さく
    hm = band(hum(MAIN_SEC - 1.2, wobble=0.01, seed=5), 100, 900) * 0.10
    hm *= np.minimum(1, np.arange(len(hm)) / SR / 1.5)
    add(buf, 1.2, hm, 1.0)
    # 照明のびりびり（回数を減らした）: 2.9・6.2・10.2・12.4・16.2 秒に短く 5 回だけ
    bz = buzz(MAIN_SEC - 1.0, seed=77, flutter=1.4)
    bz *= bursts(len(bz), [2.9, 6.2, 10.2, 12.4, 16.2], 0.7, offset=1.0)
    add(buf, 1.0, bz, 0.42, pan=-0.1)
    # 非常灯の山に合わせた警報: 2 音 (下がる) のごく小さなビープ。山の 0.0 / 0.20 秒
    for k, p in enumerate(LAMP_PEAKS):
        g = 0.07 + 0.012 * k
        add(buf, p, beep(880, 0.15), g, pan=0.0)
        add(buf, p + 0.20, beep(660, 0.18), g * 0.9, pan=0.0)
    # 電気のぱちぱち (まばら)
    for k, t0 in enumerate(CRACKLE):
        add(buf, t0, zap(0.05 + 0.03 * (k % 3), seed=30 + k), 0.16, pan=rng.uniform(-0.6, 0.6))
    # 10 秒から雑音がせり上がる (電圧がふらつきはじめる = 画面のちらつきが強くなるのと同じ向き)
    sw = band(rng.standard_normal(int(10.0 * SR)), 700, 2600)
    sw *= np.linspace(0, 1, len(sw)) ** 2.2 * 0.05
    sw *= np.where(np.sin(2 * np.pi * 9 * np.arange(len(sw)) / SR) > -0.2, 1, 0.45)
    add(buf, 10.0, sw, 1.0)
    # 最後の 1 秒で消える
    fade = np.where(t > MAIN_SEC - 1.0, np.clip((MAIN_SEC - t) / 1.0, 0, 1), 1)
    buf *= fade[:, None]
    buf = reverb(buf, 1.0, 0.20)
    out = buf / np.max(np.abs(buf)) * 0.66
    out *= np.minimum(1, np.arange(n) / (0.002 * SR))[:, None]
    out[-1] = 0
    return out


# ---------- 復旧の音 (2 秒) ----------
def restore_track():
    n = int(RESTORE_SEC * SR)
    t = np.arange(n) / SR
    buf = np.zeros((n, 2))
    add(buf, 0.0, thud(58, 0.4, 10.0), 0.9)           # ガコン (ブレーカーが上がる)
    add(buf, 0.05, sweep(120, 620, 0.6, decay=2.5, harm=0.9), 0.50)   # 昇る (インバーターが立ち上がる)
    for k, (t0, m) in enumerate(CHIME):
        add(buf, t0, bell(m, 1.2, 3.2), 0.30 - 0.03 * k, pan=(-0.3, 0.0, 0.3, 0.0)[k])
    # 安定した唸り (電気が戻った)。0.6 秒から入って 2 秒で消える
    h = hum(RESTORE_SEC - 0.6, wobble=0.0, seed=9) * 0.20
    h *= np.minimum(1, np.arange(len(h)) / SR / 0.2) * np.clip((RESTORE_SEC - 0.6 - np.arange(len(h)) / SR) / 0.8, 0, 1)
    add(buf, 0.6, h, 1.0)
    buf = reverb(buf, 0.9, 0.20)
    out = buf / np.max(np.abs(buf)) * 0.62
    out *= np.minimum(1, np.arange(n) / (0.002 * SR))[:, None]
    out *= np.where(t > RESTORE_SEC - 0.1, np.clip((RESTORE_SEC - t) / 0.1, 0, 1), 1)[:, None]
    return out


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
    omen, main, restore = omen_track(), main_track(), restore_track()
    write_wav(os.path.join(OUT, 'blackout_omen.wav'), omen)
    write_wav(os.path.join(OUT, 'blackout_main.wav'), main)
    write_wav(os.path.join(OUT, 'blackout_restore.wav'), restore)
    print('omen %.2f 秒 / main %.2f 秒 / restore %.2f 秒' % (len(omen) / SR, len(main) / SR, len(restore) / SR))
    if '--check' in sys.argv:
        for name, x in (('omen', omen), ('main', main), ('restore', restore)):
            print('%s 最大 %.3f / 先頭 %.5f 末尾 %.5f / 音域 (〜200Hz・200〜2kHz・2kHz〜) %s' % (
                name, np.max(np.abs(x)), abs(x[0, 0]), abs(x[-1, 0]),
                ['%.0f%%' % (100 * p) for p in band_power(x)]))
        rms = lambda x, a, b: np.sqrt(np.mean(x[int(a * SR):int(b * SR)] ** 2))
        print('前兆の音量 (実効値) 1 秒ごと: ' + ' '.join('%.3f' % rms(omen, a, a + 1) for a in range(7)))
        print('本編の音量 (実効値) 2 秒ごと: ' + ' '.join('%.3f' % rms(main, a, a + 2) for a in range(0, 20, 2)))
        print('復旧の音量 (実効値) 0.5 秒ごと: ' + ' '.join('%.3f' % rms(restore, a / 2, a / 2 + 0.5) for a in range(4)))
