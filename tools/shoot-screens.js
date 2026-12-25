// Turns the pages written by "tycoon screens" into pictures: node tools/shoot-screens.js <folder> [name ...]
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');

(async () => {
  const folder = path.resolve(process.argv[2]);
  const names = process.argv.slice(3);
  const files = fs.readdirSync(folder).filter(f => f.endsWith('.html') && (names.length === 0 || names.includes(f.slice(0, -5))));
  const browser = await chromium.launch({ args: ['--allow-file-access-from-files'] });
  const page = await browser.newPage({ deviceScaleFactor: 2 });
  for (const file of files) {
    await page.goto('file://' + path.join(folder, file));
    const box = await page.locator('#phone').boundingBox();
    await page.setViewportSize({ width: Math.round(box.width), height: Math.round(box.height) });
    await page.evaluate(() => document.fonts.ready);

    // Text that sticks out of the phone, or lines of text on top of each other, are mistakes.
    const wide = await page.evaluate(() => {
      const width = document.getElementById('phone').clientWidth;
      return [...document.querySelectorAll('.t')].filter(e => { const r = e.getBoundingClientRect(); return r.width > 0 && (r.right > width + 1 || r.left < -1 || e.scrollWidth > e.clientWidth + 1); }).map(e => e.textContent.slice(0, 60));
    });
    if (wide.length) console.log(file + ' does not fit: ' + wide.join(' | '));
    await page.screenshot({ path: path.join(folder, file.replace('.html', '.png')) });
  }
  await browser.close();
  console.log(files.length + ' pictures');
})();
