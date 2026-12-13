// ブラウザのウィンドウとキャンバスの大きさ (CSS ピクセル)。index.html (配信側) には手を入れず、ゲームの中から直接読む
// - 縦画面の「横画面専用」表示の判定と、その表示を見えている範囲に収める大きさの計算に使う (GameUI.Portrait.cs)。
//   PC の Default テンプレートはキャンバスを 960x600 に固定するので、Screen.width / height ではウィンドウを縦長にしても分からない
// - スマホで起動した直後に、ページがずれたまま (スクロール・visualViewport のずれ) にならないよう戻す (WakuseiViewportInit)
// - ホーム画面から開いたとき (アドレスバーの無い全画面) は、ゲームの入れ物を「画面に固定 (fixed)」から「ページの左上に置く (absolute)」に
//   置き直し、大きさが変わるたびに置き直す (WakuseiViewportInit の pin)
// - URL に sizelog=1 を付けたときの、大きさとタッチの位置の記録 (WakuseiViewportInfo)
mergeInto(LibraryManager.library, {
  // 設定「アプリを裏にしたら音を止める」: on=1 なら、ページが隠れている間 (ほかのアプリ・タブ) は音の出口 (WebAudio) を止める
  WakuseiSetPageMute: function (on) {
    try {
      window.__wkBgMute = !!on;
      if (window.__wkBgMuteHooked) return;
      window.__wkBgMuteHooked = true;
      document.addEventListener('visibilitychange', function () {
        try {
          var ctx = (typeof WEBAudio !== 'undefined' && WEBAudio) ? WEBAudio.audioContext : null;
          if (!ctx) return;
          if (document.hidden && window.__wkBgMute) ctx.suspend();
          else if (!document.hidden && ctx.state === 'suspended') ctx.resume();
        } catch (e) { }
      });
    } catch (e) { }
  },
  // 設定「振動」: ms ミリ秒だけ震わせる (対応していない端末・ブラウザでは何もしない)
  WakuseiVibrate: function (ms) {
    try { if (ms > 0 && navigator.vibrate) navigator.vibrate(ms | 0); } catch (e) { }
  },
  // 端末の「視差効果を減らす」(prefers-reduced-motion) が有効なら 1 (設定の「演出の動き」の初期値。Issue #60)
  WakuseiPrefersReducedMotion: function () {
    try { return (window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches) ? 1 : 0; } catch (e) { return 0; }
  },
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

  // 画面の端の、ノッチやホームバーで隠れる幅 (CSS px)。side: 0=左 1=上 2=右 3=下 (Issue #71)。
  // ページを画面の端まで広げているとき (viewport-fit=cover) だけ 0 でなくなる。
  // URL に safetest=左,上,右,下 があれば、確かめ (UI プローブ) のためにその値を返す
  WakuseiSafeInset: function (side) {
    try {
      var m = /[?&]safetest=([0-9.]+),([0-9.]+),([0-9.]+),([0-9.]+)/.exec(location.search || '');
      if (m) return parseFloat(m[side + 1]) || 0;
      var d = window.__wkSafeProbe;
      if (!d) {
        d = document.createElement('div');
        d.style.cssText = 'position:fixed;left:0;top:0;width:0;height:0;visibility:hidden;pointer-events:none;'
          + 'padding-left:env(safe-area-inset-left);padding-top:env(safe-area-inset-top);'
          + 'padding-right:env(safe-area-inset-right);padding-bottom:env(safe-area-inset-bottom);';
        document.body.appendChild(d);
        window.__wkSafeProbe = d;
      }
      var cs = window.getComputedStyle(d);
      var v = [cs.paddingLeft, cs.paddingTop, cs.paddingRight, cs.paddingBottom][side];
      return parseFloat(v) || 0;
    } catch (e) { return 0; }
  },

  // 起動時に 1 回だけ呼ぶ。settle はスマホ (モバイルのブラウザ) のときだけ 1、log は URL に sizelog=1 があるときだけ 1。
  // スマホのページはキャンバス 1 枚で、本来スクロールしない。それでも iOS の Safari では、起動直後のバーの出入りや回転・キーボードのあとに
  // ページがずれたまま (scrollY や visualViewport.offsetTop が 0 でない) になり、見えている絵と指の位置が食い違うことがある。
  // そうなっていたら (0, 0) に戻す。文字の入力中 (キーボードを出している間) と、ページを拡大している間は動かさない
  WakuseiViewportInit: function (doSettle, log) {
    if (window.__wkVp) return;
    var vp = { log: !!log, start: performance.now(), resets: 0, pins: 0, touch: null };
    window.__wkVp = vp;
    var typing = function () {
      var a = document.activeElement;
      return !!a && (a.tagName === 'INPUT' || a.tagName === 'TEXTAREA' || a.isContentEditable);
    };
    // ホーム画面から開いたか (iOS の navigator.standalone、ほかのブラウザの display-mode)。
    // URL に standalonetest=1 があれば、確かめ (UI プローブ) のためにホーム画面から開いたものとして扱う
    var mm = function (q) { return !!(window.matchMedia && window.matchMedia(q).matches); };
    vp.standalone = navigator.standalone === true || mm('(display-mode: standalone)') || mm('(display-mode: fullscreen)')
      || /[?&]standalonetest=1(&|#|$)/.test(location.search || '');
    // iOS では、ホーム画面から開いたページ (全画面) で回転などのあとに、「画面に固定 (position: fixed)」の要素の位置が古いまま残り、
    // getBoundingClientRect が実際に描かれている位置と食い違う (WebKit の不具合 179526)。Unity は指の位置からキャンバスの
    // getBoundingClientRect を引いてゲーム内の位置にするので、その食い違いがそのままタップのずれになる (指より上が押される)。
    // そこで、ホーム画面から開いたときだけ、ゲームの入れ物 (#unity-container、スマホ用テンプレートでは fixed で全面) を
    // ページの左上に absolute で置き、ウィンドウの大きさ (px) をそのまま幅・高さにする。大きさが変わるたびに置き直す。
    // Safari で直接開いたときは何もしない (そちらは正しく動いている)。文字の入力中 (キーボードを出している間) も動かさない
    var pin = function () {
      if (!vp.standalone || typing()) return;
      var c = document.getElementById('unity-container');
      if (!c || String(c.className).indexOf('unity-mobile') < 0) return; // PC 用の置き方 (真ん中に固定の大きさ) には触らない
      var w = Math.round(window.innerWidth || document.documentElement.clientWidth || 0);
      var h = Math.round(window.innerHeight || document.documentElement.clientHeight || 0);
      if (w <= 0 || h <= 0) return;
      var s = c.style;
      var size = w + 'px', height = h + 'px';
      if (s.position === 'absolute' && s.width === size && s.height === height) return;
      s.position = 'absolute';
      s.left = '0px';
      s.top = '0px';
      s.width = size;
      s.height = height;
      document.documentElement.style.overflow = 'hidden';
      document.body.style.overflow = 'hidden';
      document.body.style.height = height;
      void c.offsetHeight; // 置き直しをすぐに反映させる
      vp.pins++;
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
    vp.pin = pin;
    var both = function () { pin(); settle(); };
    // 大きさが変わった直後と、少し落ち着いたあとにも見る (回転やバーの出入りは数百ミリ秒かけて動く)
    var soon = function () {
      both();
      setTimeout(both, 150);
      setTimeout(both, 500);
      setTimeout(both, 1000);
    };
    window.addEventListener('resize', soon);
    window.addEventListener('orientationchange', soon);
    window.addEventListener('focusout', soon); // キーボードを閉じたあと
    if (window.visualViewport) {
      window.visualViewport.addEventListener('resize', soon);
      window.visualViewport.addEventListener('scroll', soon);
    }
    [0, 250, 750, 1500, 3000].forEach(function (t) { setTimeout(both, t); });
    // ホーム画面から開いたときは、大きさの知らせが来ないまま位置だけ変わることがあるので、ときどき見直す (変わっていなければ何もしない)
    if (vp.standalone) setInterval(both, 1000);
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
  // 18-20 最後のタッチ x,y,時刻ms (無ければ -1) /
  // 21 ホーム画面から開いたか (1/0) / 22 入れ物を置き直した回数 / 23-24 screen 幅,高さ / 25-28 セーフエリア 上,右,下,左 /
  // 29 入れ物 (#unity-container) の上端 / 30 入れ物の position が fixed か (1/0)
  WakuseiViewportInfo: function () {
    var vp = window.__wkVp || { start: 0, resets: 0, touch: null };
    var v = window.visualViewport;
    var c = Module['canvas'];
    var r = c ? c.getBoundingClientRect() : { left: 0, top: 0, width: 0, height: 0 };
    var t = vp.touch || [-1, -1, -1];
    // セーフエリア (切り欠きやホームバーの分) は CSS の env() でしか読めないので、見えない要素に当てて測る
    var sa = vp.safe;
    if (!sa) {
      sa = document.createElement('div');
      sa.style.cssText = 'position:absolute;left:-9999px;top:0;width:1px;height:1px;visibility:hidden;pointer-events:none;'
        + 'padding:env(safe-area-inset-top,0px) env(safe-area-inset-right,0px) env(safe-area-inset-bottom,0px) env(safe-area-inset-left,0px)';
      document.body.appendChild(sa);
      vp.safe = sa;
    }
    var cs = window.getComputedStyle(sa);
    var px = function (v) { var n = parseFloat(v); return isFinite(n) ? n : 0; };
    var box = document.getElementById('unity-container');
    var br = box ? box.getBoundingClientRect() : { top: 0 };
    var fixed = box && window.getComputedStyle(box).position === 'fixed' ? 1 : 0;
    var a = [
      performance.now() - vp.start,
      window.innerWidth, window.innerHeight,
      v ? v.width : -1, v ? v.height : -1, v ? v.scale : -1, v ? v.offsetLeft : 0, v ? v.offsetTop : 0,
      window.scrollX || window.pageXOffset || 0, window.scrollY || window.pageYOffset || 0,
      r.left, r.top, r.width, r.height,
      c ? c.width : 0, c ? c.height : 0,
      window.devicePixelRatio || 1,
      vp.resets,
      t[0], t[1], t[2],
      vp.standalone ? 1 : 0, vp.pins || 0,
      screen.width || 0, screen.height || 0,
      px(cs.paddingTop), px(cs.paddingRight), px(cs.paddingBottom), px(cs.paddingLeft),
      br.top, fixed
    ];
    var s = a.map(function (x) { return (Math.round(x * 100) / 100).toString(); }).join(',');
    var n = lengthBytesUTF8(s) + 1;
    var b = _malloc(n);
    stringToUTF8(s, b, n);
    return b;
  }
});
