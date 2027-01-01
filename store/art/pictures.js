// Makes the pictures for the App Store page out of the game's own screens, as `tycoon screens` writes them.
// node store/art/pictures.js <folder with the screens> [folder for the result]
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const root = path.join(__dirname, '..', '..'), from = path.resolve(process.argv[2]), to = path.resolve(process.argv[3] || path.join(root, 'store', 'screenshots'));
// Apple wants pictures that suit every age, also for a game for adults: none of the casino.
const shots = [
  ['grand/grand-luxury_tower-map', 'Buy the skyline'],
  ['main/desk', 'Trade from your own desk'],
  ['main/worth', 'Turn a paycheck into a fortune'],
  ['states/states-start', 'Build an empire across America'],
  ['beach/beach-deco-beach-phone', 'Own a place by the ocean'],
  ['main/firm', 'Run your own businesses'],
  ['things/thing-superyacht', 'Enjoy what you earned'],
  ['ranches/ranch-summer', 'Raise cattle on your own ranch'],
  ['goals/richlist-you', 'Climb the rich list'],
  ['lessons/lesson-first_share-3', 'Learn while you play'],
];
const sizes = { APP_IPHONE_67: [440, 956], APP_IPHONE_61: [402, 874] };
const font = 'data:font/ttf;base64,' + fs.readFileSync(path.join(root, 'app/Unity/Assets/Resources/Fonts/Inter-SemiBold.ttf'), 'base64');
const bar = `<div class="bar"><b>9:41</b><svg width="78" height="14" viewBox="0 0 78 14" fill="#fff"><rect x="0" y="8" width="3" height="5" rx="1"/><rect x="5" y="6" width="3" height="7" rx="1"/><rect x="10" y="3.5" width="3" height="9.5" rx="1"/><rect x="15" y="1" width="3" height="12" rx="1"/><path d="M33 2.2c2.700 0 5.200 1 7.100 2.800l1.300-1.400A12.200 12.200 0 0 0 33 .3c-3.200 0-6.200 1.200-8.400 3.300l1.300 1.400A10.300 10.300 0 0 1 33 2.200zm0 4.200c1.600 0 3.100.6 4.200 1.700l1.300-1.400A7.900 7.900 0 0 0 33 4.500c-2.100 0-4.100.8-5.500 2.200l1.300 1.400A6 6 0 0 1 33 6.400zm0 4.100-2.700-.9L33 13l2.700-3.400A4 4 0 0 0 33 8.600z"/><rect x="50.500" y="1" width="23" height="12" rx="3.600" fill="none" stroke="#fff" stroke-opacity=".45"/><rect x="52" y="2.500" width="20" height="9" rx="2.300"/><path d="M75 5v4c.8-.3 1.400-1.100 1.400-2S75.800 5.300 75 5z" fill-opacity=".5"/></svg></div>`;
(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 440, height: 956 }, deviceScaleFactor: 3 });
  const screens = [];
  for (const [file] of shots) {
    await page.goto('file://' + path.join(from, file + '.html'));
    await page.waitForTimeout(200);
    screens.push((await page.screenshot({ clip: { x: 0, y: 0, width: 440, height: 956 } })).toString('base64'));
  }
  for (const [kind, [width, height]] of Object.entries(sizes)) {
    const folder = path.join(to, kind), scale = width / 440;
    fs.mkdirSync(folder, { recursive: true });
    await page.setViewportSize({ width, height });
    for (let i = 0; i < shots.length; i++) {
      await page.setContent(`<style>
        @font-face { font-family: Inter; src: url(${font}); }
        body { margin: 0; width: ${width}px; height: ${height}px; overflow: hidden; background: #171b22; font-family: Inter; color: #fff; }
        .all { width: 440px; height: ${height / scale}px; transform: scale(${scale}); transform-origin: 0 0; position: relative; overflow: hidden; background: linear-gradient(#35506f, #1b2330 62%); }
        h1 { position: absolute; left: 28px; right: 28px; top: 52px; height: 96px; margin: 0; display: flex; align-items: center; justify-content: center; text-align: center; font-size: 37px; line-height: 1.16; letter-spacing: -.02em; text-wrap: balance; }
        .phone { position: absolute; left: 34px; top: 184px; width: 440px; transform: scale(.8455); transform-origin: 0 0; border-radius: 58px; overflow: hidden; box-shadow: 0 0 0 9px #08090b, 0 0 0 11px #5b6675, 0 30px 70px rgba(0,0,0,.5); }
        .phone img { display: block; width: 440px; }
        .bar { position: absolute; top: 20px; left: 44px; right: 34px; display: flex; justify-content: space-between; align-items: center; font-size: 17px; }
      </style><div class="all"><h1><span>${shots[i][1]}</span></h1><div class="phone"><img src="data:image/png;base64,${screens[i]}">${bar}</div></div>`);
      await page.evaluate(() => document.fonts.ready);
      // JPEG would blur the text, and a page without see-through parts gives a PNG without them.
      await page.screenshot({ path: path.join(folder, `${i + 1}-${path.basename(shots[i][0])}.png`) });
    }
  }
  await browser.close();
})();
