// 画面の確かめ用の窓口 (UI 修正 第3弾)。URL に touchprobe=1 を付けて開いたときだけ GameUI.Probe.cs が呼ぶ。
// - WakuseiProbePublish: ゲーム側の状態 (マスの画面上の位置・一番上で当たる部品・最後にタップされたマス) を window.__wkProbe に置く
// - WakuseiProbeTakeCommand: 確かめる側 (CI の Playwright) が window.__wkProbeCmd に置いた命令を1つ受け取って消す
// 普段の遊びでは呼ばれない (何もしない)。
mergeInto(LibraryManager.library, {
  WakuseiProbePublish: function (ptr) {
    try {
      var o = JSON.parse(UTF8ToString(ptr));
      window.__wkProbe = o;
      if (o.cells) window.__wkProbeFull = o; // 重い中身 (マス・ボタン・文字) は命令 publish の1フレームだけ来るので取っておく
    } catch (e) {
      window.__wkProbeError = String(e);
    }
  },
  WakuseiProbeTakeCommand: function () {
    var c = window.__wkProbeCmd;
    if (!c) return 0;
    window.__wkProbeCmd = null;
    var n = lengthBytesUTF8(c) + 1;
    var b = _malloc(n);
    stringToUTF8(c, b, n);
    return b;
  }
});
