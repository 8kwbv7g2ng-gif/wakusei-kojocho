// 保存のファイル (Application.persistentDataPath = IndexedDB の上の仮のファイル) を、すぐに IndexedDB へ書き出す。
// Unity 任せだと、書いてからページを閉じる・開き直すまでの間に IndexedDB へ届かないことがある
// (Issue #77 のプローブ: 開拓ツリーを買った後の保存が、開き直すと脱出直後の中身に戻っていた)。
// 書き出し中に次の依頼が来たら、終わってからもう1回だけ書き出す (重ねて走らせない)。
mergeInto(LibraryManager.library, {
  WakuseiSyncFiles: function () {
    if (typeof FS === 'undefined' || !FS.syncfs) return;
    if (Module.wkSyncBusy) { Module.wkSyncAgain = true; return; }
    Module.wkSyncBusy = true;
    var run = function () {
      Module.wkSyncAgain = false;
      FS.syncfs(false, function (err) {
        if (err) console.warn('WakuseiSyncFiles', err);
        if (Module.wkSyncAgain) run();
        else Module.wkSyncBusy = false;
      });
    };
    run();
  }
});
