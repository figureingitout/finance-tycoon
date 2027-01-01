// Looks for text that is cut off, broken inside a word, on top of other text, or outside the screen, and for buttons that are too small.
// Usage: node tools/check-reading.js <folder with pages from "screens">
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  const folder = path.resolve(process.argv[2]), browser = await chromium.launch(), page = await browser.newPage({ viewport: { width: 900, height: 1000 } });
  let found = 0;
  for (const file of fs.readdirSync(folder).filter(name => name.endsWith('.html')).sort()) {
    await page.goto('file://' + path.join(folder, file));
    await page.evaluate(() => document.fonts.ready);
    const problems = await page.evaluate(() => {
      const out = [], phone = document.getElementById('phone').getBoundingClientRect(), short = text => text.trim().replace(/\s+/g, ' ').slice(0, 60);
      // What a rounded or clipped box shows of something inside it.
      const seen = (e, box) => { for (let p = e.parentElement; p && p.id !== 'phone'; p = p.parentElement) if (getComputedStyle(p).overflow === 'hidden' && !p.classList.contains('s')) { const r = p.getBoundingClientRect(); if (box.left < r.left - 1 || box.right > r.right + 1 || box.top < r.top - 1 || box.bottom > r.bottom + 1) return false; } return true; };
      const layer = e => { let at = null; for (let p = e; p && p.id !== 'phone'; p = p.parentElement) if (p.style.position === 'absolute') at = p; return at; };
      const texts = [];
      for (const e of document.querySelectorAll('.t')) {
        const range = document.createRange(); range.selectNodeContents(e); const lines = [...range.getClientRects()].filter(r => r.width > 0);
        if (!lines.length) continue;
        const box = { left: Math.min(...lines.map(r => r.left)), right: Math.max(...lines.map(r => r.right)), top: Math.min(...lines.map(r => r.top)), bottom: Math.max(...lines.map(r => r.bottom)) }, words = short(e.textContent);
        if (box.left < phone.left - 1 || box.right > phone.right + 1) out.push('outside the screen: ' + words);
        else if (!seen(e, box)) out.push('cut off: ' + words);
        const node = e.firstChild; if (node && node.nodeType === 3) for (const m of node.data.matchAll(/[\p{L}\p{N}$.,%'-]+/gu)) { range.setStart(node, m.index); range.setEnd(node, m.index + m[0].length); const tops = new Set([...range.getClientRects()].filter(r => r.width > 0).map(r => Math.round(r.top))); if (tops.size > 1 && !m[0].includes('-')) out.push('broken word: ' + m[0] + ' in ' + words); }
        // Only what a scrolling page shows of it can be on top of something else.
        for (let p = e.parentElement; p; p = p.parentElement) if (p.classList.contains('s')) { const r = p.getBoundingClientRect(); box.top = Math.max(box.top, r.top); box.bottom = Math.min(box.bottom, r.bottom); }
        texts.push({ e, box, words, layer: layer(e) });
      }
      for (let i = 0; i < texts.length; i++) for (let j = i + 1; j < texts.length; j++) {
        const a = texts[i], b = texts[j]; if (a.layer !== b.layer) continue;
        const wide = Math.min(a.box.right, b.box.right) - Math.max(a.box.left, b.box.left), high = Math.min(a.box.bottom, b.box.bottom) - Math.max(a.box.top, b.box.top);
        if (wide > 2 && high > 4) out.push('on top of each other: ' + a.words + ' / ' + b.words);
      }
      for (const e of document.querySelectorAll('.b')) { const r = e.getBoundingClientRect(); if (r.width > 0 && (r.height < 43.5 || r.width < 43.5)) out.push('small button ' + Math.round(r.width) + 'x' + Math.round(r.height) + ': ' + short(e.textContent)); }
      return [...new Set(out)];
    });
    for (const problem of problems) { console.log(file.replace('.html', '') + ': ' + problem); found++; }
  }
  await browser.close();
  console.log(found + ' found');
})();
