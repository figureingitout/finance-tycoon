// Takes pictures of a neighborhood that turns: node tools/shoot-turning.js <file from "tycoon turning"> <output folder> <side:moment,side:moment...>
// Run it from the repository folder. There are four sides with 46 moments each, from 0 to 45.
const {chromium} = require('playwright');
const http = require('http'), fs = require('fs'), path = require('path');

const [file, folder, list] = process.argv.slice(2);
const art = path.resolve('app/Unity/Assets/Resources/Art'), page = path.join(__dirname, 'turning.html');

(async () => {
  const server = http.createServer((request, answer) => {
    const from = request.url === '/' ? page : request.url === '/turning.json' ? file : path.join(art, path.normalize(request.url).replace(/^\/Art\//, ''));
    fs.readFile(from, (error, data) => {
      if (error) answer.statusCode = 404;
      if (from === page) answer.setHeader('content-type', 'text/html');
      answer.end(data);
    });
  }).listen(0, '127.0.0.1');
  const browser = await chromium.launch({args: ['--use-gl=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist']});
  const tab = await browser.newPage();
  tab.on('pageerror', error => console.error(String(error)));
  await tab.goto(`http://127.0.0.1:${server.address().port}/`);
  await tab.evaluate(() => load('/turning.json'));
  fs.mkdirSync(folder, {recursive: true});
  let number = 0;
  for (const one of list.split(',')) {
    const data = await tab.evaluate(async ([side, moment]) => { await draw(side, moment); return document.getElementById('page').toDataURL('image/png'); }, one.split(':').map(Number));
    fs.writeFileSync(path.join(folder, String(number++).padStart(3, '0') + '.png'), Buffer.from(data.split(',')[1], 'base64'));
  }
  await browser.close();
  server.close();
})();
