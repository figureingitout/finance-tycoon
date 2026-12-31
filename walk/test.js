// Walks through a neighborhood by itself: node walk/test.js <page folder> <town> [three build folder] [which fifth, 0 to 4]
// Checks that every fifth address is reached on foot, how long finding the way takes, and that the view behind you never jumps or turns fast.
const { chromium } = require('playwright'), http = require('http'), fs = require('fs'), path = require('path');
const [folder, town, three, first = 0] = process.argv.slice(2), types = { '.html': 'text/html', '.js': 'text/javascript' };
(async () => {
  const server = http.createServer((q, a) => { const f = path.join(folder, q.url.split('?')[0].replace(/\/$/, '/index.html')); if (!fs.existsSync(f)) { a.writeHead(404); return a.end(); } a.writeHead(200, { 'Content-Type': types[path.extname(f)] ?? 'application/octet-stream' }); fs.createReadStream(f).pipe(a); }).listen(0);
  const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] }), page = await browser.newPage({ viewport: { width: 440, height: 860 } }), errors = [];
  page.on('pageerror', e => errors.push(e.message));
  if (three) await page.route('https://cdn.jsdelivr.net/**', r => r.fulfill({ path: path.join(three, path.basename(r.request().url())), contentType: 'text/javascript' }));
  await page.route('https://fonts.g*/**', r => r.abort());
  await page.goto(`http://localhost:${server.address().port}/?still&town=${town}`); await page.waitForFunction(() => window.walk);
  const result = await page.evaluate(first => {
    const T = walk.town(), P = 40.2, missed = []; let walks = 0, longestSearch = 0, turn = 0, jump = 0; walk.setWay('behind');
    T.data.lots.forEach((l, i) => {
      if (i % 5 !== first) return; walks++;
      const c = l.block % 7, r = l.block >= 49 ? 7 : 6 - Math.floor(l.block / 7), x = c * P + l.x + l.wide / 2, y = r * P + l.y + (l.back ? l.deep + 1 : -1), t = performance.now();
      walk.goTo(x, y); longestSearch = Math.max(longestSearch, performance.now() - t); let was = null;
      for (let k = 0; walk.route.points.length && k < 9000; k++) { const yaw = walk.look.yaw; walk.step(1 / 30); turn = Math.max(turn, Math.abs(walk.look.yaw - yaw) * 30 * 57.3); const q = walk.camera.position; if (was) jump = Math.max(jump, Math.hypot(q.x - was[0], q.z - was[1])); was = [q.x, q.z]; }
      if (Math.hypot(x - walk.me.x, y - walk.me.y) > 1.6) missed.push([l.number, +walk.me.x.toFixed(2), +walk.me.y.toFixed(2)]);
    });
    return { walks, missed, longestSearch: Math.round(longestSearch), degreesPerSecond: Math.round(turn), longestCameraStep: +jump.toFixed(2) };
  }, +first);
  console.log(town, JSON.stringify(result), errors.join('\n')); await browser.close(); server.close();
  if (errors.length || result.missed.length || result.degreesPerSecond > 45 || result.longestCameraStep > .7) process.exit(1);
})();
