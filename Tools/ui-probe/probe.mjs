// WebGL ビルドを実際に動かして、画面とタッチを確かめる (UI 修正 第3弾)。
// build-webgl.yml のビルドだけの手動実行 (deploy を外したとき) で、public/ を手元のサーバーで配って動かす。
//
// 確かめること (端末・縦横比ごと):
//  1. タッチ: 見えているマスの真ん中と端をタップして、そのマスが反応するか (ズーム 最小・既定・最大、採掘場と精錬)
//     - マスの真ん中で一番上に当たる部品も数える (パネルの下に透けて見えるマスは押せない = 押すと別の部品が反応する)
//     - ピンチ (2本指) のあとに、指を置いていたマスが勝手にタップされないか
//  2. 大きさ: ボタンの当たり判定・文字の大きさ (CSS px)、画面からのはみ出し・ボタンの重なり・文字のはみ出し
//  3. 「はじめから」で惑星の名前を聞くか (初期値が既定の名前か)
//  4. スクリーンショット (jpeg を base64 でログに出す。成果物にも残す)
//  5. 縦画面 (portrait): 「横画面専用」の表示が出て、アイコン・見出し・本文が画面 (見えている範囲) に収まり、文字がはみ出さないか。
//     横に戻すと消え、縦にするとまた出るか (iPhone の実機フィードバック: 縦画面で見出しと本文が左右に見切れていた)
//  6. 起動直後のタップ (early): 起動した直後・縦から横へ回した直後・ブラウザのバーの出入りの直後に押して、
//     Unity が受けた位置と押した位置のずれ (CSS px) を見る (iPhone の実機フィードバック: 開いた直後だけタップがずれる)
//
// ゲーム側の窓口は Assets/Scripts/Unity/GameUI.Probe.cs (URL に touchprobe=1 のときだけ動く)。
//
// 速さ (2026-12-10): CI のソフト描画では 1 フレームが画面の実ピクセル数に比例して重く (19.5:9 の 3 倍で約 1 秒)、
// 6 端末を 1 本で回すと 40 分を超えた。build-webgl.yml は端末と確かめる部分ごとにジョブを分けて並べて走らせ、
// 最後に `node probe.mjs report <dir>` で結果をまとめる。待ちは決まった秒数でなく、ゲームのフレームで数える。
//  - PROBE_VIEWS   回す端末 (名前をカンマ区切り。無ければ全部)
//  - PROBE_PARTS   確かめる部分: screens (画面写真・大きさ・ツリー) / touch (マスのタップ) / pinch (2本指) /
//                  portrait (縦画面の表示) / early (起動直後のタップ) /
//                  core2 (新核の縦切り ?core=2 の画面写真・大きさ・ボタンのタップ。core2-flow / core2-main で半分ずつ。core2-sp は特殊イベント、core2-op はオープニングムービー、core2-esc は脱出の写真)。既定は core2 以外の全部
//  - PROBE_LABELS  touch で回すズーム (例 Mining-min,Smelting-max。無ければ 5 つ全部)
//  - PROBE_DEADLINE_SEC  この秒数を過ぎたら残りを飛ばして、そこまでの結果を書く (0 なら無し)
//  - PROBE_JOB     ジョブの名前 (結果と所要時間の表に出す)。付けると Summary にはまとめ役のジョブだけが書く
import fs from 'node:fs';
import path from 'node:path';

const BASE = process.env.PROBE_URL || 'http://127.0.0.1:8080/index.html';
const OUT = process.env.PROBE_OUT || 'probe-out';
const SUMMARY = process.env.GITHUB_STEP_SUMMARY;
const PRINT_SHOTS = process.env.PROBE_PRINT_SHOTS !== '0';
fs.mkdirSync(OUT, { recursive: true });

const IPHONE_UA = 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1';
const ANDROID_UA = 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Mobile Safari/537.36';
const IPAD_UA = 'Mozilla/5.0 (iPad; CPU OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1';

const VIEWS = [
  { name: 'pc-1280x800', width: 1280, height: 800, dpr: 1, touch: false },
  { name: 'phone-19.5x9-844x390@3', width: 844, height: 390, dpr: 3, touch: true, ua: IPHONE_UA },
  { name: 'phone-21x9-960x411@2', width: 960, height: 411, dpr: 2, touch: true, ua: ANDROID_UA },
  // 比べる用: スマホの UI の倍率 (GameUI.UiScale) を 1 に戻した 21:9
  { name: 'phone-21x9-960x411@2-scale1', width: 960, height: 411, dpr: 2, touch: true, ua: ANDROID_UA, query: '&uiscale=1' },
  { name: 'phone-16x9-732x412@2', width: 732, height: 412, dpr: 2, touch: true, ua: ANDROID_UA },
  { name: 'tablet-1180x820@2', width: 1180, height: 820, dpr: 2, touch: true, ua: IPAD_UA },
];
const only = process.env.PROBE_VIEWS ? process.env.PROBE_VIEWS.split(',') : null;
const PARTS = new Set((process.env.PROBE_PARTS || 'screens,touch,pinch,portrait,early').split(',').map((x) => x.trim()).filter(Boolean));
const TOUCH_LABELS = [['Mining', 'min'], ['Mining', 'default'], ['Mining', 'max'], ['Smelting', 'min'], ['Smelting', 'max']];
const onlyLabels = process.env.PROBE_LABELS ? process.env.PROBE_LABELS.split(',').map((x) => x.trim()).filter(Boolean) : null;
const JOB = process.env.PROBE_JOB || '';
const T_START = Date.now();
const DEADLINE = Number(process.env.PROBE_DEADLINE_SEC || 0) > 0 ? T_START + Number(process.env.PROBE_DEADLINE_SEC) * 1000 : 0;
const JOB_START = Number(process.env.PROBE_JOB_START || 0) * 1000; // ジョブの始まり (準備にかかった時間を出すため)

const results = [];
const log = (...a) => console.log(...a);
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

async function probeState(page) {
  return page.evaluate(() => window.__wkProbe || null);
}

/** 命令を置いて、ゲームが受け取って数フレーム進むまで待つ。 */
async function cmd(page, c, frames = 3) {
  const s0 = (await probeState(page))?.seq ?? 0;
  await page.evaluate((x) => { window.__wkProbeCmd = x; window.__wkProbeFull = null; }, c);
  await page.waitForFunction((n) => window.__wkProbe && window.__wkProbe.seq >= n && !window.__wkProbeCmd, s0 + frames, { timeout: 60000, polling: 50 });
}

async function full(page, prefix = '') {
  await cmd(page, prefix + 'publish', 2);
  await page.waitForFunction(() => !!window.__wkProbeFull, null, { timeout: 30000, polling: 50 });
  return page.evaluate(() => window.__wkProbeFull);
}

async function canvasRect(page) {
  return page.evaluate(() => {
    const c = document.querySelector('#unity-canvas') || document.querySelector('canvas');
    const r = c.getBoundingClientRect();
    return { left: r.left, top: r.top, width: r.width, height: r.height };
  });
}

/** Unity の画面 px (左下が原点) → ページの CSS px。 */
function toCss(rect, screen, x, y) {
  return { x: rect.left + (x * rect.width) / screen[0], y: rect.top + ((screen[1] - y) * rect.height) / screen[1] };
}
const cssW = (rect, screen, w) => (w * rect.width) / screen[0];
const cssH = (rect, screen, h) => (h * rect.height) / screen[1];

async function shot(page, view, label) {
  const file = path.join(OUT, `${view.name}--${label}.jpg`);
  const buf = await page.screenshot({ type: 'jpeg', quality: 55, scale: 'css' });
  fs.writeFileSync(file, buf);
  if (PRINT_SHOTS) {
    const b64 = buf.toString('base64');
    log(`::group::SHOT ${view.name}--${label} (${buf.length} bytes)`);
    log(`SHOT-BEGIN ${view.name}--${label}`);
    for (let i = 0; i < b64.length; i += 8000) log('SHOT ' + b64.slice(i, i + 8000));
    log(`SHOT-END ${view.name}--${label}`);
    log('::endgroup::');
  }
}

const cdpSessions = new WeakMap();
async function cdpFor(page) {
  if (!cdpSessions.has(page)) cdpSessions.set(page, await page.context().newCDPSession(page));
  return cdpSessions.get(page);
}

/**
 * 1回タップする。押してから離すまで、ゲームのフレームが 2 つ進むのを待つ (実機の指は数フレーム触れている)。
 * CI のソフト描画では 1 フレームが 0.2〜1.5 秒かかり、押す・離すが同じフレームに入るとタップが落ちるため。
 */
async function tap(page, view, p) {
  const f0 = (await probeState(page)).frame;
  const twoFrames = () => page.waitForFunction((n) => window.__wkProbe && window.__wkProbe.frame >= n + 2, f0, { timeout: 8000, polling: 20 }).catch(() => {});
  if (view.touch) {
    const cdp = await cdpFor(page);
    const pt = { x: p.x, y: p.y, id: 1, radiusX: 4, radiusY: 4, force: 1 };
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [pt] });
    await twoFrames();
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  } else {
    await page.mouse.move(p.x, p.y);
    await page.mouse.down();
    await twoFrames();
    await page.mouse.up();
  }
}

/**
 * 1回タップして、ゲームが受けたタップ (無ければ cell: null) と、ゲームが見た指の位置・ステージを返す。
 * 反応が無いことは、離してからゲームのフレームが 4 つ進んでも数が増えないことで決める
 * (以前は 4 秒待っていた。PC では 15 フレーム近く待つことになり、反応の無いはずのタップのたびに無駄に待っていた)。
 */
async function tapAndRead(page, view, p) {
  const before = await probeState(page);
  await tap(page, view, p);
  const released = (await probeState(page)).frame;
  await page.waitForFunction((a) => window.__wkProbe && (window.__wkProbe.taps > a[0] || window.__wkProbe.frame >= a[1] + 4),
    [before.taps, released], { timeout: 15000, polling: 30 }).catch(() => {});
  const after = await probeState(page);
  if (!(after.taps > before.taps)) {
    return { cell: null, stage: after.stage, switches: after.stageSwitches - before.stageSwitches, lastSwitch: after.lastSwitch, dt: after.dt, cols: after.cols };
  }
  return { cell: after.lastTap, pointer: after.lastPointer, tapStage: after.lastTapStage, stage: after.stage,
    switches: after.stageSwitches - before.stageSwitches, lastSwitch: after.lastSwitch, dt: after.dt };
}

function inside(r, x, y) {
  return x >= r[0] && x <= r[2] && y >= r[1] && y <= r[3];
}

/** 画面の状態 (ボタン・文字) の大きさを調べる。 */
function measureLayout(f, rect) {
  const sc = f.screen;
  const buttons = f.buttons.map((b) => ({
    n: b.n.replace(/\n/g, ' ').slice(0, 24),
    w: cssW(rect, sc, b.r[2] - b.r[0]),
    h: cssH(rect, sc, b.r[3] - b.r[1]),
    off: b.r[0] < -1 || b.r[1] < -1 || b.r[2] > sc[0] + 1 || b.r[3] > sc[1] + 1,
    clip: !!b.clip, // スクロールの見える範囲の外 (スクロールすれば出る。重なり・画面外には数えない)
    covered: b.hit !== 'self' ? b.hit : null,
  }));
  const texts = f.texts.map((t) => ({
    t: t.t.replace(/\n/g, ' ').slice(0, 24),
    px: (t.px * rect.height) / sc[1],
    over: t.over,
    off: !!t.clip || t.r[0] < -1 || t.r[1] < -1 || t.r[2] > sc[0] + 1 || t.r[3] > sc[1] + 1,
  }));
  const onScreen = buttons.filter((b) => !b.off && !b.clip);
  const minH = onScreen.length ? Math.min(...onScreen.map((b) => b.h)) : 0;
  const small = onScreen.filter((b) => b.h < 32 || b.w < 32);
  const minText = texts.length ? Math.min(...texts.map((t) => t.px)) : 0;
  return {
    buttons: buttons.length,
    minButtonCssH: +minH.toFixed(1),
    smallButtons: small.map((b) => `${b.n}(${b.w.toFixed(0)}x${b.h.toFixed(0)})`),
    offscreenButtons: buttons.filter((b) => b.off && !b.clip).map((b) => b.n),
    scrolledButtons: buttons.filter((b) => b.clip).length,
    coveredButtons: buttons.filter((b) => b.covered && !b.off && !b.clip).map((b) => `${b.n}<-${b.covered}`),
    minTextCssPx: +minText.toFixed(1),
    // 小さい文字 (CSS 11px 未満) を小さい順に。何が小さいのかを見るため
    smallTexts: texts.filter((t) => !t.off && t.px < 11).sort((x, y) => x.px - y.px).slice(0, 14).map((t) => `${t.t}(${t.px.toFixed(1)})`),
    textsUnder11: texts.filter((t) => !t.off && t.px < 11).length,
    texts: texts.filter((t) => !t.off).length,
    overflowingTexts: texts.filter((t) => t.over).map((t) => t.t),
    offscreenTexts: texts.filter((t) => t.off).map((t) => t.t),
  };
}

/** そのズームで見えているマスをタップして、触ったマスが反応するかを数える。 */
async function touchCheck(page, view, label) {
  const f = await full(page);
  const rect = await canvasRect(page);
  const sc = f.screen;
  const cells = f.cells;
  const focus = f.focus;
  const hittable = cells.filter((c) => c.hit === 'self');
  const blocked = cells.filter((c) => c.hit !== 'self');
  // 真ん中が窓の縁から 2 px 以内のマスは、どちらにも数えない (縁ちょうどのマスはゲームが外として扱う)
  const inner = [focus[0] + 2, focus[1] + 2, focus[2] - 2, focus[3] - 2];
  const outer = [focus[0] - 2, focus[1] - 2, focus[2] + 2, focus[3] + 2];
  const blockedIn = blocked.filter((c) => inside(inner, (c.r[0] + c.r[2]) / 2, (c.r[1] + c.r[3]) / 2));
  // 窓の外なのに押せるマス (修正後は 0 のはず) と、薄くしたマスの数
  const hittableOut = hittable.filter((c) => !inside(outer, (c.r[0] + c.r[2]) / 2, (c.r[1] + c.r[3]) / 2));
  const faded = cells.filter((c) => c.a !== undefined && c.a < 0.99).length;
  const blockers = {};
  for (const c of blocked) blockers[c.hit] = (blockers[c.hit] || 0) + 1;
  const cellCss = cells.length ? cssW(rect, sc, cells[0].r[2] - cells[0].r[0]) : 0;

  // 見本: 押せるマスから均等に最大 8 つ。うち 3 つは端 (真ん中から 40% ずらした4点) も
  const pick = [];
  const step = Math.max(1, Math.floor(hittable.length / 8));
  for (let i = 0; i < hittable.length && pick.length < 8; i += step) pick.push(hittable[i]);
  let ok = 0, wrong = 0, none = 0;
  const wrongList = [];
  // 外れたタップが別の部品を押して画面が変わったら (名前の入力・カラムの開閉・ステージ・タイトルに戻る)、記録して元に戻す。
  // 戻さないと、後のタップが全部ずれた位置を押して、1回の外れが何十回にも数えられる
  const s0 = await probeState(page);
  const incidents = [];
  const restore = async () => {
    const st = await probeState(page);
    if (!st.inGame) { incidents.push('title'); return false; }
    if (st.namePanel) { incidents.push('name-panel'); await cmd(page, 'closename', 3); }
    if (st.cols !== s0.cols) { incidents.push('columns ' + st.cols); await cmd(page, 'collapse:none', 4); }
    if (st.stage !== s0.stage) { incidents.push('stage ' + st.stage); await cmd(page, 'stage:' + s0.stage, 4); }
    return true;
  };
  const pointerErr = []; // ゲームが見た指の位置と、押した位置の差 (Unity の画面 px)
  const details = [];
  let aborted = false;
  for (let i = 0; i < pick.length && !aborted; i++) {
    const c = pick[i];
    const cx = (c.r[0] + c.r[2]) / 2, cy = (c.r[1] + c.r[3]) / 2;
    const hw = (c.r[2] - c.r[0]) * 0.4, hh = (c.r[3] - c.r[1]) * 0.4;
    // 端の4点は見える窓の中にある点だけ (窓の外はカラム・タブの下なので、マスでなく上の部品が反応するのが正しい)
    const pts = [[cx, cy]];
    if (i < 3) for (const q of [[cx - hw, cy], [cx + hw, cy], [cx, cy - hh], [cx, cy + hh]]) if (inside(focus, q[0], q[1])) pts.push(q);
    for (const [x, y] of pts) {
      const r = await tapAndRead(page, view, toCss(rect, sc, x, y));
      if (r.pointer) pointerErr.push([+(r.pointer[0] - x).toFixed(1), +(r.pointer[1] - y).toFixed(1)]);
      if (r.cell === c.c) ok++;
      else {
        if (r.cell === null) none++;
        else { wrong++; wrongList.push(`${c.c}->${r.cell}`); }
        if (details.length < 6) {
          // 外れたら、そのマスがいまどこにあるかを測り直す (タップの後に動いたのか、位置の読み替えがずれているのか)
          const g = await full(page);
          const now = g.cells.find((q) => q.c === c.c);
          details.push({ target: c.c, at: [+x.toFixed(1), +y.toFixed(1)], got: r, was: c.r, now: now ? now.r : null, nowHit: now ? now.hit : null, zoomNow: g.zoom });
        }
        if (!(await restore())) { aborted = true; break; }
      }
    }
  }
  // パネルの下に透けたマスの真ん中を押すと、何が反応するか (マスでないこと)。ボタンの下のマスは押さない (押すとタブが切り替わる)
  let blockedTapCell = 0;
  for (const c of blocked.filter((q) => !/Button|Toggle|Slider|ScrollList|Row/.test(q.hit)).slice(0, 3)) {
    const cx = (c.r[0] + c.r[2]) / 2, cy = (c.r[1] + c.r[3]) / 2;
    const r = await tapAndRead(page, view, toCss(rect, sc, cx, cy));
    if (r.cell !== null) blockedTapCell++;
    if (!(await restore())) break;
  }
  const r = {
    view: view.name, label, zoom: f.zoom, zoomRange: f.zoomRange,
    cellCssPx: +cellCss.toFixed(1), visibleCells: cells.length, hittable: hittable.length,
    blockedInsideWindow: blockedIn.length, blockedOutsideWindow: blocked.length - blockedIn.length, blockers,
    hittableOutsideWindow: hittableOut.length, faded,
    taps: ok + wrong + none, ok, wrong, none, wrongList, blockedTapCell, incidents,
    pointerErrMax: pointerErr.length ? Math.max(...pointerErr.map((e) => Math.hypot(e[0], e[1]))).toFixed(1) : null,
    pointerErr: pointerErr.slice(0, 8), details,
  };
  log(JSON.stringify(r));
  return r;
}

/** 2本指のピンチ: 1本目はマスの上に置いたまま、2本目を離していく。指を離したあとにマスがタップされたら「勝手なタップ」。 */
async function pinchCheck(page, view, context) {
  const f = await full(page);
  const rect = await canvasRect(page);
  const sc = f.screen;
  const c = f.cells.find((x) => x.hit === 'self' && inside(f.focus, (x.r[0] + x.r[2]) / 2, (x.r[1] + x.r[3]) / 2));
  if (!c) return { view: view.name, pinch: 'no cell' };
  const a = toCss(rect, sc, (c.r[0] + c.r[2]) / 2, (c.r[1] + c.r[3]) / 2);
  const cdp = await context.newCDPSession(page);
  const before = await probeState(page);
  const pt = (x, y, id) => ({ x, y, id, radiusX: 4, radiusY: 4, force: 1 });
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [pt(a.x, a.y, 1)] });
  await sleep(120);
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [pt(a.x, a.y, 1), pt(a.x + 30, a.y + 10, 2)] });
  for (let i = 1; i <= 8; i++) {
    await sleep(80);
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [pt(a.x, a.y, 1), pt(a.x + 30 + i * 12, a.y + 10 + i * 4, 2)] });
  }
  await sleep(120);
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [pt(a.x, a.y, 1)] });
  await sleep(150);
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  await frames(page, 3); // 離したあとの勝手なタップが届くまで (以前は 0.6 秒。3 倍の端末では 1 フレームより短かった)
  const after = await probeState(page);
  const r = { view: view.name, pinchZoomFrom: before.zoom, pinchZoomTo: after.zoom, ghostTap: after.taps > before.taps ? after.lastTap : null };
  log(JSON.stringify(r));
  return r;
}

/** ゲームのフレームが n 進むまで待つ (CI のソフト描画では 1 フレームが長い)。 */
async function frames(page, n) {
  const f0 = (await probeState(page)).frame;
  await page.waitForFunction((a) => window.__wkProbe && window.__wkProbe.frame >= a[0] + a[1], [f0, n], { timeout: 15000, polling: 30 }).catch(() => {});
}

/** 指 (またはマウス) で a から b へ引きずる。途中の点ごとにフレームを進める。 */
async function drag(page, view, a, b, steps = 6) {
  const cdp = view.touch ? await cdpFor(page) : null;
  const pt = (x, y) => ({ x, y, id: 1, radiusX: 4, radiusY: 4, force: 1 });
  if (cdp) await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [pt(a.x, a.y)] });
  else { await page.mouse.move(a.x, a.y); await page.mouse.down(); }
  await frames(page, 2);
  for (let i = 1; i <= steps; i++) {
    const x = a.x + ((b.x - a.x) * i) / steps, y = a.y + ((b.y - a.y) * i) / steps;
    if (cdp) await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [pt(x, y)] });
    else await page.mouse.move(x, y);
    await frames(page, 1);
  }
  if (cdp) await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  else await page.mouse.up();
  await frames(page, 2);
}

/**
 * アップグレードのツリー (第4弾): 本物のタップでノードを選べるか・パン・ズーム・購入の流れ。
 * 購入は「銅鉱石の解放」を選んで購入ボタンを押し、資源リストに銅鉱石が現れるかまで見る。
 */
async function treeCheck(page, view, context, out) {
  const rect = await canvasRect(page);
  let f = await full(page);
  const sc = f.screen;
  const r = { view: view.name, tab: f.tree.tab, zoom0: f.tree.zoom };
  const visible = f.nodes.filter((n) => n.hit === 'self' && !n.clip);
  r.nodesVisible = visible.length;
  r.nodesTotal = f.nodes.length;
  r.nodeCss = visible.length ? [+cssW(rect, sc, visible[0].r[2] - visible[0].r[0]).toFixed(1), +cssH(rect, sc, visible[0].r[3] - visible[0].r[1]).toFixed(1)] : null;
  // 1) 見えているノードから最大 6 つを押して、選ばれたノードを読む
  const pick = [];
  const step = Math.max(1, Math.floor(visible.length / 6));
  for (let i = 0; i < visible.length && pick.length < 6; i += step) pick.push(visible[i]);
  let ok = 0, wrong = 0, none = 0;
  const wrongList = [];
  for (const n of pick) {
    const before = (await probeState(page)).tree.sel;
    await tap(page, view, toCss(rect, sc, (n.r[0] + n.r[2]) / 2, (n.r[1] + n.r[3]) / 2));
    await frames(page, 2);
    const sel = (await probeState(page)).tree.sel;
    if (sel === n.id) ok++;
    else if (sel === before) { none++; wrongList.push(`${n.id}->(なし)`); }
    else { wrong++; wrongList.push(`${n.id}->${sel}`); }
  }
  Object.assign(r, { tapOk: ok, tapWrong: wrong, tapNone: none, wrongList });
  await shot(page, view, 'tree-detail');
  out.layout['tree-detail'] = measureLayout(await full(page), rect);

  // 2) パン: 窓の真ん中から左上へ引きずる (ツリーは右下へ広がっているので、左上へ動かせる)
  f = await full(page);
  const vp = f.treeViewport;
  const mid = toCss(rect, sc, (vp[0] + vp[2]) / 2, (vp[1] + vp[3]) / 2);
  const p0 = (await probeState(page)).tree.pos;
  await drag(page, view, mid, { x: mid.x - 160, y: mid.y - 90 });
  const p1 = (await probeState(page)).tree.pos;
  r.pan = [+(p1[0] - p0[0]).toFixed(1), +(p1[1] - p0[1]).toFixed(1)];

  // 3) ズーム: PC はホイール、スマホ・タブレットは2本指のピンチ (窓の真ん中で広げる)
  const z0 = (await probeState(page)).tree.zoom;
  if (view.touch) {
    const cdp = await context.newCDPSession(page);
    const pt = (x, y, id) => ({ x, y, id, radiusX: 4, radiusY: 4, force: 1 });
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [pt(mid.x - 20, mid.y, 1), pt(mid.x + 20, mid.y, 2)] });
    await frames(page, 2);
    for (let i = 1; i <= 8; i++) {
      await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [pt(mid.x - 20 - i * 10, mid.y, 1), pt(mid.x + 20 + i * 10, mid.y, 2)] });
      await frames(page, 1);
    }
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    await frames(page, 2);
  } else {
    await page.mouse.move(mid.x, mid.y);
    await page.mouse.wheel(0, -300);
    await frames(page, 3);
  }
  r.zoom = [z0, (await probeState(page)).tree.zoom];
  await cmd(page, 'tree:fit', 3);
  await frames(page, 2);
  await shot(page, view, 'tree-fit');
  out.layout['tree-fit'] = measureLayout(await full(page), rect);

  // 4) 購入の流れ: 銅鉱石の解放を窓の中へ出し、本物のタップで選んで購入ボタンを押す
  const resBefore = f.res || [];
  await cmd(page, 'tree:reveal:grid_ore_1', 3);
  f = await full(page);
  const node = f.nodes.find((n) => n.id === 'grid_ore_1');
  const oresBefore = (await probeState(page)).ores;
  if (node && node.hit === 'self') {
    await tap(page, view, toCss(rect, sc, (node.r[0] + node.r[2]) / 2, (node.r[1] + node.r[3]) / 2));
    await frames(page, 2);
    f = await full(page);
    const buy = f.buttons.find((b) => b.n.startsWith('購入 (') && b.on);
    r.buySelected = (await probeState(page)).tree.sel;
    if (buy) {
      await tap(page, view, toCss(rect, sc, (buy.r[0] + buy.r[2]) / 2, (buy.r[1] + buy.r[3]) / 2));
      await frames(page, 3);
    }
    r.buyButton = buy ? buy.n : null;
  } else r.buyButton = node ? 'ノードが押せない ' + node.hit : 'ノードが無い';
  await frames(page, 2);
  const g = await full(page);
  r.ores = [oresBefore, (await probeState(page)).ores];
  r.copperAppeared = !resBefore.includes('CopperOre') && (g.res || []).includes('CopperOre');
  r.resAfter = g.res;
  await shot(page, view, 'tree-bought');

  // 5) 開拓ツリーのタブ
  await cmd(page, 'tab:frontier', 3);
  await frames(page, 2);
  await shot(page, view, 'upgrade-frontier');
  out.layout['upgrade-frontier'] = measureLayout(await full(page), rect);
  await cmd(page, 'tab:tree', 3);
  log(JSON.stringify(r));
  return r;
}

/** 時間切れなら投げる (呼んだところまでの結果は残る)。 */
function checkDeadline(what) {
  if (DEADLINE && Date.now() > DEADLINE) throw new Error(`時間切れ (${process.env.PROBE_DEADLINE_SEC} 秒): ${what} の前で止めた`);
}

/** 端末の設定でページを開く (size を渡すとその大きさで)。ページのエラーは errors に貯める。 */
async function openPage(browser, view, errors, size) {
  const context = await browser.newContext({
    viewport: size || { width: view.width, height: view.height },
    deviceScaleFactor: view.dpr,
    isMobile: view.touch,
    hasTouch: view.touch,
    userAgent: view.ua,
  });
  const page = await context.newPage();
  page.on('pageerror', (e) => errors.push(String(e).slice(0, 200)));
  page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text().slice(0, 200)); });
  return { context, page };
}

/** ゲームを開いて、確かめ用の窓口が動き出すまで待つ。 */
async function boot(page, view) {
  await page.goto(BASE + '?touchprobe=1' + (view.query || ''), { waitUntil: 'load', timeout: 180000 });
  await page.waitForFunction(() => !!window.__wkProbe, null, { timeout: 240000, polling: 200 });
}

/** 縦長の大きさ: スマホ・タブレットは端末を縦にした大きさ、PC はウィンドウを縦長にした大きさ (キャンバスは 960x600 のまま)。 */
const portraitSize = (view) => (view.touch
  ? { width: Math.min(view.width, view.height), height: Math.max(view.width, view.height) }
  : { width: 600, height: 900 });

/** Unity の画面 px の範囲 [左, 下, 右, 上] → ページの CSS px の範囲 [左, 上, 右, 下]。 */
function rectCss(rect, screen, r) {
  const a = toCss(rect, screen, r[0], r[1]), b = toCss(rect, screen, r[2], r[3]);
  return [a.x, b.y, b.x, a.y];
}
const within = (r, box, tol = 1) => r[0] >= box[0] - tol && r[1] >= box[1] - tol && r[2] <= box[2] + tol && r[3] <= box[3] + tol;
const r1 = (r) => r.map((v) => Math.round(v * 10) / 10);

/** いまの「横画面専用」表示の中身を、見えている範囲 (キャンバスとウィンドウの重なり) と比べる。 */
async function measurePortrait(page, size) {
  const st = await probeState(page);
  const p = st.portrait;
  if (!p) return { shown: false };
  const rect = await canvasRect(page);
  const visible = [Math.max(0, rect.left), Math.max(0, rect.top), Math.min(size.width, rect.left + rect.width), Math.min(size.height, rect.top + rect.height)];
  const sc = st.screen;
  const panel = p.panel ? rectCss(rect, sc, p.panel) : null;
  const items = [];
  if (panel) items.push({ n: 'パネル', r: panel });
  if (p.icon) items.push({ n: 'アイコン', r: rectCss(rect, sc, p.icon) });
  for (const t of p.texts) items.push({ n: t.t.split('\n')[0].slice(0, 16), r: rectCss(rect, sc, t.ink && t.ink[2] > t.ink[0] ? t.ink : t.r), over: t.over, px: t.px });
  const outside = items.filter((x) => !within(x.r, visible)).map((x) => `${x.n} ${r1(x.r).join(',')}`);
  const outsidePanel = panel ? items.filter((x) => x.n !== 'パネル' && !within(x.r, panel)).map((x) => x.n) : [];
  const overflow = items.filter((x) => x.over).map((x) => x.n);
  const textPx = items.filter((x) => x.px !== undefined).map((x) => +(x.px * rect.height / sc[1]).toFixed(1));
  return { shown: true, scale: p.scale, visible: r1(visible), panel: panel ? r1(panel) : null, outside, outsidePanel, overflow, minTextCssPx: textPx.length ? Math.min(...textPx) : null };
}

/**
 * 縦画面 (iPhone の実機フィードバック): 縦長で開くと「横画面専用」が出て、全部が見えている範囲に収まるか。
 * 横にすると消え、縦に戻すとまた出て、収まっているか。
 */
async function portraitCheck(browser, view, errors) {
  const size = portraitSize(view);
  const { context, page } = await openPage(browser, view, errors, size);
  const out = { size: `${size.width}x${size.height}` };
  try {
    await boot(page, view);
    await frames(page, 4);
    Object.assign(out, await measurePortrait(page, size));
    await shot(page, view, 'portrait');
    await page.setViewportSize({ width: view.width, height: view.height });
    await frames(page, 4);
    out.hiddenInLandscape = !(await probeState(page)).portrait;
    await page.setViewportSize(size);
    await frames(page, 4);
    const again = await measurePortrait(page, size);
    out.shownAgain = again.shown;
    out.outsideAgain = again.outside;
  } catch (e) {
    out.failure = String(e).slice(0, 300);
  }
  await context.close();
  log('PORTRAIT ' + view.name + ' ' + JSON.stringify(out));
  return out;
}

/**
 * 押して、Unity が受けた位置 (press) と押した位置のずれを CSS px で返す。押す位置はキャンバスの割合 (fx, fy)。
 * Unity の位置は、受けたフレームの画面の大きさとキャンバスの範囲で CSS px に直す。
 */
async function pressAndCompare(page, view, fx, fy) {
  const rect = await canvasRect(page);
  const p = { x: rect.left + rect.width * fx, y: rect.top + rect.height * fy };
  const before = (await probeState(page)).press;
  if (!before) return { at: [fx, fy], unsupported: true };
  await tap(page, view, p);
  await page.waitForFunction((n) => window.__wkProbe && window.__wkProbe.press[0] > n, before[0], { timeout: 15000, polling: 30 }).catch(() => {});
  const st = await probeState(page);
  if (!(st.press[0] > before[0])) return { at: [fx, fy], seen: false };
  const css = toCss(await canvasRect(page), st.screen, st.press[1], st.press[2]);
  return { at: [fx, fy], seen: true, err: [+(css.x - p.x).toFixed(1), +(css.y - p.y).toFixed(1)] };
}

const EARLY_POINTS = [[0.25, 0.3], [0.5, 0.5], [0.75, 0.7]];

/**
 * 起動直後のタップ (iPhone の実機フィードバック: 開いた直後だけタップがずれ、しばらく触ると治る)。
 * 待たずにすぐ押して、Unity が受けた位置と押した位置のずれを見る。
 *  - boot: 起動した直後 (タイトル画面)
 *  - rotate: 縦で開いて (「横画面専用」が出ている)、横に回した直後 (タッチの端末だけ)
 *  - bar: ブラウザのバーが出た大きさで開いて、バーが引っ込んだ直後 (タッチの端末だけ。縦 50 CSS px)
 */
async function earlyCheck(browser, view, errors) {
  const out = { scenarios: [] };
  const scenarios = [{ name: 'boot' }];
  if (view.touch) {
    scenarios.push({ name: 'rotate', start: portraitSize(view) });
    scenarios.push({ name: 'bar', start: { width: view.width, height: view.height - 50 } });
    // ホーム画面から開いた (アドレスバーの無い全画面) ものとして縦で起動し、横に回す。iOS の不具合そのものは
    // Chromium では起きないので、ここで見るのは「ホーム画面用の置き直しが動き、置き直したあともタップがずれない」こと
    scenarios.push({ name: 'standalone', start: portraitSize(view), query: '&standalonetest=1' });
  }
  for (const sc of scenarios) {
    checkDeadline(`起動直後のタップ ${sc.name}`);
    const { context, page } = await openPage(browser, view, errors, sc.start);
    const r = { name: sc.name, presses: [] };
    try {
      await boot(page, sc.query ? { ...view, query: (view.query || '') + sc.query } : view);
      if (sc.start) {
        await frames(page, 2);
        await page.setViewportSize({ width: view.width, height: view.height });
      }
      for (const [fx, fy] of EARLY_POINTS) r.presses.push(await pressAndCompare(page, view, fx, fy));
      const errs = r.presses.filter((x) => x.seen).map((x) => Math.hypot(x.err[0], x.err[1]));
      r.seen = errs.length;
      r.unsupported = r.presses.every((x) => x.unsupported); // 押した位置を出さない古いビルド
      r.maxErr = errs.length ? +Math.max(...errs).toFixed(1) : null;
      r.vp = await page.evaluate(() => {
        const vp = window.__wkVp;
        if (!vp) return null;
        const c = document.getElementById('unity-container');
        return { resets: vp.resets, standalone: !!vp.standalone, pins: vp.pins || 0, position: c ? getComputedStyle(c).position : null };
      });
    } catch (e) {
      r.failure = String(e).slice(0, 300);
    }
    await context.close();
    out.scenarios.push(r);
  }
  log('EARLY ' + view.name + ' ' + JSON.stringify(out));
  return out;
}

/**
 * 新核 (?core=2) の工程チェーン画面。途中の状態 (core2demo=1、保存しない) で撮り、大きさを測り、
 * 鉄板の同じ Lv の設備2台を実際にタップして選び (マージの確認が出たところを撮る)、「マージ」をタップして
 * ゲームが受けたか (マージの回数が増えたか) を見る。精錬の点線の空き枠をタップして1台買えたかも見る。
 * スキルツリーではノードをタップして選び、「購入」をタップして段が上がるかと、路線の一覧のタップを見る。
 * 続けて惑星1〜3 の工場 (core2planet=1〜3) も撮り、それぞれ出荷の空き枠をタップして確かめる。
 */
async function core2Check(page, view, out) {
  const t0 = Date.now();
  await page.goto(BASE + '?touchprobe=1&core=2&core2demo=1' + (view.query || ''), { waitUntil: 'load', timeout: 180000 });
  await page.waitForFunction(() => window.__wkProbe && window.__wkProbe.core2, null, { timeout: 240000, polling: 200 });
  out.bootSeconds = +((Date.now() - t0) / 1000).toFixed(1);
  await frames(page, 3);
  const r = { taps: [] };
  // ショップ (Issue #89) が勝手に開くと押す場所がふさがるので、次のショップを遠くへ (ショップは下で開く)
  await cmd(page, 'shop:in:1800', 3);
  await shot(page, view, 'core2-line');
  let f = await full(page);
  const rect = await canvasRect(page);
  out.layout['core2-line'] = measureLayout(f, rect);
  // 盤 (Issue #290): マスの大きさ (CSS px) が指で押せる大きさか。6×7 の既定の盤で 32 px 以上 (上限 10×11 のときは確かめない)
  {
    const st = await probeState(page);
    if (st.board) {
      const cellCss = +((st.board.cellScreen * rect.width) / f.screen[0]).toFixed(1);
      r.board = { ...st.board, cellCss };
      r.taps.push({ stage: '盤', label: `マスの大きさ ${cellCss}px (${st.board.cols}×${st.board.rows})`, ok: cellCss >= 32 || st.board.cols * st.board.rows > 100, before: st.board.pieces, after: st.board.hand });
      // 設備の見た目 (Issue #343): 機械の絵 (本体・端の部品・つなぎの部品・配管) が、占めるマスぶんそろって作られているか。
      // expect は Core の配置 (LineMachineLayout) から数えた数、found は実際に作った絵の数。絵 (Resources/Icons/machine_*.png) が無いと found が 0 になって落ちる
      if (st.board.machine && st.board.pieces > 0) {
        const m = st.board.machine;
        const same = ['hero', 'end', 'link', 'pipe', 'collar', 'stage', 'bridge'].every((k) => m.expect[k] === m.found[k]);
        r.taps.push({ stage: '盤', label: `設備の機械の絵 (本体${m.found.hero}・端${m.found.end}・つなぎ${m.found.link}・配管${m.found.pipe}・金具${m.found.collar}・工程札${m.found.stage}・橋${m.found.bridge}。期待 ${m.expect.hero}/${m.expect.end}/${m.expect.link}/${m.expect.pipe}/${m.expect.collar}/${m.expect.stage}/${m.expect.bridge})`, ok: same && m.found.hero === st.board.pieces, before: m.expect.hero, after: m.found.hero });
      }
      // 盤の設備を1台選んだところ (ゴースト・操作の帯・置ける場所の色が崩れないか)
      if (st.board.firstPiece > 0) {
        await cmd(page, 'board:piece:' + st.board.firstPiece, 4);
        await frames(page, 2);
        await shot(page, view, 'core2-board-pick');
        out.layout['core2-board-pick'] = measureLayout(await full(page), rect);
        await cmd(page, 'board:clear', 3);
        // 長押しで選ぶ (Issue #342): 長押し→選ぶ / 選んでいる設備をもう一度長押し→選びのまま / タップ→解除 (タップだけの操作は今までどおり)。
        // 指の判定 (0.4 秒・ずらし) は Core の xUnit が確かめる。ここは「長押しが決まったあとの振り分け」が画面の状態に出るかだけ
        const pieceId = st.board.firstPiece;
        const pickOf = async () => { const b = (await probeState(page)).board; return b ? b.pick : null; };
        await cmd(page, 'board:holdpiece:' + pieceId, 3);
        const afterHold = await pickOf();
        await cmd(page, 'board:holdpiece:' + pieceId, 3);
        const afterHoldAgain = await pickOf();
        await cmd(page, 'board:tappiece:' + pieceId, 3);
        const afterTap = await pickOf();
        r.taps.push({ stage: '盤', label: `長押しで選ぶ→もう一度長押し→タップで解除 (${afterHold}→${afterHoldAgain}→${afterTap})`, ok: afterHold === 'Piece' && afterHoldAgain === 'Piece' && afterTap === 'None', before: 'None', after: afterTap });
        await cmd(page, 'board:clear', 3);
      }
    }
  }
  // ボタンを押して確かめる (押した所と反応した工程が合っているか)
  const press = async (stage, label, check) => {
    const f2 = await full(page);
    // label はボタンの文字の頭か、部品の名前 (Tile-鉄板-0・Empty-Smelt・MergeConfirm など)
    const b = f2.buttons.find((x) => (x.stage === stage || stage === '') && (x.id === label || x.n.startsWith(label)));
    if (!b) { r.taps.push({ stage, label, ok: false, why: 'ボタンが無い' }); return; }
    const p = toCss(rect, f2.screen, (b.r[0] + b.r[2]) / 2, (b.r[1] + b.r[3]) / 2);
    const before = await probeState(page);
    await tap(page, view, p);
    await frames(page, 2);
    const after = await probeState(page);
    r.taps.push({ stage, label, ok: check(before, after), hit: b.hit, before: before.units[stage], after: after.units[stage] });
  };
  // 鉄板の同じ Lv の2台 (タイルの並びは units と同じ、高い Lv から) をタップして選び、確認のパネルの「マージ」
  const plate = (await probeState(page)).units.Plate || [];
  let pair = null;
  for (let i = 0; i < plate.length && !pair; i++) for (let j = i + 1; j < plate.length; j++) if (plate[i] === plate[j]) { pair = [i, j]; break; }
  if (!pair) r.taps.push({ stage: 'Plate', label: '2台を選ぶ', ok: false, why: '同じ Lv の2台が無い' });
  else {
    await press('Plate', 'Tile-Plate-' + pair[0], (a, b) => b.selected === 1);
    await press('Plate', 'Tile-Plate-' + pair[1], (a, b) => b.selected === 2 && b.merging);
    await frames(page, 2);
    await shot(page, view, 'core2-merge');
    out.layout['core2-merge'] = measureLayout(await full(page), rect);
    await press('', 'MergeConfirm', (a, b) => b.merges === a.merges + 1 && !b.merging);
    r.taps[r.taps.length - 1].stage = 'Plate';
    // マージの演出 (Issue #85): 光・輪・「LvN！」・お知らせ
    await frames(page, 12);
    await shot(page, view, 'core2-merge-fx');
    r.mergeBanner = (await probeState(page)).banner; // チェーンの下のお知らせ (「律速解消！」か「<工程> LvN」)
  }
  // 設備の Lv30 化 (案1): Lv5 から先は1台タップで強化 (同じ工程のほかの設備を、Lv の低い順に素材として消す)
  {
    const keep = ((await probeState(page)).units.Plate || []).join(',');
    await cmd(page, 'units:Plate:9,5,1,1', 3);
    await frames(page, 2);
    // 職人の上限 (開拓ツリー) が無いと Lv5 が最高: タップしても強化にならない
    await press('Plate', 'Tile-Plate-1', (a, b) => !b.upgrading);
    r.capBlocked = !(await probeState(page)).upgrading;
    await frames(page, 2);
    await shot(page, view, 'core2-upgrade-cap');
    // 職人の上限 I〜V を全部取った形 (最高 Lv30)
    await cmd(page, ['mg_cap1', 'mg_cap2', 'mg_cap3', 'mg_cap4', 'mg_cap5'].map((x) => `frontier:set:${x}:5`).join(';'), 3);
    await press('Plate', 'Tile-Plate-1', (a, b) => b.selected === 1 && b.upgrading);
    await frames(page, 2);
    await shot(page, view, 'core2-upgrade');
    out.layout['core2-upgrade'] = measureLayout(await full(page), rect);
    await press('', 'MergeConfirm', (a, b) => (b.units.Plate || []).join(',') === '9,6,1' && !b.merging);
    r.taps[r.taps.length - 1].stage = 'Plate (強化)';
    await frames(page, 12);
    await shot(page, view, 'core2-upgrade-fx');
    await cmd(page, 'units:Plate:30,21,12,6', 3);
    await frames(page, 2);
    await shot(page, view, 'core2-lv30');
    r.lv30 = (await probeState(page)).units.Plate;
    if (keep) await cmd(page, 'units:Plate:' + keep, 3);
    await cmd(page, ['mg_cap1', 'mg_cap2', 'mg_cap3', 'mg_cap4', 'mg_cap5'].map((x) => `frontier:set:${x}:0`).join(';'), 3);
  }
  // 設備はショップでだけ買える (Issue #89): 空き枠を押しても買えない。ショップを開いてカードを買い、入れ替え、工場へ戻る
  const unitsTotal = (x) => Object.values(x.units || {}).reduce((n, u) => n + u.length, 0);
  await cmd(page, 'rich', 3);
  await press('Smelt', 'Empty-Smelt', (a, b) => b.units.Smelt.length === a.units.Smelt.length);
  await cmd(page, 'shop:open', 4);
  await frames(page, 2);
  await shot(page, view, 'core2-shop');
  out.layout['core2-shop'] = measureLayout(await full(page), rect);
  r.shop = { opened: (await probeState(page)).shop };
  await press('', 'ShopBuy0', (a, b) => unitsTotal(b) === unitsTotal(a) + 1 && b.shop.offers[0].state === 'Sold');
  await frames(page, 2);
  await shot(page, view, 'core2-shop-bought');
  await press('', 'ShopReroll', (a, b) => b.shop.offers[0].state === 'Sold' && JSON.stringify(b.shop.offers.slice(1)) !== JSON.stringify(a.shop.offers.slice(1)));
  await press('', 'ShopBack', (a, b) => !b.shop.open && (b.shop.in > 0 || b.shop.in === -1));
  for (const x of r.taps.slice(-3)) x.stage = 'ショップ';
  r.shop.closed = (await probeState(page)).shop;
  await frames(page, 8);
  await shot(page, view, 'core2-buy-fx');
  await cmd(page, 'shop:in:1800', 2);
  // 左右の欄を畳む (「ラインを広く」)
  await cmd(page, 'sides:on', 4);
  await frames(page, 2);
  await shot(page, view, 'core2-sides');
  out.layout['core2-sides'] = measureLayout(await full(page), rect);
  await cmd(page, 'sides:off', 4);
  // ヘッダーの「スキル」は外した (Issue #193): 持っているスキルはスキルショップの「持っているスキル」から開く
  await cmd(page, 'shop:open', 4);
  await press('', 'ShopSkills', (a, b) => b.tree === true);
  r.taps[r.taps.length - 1].stage = 'ツリー';
  await cmd(page, 'tree:close;shop:close', 4);
  await cmd(page, 'tree:open', 4);
  await frames(page, 2);
  // スキルの画面 (見るだけ。Issue #84): ノードをタップして選べるか。「スキルショップで買う」は押しても段が上がらないか。路線の一覧のタップで選択が移るか
  await press('', 'Node-speed_smelt', (a, b) => b.treeSel === 'speed_smelt');
  await frames(page, 2);
  await shot(page, view, 'core2-tree');
  out.layout['core2-tree'] = measureLayout(await full(page), rect);
  await press('', 'TreeBuy', (a, b) => (b.treeLv.speed_smelt || 0) === (a.treeLv.speed_smelt || 0));
  await press('', 'Route-Workshop', (a, b) => b.treeSel === 'discount');
  await frames(page, 2);
  await shot(page, view, 'core2-tree-workshop');
  for (const x of r.taps.slice(-3)) x.stage = 'ツリー';
  await cmd(page, 'tree:close', 4);
  // スキルショップ (Issue #84): スキルのカードが出るショップを開き、スキルのカードを買うと段が上がるか
  await cmd(page, 'shop:skills', 4);
  await frames(page, 2);
  await shot(page, view, 'core2-skillshop');
  out.layout['core2-skillshop'] = measureLayout(await full(page), rect);
  {
    const st = await probeState(page);
    const si = st.shop.offers.findIndex((o) => o.kind === 'skill' && o.state === 'CanBuy');
    if (si >= 0) {
      const node = st.shop.offers[si].node;
      await press('', 'ShopBuy' + si, (a, b) => (b.treeLv[node] || 0) === (a.treeLv[node] || 0) + 1);
    } else r.taps.push({ stage: 'スキルショップ', label: 'ShopBuy(skill)', ok: false, why: 'スキルのカードが無い' });
    // 品物のカード (Issue #187): どのショップにも (最初にも)、いちばん右に品物のカードが1枚つく
    {
      const offers = (await probeState(page)).shop.offers;
      const items = offers.filter((o) => o.kind === 'item');
      r.shopItem = items.length ? items[0].item : null;
      if (items.length !== 1 || offers[offers.length - 1].kind !== 'item')
        r.taps.push({ stage: 'スキルショップ', label: 'ShopItemCard', ok: false, why: `品物のカードが ${items.length} 枚 (1 枚・いちばん右のはず)` });
    }
    // レア設備 (Issue #88): 1枚目の設備のカードをエピックにして買う → 閉じるとレア設備の演出と図鑑 NEW
    await cmd(page, 'shop:rare:0:2', 3);
    await frames(page, 2);
    await shot(page, view, 'core2-shop-rare');
    const c0 = (await probeState(page)).codex;
    await press('', 'ShopBuy0', (a, b) => b.codex === c0 + 1 && b.shop.offers[0].state === 'Sold');
    for (const x of r.taps.slice(-2)) x.stage = 'スキルショップ';
  }
  await cmd(page, 'shop:close', 4);
  await frames(page, 10);
  await shot(page, view, 'core2-rare-fx');
  await frames(page, 30);
  await shot(page, view, 'core2-skill-fx');
  // 図鑑 (Issue #88): 何枠か埋めて開く
  await cmd(page, 'codex:add:Miner:1;codex:add:Port:3;codex:add:Assembler:1', 3);
  await press('', 'OpenCodex', (a, b) => b.codexOpen);
  await frames(page, 2);
  await shot(page, view, 'core2-codex');
  out.layout['core2-codex'] = measureLayout(await full(page), rect);
  await press('', 'CodexClose', (a, b) => !b.codexOpen);
  // 交易UFOの専用演出 (Issue #268): 前兆 → 止まる瞬間 → いる間 → 去る前 → 去る。船体・札・光の柱が崩れないか (16:9・21:9・PC)
  await cmd(page, 'ufo:fx:omen:4.2', 3);
  await shot(page, view, 'core2-ufo-fx-omen');
  await cmd(page, 'ufo:fx:here:1.05', 3);
  await shot(page, view, 'core2-ufo-fx-stop');
  await cmd(page, 'ufo:fx:here:6', 3);
  await shot(page, view, 'core2-ufo-fx-here');
  out.layout['core2-ufo-fx-here'] = measureLayout(await full(page), rect);
  await cmd(page, 'ufo:fx:soon', 3);
  await shot(page, view, 'core2-ufo-fx-soon');
  await cmd(page, 'ufo:fx:leave:time:0.9', 2);
  await shot(page, view, 'core2-ufo-fx-leave');
  await frames(page, 120);
  // 交易UFO (Issue #81): 来た札 → 「あとで」 → 右上の札 → 交易 (酸素が止まる) → 1つ買う → 終える
  await cmd(page, 'shop:in:1800;ufo:arrive', 4);
  await frames(page, 2);
  await shot(page, view, 'core2-ufo-banner');
  out.layout['core2-ufo-banner'] = measureLayout(await full(page), rect);
  await press('', 'UfoLater', (a, b) => !b.ufo.banner && b.ufo.chip);
  await frames(page, 2);
  await shot(page, view, 'core2-ufo-chip');
  await press('', 'UfoChip', (a, b) => b.ufo.trading && b.oxygen.paused);
  await frames(page, 2);
  await shot(page, view, 'core2-ufo-trade');
  out.layout['core2-ufo-trade'] = measureLayout(await full(page), rect);
  await press('', 'UfoBuy0', (a, b) => b.items.line_x2 === a.items.line_x2 + 1);
  await press('', 'UfoClose', (a, b) => !b.ufo.trading && b.ufo.state === 'Gone');
  // アイテム: タップで使う (ライン ×2 が60秒効く)
  await cmd(page, 'item:add:oxygen:1;item:add:bn_up:2', 3);
  await press('', 'Item-line_x2', (a, b) => b.boosts.line_x2 > 0 && b.items.line_x2 === a.items.line_x2 - 1);
  for (const x of r.taps.slice(-6)) x.stage = '交易UFO';
  await frames(page, 6);
  await shot(page, view, 'core2-items');
  out.layout['core2-items'] = measureLayout(await full(page), rect);
  // 天気 (Issue #82): 次の悪い天気まで進める → ヘッダーの札・工程の ▼ (時間がたてば晴れる。ミニゲームは無い)
  await cmd(page, 'weather:bad', 4);
  await frames(page, 4);
  await shot(page, view, 'core2-weather');
  out.layout['core2-weather'] = measureLayout(await full(page), rect);
  r.weather = (await probeState(page)).weather;
  // 障害 (Issue #83): 精錬に過熱 → 枠の下の「▲ 障害 −50% あと 0:45」→ 残り数秒にして自然に直るのを待つ
  await cmd(page, 'fault:start:Smelt:2', 4);
  await frames(page, 4);
  await shot(page, view, 'core2-fault');
  out.layout['core2-fault'] = measureLayout(await full(page), rect);
  await cmd(page, 'fault:left:1.5', 3);
  for (let i = 0; i < 20; i++) {
    const st = await probeState(page);
    if (!st.fault.stage) break;
    await page.waitForTimeout(250);
  }
  r.events = (await probeState(page)).fault;
  r.taps.push({ stage: '天気・障害', label: '障害が自然に直る', ok: r.events.stage === '' });
  // 酸素 (Issue #80): ラスト1分の警告・ラスト10秒・酸素切れの結果。最後に満タンへ戻す
  await cmd(page, 'oxygen:58', 4);
  await frames(page, 3);
  await shot(page, view, 'core2-oxygen-warn');
  // ラスト1分の BGM は急ぎ版 (同じ音程でテンポだけ速い。Issue #123)。作るのに数秒かかるので待って記録する (音が鳴らない環境なら false のまま)
  for (let i = 0; i < 24; i++) {
    const st = await probeState(page);
    r.bgmUrgent = { playing: st.bgmPlaying, urgent: st.bgmUrgent };
    if (st.bgmUrgent) break;
    await page.waitForTimeout(500);
  }
  await cmd(page, 'oxygen:6.5', 3);
  await shot(page, view, 'core2-oxygen-count');
  await cmd(page, 'oxygen:0', 4);
  await frames(page, 2);
  r.oxygen = (await probeState(page)).oxygen;
  await shot(page, view, 'core2-oxygen-out');
  out.layout['core2-oxygen-out'] = measureLayout(await full(page), rect);
  await cmd(page, 'oxygen:600', 4);
  // 倍速 (Issue #191): 最初からボタンがある → 押すたびに ×2 → ×4 → ×8 → ×1。×2 で酸素が約2倍、×8 で約8倍の速さで減る
  {
    await cmd(page, 'speed:off', 3);
    const first = (await probeState(page)).speed;
    r.taps.push({ stage: '倍速', label: '最初からボタンがある', ok: !!first && first.unlocked && (first.button || first.rail) });
    await press('', 'Speed', (a, b) => b.speed && b.speed.x === 2);
    await frames(page, 3);
    await shot(page, view, 'core2-speed');
    out.layout['core2-speed'] = measureLayout(await full(page), rect);
    const drain = async () => {
      const a = await probeState(page);
      const t0 = Date.now();
      await page.waitForTimeout(2000);
      const b = await probeState(page);
      return (a.oxygen.left - b.oxygen.left) / ((Date.now() - t0) / 1000);
    };
    const fast = await drain();
    await cmd(page, 'oxygen:600', 3);
    await press('', 'Speed', (a, b) => b.speed && b.speed.x === 4);
    await press('', 'Speed', (a, b) => b.speed && b.speed.x === 8);
    await frames(page, 3);
    await shot(page, view, 'core2-speed-8');
    const fast8 = await drain();
    await cmd(page, 'oxygen:600', 3);
    await press('', 'Speed', (a, b) => b.speed && b.speed.x === 1);
    const slow = await drain();
    r.speed = { first, fast: +fast.toFixed(3), fast8: +fast8.toFixed(3), slow: +slow.toFixed(3), ratio: slow > 0 ? +(fast / slow).toFixed(2) : null, ratio8: slow > 0 ? +(fast8 / slow).toFixed(2) : null };
    r.taps.push({ stage: '倍速', label: '×2 で酸素が約2倍で減る', ok: slow > 0 && fast / slow > 1.6 && fast / slow < 2.4 });
    r.taps.push({ stage: '倍速', label: '×8 で酸素が約8倍で減る', ok: slow > 0 && fast8 / slow > 6 && fast8 / slow < 9.5 });
    for (const x of r.taps.slice(-7)) x.stage = '倍速';
    await cmd(page, 'oxygen:600', 3);
  }
  await cmd(page, 'complete', 4);
  await frames(page, 2);
  await shot(page, view, 'core2-complete');
  out.layout['core2-complete'] = measureLayout(await full(page), rect);
  r.bottleneck = (await probeState(page)).bottleneck;
  // 留守の進みは無くした (Issue #91)
  await cmd(page, 'closecomplete', 4);
  // 速さの段位・フルライン (Issue #129) と、持っているプロトコルの札・カード 9 枚のショップ (Issue #132)
  await cmd(page, 'protocol:add:P01;protocol:add:P01;protocol:add:P09;protocol:add:P26;protocol:add:P17;protocol:add:P18;protocol:add:P18;protocol:add:P18', 3);
  await cmd(page, 'full:on', 6);
  await shot(page, view, 'core2-fullline');
  out.layout['core2-fullline'] = measureLayout(await full(page), rect);
  await cmd(page, 'rank:set:3', 8);
  await shot(page, view, 'core2-rank-up');
  r.rank = { rank: (await probeState(page)).rank, full: (await probeState(page)).full, protocols: (await probeState(page)).protocols };
  await cmd(page, 'full:off;rich;shop:open', 4);
  await shot(page, view, 'core2-shop-9');
  out.layout['core2-shop-9'] = measureLayout(await full(page), rect);
  await cmd(page, 'shop:close', 3);
  // 設定 (見直し版。モック Tools/design-mock-settings): 歯車のボタンで開き、ゲーム・画面・サウンドと振動 (曲のリスト)・データと確認 2 種。
  // 最後に「タイトルへ戻る」
  await press('', 'OpenSettings', (a, b) => !!b.settings);
  for (const cat of ['game', 'screen', 'sound']) {
    await cmd(page, 'settings:cat:' + cat, 4);
    await frames(page, 2);
    await shot(page, view, 'core2-settings-' + cat);
    out.layout['core2-settings-' + cat] = measureLayout(await full(page), rect);
  }
  // 「オープニングをもう一度見る」: 設定を開いたまま、その上で流れる (酸素は止まったまま)。途中で止めて 1 枚撮り、飛ばす
  await cmd(page, 'settings:cat:game;settings:opening', 4);
  await cmd(page, 'opening:at:22.5', 4);
  await frames(page, 3);
  await shot(page, view, 'core2-opening-rewatch');
  {
    const st = await probeState(page);
    out.core2OpeningRewatch = { opening: st.opening, settings: st.settings, paused: st.oxygen ? st.oxygen.paused : null };
  }
  await cmd(page, 'opening:skip', 3);
  await page.waitForFunction(() => window.__wkProbe && window.__wkProbe.opening && !window.__wkProbe.opening.playing, null, { timeout: 10000, polling: 100 }).catch(() => {});
  out.core2OpeningRewatch.after = (await probeState(page)).opening;
  await cmd(page, 'settings:songs', 4);
  await cmd(page, 'settings:preview:04', 3);
  await frames(page, 30);
  await shot(page, view, 'core2-settings-songs');
  out.layout['core2-settings-songs'] = measureLayout(await full(page), rect);
  await cmd(page, 'settings:choose:06;settings:back;settings:cat:data', 4);
  await frames(page, 2);
  await shot(page, view, 'core2-settings-data');
  out.layout['core2-settings-data'] = measureLayout(await full(page), rect);
  await cmd(page, 'settings:ask:quit', 4);
  await frames(page, 2);
  await shot(page, view, 'core2-settings-quit');
  const quitAsk = (await probeState(page)).set;
  await cmd(page, 'settings:cancel;settings:ask:wipe', 4);
  await frames(page, 2);
  await shot(page, view, 'core2-settings-wipe');
  // 文字の大きさ「大きい」・数値の表記「12,000」(枠からはみ出さないか)
  await cmd(page, 'settings:cancel;settings:set:text:1;settings:set:numbers:1;settings:cat:screen', 4);
  await frames(page, 3);
  await shot(page, view, 'core2-settings-large');
  const st = await probeState(page);
  r.settings = { open: !!st.settings, cat: st.settingsCat, set: st.set, quitAsk: quitAsk && quitAsk.confirm, bgm: st.bgm, bgmPlaying: st.bgmPlaying, preview: st.bgmPreview, numbers: st.numbers, motion: st.motion };
  await cmd(page, 'settings:set:text:0;settings:set:numbers:0;settings:cat:data', 4);
  // 「タイトルへ戻る」は新核の画面を消すので、命令が受け取られるのだけ待つ (フレームの数は数えない)
  try {
    await page.evaluate(() => { window.__wkProbeCmd = 'settings:totitle'; });
    await page.waitForFunction(() => !window.__wkProbeCmd, null, { timeout: 30000, polling: 100 });
    await sleep(4000);
    await shot(page, view, 'core2-to-title');
    r.settings.afterTitle = { ok: true };
  } catch (e) {
    r.settings.afterTitle = { ok: false, why: String(e).slice(0, 200) };
  }
  // 惑星1〜4 の工場 (列と段が表から決まる。テンペスト・ヴォルカン・エリュシオンは8工程) の画面と、出荷の「買う」のタップ
  // 時間の上限が近ければ残りの惑星は飛ばす (1惑星でページを開き直すぶん、30〜60秒かかる)
  r.planets = [];
  for (const planet of [1, 2, 3, 4]) {
    if (DEADLINE && Date.now() > DEADLINE - 60000) { r.planets.push({ planet, skipped: '時間の上限が近い' }); continue; }
    await page.goto(BASE + '?touchprobe=1&core=2&core2demo=1&core2planet=' + planet + (view.query || ''), { waitUntil: 'load', timeout: 180000 });
    await page.waitForFunction(() => window.__wkProbe && window.__wkProbe.core2, null, { timeout: 240000, polling: 200 });
    await cmd(page, 'shop:in:1800', 3);
    const name = 'core2-p' + planet;
    await shot(page, view, name);
    out.layout[name] = measureLayout(await full(page), rect);
    await cmd(page, 'rich;shop:open', 4);
    const n0 = r.taps.length;
    await press('', 'ShopBuy0', (a, b) => Object.values(b.units).reduce((n, u) => n + u.length, 0) === Object.values(a.units).reduce((n, u) => n + u.length, 0) + 1);
    if (planet === 3) await shot(page, view, 'core2-p3-shop');
    await cmd(page, 'shop:close', 3);
    if (r.taps[n0]) r.taps[n0].stage = '惑星' + planet + ' ' + r.taps[n0].stage;
    r.planets.push({ planet, tap: r.taps[n0], bottleneck: (await probeState(page)).bottleneck });
  }
  out.core2 = r;
}

/**
 * 見本ではない起動 (Issue #68): ?core=2 だけで開き (セーブを作る)、開き直して (セーブを読む・留守を進める) エラーが出ないか。
 * 端末の「視差効果を減らす」も ON にして開く (実機の iPhone と同じ形)。
 */
async function core2RealStart(browser, view, out, quiet = false) {
  const errs = [];
  const context = await browser.newContext({
    viewport: { width: view.width, height: view.height }, deviceScaleFactor: view.dpr,
    isMobile: view.touch, hasTouch: view.touch, userAgent: view.ua, reducedMotion: 'reduce',
  });
  const page = await context.newPage();
  page.on('pageerror', (e) => errs.push((String(e) + ' | ' + String(e.stack || '')).slice(0, 1500)));
  page.on('console', (m) => { if (m.type() === 'error') errs.push(m.text().slice(0, 1500)); });
  const res = { opens: [] };
  // 画面が入れ替わると窓口 (__wkProbe) の数え直しが起きるので、命令は受け取られるのだけ待ち、あとは状態で待つ
  const send = async (c) => {
    await page.evaluate((x) => { window.__wkProbeCmd = x; }, c);
    await page.waitForFunction(() => !window.__wkProbeCmd, null, { timeout: 30000, polling: 100 });
  };
  const until = (fn, ms = 60000) => page.waitForFunction(fn, null, { timeout: ms, polling: 200 }).then(() => true, () => false);
  const onTitle = () => until(() => window.__wkProbe && window.__wkProbe.onTitle && !window.__wkProbe.core2, quiet ? 60000 : 120000);
  const inCore2 = () => until(() => window.__wkProbe && window.__wkProbe.core2, 30000);
  const hasSave = () => page.evaluate(() => !!(window.__wkProbe && window.__wkProbe.titleHasSave)).catch(() => null);
  try {
    for (let i = 0; i < 2; i++) {
      // ?core=2 は新しいタイトルから始まり、「続きから」(セーブが無ければ「はじめから」) で新核へ入る (Issue #68)
      if (i === 0) await page.goto(BASE + '?touchprobe=1&core=2' + (view.query || ''), { waitUntil: 'load', timeout: 180000 });
      else await page.reload({ waitUntil: 'load', timeout: 180000 });
      const o = { title: await onTitle(), hasSave: null, core2: false };
      if (o.title) {
        await send('title:skip');
        await frames(page, 3);
        o.hasSave = await hasSave();
        if (!quiet) await shot(page, view, 'core2-title-' + (i + 1));
        o.titleTree = await page.evaluate(() => window.__wkProbe && window.__wkProbe.titleTree).catch(() => null);
        if (!quiet && i === 1 && view.dpr < 3) {
          // 開拓ツリーのボタン (Issue #122): 解放したとき (NEW・知らせ) と、ふだん。見た目だけ切り替えて写す
          // (重い 19.5:9 @3 では写さない。12 分の打ち切りに当たるので。ほかの画面で写す)
          await send('title:tree:3');
          await frames(page, 3);
          await shot(page, view, 'core2-title-tree-new');
          await send('title:tree:seen');
          await frames(page, 3);
          await shot(page, view, 'core2-title-tree');
          await send('title:tree:off');
          await frames(page, 2);
        }
        // 1回目はセーブが無いので、スロット1で「はじめから」。開き直しは「続きから」(前回のスロット。Issue #75)
        await send(i === 0 ? 'core2:new:1' : 'core2:continue');
        o.core2 = await inCore2();
      }
      if (o.core2) { await frames(page, 20); await sleep(20000); } // 曲の波形づくりが終わるまで
      if (!quiet) await shot(page, view, 'core2-real-' + (i + 1));
      if (o.core2 && i === 0) {
        // 設定 →「タイトルへ戻る」→ タイトル (セーブありの並び) →「続きから」でまた新核へ
        await send('settings:open;settings:cat:data');
        await frames(page, 4);
        await send('settings:totitle');
        o.backTitle = await onTitle();
        if (o.backTitle) {
          await frames(page, 3);
          o.backHasSave = await hasSave();
          await send('core2:continue');
          o.backCore2 = await inCore2();
        }
        // タイトルの「開拓ツリー」(不具合: 押してもツリーが開かずゲームに入った)。
        // 実績の◆だけ (脱出・酸素切れはまだ) ならボタンは鍵付き。解放してから押すと、ゲームに入って開拓ツリーが開く
        if (o.backCore2) {
          const st = () => page.evaluate(() => window.__wkProbe || {}).catch(() => ({}));
          await send('frontier:earned:3;settings:totitle');
          if (await onTitle()) {
            await frames(page, 3);
            o.treeLockedByAchOnly = ((await st()).titleTree || {}).unlocked === false;
            await send('core2:continue');
            await inCore2();
            await send('frontier:data:3;settings:totitle');
            if (await onTitle()) {
              await frames(page, 3);
              o.treeUnlockedAfterPlay = ((await st()).titleTree || {}).unlocked === true;
              await send('title:treepress');
              o.treeCore2 = await inCore2();
              await frames(page, 10);
              o.treeOpen = (await st()).frontierOpen === true;
              if (!quiet) await shot(page, view, 'core2-title-tree-open');
              await send('frontier:close');
            }
          }
          if (!(o.treeLockedByAchOnly && o.treeUnlockedAfterPlay && o.treeOpen)) res.failure = res.failure || 'タイトルの開拓ツリー: ' + JSON.stringify({ a: o.treeLockedByAchOnly, b: o.treeUnlockedAfterPlay, c: o.treeOpen });
        }
      }
      o.errors = errs.length;
      o.frame = await page.evaluate(() => window.__wkProbe ? window.__wkProbe.frame : -1).catch(() => -2);
      res.opens.push(o);
    }
  } catch (e) {
    res.failure = String(e).slice(0, 300);
  }
  res.errors = errs.slice(0, 6);
  out.core2Real = res;
  log('CORE2REAL ' + JSON.stringify(res).slice(0, 1500));
  await context.close();
}

/**
 * ノッチ・ホームバーのある端末を真似る (Issue #71): safetest=左,上,右,下 (CSS px) で開き、
 * ボタンと文字がその内側に収まっているか (背景は端まで) を測る。スマホの大きさのときだけ。
 */
async function core2SafeCheck(browser, view, out) {
  const ins = [47, 0, 47, 21];
  const context = await browser.newContext({
    viewport: { width: view.width, height: view.height }, deviceScaleFactor: view.dpr,
    isMobile: view.touch, hasTouch: view.touch, userAgent: view.ua,
  });
  const page = await context.newPage();
  const res = {};
  try {
    await page.goto(BASE + '?touchprobe=1&core=2&core2demo=1&safetest=' + ins.join(',') + (view.query || ''), { waitUntil: 'load', timeout: 180000 });
    await page.waitForFunction(() => window.__wkProbe && window.__wkProbe.core2, null, { timeout: 120000, polling: 200 });
    await frames(page, 30); // 0.5 秒ごとの見直しを待つ
    await sleep(1200);
    const f = await full(page);
    const rect = await canvasRect(page);
    const sx = f.screen[0] / rect.width, sy = f.screen[1] / rect.height;
    const L = ins[0] * sx, R = f.screen[0] - ins[2] * sx, B = ins[3] * sy, T = f.screen[1] - ins[1] * sy;
    const outside = [];
    for (const b of f.buttons || []) {
      const [x0, y0, x1, y1] = b.r;
      if (x0 < L - 1 || x1 > R + 1 || y0 < B - 1 || y1 > T + 1) outside.push(b.id);
    }
    res.safe = { L: +L.toFixed(1), R: +R.toFixed(1), B: +B.toFixed(1), T: +T.toFixed(1) };
    res.buttons = (f.buttons || []).length;
    res.outside = outside.slice(0, 10);
    await shot(page, view, 'core2-safe');
  } catch (e) {
    res.failure = String(e).slice(0, 300);
  }
  out.core2Safe = res;
  log('CORE2SAFE ' + JSON.stringify(res));
  await context.close();
}

/**
 * 脱出 (Issue #76): 新しいデータで船を完成させ、確認 → 演出 (BGM 10) → 次の惑星の紹介 → 着陸 まで進める。
 * 開き直しても次の惑星・開拓データが残っていることを見る。
 */
async function core2EscapeCheck(browser, view, out) {
  const errs = [];
  const context = await browser.newContext({
    viewport: { width: view.width, height: view.height }, deviceScaleFactor: view.dpr,
    isMobile: view.touch, hasTouch: view.touch, userAgent: view.ua,
  });
  const page = await context.newPage();
  page.on('pageerror', (e) => errs.push(String(e).slice(0, 500)));
  const res = {};
  const send = async (c) => {
    await page.evaluate((x) => { window.__wkProbeCmd = x; }, c);
    await page.waitForFunction(() => !window.__wkProbeCmd, null, { timeout: 30000, polling: 100 });
  };
  const until = (fn, arg, ms = 20000) => page.waitForFunction(fn, arg, { timeout: ms, polling: 100 }).then(() => true, () => false);
  const st = () => page.evaluate(() => {
    const p = window.__wkProbe;
    return p && p.core2 ? { planet: p.planet, frontier: p.frontier, escapes: p.escapes, escape: p.escape, canEscape: p.canEscape,
      credits: p.credits, shipped: p.shipped, earned: p.earned, bgm: p.bgmPlaying, shipNeed: p.shipNeed,
      frontierUnlocked: p.frontierUnlocked, frontierDot: p.frontierDot, frontierOpen: p.frontierOpen, frontierLv: p.frontierLv, disk: p.disk } : null;
  });
  const enter = async (c) => {
    if (!await until(() => window.__wkProbe && window.__wkProbe.onTitle, null, 120000)) return false;
    await send('title:skip');
    await send(c);
    return until(() => window.__wkProbe && window.__wkProbe.core2, null, 30000);
  };
  try {
    await page.goto(BASE + '?touchprobe=1&core=2' + (view.query || ''), { waitUntil: 'load', timeout: 180000 });
    res.entered = await enter('core2:new:1');
    await send('protocol:pick:0'); // 着陸プロトコル (Issue #132)
    await send('tut:skip;shop:in:1800');
    res.beforeEscape = await st(); // 開拓ツリーは鍵付き (Issue #77)
    await frames(page, 5);
    await shot(page, view, 'core2-frontier-locked');
    await send('complete;closecomplete');
    res.canEscape = await until(() => window.__wkProbe && window.__wkProbe.canEscape);
    await frames(page, 5);
    await shot(page, view, 'core2-escape-button');
    await send('escape:open');
    res.confirm = await until(() => window.__wkProbe && window.__wkProbe.escape === 'confirm');
    await frames(page, 5);
    await shot(page, view, 'core2-escape-confirm');
    await send('escape:go');
    res.show = await until(() => window.__wkProbe && window.__wkProbe.escape === 'show');
    // 打ち上げ演出 (Issue #85): 秒を止めて、場面ごとに写す (点火・離陸・大気圏・分離・脱出！・ワープ)
    for (const sec of ['0.3', '1.6', '2.6', '3.9', '4.7', '5.7']) {
      await send('escape:at:' + sec);
      await frames(page, 3);
      await shot(page, view, 'core2-escape-show-' + sec.replace('.', '_'));
    }
    await send('escape:at:-1');
    // 星図 (Issue #182): 打ち上げのあと。この回 (1 回目) と、見本で 輪が閉じる初回 (5)・2 周目 (6)・やり直し後 (案B: 記録 3 で 1 回目) を写す
    res.starmap = await until(() => window.__wkProbe && window.__wkProbe.escape === 'starmap', null, 30000);
    for (const [q, sec] of [['', '0.3'], ['', '0.9'], ['', '2.0'], ['5', '1.9'], ['5', '3.0'], ['6', '2.0'], ['1:fb:3', '2.0']]) {
      if (q) await send('starmap:q:' + q);
      await send('starmap:at:' + sec);
      await frames(page, 3);
      await shot(page, view, 'core2-starmap-' + (q ? 'q' + q.replace(/:/g, '-') : 'run') + '-' + sec.replace('.', '_'));
    }
    await send('starmap:at:-1');
    res.intro = await until(() => window.__wkProbe && window.__wkProbe.escape === 'intro', null, 30000);
    res.atIntro = await st();
    await frames(page, 5);
    await shot(page, view, 'core2-escape-intro');
    await send('escape:land');
    res.landed = await until(() => window.__wkProbe && window.__wkProbe.core2 && window.__wkProbe.planet === 1 && window.__wkProbe.escape === '', null, 30000);
    await frames(page, 10);
    res.afterLand = await st();
    // 次の惑星でも着陸プロトコルを選ぶ (1 つ持っている。Issue #132)
    res.protoAtLand = await page.evaluate(() => window.__wkProbe && window.__wkProbe.protocols);
    await shot(page, view, 'core2-protocol-pick2');
    await send('protocol:pick:0');
    await frames(page, 6);
    await shot(page, view, 'core2-protocol-got');
    await send('protocol:list');
    await frames(page, 4);
    await shot(page, view, 'core2-protocol-list');
    res.protoAfterPick = await page.evaluate(() => window.__wkProbe && window.__wkProbe.protocols);
    await send('protocol:close');
    await send('shop:in:1800');
    await shot(page, view, 'core2-escape-planet1');
    // 開拓ツリー (Issue #183): 遊んでいる途中にヘッダーから開くと見るだけ。買おうとしても開拓データは減らない
    await send('frontier:open');
    res.frontierOpened = await until(() => window.__wkProbe && window.__wkProbe.frontierOpen);
    await frames(page, 5);
    res.readonlyCanBuy = await page.evaluate(() => window.__wkProbe && window.__wkProbe.frontierCanBuy);
    const dataBefore = (await st()).frontier;
    await send('frontier:sel:la_credits');
    await frames(page, 4);
    await shot(page, view, 'core2-frontier-readonly');
    await send('frontier:buy:la_credits');
    await frames(page, 3);
    res.readonlyKept = (await st()).frontier === dataBefore;
    if (res.readonlyCanBuy !== false || !res.readonlyKept) res.failure = res.failure || '遊んでいる途中の開拓ツリーで買えてしまう (Issue #183)';
    // 開拓ツリー (Issue #77): ゲームの外 (タイトル・酸素切れのあと) と同じ開き方 → 着陸資金を買う → 閉じる。開き直しても段が残ること
    await send('frontier:close;frontier:open:shop');
    await frames(page, 5);
    await shot(page, view, 'core2-frontier-tree');
    await send('frontier:buy:la_credits');
    await frames(page, 5);
    res.afterBuy = await st();
    await shot(page, view, 'core2-frontier-bought');
    await send('frontier:sel:la_vet_mine');
    await frames(page, 5);
    await shot(page, view, 'core2-frontier-poor');
    // マップ (Issue #87 / #121): 追加予定・絞り込み・名前さがし・拡大
    await send('frontier:sel:mg_cap1');
    await frames(page, 4);
    await shot(page, view, 'core2-frontier-planned');
    await send('frontier:filter:2');
    await frames(page, 4);
    await shot(page, view, 'core2-frontier-filter');
    await send('frontier:filter:0;frontier:search:' + encodeURIComponent('船'));
    await frames(page, 4);
    res.searchSel = (await page.evaluate(() => window.__wkProbe && window.__wkProbe.frontierSel)) || null;
    await shot(page, view, 'core2-frontier-search');
    await send('frontier:search:;frontier:zoom:1.6');
    await frames(page, 4);
    await shot(page, view, 'core2-frontier-zoom');
    // 8方向の全体 (大ノードが見えるように開拓データを足して、各方向の入口を1段ずつ)
    await send('frontier:center;frontier:data:400');
    for (const id of ['ev_special', 'sh_stock', 'sp_sale', 'mg_tech', 'ln_speed', 'gd_fault', 'rr_finder', 'sh_reroll', 'mg_refund', 'gd_weather', 'rr_epic'])
      await send('frontier:buy:' + id);
    await send('frontier:sel:hub');
    await frames(page, 5);
    await shot(page, view, 'core2-frontier-map8');
    // 実績 (一覧とお知らせ)
    await send('ach:grant:ach_protocol5');
    await frames(page, 2); // お知らせは4秒で消える (CI のフレームは遅い)
    await shot(page, view, 'core2-ach-toast');
    await send('ach:open');
    await frames(page, 5);
    res.ach = (await page.evaluate(() => window.__wkProbe && window.__wkProbe.ach)) || null;
    await shot(page, view, 'core2-ach-list');
    await send('ach:close;frontier:close');
    await send('ach:escape:ach_spare:ach_comeback');
    await frames(page, 2);
    await shot(page, view, 'core2-ach-land');
    // 保存の中身 (メモリ上のファイル) を確かめてから、書き出しを待って開き直す
    await send('disk');
    await frames(page, 3);
    res.diskBeforeReload = (await st()).disk || null;
    await sleep(3000);
    await page.reload({ waitUntil: 'load', timeout: 180000 });
    res.reEntered = await enter('core2:continue');
    await frames(page, 10);
    res.afterReload = await st();
    await send('disk');
    await frames(page, 3);
    res.diskAfterReload = (await st()).disk || null;
  } catch (e) {
    res.failure = String(e).slice(0, 300);
  }
  res.errors = errs.slice(0, 4);
  out.core2Escape = res;
  log('CORE2ESC ' + JSON.stringify(res));
  await context.close();
}

/**
 * 特殊イベント (Issue #94〜#117): 知らせの札 → ミニゲーム → 結果、店、効いている間の帯、イベントの予報。
 * 撮るのは 19.5:9 の 1 つの画面だけ (core2-sp の別ジョブ。脱出の確かめと同じジョブだと 12 分に収まらない)。
 */
async function core2SpecialCheck(browser, view, out) {
  const errs = [];
  const context = await browser.newContext({
    viewport: { width: view.width, height: view.height }, deviceScaleFactor: view.dpr,
    isMobile: view.touch, hasTouch: view.touch, userAgent: view.ua,
  });
  const page = await context.newPage();
  page.on('pageerror', (e) => errs.push(String(e).slice(0, 500)));
  const res = {};
  const send = async (c) => {
    await page.evaluate((x) => { window.__wkProbeCmd = x; }, c);
    await page.waitForFunction(() => !window.__wkProbeCmd, null, { timeout: 30000, polling: 100 });
  };
  const until = (fn, arg, ms = 20000) => page.waitForFunction(fn, arg, { timeout: ms, polling: 100 }).then(() => true, () => false);
  const sp = async (c, n, label) => { await send(c); await frames(page, n); if (label) await shot(page, view, label); };
  try {
    const t0 = Date.now();
    await page.goto(BASE + '?touchprobe=1&core=2' + (view.query || ''), { waitUntil: 'load', timeout: 180000 });
    res.entered = await until(() => window.__wkProbe && window.__wkProbe.onTitle, null, 120000);
    out.bootSeconds = +((Date.now() - t0) / 1000).toFixed(1);
    await send('title:skip');
    await send('core2:new:1');
    res.entered = res.entered && await until(() => window.__wkProbe && window.__wkProbe.core2, null, 30000);
    await send('protocol:pick:0');
    await send('tut:skip;shop:in:1800');
    await frames(page, 5);
    // 来たときのポップアップ: 出ている間は時間が止まる。閉じると札が出る
    await sp('rich;sp:intro;sp:start:signal', 3, 'core2-sp-intro');
    res.introStops = await page.evaluate(() => !!(window.__wkProbe && window.__wkProbe.special && window.__wkProbe.special.intro && window.__wkProbe.special.open));
    await sp('sp:ok', 3, 'core2-sp-banner');
    await sp('sp:accept', 3);
    // 信号の解読のあいだも工場は動く (Issue #96 の答え): 出荷数が増えるか
    const shipAt = async () => page.evaluate(() => (window.__wkProbe && window.__wkProbe.shipped) || 0);
    const ship0 = await shipAt();
    await page.waitForTimeout(2500);
    res.signalShipped = +((await shipAt()) - ship0).toFixed(1);
    await sp('sp:at:2.4', 2, 'core2-sp-signal');
    await sp('sp:game:ok', 3, 'core2-sp-result');
    await sp('sp:close;sp:start:crystal;sp:accept', 3);
    await sp('sp:at:4.5', 2, 'core2-sp-crystal');
    await sp('sp:game:ok;sp:close;sp:start:raid', 3, 'core2-sp-raid');
    await sp('sp:accept', 3);
    await sp('sp:at:3.2', 2, 'core2-sp-raidgame');
    await sp('sp:game:ng;sp:close;sp:start:blackhole;sp:accept', 3);
    await sp('sp:at:2', 2, 'core2-sp-blackhole');
    await sp('sp:game:ok;sp:close;sp:start:gamble;sp:accept', 4, 'core2-sp-gamble');
    await sp('sp:game:ok;sp:close;sp:start:tower', 3);
    await sp('sp:ship:0.5', 3, 'core2-sp-tower');
    await sp('sp:start:whale;sp:tick:3', 5, 'core2-sp-whale');
    await sp('sp:start:eclipse;sp:tick:5', 3, 'core2-sp-eclipse');
    // 重力異常 (Issue #236): 前兆 (前ぶれの 2.5 秒) → 来た (Active の 0.4 秒) → 効いている (3.9 秒 = 2 小節目の頭のすぐあと。沈みが濃い)。
    // 下の沈みと浮いた部品が文字を隠さないか・はみ出さないかを写真で見る (写真は 16:9・21:9・1280x800)
    await sp('sp:end;sp:start:gravity;sp:tick:2.5', 3, 'core2-sp-gravity-omen');
    await sp('sp:tick:2.9', 3, 'core2-sp-gravity-arrive');
    await sp('sp:tick:3.5', 3, 'core2-sp-gravity-active');
    // 宇宙ゴミ: 帯の「ゴミを片付ける」で 1 つ片付けると Cr (Issue #114 の答え)
    await sp('sp:end;sp:start:debris;sp:tick:1', 3);
    const cr0 = await page.evaluate(() => (window.__wkProbe && window.__wkProbe.credits) || 0);
    await sp('sp:charge;sp:charge', 3, 'core2-sp-debris');
    res.debrisCr = +((await page.evaluate(() => (window.__wkProbe && window.__wkProbe.credits) || 0)) - cr0).toFixed(0);
    // 商船団 (Issue #266): 前兆 (6 秒の途中) → 来た (前兆の直後) → 札のあと船団が渡る → 取引の窓 → 出発間際
    await sp('sp:end;sp:start:convoy;sp:tick:3.5', 3, 'core2-sp-convoy-omen');
    await sp('sp:tick:2.6', 3, 'core2-sp-convoy-arrive');
    await sp('sp:tick:3', 3, 'core2-sp-convoy-banner');
    await sp('sp:accept', 4, 'core2-sp-convoy');
    await sp('sp:tick:6', 3, 'core2-sp-convoy-pass');
    await sp('sp:tick:14', 3, 'core2-sp-convoy-late');
    await sp('sp:close;sp:start:blackmarket;sp:accept', 4, 'core2-sp-blackmarket');
    await sp('sp:close;sp:start:shady;sp:accept', 3);
    await sp('sp:buy:sh_oil;sp:buy:sh_o2', 3, 'core2-sp-shady');
    await sp('sp:close;sp:held', 4, 'core2-sp-held');
    await sp('sp:use:sh_o2;sp:close', 3);
    // イベントの予報 (開拓ツリー): 30 秒以内に来る特殊イベントを右上の札に出す
    await sp('sp:end;sp:forecast', 4, 'core2-sp-forecast');
    res.forecast = (await page.evaluate(() => window.__wkProbe && window.__wkProbe.special)) || null;
    await sp('sp:end', 1);
    res.special = (await page.evaluate(() => window.__wkProbe && window.__wkProbe.special)) || null;
  } catch (e) {
    res.failure = String(e).slice(0, 300);
  }
  res.errors = errs.slice(0, 4);
  out.core2Special = res;
  log('CORE2SP ' + JSON.stringify(res));
  await context.close();
}

/**
 * 施設ブースト (モック Tools/design-mock-facility-boost): タイルの札 → 確認 → ミニゲーム 5 種 → 成功 (金の枠と ×3) / 失敗のお知らせ。
 * 1 ラウンド 1 回 (成功のあとは札が消える)・ミニゲーム中は止まることも見る。19.5:9 の core2-sp ジョブ。
 */
async function core2BoostCheck(browser, view, out) {
  const errs = [];
  const context = await browser.newContext({
    viewport: { width: view.width, height: view.height }, deviceScaleFactor: view.dpr,
    isMobile: view.touch, hasTouch: view.touch, userAgent: view.ua,
  });
  const page = await context.newPage();
  page.on('pageerror', (e) => errs.push(String(e).slice(0, 500)));
  const res = {};
  const send = async (c) => {
    await page.evaluate((x) => { window.__wkProbeCmd = x; }, c);
    await page.waitForFunction(() => !window.__wkProbeCmd, null, { timeout: 30000, polling: 100 });
  };
  const until = (fn, arg, ms = 20000) => page.waitForFunction(fn, arg, { timeout: ms, polling: 100 }).then(() => true, () => false);
  const fb = async (c, n, label) => { await send(c); await frames(page, n); if (label) await shot(page, view, label); };
  const boost = () => page.evaluate(() => window.__wkProbe && window.__wkProbe.boost);
  try {
    await page.goto(BASE + '?touchprobe=1&core=2' + (view.query || ''), { waitUntil: 'load', timeout: 180000 });
    res.entered = await until(() => window.__wkProbe && window.__wkProbe.onTitle, null, 120000);
    await send('title:skip');
    await send('core2:new:1');
    res.entered = res.entered && await until(() => window.__wkProbe && window.__wkProbe.core2, null, 30000);
    await send('protocol:pick:0');
    await send('tut:skip;shop:in:1800');
    await fb('rich', 5, 'core2-fb-tiles');
    res.start = await boost();
    await fb('fb:pick', 3, 'core2-fb-pick');
    await fb('fb:go:weld', 3, 'core2-fb-ready');
    res.ready = await boost();
    await fb('fb:start;fb:at:1.3', 2, 'core2-fb-weld');
    // 撮るのに時間がかかり、溶接の制限時間が切れていることがある。挑戦し直してすぐ測る・クリアする
    await send('fb:lose;fb:reset;fb:pick;fb:go:weld;fb:start');
    // ミニゲームの間は止まっている (酸素が減らない)
    const ox0 = await page.evaluate(() => window.__wkProbe && window.__wkProbe.oxygen && window.__wkProbe.oxygen.left);
    await frames(page, 10);
    const ox1 = await page.evaluate(() => window.__wkProbe && window.__wkProbe.oxygen && window.__wkProbe.oxygen.left);
    res.pausedOxygen = [ox0, ox1];
    res.openWhileMeasured = (await boost() || {}).open;
    await fb('fb:win', 4, 'core2-fb-win');
    res.win = await boost();
    if (!res.win || !(res.win.left > 0)) res.failure = 'クリアしてもブーストが効いていない';
    await fb('fb:tick:6', 3, 'core2-fb-active');
    for (const [g, at] of [['wire', 1.2], ['press', 1.5], ['seq', 0.9], ['catch', 2.6]]) {
      await fb('fb:reset;fb:pick;fb:go:' + g + ';fb:start;fb:at:' + at, 3, 'core2-fb-' + g);
      await send('fb:lose');
    }
    await frames(page, 3);
    await shot(page, view, 'core2-fb-lose');
    res.lose = await boost();
  } catch (e) {
    res.failure = String(e).slice(0, 300);
  }
  res.errors = errs.slice(0, 4);
  out.core2Boost = res;
  log('CORE2FB ' + JSON.stringify(res));
  await context.close();
}

/**
 * 最初の案内 (Issue #72。作り直しの手順。施設ブーストを足して 9 手順): 新しいデータ (まっさらなページ) で ?core=2 を始め、
 * 着陸プロトコル → ショップ → Cr → マージ → 施設ブースト → 酸素 → 障害 → 災害 → 特殊イベント → 案内おわり (3 秒) を順に進める。
 * スキップの確認、開き直して「続きから」では出ないこと、別のスロットの「はじめから」ではまた出ること (Issue #75)、
 * 設定の「案内をもう一度見る」も見る。
 */
async function core2TutorialCheck(browser, view, out) {
  const errs = [];
  const context = await browser.newContext({
    viewport: { width: view.width, height: view.height }, deviceScaleFactor: view.dpr,
    isMobile: view.touch, hasTouch: view.touch, userAgent: view.ua,
  });
  const page = await context.newPage();
  page.on('pageerror', (e) => errs.push(String(e).slice(0, 500)));
  const res = { steps: [] };
  const send = async (c) => {
    await page.evaluate((x) => { window.__wkProbeCmd = x; }, c);
    await page.waitForFunction(() => !window.__wkProbeCmd, null, { timeout: 30000, polling: 100 });
  };
  const until = (fn, arg, ms = 20000) => page.waitForFunction(fn, arg, { timeout: ms, polling: 100 }).then(() => true, () => false);
  const tut = () => page.evaluate(() => {
    const p = window.__wkProbe;
    if (!p || !p.core2) return null;
    return { step: p.tut, ring: p.tutRing, coach: p.tutCoach, ask: p.tutAsk, count: p.tutCountdown, replay: p.tutReplay,
      paused: p.oxygen ? p.oxygen.paused : null, left: p.oxygen ? p.oxygen.left : null, shop: p.shop ? p.shop.open : null,
      weather: p.weather ? p.weather.now : null, fault: p.fault ? p.fault.stage : null };
  });
  const waitStep = (n) => until((k) => window.__wkProbe && window.__wkProbe.core2 && window.__wkProbe.tut === k, n);
  const enter = async (c) => {
    if (!await until(() => window.__wkProbe && window.__wkProbe.onTitle, null, 120000)) return false;
    await send('title:skip');
    await send(c);
    return until(() => window.__wkProbe && window.__wkProbe.core2, null, 30000);
  };
  const note = async (label) => { await frames(page, 5); res.steps.push({ label, ...(await tut()) }); await shot(page, view, 'core2-tut-' + label); };
  try {
    await page.goto(BASE + '?touchprobe=1&core=2' + (view.query || ''), { waitUntil: 'load', timeout: 180000 });
    res.entered = await enter('core2:new:1');
    await frames(page, 10);
    // はじめから: 着陸プロトコルを選ぶ画面の上から案内が始まる (手順1)
    res.pickOpen = await page.evaluate(() => window.__wkProbe && window.__wkProbe.protocols ? window.__wkProbe.protocols.picking : null);
    await note('1-protocol');
    await send('protocol:pick:0');
    res.toShop = await waitStep(2);
    await until(() => window.__wkProbe && window.__wkProbe.shop && window.__wkProbe.shop.open, null, 5000);
    await note('2-shop');
    // 案内の設備を買うまでは閉じない
    await send('shop:close');
    await frames(page, 3);
    res.closeBlocked = await tut();
    await send('shop:buy:0');
    await frames(page, 3);
    await send('shop:close');
    // パズル配置の手順 (Issue #294): 置く・回す・つなぐ (1 つの手順) → 隣接ボーナス → マージ。条件を満たすまで「次へ」は出ない
    res.toConnect = await waitStep(3);
    await note('3-connect');
    await send('board:auto'); // 買った設備を盤へ置く (遊ぶ人は長押しで選んでタップして置く。ここでは置く操作の結果だけ作る)
    await frames(page, 3);
    await send('tut:next'); // 置いてつながっていれば「次へ」が出ている (切れていると進まない)
    res.toAdjacency = await waitStep(4);
    await note('4-adjacency');
    await send('tut:next');
    res.toMerge = await waitStep(5);
    await note('5-merge');
    await send('merge:Mine');
    res.toCredits = await waitStep(6);
    await note('6-credits');
    await send('tut:next');
    res.toBoost = await waitStep(7);
    await note('7-boost');
    await send('tut:next');
    res.toOxygen = await waitStep(8);
    await note('8-oxygen');
    await send('tut:next');
    res.toFault = await waitStep(9);
    await note('9-fault');
    await send('tut:next');
    res.toWeather = await waitStep(10);
    await note('10-weather');
    await send('tut:next');
    res.toSpecial = await waitStep(11);
    await note('11-special');
    // スキップの確認 →「案内を続ける」
    await send('tut:ask');
    await note('skip-ask');
    await send('tut:stay');
    await frames(page, 2);
    res.afterStay = await tut();
    await send('tut:next');
    res.done = await waitStep(12);
    await note('done');
    // 3 秒数えてから酸素が動き出す
    res.started = await until(() => window.__wkProbe && window.__wkProbe.oxygen && !window.__wkProbe.oxygen.paused && !window.__wkProbe.tutCountdown, null, 8000);
    res.afterDone = await tut();
    // ショップのあとのカウントダウン: Design のカウントダウン音 (Tools/countdown) で 3・2・1・発進。
    // sounds は鳴らした音の名前 (新しい順)。発進のあとは countdown_go,countdown_1,countdown_3,countdown_3 になる
    {
      const cd = () => page.evaluate(() => (window.__wkProbe && window.__wkProbe.shopHold) || null);
      const cdIs = (k) => until((x) => window.__wkProbe && window.__wkProbe.shopHold && window.__wkProbe.shopHold.text === x, k, 4000);
      await send('shop:open');
      await until(() => window.__wkProbe && window.__wkProbe.shop && window.__wkProbe.shop.open, null, 5000);
      await send('shop:close');
      res.cd3 = (await cdIs('3')) ? await cd() : null;
      await shot(page, view, 'core2-countdown-3');
      res.cdGo = (await until(() => window.__wkProbe && window.__wkProbe.shopHold && window.__wkProbe.shopHold.go, null, 6000)) ? await cd() : null;
      await shot(page, view, 'core2-countdown-go');
      await until(() => window.__wkProbe && window.__wkProbe.shopHold && !window.__wkProbe.shopHold.go, null, 4000);
      res.cdEnd = await cd();
      res.cdOk = !!(res.cdEnd && res.cdEnd.sounds.startsWith('countdown_go,countdown_1,countdown_3,countdown_3'));
    }
    // 設定の「案内をもう一度見る」(全部「次へ」。スキップで終える)
    await send('tut:replay');
    await frames(page, 3);
    res.replay = await tut();
    await send('tut:next');
    await frames(page, 3);
    res.replay2 = await tut();
    await send('tut:skip');
    await frames(page, 2);
    res.replayEnd = await tut();
    // 開き直して「続きから」: もう出さない
    await page.reload({ waitUntil: 'load', timeout: 180000 });
    res.reEntered = await enter('core2:continue');
    await frames(page, 10);
    res.afterReload = await tut(); // 終えたデータでは 3 秒の数えも出さない (count:false)
    // 設定で「案内をもう一度見る」(次のランで見る) を選び、タイトルへ戻る
    await send('settings:open;settings:set:tutnext:1;settings:cat:data');
    await frames(page, 4);
    await send('settings:totitle');
    res.slotsOnTitle = await until(() => window.__wkProbe && window.__wkProbe.onTitle && !window.__wkProbe.core2, null, 60000)
      ? await page.evaluate(() => window.__wkProbe.titleSlots) : null;
    await send('title:skip');
    await frames(page, 5);
    await shot(page, view, 'core2-title-data');
    // タイトルの設定 (タイトル版): データのグループに「保存中のラン」(見るだけ)
    await send('tset:open;tset:cat:data');
    await frames(page, 4);
    await shot(page, view, 'core2-title-settings-data');
    res.titleSettings = await page.evaluate(() => window.__wkProbe.tset || null);
    // タイトルの「すべてのデータを消す」(Issue #190): 確かめに消えるものが並ぶ (押さずに閉じる)
    await send('tset:ask:wipe');
    await frames(page, 2);
    await shot(page, view, 'core2-title-settings-wipe');
    res.titleWipeAsk = await page.evaluate(() => window.__wkProbe.tset ? window.__wkProbe.tset.confirm : null);
    await send('tset:cancel');
    await send('tset:close');
    await frames(page, 2);
    // 「新しく発進」: 確認のダイアログ →「消して新しく発進」。開拓ツリー・記録は残り、選んでおいたので案内は手順1から
    await send('core2:restart');
    await frames(page, 3);
    await shot(page, view, 'core2-title-restart');
    res.newConfirm = await page.evaluate(() => !!(window.__wkProbe && window.__wkProbe.titleNewConfirm));
    res.newSlot2 = await enter('core2:restartyes');
    await frames(page, 10);
    res.slot2 = await page.evaluate(() => window.__wkProbe ? { slot: window.__wkProbe.slot, step: window.__wkProbe.tut, coach: window.__wkProbe.tutCoach, planet: window.__wkProbe.planet } : null);
    // スキップ (確認つき)
    await send('tut:ask');
    await frames(page, 2);
    await send('tut:yes');
    await frames(page, 3);
    res.skipped = await tut();
    // 設定のデータ「いまのランをやめる」→ タイトルは「発進」(続きは無い)・タイトルの設定は「保存中のランはありません」
    await send('settings:ask:quit');
    await frames(page, 3);
    res.quitAsk = await page.evaluate(() => window.__wkProbe && window.__wkProbe.set ? window.__wkProbe.set.confirm : null);
    await send('settings:yes');
    res.quitTitle = await until(() => window.__wkProbe && window.__wkProbe.onTitle && !window.__wkProbe.core2, null, 60000)
      ? await page.evaluate(() => ({ hasSave: window.__wkProbe.titleHasSave, runOver: window.__wkProbe.titleRunOver, tree: window.__wkProbe.titleTree })) : null;
    await send('title:skip;tset:open;tset:cat:data');
    await frames(page, 4);
    await shot(page, view, 'core2-title-settings-none');
    await send('tset:close');
    // 「発進」で新しいラン (惑星0)。案内は終えた (スキップした) ので出さない
    res.relaunch = await enter('core2:continue');
    await frames(page, 10);
    res.relaunched = await page.evaluate(() => window.__wkProbe ? { planet: window.__wkProbe.planet, step: window.__wkProbe.tut } : null);
  } catch (e) {
    res.failure = String(e).slice(0, 300);
  }
  res.errors = errs.slice(0, 4);
  out.core2Tutorial = res;
  log('CORE2TUT ' + JSON.stringify(res));
  await context.close();
}

/**
 * オープニングムービー (モック Tools/design-mock-opening): まっさらなページで ?core=2 を開くと、タイトルの上で自動で流れる
 * (確かめ用のページでは opening=1 のときだけ)。場面ごとに止めて撮り、2 段階のスキップ (1 回目で「スキップ」、2 回目で飛ばす)、
 * 開き直すと流れない (見たことが残る)、タイトルの設定から「もう一度見る」を確かめる。
 */
async function core2OpeningCheck(browser, view, out) {
  const errs = [];
  const context = await browser.newContext({
    viewport: { width: view.width, height: view.height }, deviceScaleFactor: view.dpr,
    isMobile: view.touch, hasTouch: view.touch, userAgent: view.ua,
  });
  const page = await context.newPage();
  page.on('pageerror', (e) => errs.push(String(e).slice(0, 500)));
  const res = { shots: [] };
  const send = async (c) => {
    await page.evaluate((x) => { window.__wkProbeCmd = x; }, c);
    await page.waitForFunction(() => !window.__wkProbeCmd, null, { timeout: 30000, polling: 100 });
  };
  const until = (fn, arg, ms = 20000) => page.waitForFunction(fn, arg, { timeout: ms, polling: 100 }).then(() => true, () => false);
  const op = () => page.evaluate(() => window.__wkProbe ? window.__wkProbe.opening : null);
  const url = BASE + '?touchprobe=1&core=2&opening=1' + (view.query || '');
  try {
    await page.goto(url, { waitUntil: 'load', timeout: 180000 });
    res.autoplay = await until(() => window.__wkProbe && window.__wkProbe.opening && window.__wkProbe.opening.playing, null, 120000);
    res.first = await op();
    // 場面ごとに止めて撮る (警報・不時着・目覚め・調査・工場・船・発進・タイトル)
    for (const t of [1.0, 5.9, 9.5, 11.8, 18.5, 22.5, 25.3, 27.5, 29.5]) {
      await send('opening:at:' + t);
      await frames(page, 3);
      const label = 'core2-opening-' + String(Math.round(t * 10)).padStart(3, '0');
      await shot(page, view, label);
      res.shots.push({ t, ...(await op()) });
    }
    // 2 段階のスキップ: 1 回目は「スキップ」が出るだけ、2 回目で飛ばしてタイトルへ
    await send('opening:at:12');
    await send('opening:tap');
    await frames(page, 6);
    res.tap1 = await op();
    await shot(page, view, 'core2-opening-skip');
    await send('opening:tap');
    res.closed = await until(() => window.__wkProbe && window.__wkProbe.opening && !window.__wkProbe.opening.playing, null, 10000);
    res.title = await page.evaluate(() => window.__wkProbe ? { onTitle: window.__wkProbe.onTitle, opening: window.__wkProbe.opening } : null);
    // 開き直すと流れない (見たことが残る)
    await page.goto(url, { waitUntil: 'load', timeout: 180000 });
    await until(() => window.__wkProbe && window.__wkProbe.onTitle, null, 120000);
    await frames(page, 30);
    res.reload = await op();
    // タイトルの設定 (ゲーム) の「オープニングをもう一度見る」
    await send('title:skip;tset:open;tset:cat:game');
    await frames(page, 4);
    await shot(page, view, 'core2-title-settings-game');
    await send('tset:opening');
    res.rewatch = await until(() => window.__wkProbe && window.__wkProbe.opening && window.__wkProbe.opening.playing, null, 10000);
    await send('opening:end');
    res.rewatchEnd = await until(() => window.__wkProbe && window.__wkProbe.opening && !window.__wkProbe.opening.playing, null, 10000);
    res.afterRewatch = await page.evaluate(() => window.__wkProbe ? { tsetOpen: window.__wkProbe.tset ? window.__wkProbe.tset.open : null, opening: window.__wkProbe.opening } : null);
  } catch (e) {
    res.failure = String(e).slice(0, 300);
  }
  res.errors = errs.slice(0, 4);
  out.core2Opening = res;
  log('CORE2OPENING ' + JSON.stringify(res));
  await context.close();
}

/** 新核の縦切りの確かめを、専用のページを開いて行う (旧核の確かめとは別のページ)。 */
async function runCore2(browser, view, errors, out) {
  // core2 = 全部。重い画面 (19.5:9 @3) は core2-flow (入口・案内) ・core2-esc (脱出)・core2-main (本編の画面) のジョブに分ける
  const flow = PARTS.has('core2') || PARTS.has('core2-flow');
  const main = PARTS.has('core2') || PARTS.has('core2-main');
  if (flow) await runCore2Flow(browser, view, out);
  // 脱出はスマホの大きさだけ。19.5:9 では core2-esc (別ジョブ) に分ける (core2-flow に入れると 12 分を超える。2026-12-13)
  if ((PARTS.has('core2') || PARTS.has('core2-esc')) && view.touch && view.width < 1000) {
    try { await core2EscapeCheck(browser, view, out); } catch (e) { out.core2Escape = { failure: String(e).slice(0, 300) }; }
  }
  if (main) await runCore2Main(browser, view, errors, out);
  // オープニングムービーは core2-op (19.5:9 の別ジョブ) だけ。core2-flow や core2 (全部) の画面に入れると 12 分を超える
  if (PARTS.has('core2-op')) {
    try { await core2OpeningCheck(browser, view, out); } catch (e) { out.core2Opening = { failure: String(e).slice(0, 300) }; }
  }
  // 特殊イベントの写真は 19.5:9 の core2-sp ジョブだけ
  if (PARTS.has('core2-sp')) { try { await core2SpecialCheck(browser, view, out); } catch (e) { out.core2Special = { failure: String(e).slice(0, 300) }; } }
  if (PARTS.has('core2-sp')) { try { await core2BoostCheck(browser, view, out); } catch (e) { out.core2Boost = { failure: String(e).slice(0, 300) }; } }
}

async function runCore2Flow(browser, view, out) {
  try { await core2RealStart(browser, view, out); } catch (e) { out.core2Real = { failure: String(e).slice(0, 300) }; }
  if (view.touch) { try { await core2SafeCheck(browser, view, out); } catch (e) { out.core2Safe = { failure: String(e).slice(0, 300) }; } }
  if (view.touch) { try { await core2TutorialCheck(browser, view, out); } catch (e) { out.core2Tutorial = { failure: String(e).slice(0, 300) }; } }
}

async function runCore2Main(browser, view, errors, out) {
  const { context, page } = await openPage(browser, view, errors);
  const boot = out.bootSeconds;
  try {
    checkDeadline('新核の縦切り');
    await core2Check(page, view, out);
  } catch (e) {
    out.failure = (out.failure ? out.failure + ' / ' : '') + 'core2: ' + String(e).slice(0, 300);
    try { await shot(page, view, 'core2-failure'); } catch { /* 撮れなくても続ける */ }
  }
  if (boot !== undefined) out.bootSeconds = Math.max(boot, out.bootSeconds ?? 0);
  await context.close();
}

const MAIN_PARTS = ['screens', 'touch', 'pinch'];

async function runView(browser, view) {
  const errors = [];
  const parts = [...PARTS];
  const out = { view: view.name, job: JOB, parts, errors, touch: [], layout: {} };
  const t0 = Date.now();
  if (['core2', 'core2-flow', 'core2-main', 'core2-sp', 'core2-op', 'core2-esc'].some((x) => PARTS.has(x))) await runCore2(browser, view, errors, out);
  if (MAIN_PARTS.some((x) => PARTS.has(x))) await runMain(browser, view, errors, out, t0);
  for (const [part, fn] of [['portrait', portraitCheck], ['early', earlyCheck]]) {
    if (!PARTS.has(part)) continue;
    try {
      checkDeadline(part === 'portrait' ? '縦画面の表示' : '起動直後のタップ');
      out[part] = await fn(browser, view, errors);
    } catch (e) {
      out.failure = (out.failure ? out.failure + ' / ' : '') + String(e).slice(0, 300);
    }
  }
  out.seconds = +((Date.now() - t0) / 1000).toFixed(1);
  return out;
}

/** 画面写真・大きさ・タップ・ピンチ・ツリー (1 つのページで順に)。 */
async function runMain(browser, view, errors, out, t0) {
  const { context, page } = await openPage(browser, view, errors);
  try {
    await boot(page, view);
    out.bootSeconds = +((Date.now() - t0) / 1000).toFixed(1);
    await frames(page, 3);
    if (PARTS.has('screens')) {
      await shot(page, view, 'title-intro'); // 登場の演出の途中
      await cmd(page, 'title:skip', 3);
      await shot(page, view, 'title');
    }

    // はじめから → 惑星の名前を聞く
    await cmd(page, 'newgame:1', 5);
    await page.waitForFunction(() => window.__wkProbe && window.__wkProbe.inGame, null, { timeout: 30000 });
    await frames(page, 2);
    const st = await probeState(page);
    out.namePrompt = { open: st.namePanel, text: st.nameText };
    if (PARTS.has('screens')) await shot(page, view, 'name-prompt');
    await cmd(page, 'closename', 3);
    if (PARTS.has('screens')) {
      await frames(page, 2);
      await shot(page, view, 'mining-tutorial');
      const f = await full(page);
      out.layout['mining-tutorial'] = measureLayout(f, await canvasRect(page));
      out.resStart = f.res; // 資源リストに出ている行 (はじめ。鉄鉱石だけのはず)
    }

    await cmd(page, 'tutorial:off', 3);
    if (PARTS.has('touch')) {
      for (const [stage, z] of TOUCH_LABELS) {
        if (onlyLabels && !onlyLabels.includes(`${stage}-${z}`)) continue;
        checkDeadline(`タップ ${stage}-${z}`);
        await cmd(page, `stage:${stage};zoom:${z}`, 4);
        await frames(page, 1);
        out.touch.push(await touchCheck(page, view, `${stage}-${z}`));
      }
    }
    if (PARTS.has('pinch') && view.touch) {
      checkDeadline('ピンチ');
      await cmd(page, 'stage:Mining;zoom:default', 4);
      out.pinch = await pinchCheck(page, view, context);
    }

    if (PARTS.has('screens')) {
      // 収取場所とベルト・アップグレード画面の見た目 (お金を足して置く)
      checkDeadline('収取場所の画面');
      await cmd(page, 'rich;stage:Smelting;place:Smelter:1:1;place:Smelter:2:1;place:Smelter:4:4;zoom:default', 4);
      await cmd(page, 'stage:Smelting;place:Belt:4:5;place:Belt:4:6;place:Belt:4:7;stock:1:1:120;stock:2:1:5000', 4);
      await frames(page, 2);
      await shot(page, view, 'smelting-stock');
      {
        const f = await full(page);
        out.layout['smelting-stock'] = measureLayout(f, await canvasRect(page));
        out.resRich = f.res;
      }
      checkDeadline('アップグレードの画面');
      await cmd(page, 'upgrade:open', 4);
      await frames(page, 2);
      await shot(page, view, 'upgrade');
      out.layout['upgrade'] = measureLayout(await full(page), await canvasRect(page));
      checkDeadline('ツリー');
      // ツリーの画面が無い版 (第4弾より前のビルド) では飛ばす
      if ((await probeState(page)).tree) out.tree = await treeCheck(page, view, context, out);
      checkDeadline('カラムを畳んだ画面');
      await cmd(page, 'upgrade:close;collapse:both', 4);
      await frames(page, 2);
      await shot(page, view, 'collapsed');
      out.layout['collapsed'] = measureLayout(await full(page), await canvasRect(page));
      await cmd(page, 'collapse:none', 3);
    }
  } catch (e) {
    out.failure = String(e).slice(0, 400);
    try { await shot(page, view, 'failure'); } catch { /* 撮れなくても続ける */ }
  }
  await context.close();
}

// ---- まとめ (Summary の表) ----

const VIEW_ORDER = VIEWS.map((v) => v.name);
const LABEL_ORDER = TOUCH_LABELS.map(([a, b]) => `${a}-${b}`);

/** 端末ごとに、ジョブ (部分) に分かれた結果を 1 つにまとめる。 */
function mergeByView(parts) {
  const byView = new Map();
  for (const r of parts) {
    if (!byView.has(r.view)) byView.set(r.view, { view: r.view, errors: [], touch: [], layout: {}, jobs: [] });
    const m = byView.get(r.view);
    m.jobs.push({ job: r.job, parts: r.parts, seconds: r.seconds, boot: r.bootSeconds, setup: r.setupSeconds, failure: r.failure });
    m.errors.push(...(r.errors || []));
    m.touch.push(...(r.touch || []));
    Object.assign(m.layout, r.layout || {});
    for (const k of ['namePrompt', 'pinch', 'tree', 'resStart', 'resRich', 'portrait', 'early', 'core2']) if (r[k] !== undefined && m[k] === undefined) m[k] = r[k];
    if (r.bootSeconds !== undefined) m.bootSeconds = m.bootSeconds === undefined ? r.bootSeconds : Math.max(m.bootSeconds, r.bootSeconds);
    if (r.failure) m.failure = (m.failure ? m.failure + ' / ' : '') + `${r.job || ''} ${r.failure}`.trim();
  }
  const merged = [...byView.values()];
  merged.sort((a, b) => VIEW_ORDER.indexOf(a.view) - VIEW_ORDER.indexOf(b.view));
  for (const m of merged) m.touch.sort((a, b) => LABEL_ORDER.indexOf(a.label) - LABEL_ORDER.indexOf(b.label));
  return merged;
}

function summaryMarkdown(results, parts) {
  const lines = ['### 画面とタッチの確かめ (ui-probe)', ''];
  lines.push('| 端末 | 起動 s | 名前の初期値 | タップ 正/誤/無反応 (別の部品が反応) | 窓の中で押せないマス | 窓の外で押せるマス | ピンチ後の勝手なタップ | 最小ボタン高 (CSS px) | 最小文字 (CSS px) | はみ出し/重なり |');
  lines.push('|---|---:|---|---|---:|---:|---|---:|---:|---|');
  for (const r of results) {
    const t = r.touch.reduce((a, x) => ({ ok: a.ok + x.ok, wrong: a.wrong + x.wrong, none: a.none + x.none, bin: a.bin + x.blockedInsideWindow, hout: a.hout + (x.hittableOutsideWindow ?? 0), inc: a.inc + (x.incidents ? x.incidents.length : 0) }), { ok: 0, wrong: 0, none: 0, bin: 0, hout: 0, inc: 0 });
    const lay = r.layout['mining-tutorial'] || {};
    const issues = Object.entries(r.layout).map(([k, v]) => `${k}: 画面外ボタン ${v.offscreenButtons.length}・重なり ${v.coveredButtons.length}・文字はみ出し ${v.overflowingTexts.length} (スクロールの外 ${v.scrolledButtons ?? 0})`).join('<br>');
    const fail = r.failure ? `<br>**止まった**: ${r.failure}` : '';
    lines.push(`| ${r.view} | ${r.bootSeconds ?? '-'} | ${r.namePrompt ? (r.namePrompt.open ? r.namePrompt.text : '出ない') : '-'} | ${t.ok}/${t.wrong}/${t.none} (${t.inc}) | ${t.bin} | ${t.hout} | ${r.pinch ? (r.pinch.pinch ? r.pinch.pinch : r.pinch.ghostTap === null ? 'なし' : 'あり ' + r.pinch.ghostTap) : '-'} | ${lay.minButtonCssH ?? '-'} | ${lay.minTextCssPx ?? '-'} | ${(issues || '-') + fail} |`);
  }
  lines.push('', '#### アップグレードのツリーと資源リスト', '');
  lines.push('| 端末 | ノード (CSS px) | ノードのタップ 正/誤/無反応 | パン (ツリーの移動) | ズーム 前→後 | 購入 (鉱石 前→後) | 銅鉱石がリストに出た | 資源リスト (はじめ) |');
  lines.push('|---|---|---|---|---|---|---|---|');
  for (const r of results) {
    const t = r.tree;
    if (!t) { lines.push(`| ${r.view} | - | - | - | - | - | - | ${(r.resStart || []).join(' ')} |`); continue; }
    lines.push(`| ${r.view} | ${t.nodeCss ? t.nodeCss.join('×') : '-'} | ${t.tapOk}/${t.tapWrong}/${t.tapNone} | ${t.pan ? t.pan.join(', ') : '-'} | ${t.zoom ? t.zoom.join('→') : '-'} | ${t.buyButton ?? '-'} (${t.ores ? t.ores.join('→') : '-'}) | ${t.copperAppeared ? 'はい' : 'いいえ'} | ${(r.resStart || []).join(' ')} |`);
  }
  if (results.some((r) => r.portrait || r.early)) {
    lines.push('', '#### 縦画面の表示と起動直後のタップ', '');
    lines.push('| 端末 | 縦画面 (CSS px) | 「横画面専用」 | 倍率 | 見えている範囲の外 | パネルの外 | 文字のはみ出し | 最小文字 (CSS px) | 横で消える / 縦でまた出る | 起動直後のタップのずれ 最大 (CSS px) |');
    lines.push('|---|---|---|---:|---|---|---|---:|---|---|');
    for (const r of results) {
      if (!r.portrait && !r.early) continue;
      const p = r.portrait || {};
      const list = (a) => (a && a.length ? a.join('<br>') : 'なし');
      const early = r.early ? r.early.scenarios.map((s) => `${s.name} ${s.failure ? '止まった' : s.unsupported ? '確かめられない (古いビルド)' : s.maxErr === null ? '受けない' : s.maxErr}${!s.unsupported && s.seen !== undefined && s.seen < EARLY_POINTS.length ? ` (${s.seen}/${EARLY_POINTS.length} 回)` : ''}${s.vp && s.vp.standalone ? ` [置き直し ${s.vp.pins} 回・${s.vp.position}]` : ''}`).join('<br>') : '-';
      const port = r.portrait
        ? [p.size, p.failure ? `止まった ${p.failure}` : p.shown ? '出る' : '出ない', p.scale ?? '-', list(p.outside), list(p.outsidePanel), list(p.overflow), p.minTextCssPx ?? '-',
          `${p.hiddenInLandscape ? 'はい' : 'いいえ'} / ${p.shownAgain ? 'はい' : 'いいえ'}${p.outsideAgain && p.outsideAgain.length ? ' (外: ' + p.outsideAgain.join(', ') + ')' : ''}`]
        : ['-', '-', '-', '-', '-', '-', '-', '-'];
      lines.push(`| ${r.view} | ${port.join(' | ')} | ${early} |`);
    }
  }
  if (results.some((r) => r.core2)) {
    lines.push('', '#### 新核の縦切り (?core=2)', '');
    lines.push('| 端末 | ボタンのタップ (押した工程が反応) | 詰まり (完成表示のとき) |');
    lines.push('|---|---|---|');
    for (const r of results) {
      if (!r.core2) continue;
      const taps = r.core2.taps.map((x) => `${x.stage} ${x.label}: ${x.ok ? 'OK' : 'NG'}${x.why ? ' ' + x.why : ''} (${JSON.stringify(x.before)}→${JSON.stringify(x.after)})`).join('<br>');
      lines.push(`| ${r.view} | ${taps} | ${r.core2.bottleneck} |`);
    }
  }
  // 所要時間 (ジョブごと)。準備 = ジョブの始まりからプローブが動き出すまで (成果物の取得・ブラウザの用意)
  lines.push('', '#### 所要時間', '');
  lines.push('| ジョブ | 端末 | 部分 | 準備 s | 起動 s | プローブ s |');
  lines.push('|---|---|---|---:|---:|---:|');
  const rows = [...parts].sort((a, b) => (VIEW_ORDER.indexOf(a.view) - VIEW_ORDER.indexOf(b.view)) || String(a.job).localeCompare(String(b.job)));
  for (const r of rows) lines.push(`| ${r.job || '-'} | ${r.view} | ${(r.parts || []).join(',')} | ${r.setupSeconds ?? '-'} | ${r.bootSeconds ?? '-'} | ${r.seconds ?? '-'}${r.failure ? ' (止まった)' : ''} |`);
  const starts = parts.map((r) => r.jobStartedAt || r.startedAt).filter(Boolean);
  const ends = parts.map((r) => r.finishedAt).filter(Boolean);
  if (starts.length && ends.length) {
    const wall = (Math.max(...ends) - Math.min(...starts)) / 1000;
    lines.push('', `プローブ全体 (最初のジョブの始まり → 最後のジョブの終わり): ${(wall / 60).toFixed(1)} 分`);
  }
  return lines.join('\n') + '\n';
}

/** dir の下の results.json (ジョブごと) を全部読む。 */
function readResults(dir) {
  const found = [];
  const walk = (d) => {
    for (const e of fs.readdirSync(d, { withFileTypes: true })) {
      const q = path.join(d, e.name);
      if (e.isDirectory()) walk(q);
      else if (e.name === 'results.json') found.push(...JSON.parse(fs.readFileSync(q, 'utf8')));
    }
  };
  walk(dir);
  return found;
}

if (process.argv[2] === 'report') {
  // まとめ役: 各ジョブの results.json を集めて、端末ごとに 1 行の表にする
  const dir = process.argv[3] || OUT;
  const parts = readResults(dir);
  const merged = mergeByView(parts);
  fs.writeFileSync(path.join(dir, 'merged.json'), JSON.stringify(merged, null, 2));
  const md = parts.length ? summaryMarkdown(merged, parts) : '### 画面とタッチの確かめ (ui-probe)\n\n結果がありません (プローブのジョブが全部止まった)\n';
  fs.writeFileSync(path.join(dir, 'summary.md'), md);
  log(md);
  if (SUMMARY) fs.appendFileSync(SUMMARY, md);
} else {
  const { chromium } = await import('playwright');
  const browser = await chromium.launch({
    args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required'],
  });
  for (const view of VIEWS) {
    if (only && !only.includes(view.name)) continue;
    log(`=== ${view.name} (${[...PARTS].join(',')}${onlyLabels ? ' ' + onlyLabels.join(',') : ''}) ===`);
    const startedAt = Date.now();
    const r = await runView(browser, view);
    Object.assign(r, { startedAt, finishedAt: Date.now(), jobStartedAt: JOB_START || undefined,
      setupSeconds: JOB_START ? +((T_START - JOB_START) / 1000).toFixed(1) : undefined });
    results.push(r);
    log('RESULT ' + JSON.stringify(r));
  }
  await browser.close();
  fs.writeFileSync(path.join(OUT, 'results.json'), JSON.stringify(results, null, 2));
  const md = summaryMarkdown(mergeByView(results), results);
  log(md);
  // ジョブに分けて走らせているときは、まとめ役のジョブだけが Summary に書く
  if (SUMMARY && !JOB) fs.appendFileSync(SUMMARY, md);
}
