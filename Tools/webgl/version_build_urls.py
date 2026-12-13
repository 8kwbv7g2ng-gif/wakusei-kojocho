"""
index.html の Build のファイル (loader / framework / data / wasm / symbols) の URL に、出したビルドの印 (?v=<commit>) を付ける。

iPhone の Safari が、途中で切れた framework.js や前のビルドのファイルを覚えたままだと
「Unable to parse Build/WebGL.framework.js!」で開けなくなる。ビルドごとに URL を変えて、前のビルドのファイルと混ざらないようにする。
読み込みに失敗したときは、URL を変えて 1 回だけ読み直す (同じビルドで 1 回まで。sessionStorage に覚える)。
productVersion もビルドの印にして、Unity が IndexedDB に覚えた前のビルドの .data を消すようにする (UnityCache の cleanUpCache)。

使い方: python3 Tools/webgl/version_build_urls.py public/index.html <印>
"""
import re
import sys
import pathlib

path, tag = pathlib.Path(sys.argv[1]), re.sub(r'[^0-9A-Za-z]', '', sys.argv[2])[:16]
if not tag:
    raise SystemExit('印が空')
s = path.read_text(encoding='utf-8')

anchor = 'var buildUrl = "Build";'
if s.count(anchor) != 1:
    raise SystemExit('index.html に ' + anchor + ' が 1 つだけ無い')

helper = anchor + '''
      // ビルドの印 (Tools/webgl/version_build_urls.py)。読み直したときは wkr も足して、覚えているファイルを使わない
      var wkBuild = "%s";
      var wkRetryMark = (/[?&]wkr=([0-9a-z]+)/.exec(location.search) || ["", ""])[1];
      var wkQ = "?v=" + wkBuild + (wkRetryMark ? "-" + wkRetryMark : "");
      // 読み込みに失敗したら (途中で切れた・前のビルドのファイルを覚えていた)、URL を変えて 1 回だけ読み直す
      var wkShowBanner = unityShowBanner;
      unityShowBanner = function (msg, type) {
        try {
          if (type == "error" && /Unable to (parse|load)/.test(String(msg))) {
            var key = "wkLoadRetry-" + wkBuild;
            if (!sessionStorage.getItem(key)) {
              sessionStorage.setItem(key, "1");
              var url = location.href.replace(/([?&])wkr=[^&#]*&?/, "$1").replace(/[?&]$/, "");
              var hash = "";
              var h = url.indexOf("#");
              if (h >= 0) { hash = url.slice(h); url = url.slice(0, h); }
              location.replace(url + (url.indexOf("?") >= 0 ? "&" : "?") + "wkr=" + Date.now().toString(36) + hash);
              return;
            }
          }
        } catch (e) { }
        wkShowBanner(msg, type);
      };''' % tag
s = s.replace(anchor, helper, 1)

n = 0
def add_q(m):
    global n
    n += 1
    return m.group(1) + ' + wkQ'
# buildUrl + "/WebGL.xxx" → buildUrl + "/WebGL.xxx" + wkQ (loader・framework・data・wasm・symbols)
s = re.sub(r'(buildUrl \+ "/[^"]+\.(?:loader\.js|framework\.js|data|wasm|symbols\.json)")', add_q, s)
if n < 4:
    raise SystemExit('Build の URL を %d 個しか直せなかった' % n)

pv = re.subn(r'productVersion: "([^"]*)"', lambda m: 'productVersion: "%s-%s"' % (m.group(1), tag), s)
s = pv[0]
if pv[1] != 1:
    raise SystemExit('productVersion が見つからない')

path.write_text(s, encoding='utf-8')
print('Build の URL %d 個に ?v=%s を付けた' % (n, tag))
