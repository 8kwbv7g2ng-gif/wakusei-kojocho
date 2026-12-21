// モック（Tools/design-mock-*/index.html）を 16:9・21:9・PC の3サイズで撮る。
// 使い方: node shots.js <モック名 例: opening> [出力先]
// 画面比は CLAUDE.md の「スマホ 16:9・21:9 と PC 1280x800 で崩れない」に合わせている。
const path = require('path');
const fs = require('fs');
const os = require('os');
const { chromium } = require('playwright');

const name = process.argv[2];
if (!name) { console.error('モック名を指定してください（例: opening）'); process.exit(1); }
const root = path.resolve(__dirname, '../../..');
const dir = path.join(root, 'Tools', name.startsWith('design-mock-') ? name : 'design-mock-' + name);
const file = path.join(dir, 'index.html');
if (!fs.existsSync(file)) { console.error('見つかりません: ' + file); process.exit(1); }
const out = process.argv[3] || path.join(os.tmpdir(), 'mock-shots', path.basename(dir));
fs.mkdirSync(out, { recursive: true });

const sizes = [
  // 多くのモックは 1920x1080 固定の舞台で作られているので、基準は 1920x1080（16:9）
  ['16x9', 1920, 1080],
  ['21x9', 2520, 1080],
  ['pc', 1280, 800],
];

(async () => {
  const browser = await chromium.launch();
  const errors = [];
  for (const [label, width, height] of sizes) {
    const page = await browser.newPage({ viewport: { width, height } });
    page.on('pageerror', (e) => errors.push(`${label}: ${e.message}`));
    page.on('console', (m) => { if (m.type() === 'error') errors.push(`${label}: ${m.text()}`); });
    await page.goto('file://' + file);
    await page.waitForTimeout(800);
    const overflow = await page.evaluate(() => ({
      x: document.documentElement.scrollWidth > innerWidth,
      y: document.documentElement.scrollHeight > innerHeight,
    }));
    const png = path.join(out, `${label}.png`);
    await page.screenshot({ path: png });
    console.log(`${png}${overflow.x || overflow.y ? '  ※内容が画面より大きい（横:' + overflow.x + ' 縦:' + overflow.y + '）' : ''}`);
    await page.close();
  }
  await browser.close();
  if (errors.length) console.log('コンソールエラー:\n' + [...new Set(errors)].slice(0, 10).join('\n'));
})();
