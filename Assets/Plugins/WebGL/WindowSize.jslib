// ブラウザのウィンドウとキャンバスの大きさ (CSS ピクセル)。index.html (配信側) には手を入れず、ゲームの中から直接読む
// - 縦画面の「横画面専用」表示の判定と、その表示を見えている範囲に収める大きさの計算に使う (GameUI.Portrait.cs)。
//   PC の Default テンプレートはキャンバスを 960x600 に固定するので、Screen.width / height ではウィンドウを縦長にしても分からない
// - スマホで起動した直後に、ページがずれたまま (スクロール・visualViewport のずれ) にならないよう戻す (WakuseiViewportInit)
// - URL に sizelog=1 を付けたときの、大きさとタッチの位置の記録 (WakuseiViewportInfo)
mergeInto(LibraryManager.library, {
  WakuseiWindowWidth: function () {
    return (window.innerWidth || document.documentElement.clientWidth || 0) | 0;
  },
  WakuseiWindowHeight: function () {
    return (window.innerHeight || document.documentElement.clientHeight || 0) | 0;
  },
  // キャンバスの見た目の大きさ (CSS px)。読めなければ 0
  WakuseiCanvasCssWidth: function () {
    var c = Module['canvas'];
    return c ? Math.round(c.getBoundingClientRect().width) | 0 : 0;
  },
  WakuseiCanvasCssHeight: function () {
    var c = Module['canvas'];
    return c ? Math.round(c.getBoundingClientRect().height) | 0 : 0;
  },

  // 起動時に 1 回だけ呼ぶ。settle はスマホ (モバイルのブラウザ) のときだけ 1、log は URL に sizelog=1 があるときだけ 1。
  // スマホのページはキャンバス 1 枚で、本来スクロールしない。それでも iOS の Safari では、起動直後のバーの出入りや回転・キーボードのあとに
  // ページがずれたまま (scrollY や visualViewport.offsetTop が 0 でない) になり、見えている絵と指の位置が食い違うことがある。
  // そうなっていたら (0, 0) に戻す。文字の入力中 (キーボードを出している間) と、ページを拡大している間は動かさない
  WakuseiViewportInit: function (doSettle, log) {
    if (window.__wkVp) return;
    var vp = { log: !!log, start: performance.now(), resets: 0, touch: null };
    window.__wkVp = vp;
    var typing = function () {
      var a = document.activeElement;
      return !!a && (a.tagName === 'INPUT' || a.tagName === 'TEXTAREA' || a.isContentEditable);
    };
    var settle = function () {
      if (!doSettle || typing()) return;
      var v = window.visualViewport;
      if (v && Math.abs(v.scale - 1) > 0.01) return;
      var sx = window.scrollX || window.pageXOffset || 0, sy = window.scrollY || window.pageYOffset || 0;
      var ox = v ? v.offsetLeft : 0, oy = v ? v.offsetTop : 0;
      if (Math.abs(sx) + Math.abs(sy) + Math.abs(ox) + Math.abs(oy) < 0.5) return;
      window.scrollTo(0, 0);
      vp.resets++;
    };
    vp.settle = settle;
    // 大きさが変わった直後と、少し落ち着いたあとにも見る (回転やバーの出入りは数百ミリ秒かけて動く)
    var soon = function () {
      settle();
      setTimeout(settle, 150);
      setTimeout(settle, 500);
    };
    window.addEventListener('resize', soon);
    window.addEventListener('orientationchange', soon);
    window.addEventListener('focusout', soon); // キーボードを閉じたあと
    if (window.visualViewport) {
      window.visualViewport.addEventListener('resize', soon);
      window.visualViewport.addEventListener('scroll', soon);
    }
    [0, 250, 750, 1500, 3000].forEach(function (t) { setTimeout(settle, t); });
    if (vp.log) {
      var note = function (x, y) { vp.touch = [x, y, performance.now() - vp.start]; };
      window.addEventListener('touchstart', function (e) {
        var t = e.touches && e.touches[0];
        if (t) note(t.clientX, t.clientY);
      }, { passive: true, capture: true });
      window.addEventListener('mousedown', function (e) { note(e.clientX, e.clientY); }, { passive: true, capture: true });
    }
  },

  // sizelog=1 のときの記録用。カンマ区切りの数値:
  // 0 経過ms / 1-2 窓 幅,高さ / 3-7 visualViewport 幅,高さ,拡大,ずれx,ずれy / 8-9 スクロール x,y /
  // 10-13 キャンバス (CSS) 左,上,幅,高さ / 14-15 キャンバス (実ピクセル) 幅,高さ / 16 devicePixelRatio / 17 戻した回数 /
  // 18-20 最後のタッチ x,y,時刻ms (無ければ -1)
  WakuseiViewportInfo: function () {
    var vp = window.__wkVp || { start: 0, resets: 0, touch: null };
    var v = window.visualViewport;
    var c = Module['canvas'];
    var r = c ? c.getBoundingClientRect() : { left: 0, top: 0, width: 0, height: 0 };
    var t = vp.touch || [-1, -1, -1];
    var a = [
      performance.now() - vp.start,
      window.innerWidth, window.innerHeight,
      v ? v.width : -1, v ? v.height : -1, v ? v.scale : -1, v ? v.offsetLeft : 0, v ? v.offsetTop : 0,
      window.scrollX || window.pageXOffset || 0, window.scrollY || window.pageYOffset || 0,
      r.left, r.top, r.width, r.height,
      c ? c.width : 0, c ? c.height : 0,
      window.devicePixelRatio || 1,
      vp.resets,
      t[0], t[1], t[2]
    ];
    var s = a.map(function (x) { return (Math.round(x * 100) / 100).toString(); }).join(',');
    var n = lengthBytesUTF8(s) + 1;
    var b = _malloc(n);
    stringToUTF8(s, b, n);
    return b;
  }
});
