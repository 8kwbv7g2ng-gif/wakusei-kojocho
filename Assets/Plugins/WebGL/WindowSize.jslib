// ブラウザのウィンドウの大きさ (CSS ピクセル)。縦画面の「横画面専用」表示の判定に使う (GameUI.Portrait.cs)。
// PC の Default テンプレートはキャンバスを 960x600 に固定するので、Screen.width / height ではウィンドウを縦長にしても分からない。
// index.html (配信側) には手を入れず、ゲームの中から直接読む
mergeInto(LibraryManager.library, {
  WakuseiWindowWidth: function () {
    return (window.innerWidth || document.documentElement.clientWidth || 0) | 0;
  },
  WakuseiWindowHeight: function () {
    return (window.innerHeight || document.documentElement.clientHeight || 0) | 0;
  }
});
