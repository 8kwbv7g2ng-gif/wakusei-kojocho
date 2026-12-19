"""古代の信号塔の BGM (make_bgm_tower.py) をゲームに入れる形 (WAV・1ch・32kHz・16bit) で書き出す (Issue #267)。

出力: Assets/Resources/Sounds/tower_omen.bytes・tower_main.bytes・tower_send.bytes
  (Unity は Resources.Load<TextAsset> で読み、WavPcm.TryDecode → AudioClip.Create で鳴らす。ブラックホールの音と同じ道)

ogg でなく WAV にした理由: ループ点 (開始 4.0 秒・終わり 20.0 秒) をサンプル単位で切るため。ogg は符号化の遅れで継ぎ目がずれる。
main は 20.0 秒ちょうど (640000 サンプル)。ループの継ぎ目は、ループ 2 周目の頭を足してから変換し、先頭の 20 秒だけ残す
(変換のフィルターが曲の終わりで途切れないようにするため)。

使い方 (numpy・scipy が要る): python3 Tools/bgm-proto/export_tower_for_game.py
"""
import os
import sys
import wave

import numpy as np
from scipy.signal import resample_poly

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import make_bgm_tower as m  # noqa: E402

OUT = os.path.normpath(os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Sounds'))
RATE = 32000


def to_mono32k(buf):
    mono = buf.mean(axis=1)
    return resample_poly(mono, 320, 441)  # 44100 → 32000


def write(name, mono):
    pcm = np.clip(mono, -1, 1)
    data = (pcm * 32767).astype('<i2').tobytes()
    path = os.path.join(OUT, name + '.bytes')
    with wave.open(path, 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(data)
    return path, len(pcm)


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    omen = m.omen_track()
    main, loop, loop_next = m.main_track()
    send = m.send_track()
    main_ext = to_mono32k(np.concatenate([main, loop_next]))[:int(m.INTRO_SEC * RATE) + int(m.LOOP_SEC * RATE)]
    for nm, mono in (('omen', to_mono32k(omen)), ('main', main_ext), ('send', to_mono32k(send))):
        path, n = write('tower_' + nm, mono)
        print('%s: %d サンプル (%.3f 秒) 最大 %.3f' % (os.path.basename(path), n, n / RATE, np.max(np.abs(mono))))
