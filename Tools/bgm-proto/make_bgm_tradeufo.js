/*
交易UFO (Issue #268) 用の BGM の試作。node make_bgm_tradeufo.js で、このフォルダに wav を 2 つ書く (--check で数値の確認も出す)。

  tradeufo_omen.wav ... 前兆の曲 (6.0 秒 + 余韻 1.2 秒、ループなし)。ふだんの曲から切り替わって鳴り始める
  tradeufo_main.wav ... 来た〜いる間の曲 (12.5 秒 = 来た 1 小節 2.5 秒 + ループ 4 小節 10.0 秒)。
                        ループ点は 2.5 秒 → 12.5 秒 (12.5 秒に来たら 2.5 秒に戻る。ループの中は輪にして作るので継ぎ目の段差なし)

ほかの曲 (make_bgm_*.py) と違い Python ではなく JS で書いた。理由: モック Tools/design-mock-event-fx/index.html が
「同じ式」で鳴らすため (音のファイルを埋め込まないのでモックが軽い)。下の TRADEUFO_BEGIN〜TRADEUFO_END の間は
モックの中の同じ区間と 1 字ちがわず同じにする (--check で照合する)。

曲の作りの狙い (交易UFO = 品物を売りに来た、ちょっととぼけた宇宙の行商人):
  - テンポ 96 (1 拍 0.625 秒、1 小節 2.5 秒)。C のリディアン (C D E F# G A B)。#4 (F#) のふわっとした響きが「宇宙」、
    ボサノバ風のゆるい刻みが「お店の BGM」
  - 主旋律: テルミン風の声 (サイン波 + ゆれ + 音から音へすべる)。UFO の映画の定番の音色
  - 「ピポ」: UFO のしゃべり声 (交易の画面の「ピポ… イイ シナ ソロッテル」)。四角い波の短い 2 音。画面の船体の灯りと同じ時刻
  - 前兆: ドラムなし。低いうなり + 遠くですべり上がるテルミン + 信号の「ピポ」5 回 (画面の四角い信号の輪と同じ時刻。間がつまる)
  - 来た: 0〜1.0 秒 上から下へすべり降りる音 (画面: UFO が右上から飛んでくる) → 1.0 秒「ドン」と止まる + ピポ (あいさつ)
          → 1.1 秒から光の柱が開くきらきら (鈴の上り) → 2.5 秒からループ
  - ループ: Cmaj7 → D/C → Bm7 → Am7・D7。ベース・エレピ・クラーベ (木の音)・シェイカー・弱いキック・テルミン・ピポ

ゲームやモックで使うときは ogg にする:
  ffmpeg -y -i tradeufo_omen.wav -c:a libvorbis -q:a 2 tradeufo_omen.ogg
  ffmpeg -y -i tradeufo_main.wav -c:a libvorbis -q:a 2 tradeufo_main.ogg
作った側 (Claude) は音を聞けない。波形と数値だけで確かめている。
*/
'use strict';
const fs = require('fs'), path = require('path');

// ==== TRADEUFO_BEGIN ====
// 交易UFO の BGM (Issue #268)。表と合成。Tools/bgm-proto/make_bgm_tradeufo.js とモックで同じ文。数値は仮
var TU = (function () {
  var BEAT = 60 / 96, BAR = BEAT * 4;
  var T = {
    BEAT: BEAT, BAR: BAR, OMEN: 6.0, OMEN_TAIL: 1.2, INTRO: BAR, LOOP: BAR * 4, MAIN: BAR * 5,
    PINGS: [1.6, 3.0, 4.0, 4.8, 5.4],      // 前兆の信号 (画面の四角い輪と同じ時刻)
    STOP: 1.0, BEAM: 1.1,                  // 来た: UFO が止まる・光の柱が開く (画面と同じ)
    // ループの中の「ピポ」(小節, 拍, MIDI)。画面の船体の灯りが同じ時刻に光る
    BEEPS: [[1, 3.0, 88], [1, 3.25, 81], [3, 3.0, 88], [3, 3.25, 81], [3, 3.5, 86]],
    // テルミンの旋律 (小節, 拍, MIDI, 長さ拍)
    LEAD: [[0, .5, 79, 1], [0, 1.5, 76, .5], [0, 2, 78, 1.5], [1, 0, 81, 1], [1, 1, 79, .5], [1, 1.5, 74, 1.5],
      [2, .5, 78, .5], [2, 1, 79, .5], [2, 1.5, 81, .5], [2, 2, 83, 1.5], [3, 0, 84, 1], [3, 1, 83, .5], [3, 1.5, 81, .5], [3, 2, 78, 1]],
    // 和音 (小節, 拍, 長さ拍, ベースの根音, 5 度, エレピの音)
    CHORDS: [[0, 0, 4, 48, 55, [52, 55, 59, 62]], [1, 0, 4, 48, 57, [54, 57, 62, 66]], [2, 0, 4, 47, 54, [50, 54, 57, 59]],
      [3, 0, 2, 45, 52, [52, 55, 57, 60]], [3, 2, 2, 50, 57, [54, 57, 60, 62]]],
    CLAVE: [[0, 0], [0, 1.5], [0, 3], [1, 1], [1, 2], [2, 0], [2, 1.5], [2, 3], [3, 1], [3, 2]],
    SHIMMER: [84, 88, 91, 95, 98, 102]     // 光の柱のきらきら (1.1 秒から 0.1 秒ずつ)
  };
  T.at = function (bar, beat) { return bar * BAR + beat * BEAT };
  function mtof(m) { return 440 * Math.pow(2, (m - 69) / 12) }
  function rnd(a) { return function () { a |= 0; a = a + 0x6D2B79F5 | 0; var t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296 } }
  // 音の箱。wrap があれば [w0, n) を輪にする (ループの中で、はみ出た余韻を頭に回す)
  function Buf(SR, sec, w0) { var n = Math.round(sec * SR); return { SR: SR, n: n, L: new Float32Array(n), R: new Float32Array(n), w0: w0 == null ? -1 : Math.round(w0 * SR) } }
  function put(b, i, v, pan) {
    if (i >= b.n) { if (b.w0 < 0) return; i = b.w0 + (i - b.w0) % (b.n - b.w0) }
    b.L[i] += v * (1 - pan) ; b.R[i] += v * (1 + pan);
  }
  function env(t, a, d, r) { return t < a ? t / a : t < d ? 1 : t < d + r ? 1 - (t - d) / r : 0 }
  // 1 音。o: f0 f1 glide vib vibD vibDelay harm(倍音の強さの列) a dur r g pan dec(減衰の速さ) trem
  function tone(b, t0, o) {
    var SR = b.SR, i0 = Math.round(t0 * SR), len = Math.round((o.dur + o.r) * SR), ph = 0, f, H = o.harm || [1];
    for (var k = 0; k < len; k++) {
      var t = k / SR;
      f = o.f1 && o.glide ? o.f0 * Math.pow(o.f1 / o.f0, Math.min(1, t / o.glide)) : o.f0;
      if (o.vib) f *= Math.pow(2, o.vibD / 1200 * Math.sin(6.2832 * o.vib * t) * Math.min(1, Math.max(0, (t - (o.vibDelay || 0)) / .2)));
      ph += 6.2832 * f / SR;
      var s = 0; for (var h = 0; h < H.length; h++) if (H[h]) s += H[h] * Math.sin(ph * (h + 1));
      var e = env(t, o.a, o.dur, o.r) * (o.dec ? Math.exp(-t * o.dec) : 1) * (o.trem ? 1 - o.trem * (.5 + .5 * Math.sin(6.2832 * 4.8 * t)) : 1);
      put(b, i0 + k, s * e * o.g, o.pan || 0);
    }
  }
  // 雑音 (一次のローパス lp・ハイパス hp。値は 0〜1 の係数)
  function noise(b, t0, dur, o, seed) {
    var SR = b.SR, i0 = Math.round(t0 * SR), len = Math.round(dur * SR), r = rnd(seed), lp = 0, prev = 0, hp = 0;
    for (var k = 0; k < len; k++) {
      var t = k / SR, x = r() * 2 - 1;
      lp += o.lp * (x - lp); hp = o.hp ? o.hp * (hp + lp - prev) : lp; prev = lp;
      var e = o.shape ? o.shape(t / dur) : Math.exp(-t * o.dec);
      put(b, i0 + k, hp * e * o.g, o.pan || 0);
    }
  }
  function kick(b, t, g) {
    var SR = b.SR, i0 = Math.round(t * SR), len = Math.round(.3 * SR), ph = 0;
    for (var k = 0; k < len; k++) { var tt = k / SR, f = 45 + 75 * Math.exp(-tt * 28); ph += 6.2832 * f / SR; put(b, i0 + k, Math.sin(ph) * Math.exp(-tt * 13) * Math.min(1, tt / .002) * g, 0) }
  }
  function clave(b, t, g, pan) {
    tone(b, t, { f0: 2100, harm: [1, 0, .35], a: .001, dur: .002, r: .06, dec: 60, g: g, pan: pan });
    noise(b, t, .012, { lp: .6, hp: .9, dec: 300, g: g * .5, pan: pan }, Math.round(t * 1000));
  }
  function beep(b, t, m, g, pan) { tone(b, t, { f0: mtof(m), harm: [1, 0, .3, 0, .12], a: .003, dur: .07, r: .03, g: g, pan: pan }) }
  function ep(b, t, m, durS, g, pan) { tone(b, t, { f0: mtof(m), harm: [1, .25, .06], a: .004, dur: durS, r: .18, dec: 1.4, trem: .18, g: g, pan: pan }) }
  function bell(b, t, m, g, pan) { tone(b, t, { f0: mtof(m), harm: [1, 0, .25, 0, 0, .08], a: .002, dur: .02, r: .9, dec: 3.5, g: g, pan: pan }) }
  function bass(b, t, m, durS, g) { tone(b, t, { f0: mtof(m), harm: [1, 0, .12, 0, .04], a: .006, dur: durS, r: .06, dec: 1.6, g: g }) }
  function lead(b, t, m, durS, prevM, g) {
    tone(b, t, { f0: mtof(prevM == null ? m : prevM), f1: mtof(m), glide: prevM == null ? 0 : .09, vib: 5.6, vibD: 28, vibDelay: .12,
      harm: [1, .08, .03], a: .04, dur: durS, r: .14, g: g, pan: .15 });
  }
  // ピンポンの山びこ (左右に跳ねる)。帰りに少しこもらせる。passes 回まわして最後の 1 周を使うと輪になる
  function echo(b, from, to, wet, ring) {
    var SR = b.SR, D = Math.round(BEAT * .75 * SR), fb = .34, i0 = Math.round(from * SR), i1 = Math.round(to * SR), n = i1 - i0;
    var passes = ring ? 4 : 1, dL = new Float32Array(D), dR = new Float32Array(D), lpL = 0, lpR = 0, p = 0;
    var oL = new Float32Array(n), oR = new Float32Array(n);
    for (var q = 0; q < passes; q++) for (var k = 0; k < n; k++) {
      var yL = dL[p], yR = dR[p];
      lpL += .45 * (yL - lpL); lpR += .45 * (yR - lpR);
      dL[p] = b.R[i0 + k] * .5 + lpR * fb; dR[p] = b.L[i0 + k] * .5 + lpL * fb; // 左右を入れ替えて返す
      p = (p + 1) % D;
      if (q === passes - 1) { oL[k] = yL * wet; oR[k] = yR * wet }
    }
    for (var k2 = 0; k2 < n; k2++) { b.L[i0 + k2] += oL[k2]; b.R[i0 + k2] += oR[k2] }
  }
  function norm(b, peak) {
    var m = 0; for (var i = 0; i < b.n; i++) m = Math.max(m, Math.abs(b.L[i]), Math.abs(b.R[i]));
    var k = peak / (m || 1); for (var j = 0; j < b.n; j++) { b.L[j] *= k; b.R[j] *= k }
  }
  T.render = function (SR) {
    // ---- 前兆 (6 秒 + 余韻) ----
    var o = Buf(SR, T.OMEN + T.OMEN_TAIL);
    tone(o, 0, { f0: mtof(36), harm: [1, .3, .1], a: 4.5, dur: 6.2, r: 1.0, g: .13, pan: -.1 });
    tone(o, 0, { f0: mtof(43) * 1.003, harm: [1, .2], a: 5.0, dur: 6.2, r: 1.0, g: .09, pan: .1 });
    tone(o, .8, { f0: 300, f1: 760, glide: 5.0, vib: 4.2, vibD: 45, vibDelay: .3, harm: [1, .06], a: 1.2, dur: 4.6, r: .9, g: .10, pan: .35 });
    T.PINGS.forEach(function (p, k) { var g = .10 + .045 * k; beep(o, p, 88, g, .4); beep(o, p + .12, 81, g * .9, .4); if (k === 4) beep(o, p + .24, 86, g, .4) });
    noise(o, 4.0, 2.4, { lp: .5, hp: .97, g: .10, shape: function (u) { return u < .83 ? u / .83 : Math.max(0, 1 - (u - .83) / .17) } }, 268);
    echo(o, 0, T.OMEN + T.OMEN_TAIL, .28, false);
    var nO = o.n, fo = Math.round(.3 * SR); for (var i = 0; i < fo; i++) { var w = i / fo; o.L[nO - 1 - i] *= w; o.R[nO - 1 - i] *= w }
    norm(o, .5);
    // ---- 本編: 来た 1 小節 (輪にしない) + ループ 4 小節 (輪) ----
    var m = Buf(SR, T.MAIN, T.INTRO);
    var it = Buf(SR, T.INTRO);   // 来たの部分は別の箱で作り、山びこを 2.2 秒から消してからのせる (ループの頭に余韻を持ちこまない)
    tone(it, 0, { f0: 1400, f1: mtof(79), glide: 1.0, vib: 9, vibD: 60, harm: [1, .08], a: .05, dur: .95, r: .08, g: .22, pan: .3 });
    noise(it, 0, 1.05, { lp: .25, g: .16, shape: function (u) { return Math.pow(u, 2) * (u < .95 ? 1 : (1 - u) / .05) } }, 1);
    kick(it, T.STOP, .55);
    [48, 52, 55, 59, 62].forEach(function (n, k) { ep(it, T.STOP, n, .5, .09, (k - 2) * .15) });
    beep(it, T.STOP + .25, 88, .16, .3); beep(it, T.STOP + .40, 81, .15, .3);
    T.SHIMMER.forEach(function (n, k) { bell(it, T.BEAM + .1 * k, n, .10, -.4 + .16 * k) });
    bass(it, T.at(0, 3), 43, .3, .30); bass(it, T.at(0, 3.5), 47, .25, .30);
    clave(it, T.at(0, 3), .10, -.3); clave(it, T.at(0, 3.5), .10, -.3);
    echo(it, 0, T.INTRO, .24, false);
    var a0 = Math.round(2.2 * SR), a1 = it.n;
    for (var j = 0; j < it.n; j++) { var wv = j < a0 ? 1 : 1 - (j - a0) / (a1 - a0); m.L[j] += it.L[j] * wv; m.R[j] += it.R[j] * wv }
    var lp = Buf(SR, T.MAIN, T.INTRO), L0 = T.INTRO;
    T.CHORDS.forEach(function (c) {
      var t = L0 + T.at(c[0], c[1]);
      bass(lp, t, c[3], BEAT * .9, .22); bass(lp, t + BEAT * 1.5, c[4] - 12, BEAT * .6, .18);
      if (c[2] === 4) { bass(lp, t + BEAT * 2, c[3], BEAT * .9, .21); bass(lp, t + BEAT * 3.5, c[4] - 12, BEAT * .4, .17) }
      var hits = c[2] === 4 ? [[0, .7], [1.5, 1.2], [3, .6]] : [[0, .7], [1, .8]];
      hits.forEach(function (h) { c[5].forEach(function (n, k) { ep(lp, t + h[0] * BEAT, n, h[1] * BEAT, .065, (k - 1.5) * .18) }) });
      
    });
    for (var bar = 0; bar < 4; bar++) {
      kick(lp, L0 + T.at(bar, 0), .24); kick(lp, L0 + T.at(bar, 2), .16);
      for (var e8 = 0; e8 < 8; e8++) noise(lp, L0 + T.at(bar, e8 * .5), .09, { lp: .9, hp: .92, dec: 45, g: e8 % 2 ? .07 : .045, pan: .45 }, 100 + bar * 8 + e8);
    }
    T.CLAVE.forEach(function (c) { clave(lp, L0 + T.at(c[0], c[1]), .12, -.35) });
    var prev = null;
    T.LEAD.forEach(function (n, k) { var gap = k > 0 && T.at(n[0], n[1]) - (T.at(T.LEAD[k - 1][0], T.LEAD[k - 1][1]) + T.LEAD[k - 1][3] * BEAT) > .01; lead(lp, L0 + T.at(n[0], n[1]), n[2], n[3] * BEAT * .92, gap ? null : prev, .16); prev = n[2] });
    T.BEEPS.forEach(function (bp) { beep(lp, L0 + T.at(bp[0], bp[1]), bp[2], .13, .35) });
    echo(lp, T.INTRO, T.MAIN, .26, true);
    for (var q = Math.round(T.INTRO * SR); q < m.n; q++) { m.L[q] += lp.L[q]; m.R[q] += lp.R[q] }
    // 来たの終わり 0.3 秒に、ループの終わりの余韻 (輪で頭に回ってくる分の手前) を少しずつ重ねる。2.5 秒の境目で段差が出ないように
    var pr = Math.round(.3 * SR), iE = Math.round(T.INTRO * SR);
    for (var z = 1; z <= pr; z++) { var wz = 1 - (z - 1) / pr; m.L[iE - z] += lp.L[m.n - z] * wz; m.R[iE - z] += lp.R[m.n - z] * wz }
    norm(m, .78);
    return { omen: o, main: m };
  };
  return T;
})();
// ==== TRADEUFO_END ====

function wav(file, b) {
  const n = b.n, buf = Buffer.alloc(44 + n * 4);
  buf.write('RIFF', 0); buf.writeUInt32LE(36 + n * 4, 4); buf.write('WAVEfmt ', 8); buf.writeUInt32LE(16, 16); buf.writeUInt16LE(1, 20); buf.writeUInt16LE(2, 22);
  buf.writeUInt32LE(b.SR, 24); buf.writeUInt32LE(b.SR * 4, 28); buf.writeUInt16LE(4, 32); buf.writeUInt16LE(16, 34); buf.write('data', 36); buf.writeUInt32LE(n * 4, 40);
  for (let i = 0; i < n; i++) {
    buf.writeInt16LE(Math.max(-32767, Math.min(32767, Math.round(b.L[i] * 32767))), 44 + i * 4);
    buf.writeInt16LE(Math.max(-32767, Math.min(32767, Math.round(b.R[i] * 32767))), 46 + i * 4);
  }
  fs.writeFileSync(file, buf);
}

function check(r) {
  const SR = r.main.SR, m = r.main, o = r.omen, i0 = Math.round(TU.INTRO * SR);
  const peak = b => { let p = 0; for (let i = 0; i < b.n; i++) p = Math.max(p, Math.abs(b.L[i]), Math.abs(b.R[i])); return p };
  // 継ぎ目: ループの最後のサンプルと頭のサンプルの差 (となりあうサンプルの差の、ふだんの大きさと比べる)
  let typ = 0; for (let i = i0 + 1; i < m.n; i++) typ = Math.max(typ, Math.abs(m.L[i] - m.L[i - 1]));
  const seam = Math.abs(m.L[i0] - m.L[m.n - 1]);
  // 来たとループの境目 (2.5 秒) の段差
  const join = Math.abs(m.L[i0] - m.L[i0 - 1]);
  console.log(JSON.stringify({ omenSec: o.n / SR, mainSec: m.n / SR, loop: [TU.INTRO, TU.MAIN], peakOmen: +peak(o).toFixed(3), peakMain: +peak(m).toFixed(3),
    seamStep: +seam.toFixed(4), introJoinStep: +join.toFixed(4), maxStepInLoop: +typ.toFixed(4),
    omenStartEnd: [+Math.abs(o.L[0]).toFixed(4), +Math.abs(o.L[o.n - 1]).toFixed(4)] }));
}

function checkMock() {
  const me = fs.readFileSync(__filename, 'utf8'), mock = fs.readFileSync(path.join(__dirname, '../design-mock-event-fx/index.html'), 'utf8');
  const cut = s => { const a = s.indexOf('// ==== TRADEUFO_BEGIN ===='), b = s.indexOf('// ==== TRADEUFO_END ===='); return a < 0 || b < 0 ? null : s.slice(a, b) };
  const A = cut(me), B = cut(mock);
  console.log(B == null ? 'mock: 区間が見つからない' : A === B ? 'mock: 同じ' : 'mock: ちがう');
  return A === B;
}

if (require.main === module) {
  const args = process.argv.slice(2);
  if (args.includes('--check-mock')) process.exit(checkMock() ? 0 : 1);
  const t = Date.now(), r = TU.render(44100);
  wav(path.join(__dirname, 'tradeufo_omen.wav'), r.omen);
  wav(path.join(__dirname, 'tradeufo_main.wav'), r.main);
  console.log('wrote wav in', Date.now() - t, 'ms');
  if (args.includes('--check')) check(r);
}
module.exports = TU;
