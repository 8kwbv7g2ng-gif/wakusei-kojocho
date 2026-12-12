// 惑星の背景 (Tools/design-mock-planets の <symbol id="bgN">) を 1920x1080 の PNG に書き出す (Issue #122)
// 使い方: node Tools/planet-bg/export.mjs   → Assets/Resources/Backgrounds/bg_planet.png, bg_planet_1..3.png
// ゲームの惑星は PlanetSetup.PlanetNames の数だけ。増えたら COUNT を増やす
import { createRequire } from 'node:module';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const COUNT = 4;
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const html = readFileSync(path.join(root, 'Tools/design-mock-planets/index.html'), 'utf8');
const start = html.indexOf('<symbol id="bg0"');
const end = html.lastIndexOf('</symbol>') + '</symbol>'.length;
if (start < 0 || end <= start) throw new Error('bg symbols not found');
const symbols = html.slice(start, end);

// playwright はグローバルにある前提 (CI の ui-probe と同じ)
const { chromium } = createRequire(import.meta.url)('playwright');
const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 });
for (let i = 0; i < COUNT; i++) {
  await page.setContent(`<!DOCTYPE html><html><body style="margin:0;background:#000">
<svg width="0" height="0" style="position:absolute">${symbols}</svg>
<svg width="1920" height="1080" style="display:block"><use href="#bg${i}"/></svg></body></html>`);
  const out = path.join(root, 'Assets/Resources/Backgrounds', i === 0 ? 'bg_planet.png' : `bg_planet_${i}.png`);
  await page.screenshot({ path: out, clip: { x: 0, y: 0, width: 1920, height: 1080 } });
  console.log(out);
}
await browser.close();
