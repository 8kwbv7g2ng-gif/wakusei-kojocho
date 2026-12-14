"""気持ちいい効果音のレシピ。GameAudio.SoundSynth の AddNote / AddNoise をそのまま並べた形
op: ('n', start, hold, midi, amp, wave, attack, release, decayTau, midiEnd)  wave: s=Sine t=Triangle q=Soft
    ('z', start, length, amp, decayTau, seed, smooth)
"""
PENTA = [0, 2, 4, 7, 9]
def pm(i, base=72):  # ペンタトニックの i 番目 (C5 から)
    return base + 12 * (i // 5) + PENTA[i % 5]

def N(st, hold, m, amp, w='t', at=0.004, rel=0.3, tau=0.0, me=0.0):
    return ('n', round(st, 4), hold, m, amp, w, at, rel, tau, me)
def Z(st, ln, amp, tau, seed=1, sm=0.5):
    return ('z', round(st, 4), ln, amp, tau, seed, sm)

def bell(st, m, amp, tau=0.5, hold=0.05):
    # ベル: 基音のサイン + 2.76 倍の部分音 (きらっとした金属感)
    import math
    return [N(st, hold, m, amp, 's', 0.002, tau * 1.6, tau), N(st, hold, m + 12 * math.log2(2.76), amp * 0.35, 's', 0.002, tau, tau * 0.4)]

def pop(st, amp=0.5):
    # ぽんっ: 高いところから一気に下がる短いサイン (泡がはじける感じ)
    return [N(st, 0.035, 96, amp, 's', 0.001, 0.05, 0.03, 70)]

def whoosh(st, ln, amp, up=True, seed=3):
    # 上がる風切り: 短い雑音を少しずつ大きく・明るくして並べる
    ops = []
    k = 10
    for i in range(k):
        f = (i + 1) / k
        ops.append(Z(st + ln * i / k, ln / k * 2.2, amp * (f if up else 1 - f + 0.1), ln / k, seed + i, 0.85 - 0.5 * f if up else 0.4 + 0.4 * f))
    return ops

def boom(st, amp=0.9):
    # ドンッ: 低いサインが下がる + 丸い雑音
    return [N(st, 0.05, 45, amp, 's', 0.002, 0.45, 0.22, 28), N(st, 0.02, 57, amp * 0.5, 't', 0.001, 0.12, 0.06, 40), Z(st, 0.25, amp * 0.6, 0.06, 7, 0.9)]

def sparkle(st, n, base_i, amp, step=0.045, seed=0):
    ops = []
    for k in range(n):
        ops += bell(st + k * step, pm(base_i + (k * 2 + seed) % 7, 84), amp * (0.7 + 0.3 * ((k + seed) % 2)), 0.22)
    return ops

SFX = {}
# ---- マージ: 段で根音がペンタトニックを上がる (C D E G A C …)。根音・5度・1オクターブなので、どの段でも濁らない
def merge(t):
    r = pm(t - 1)
    ops = pop(0, 0.45)
    for i, m in enumerate([r, r + 7, r + 12]):
        ops += [N(0.03 + 0.035 * i, 0.12, m, 0.5, 't', 0.003, 0.45, 0.35), N(0.03 + 0.035 * i, 0.08, m + 12, 0.12, 's', 0.003, 0.3, 0.2)]
    ops.append(N(0.02, 0.08, r - 12, 0.35, 's', 0.008, 0.35, 0.25))
    ops += bell(0.16, r + 24, 0.22, 0.35)
    if t >= 5:   # Lv5 から: 低いドンと、きらきらの尾
        ops += [N(0.0, 0.04, r - 24, 0.5, 's', 0.002, 0.3, 0.15, r - 30)]
        ops += sparkle(0.22, 4, t, 0.12)
    if t >= 10:  # Lv10 から: もう 1 段上のきらめきの駆け上がり
        ops += sparkle(0.38, 6, t + 3, 0.1, 0.035, 1)
    return ops
for t in [1, 2, 3, 5, 8, 10, 12]:
    SFX[f'merge_lv{t}'] = merge(t)

# ---- 連続マージ: 1.5 秒以内に続けたら、マージの音に「ティン」を重ねる。回数で上がる。8 回目はきらきら
def combo(n):
    m = pm(8 + n)
    ops = bell(0.06, m, 0.35, 0.28) + [N(0.06, 0.03, m + 12, 0.12, 'q', 0.002, 0.15, 0.08)]
    if n >= 8: ops += sparkle(0.12, 6, 12, 0.13, 0.03)
    return ops
for n in [2, 3, 4, 5, 6, 8]:
    SFX[f'combo_{n}'] = combo(n)

# ---- 出荷 (+Cr のポップ、1 秒に 1 回): 小さな「チリッ」。続くと C E G A C のオルゴールになる
SHIP = [0, 2, 3, 4, 5]
def ship(k):
    m = pm(SHIP[k] + 10)
    return [N(0, 0.02, m, 0.28, 's', 0.001, 0.22, 0.12), N(0, 0.01, m + 19, 0.1, 's', 0.001, 0.08, 0.04), N(0.035, 0.02, m + 12, 0.12, 's', 0.001, 0.15, 0.08)]
for k in range(5):
    SFX[f'ship_{k+1}'] = ship(k)
# まとめて (段位アップの帯のあと): コインがじゃらっと 6 枚 + 低いベル
SFX['ship_big'] = sum([ship(k % 5) and [N(x[1] + 0.05 * k, *x[2:]) for x in ship(k % 5)] for k in range(6)], []) + bell(0.0, 67, 0.3, 0.6)

# ---- レア出現
SFX['rare_R'] = sum([bell(0.05 * i, m, 0.32, 0.35) for i, m in enumerate([pm(13), pm(15), pm(17)])], []) + pop(0, 0.25)
SFX['rare_E'] = (whoosh(0, 0.22, 0.12) + sum([bell(0.2 + 0.045 * i, pm(10 + i), 0.28, 0.35) for i in range(6)], [])
                 + [N(0.46, 0.5, m, 0.12, 't', 0.06, 0.6, 0.0) for m in [67, 72, 76, 79]])
SFX['rare_L'] = (whoosh(0, 0.42, 0.2) + [N(0.0, 0.42, 60, 0.18, 'q', 0.05, 0.05, 0.0, 84)] + boom(0.42, 0.8)
                 + [N(0.42, 0.7, m, 0.16, 't', 0.01, 0.9, 0.0) for m in [60, 67, 72, 76, 79, 84]]
                 + sum([bell(0.44 + 0.05 * i, pm(15 + i), 0.3, 0.45) for i in range(5)], []) + sparkle(0.75, 8, 15, 0.1, 0.06, 2))

# ---- フルライン: 上がるうねり → 明るい和音 (C maj9) ときらきら / 終わり: やさしく 2 音下がる
SFX['fullline_on'] = (whoosh(0, 0.5, 0.1) + [N(0, 0.5, 60, 0.14, 's', 0.3, 0.1, 0.0, 72)]
                      + [N(0.5, 0.6, m, 0.15, 't', 0.01, 0.8, 0.0) for m in [60, 64, 67, 71, 74]]
                      + [N(0.5, 0.6, m + 12, 0.05, 's', 0.01, 0.8, 0.0) for m in [64, 71]]
                      + sparkle(0.52, 6, 13, 0.12, 0.05, 1))
SFX['fullline_off'] = [N(0, 0.1, 79, 0.2, 't', 0.005, 0.35, 0.3), N(0.14, 0.15, 74, 0.18, 't', 0.005, 0.45, 0.35)]

# ---- 速さの段位 (#129 の 小・中・大)
SFX['rank_small'] = [N(0.06 * i, 0.04, m, 0.32, 'q', 0.003, 0.25, 0.18) for i, m in enumerate([72, 76, 79])] + bell(0.18, 84, 0.2, 0.3)
SFX['rank_mid'] = (whoosh(0, 0.3, 0.13) + [N(0.25 + 0.055 * i, 0.04, m, 0.3, 'q', 0.003, 0.25, 0.2) for i, m in enumerate([72, 76, 79, 84])]
                   + [N(0.47, 0.35, m, 0.14, 't', 0.005, 0.6, 0.0) for m in [72, 76, 79, 84]] + sparkle(0.5, 4, 14, 0.1))
SFX['rank_big'] = (whoosh(0, 0.35, 0.16) + boom(0.35, 0.9)
                   + [N(0.35 + 0.09 * i, 0.06, m, 0.3, 'q', 0.003, 0.2, 0.15) for i, m in enumerate([67, 72, 76])]
                   + [N(0.62, 0.7, m, 0.17, 'q', 0.005, 0.8, 0.0) for m in [67, 72, 76, 79, 84]]
                   + [N(0.62, 0.7, 48, 0.3, 's', 0.01, 0.8, 0.0)]
                   + sparkle(0.66, 8, 13, 0.1, 0.05, 3))

# ---- ブースト成功 (ミニゲームのクリア → 施設 ×3)
SFX['boost_ok'] = ([N(0, 0.3, 55, 0.22, 'q', 0.01, 0.05, 0.0, 79)] + whoosh(0, 0.3, 0.1)
                   + [N(0.3, 0.3, m, 0.18, 't', 0.004, 0.5, 0.4) for m in [67, 74, 79, 86]] + pop(0.3, 0.3) + sparkle(0.34, 4, 12, 0.12))
# ---- ショップで買った: コイン + 置かれる「トン」
SFX['buy'] = [N(0, 0.02, 83, 0.25, 's', 0.001, 0.15, 0.1), N(0.05, 0.03, 88, 0.25, 's', 0.001, 0.2, 0.12),
              N(0.1, 0.03, 48, 0.4, 's', 0.002, 0.2, 0.08, 43), Z(0.1, 0.06, 0.25, 0.015, 5, 0.7)]

LABEL = {
    'merge': ('マージ', '段で音が上がる。Lv5 から低いドンときらきら、Lv10 から駆け上がり'),
    'combo': ('連続マージ', '1.5 秒以内に続けると「ティン」を重ねる。回数で上がり、8 回目はきらきら'),
    'ship': ('出荷（+Cr）', '+Cr のポップ 5 回に 1 回の小さな「チリッ」。鳴るたびにド・ミ・ソ・ラ・ドと進むオルゴール'),
    'rare': ('レア出現', 'R：きらっと 3 音／E：風＋6 音＋和音／L：風→ドンッ→和音ときらきら'),
    'fullline': ('フルライン', 'うねって明るい和音へ／終わりはやさしく 2 音'),
    'rank': ('速さの段位', '小・中・大（#129 の演出に合わせる。大は帯と同じ長さ）'),
    'boost': ('ブースト成功', 'ミニゲームをクリアして ×3'),
    'buy': ('ショップで買う', 'コイン＋置かれる「トン」'),
}

# 音の大きさの組 (Normalize の peak)。出荷は 1 秒に 1 回鳴るので小さく
def gain(k):
    for p, g in [('ship_big', 0.8), ('ship', 0.32), ('combo', 0.6), ('merge', 0.75), ('buy', 0.6), ('fullline_off', 0.5), ('rank_small', 0.6)]:
        if k.startswith(p): return g
    return 0.9
