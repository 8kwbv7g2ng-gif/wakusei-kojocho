// make_icons.py が書き出した SVG を透過 PNG にラスタライズする (Playwright + Chromium)。
//   node Tools/icons/render.js
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');

(async () => {
  const build = path.join(__dirname, 'build');
  const outDir = path.join(build, 'png');
  fs.mkdirSync(outDir, { recursive: true });
  const files = fs.readdirSync(build).filter(f => f.endsWith('.svg'));
  const browser = await chromium.launch();
  const page = await browser.newPage({ deviceScaleFactor: 1 });
  for (const f of files) {
    const svg = fs.readFileSync(path.join(build, f), 'utf8');
    const m = svg.match(/width="(\d+)" height="(\d+)"/);
    const w = +m[1], h = +m[2];
    await page.setViewportSize({ width: w, height: h });
    await page.setContent(`<html><body style="margin:0;background:transparent">${svg}</body></html>`);
    await page.screenshot({ path: path.join(outDir, f.replace('.svg', '.png')), omitBackground: true,
                            clip: { x: 0, y: 0, width: w, height: h } });
  }
  await browser.close();
  console.log(`rendered ${files.length} files -> ${outDir}`);
})();
