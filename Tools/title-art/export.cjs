// タイトルのモック (SVG) を、21:9 でも並べ直せる3枚の静止画と、動く部品の一覧 (JSON) に書き出す。
//  back  = 空・星雲・星・太陽のにじみ・月・山並み (横に伸ばす)
//  right = 惑星・投光器・発射塔・ロケット・発射台 (右端からの距離を保つ)
//  front = 街並み・四隅の暗がり・ボタンの背後の暗がり (横に伸ばす)
const { chromium } = require('playwright');
const fs = require('fs');
// 使い方: node Tools/title-art/export.cjs <出力フォルダ> <モックの html>
//   例: node Tools/title-art/export.cjs out Tools/design-mock-title/index.html
//   出力の title_*.png は Assets/Resources/Backgrounds/、title_fx.json は Assets/Resources/Title/ へ置く。
//   レイヤーの番号 (layerOf) はモックの SVG の直下の要素の並び順。モックの絵を描き変えたら見直す。
const path = require('path');
const out = process.argv[2] || 'out';
const mock = path.resolve(process.argv[3] || 'Tools/design-mock-title/index.html');
fs.mkdirSync(out, { recursive: true });
const layerOf = (i) => (i >= 475 ? 'front' : (i >= 334 && i <= 341) || (i >= 362 && i <= 474) ? 'right' : 'back');
(async () => {
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 1920, height: 1080 } });
  await p.goto('file://' + mock);
  await p.addStyleTag({ content: '*{animation:none!important;transition:none!important} .screen>div{display:none!important} html,body{background:transparent!important} .screen{background:transparent!important}' });
  await p.waitForTimeout(300);
  const fx = await p.evaluate((src) => {
    const layerOf = eval(src);
    const svg = document.querySelector('.screen > svg.abs');
    const top = [...svg.children];
    const kinds = ['meteor', 'blink', 'weld', 'padl', 'vapor', 'puff', 'win', 'cargo', 'tw'];
    const list = [];
    for (const el of svg.querySelectorAll(kinds.map((k) => '.' + k).join(','))) {
      const k = kinds.find((x) => el.classList.contains(x));
      if (k === 'tw' && el.tagName === 'g') continue; // 十字の星は絵のまま
      let t = el; while (t.parentNode !== svg) t = t.parentNode;
      const idx = top.indexOf(t);
      const r = el.getBoundingClientRect();
      const st = getComputedStyle(el);
      const fillEl = el.tagName === 'g' ? (el.querySelector('rect') || el) : el;
      const fill = fillEl.getAttribute('fill') || getComputedStyle(fillEl).fill;
      const o = parseFloat(el.style.getPropertyValue('--o')) || parseFloat(el.getAttribute('opacity')) || 1;
      const L = parseFloat(el.style.getPropertyValue('--L')) || 0;
      const dur = el.style.animationDuration || '';
      const delay = el.style.animationDelay || '';
      list.push({ k, layer: layerOf(idx), circle: el.tagName === 'circle', x: +r.left.toFixed(1), y: +r.top.toFixed(1), w: +r.width.toFixed(1), h: +r.height.toFixed(1), fill, o: +o.toFixed(2), L, dur, delay });
      el.style.visibility = 'hidden';
    }
    return list;
  }, layerOf.toString());
  fs.writeFileSync(out + '/title_fx.json', JSON.stringify({ items: fx }));
  const counts = {};
  for (const f of fx) counts[f.k + '/' + f.layer] = (counts[f.k + '/' + f.layer] || 0) + 1;
  console.log(counts);
  for (const layer of ['back', 'right', 'front']) {
    await p.evaluate(([layer, src]) => {
      const layerOf = eval(src);
      const svg = document.querySelector('.screen > svg.abs');
      const keep = new Set(['defs', 'linearGradient', 'radialGradient', 'filter', 'clipPath', 'mask', 'pattern']);
      [...svg.children].forEach((el, i) => {
        if (keep.has(el.tagName)) return;
        el.style.display = layerOf(i) === layer ? '' : 'none';
      });
    }, [layer, layerOf.toString()]);
    await p.screenshot({ path: `${out}/title_${layer}.png`, omitBackground: layer !== 'back', clip: { x: 0, y: 0, width: 1920, height: 1080 } });
  }
  // 確かめ用: 3枚を重ねた全体
  await p.evaluate(() => { [...document.querySelector('.screen > svg.abs').children].forEach((el) => { el.style.display = ''; }); });
  await p.screenshot({ path: `${out}/title_all_static.png` });
  await b.close();
})();
