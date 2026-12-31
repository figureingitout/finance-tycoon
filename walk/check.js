// Opens the page and takes pictures of all three ways to see each neighborhood. Usage: node check.js <page folder> <picture folder> [town...]
const { chromium } = require('playwright'), http = require('http'), fs = require('fs'), path = require('path');
(async () => {
  const [folder, out, ...some] = process.argv.slice(2), types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json' }; fs.mkdirSync(out, { recursive: true });
  const server = http.createServer((q, a) => { const f = path.join(folder, q.url.split('?')[0].replace(/\/$/, '/index.html')); if (!fs.existsSync(f)) { a.writeHead(404); return a.end(); } a.writeHead(200, { 'Content-Type': types[path.extname(f)] ?? 'application/octet-stream' }); fs.createReadStream(f).pipe(a); }).listen(0);
  const port = server.address().port, browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
  await Promise.all((some.length ? some : ['cobble-village', 'exchange-row', 'park-crest']).map(async town => {
    const page = await browser.newPage({ viewport: { width: 440, height: 860 }, deviceScaleFactor: 1 });
    page.on('console', m => { if (m.type() === 'error' || /THREE/.test(m.text())) console.log(town, m.text().slice(0, 1500)); }); page.on('pageerror', e => console.log(town, 'ERROR', e.message));
    if (process.env.THREE) await page.route('https://cdn.jsdelivr.net/**', r => r.fulfill({ path: path.join(process.env.THREE, path.basename(r.request().url())), contentType: 'text/javascript' }));
    await page.route('https://fonts.g*/**', r => r.abort());
    await page.goto(`http://localhost:${port}/?still&town=${town}`); await page.waitForFunction(() => window.walk, null, { timeout: 60000 });
    for (const way of ['eyes', 'behind', 'above']) {
      const info = await page.evaluate(way => { document.getElementById('hint').hidden = true; walk.setWay(way); for (let i = 0; i < 40; i++) walk.step(.033); drawOnce(); drawOnce(); const i = walk.renderer.info.render; return [i.calls, i.triangles]; }, way);
      await page.screenshot({ path: `${out}/${town}-${way}.png` }); console.log(town, way, info.join(' draws, ') + ' triangles');
    }
  }));
  await browser.close(); server.close();
})();
