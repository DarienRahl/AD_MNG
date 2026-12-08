// Renders an SVG of the application icon (drawn on a 256 x 256 canvas: width="256" height="256") at the given pixel
// sizes into <prefix><size>.png, with a transparent background – Chromium through Playwright draws the vector at each
// size, so no picture is scaled from another. Used by build-icon.sh (AdMng.ico) and build-msix-assets.sh (the pictures
// of the Microsoft Store package).
//
//   node tools/icon/render-svg.js <file.svg> <output prefix> <size>...
const { chromium } = require('playwright');
const fs = require('fs');
(async () => {
  const [svgFile, outPrefix, ...sizes] = process.argv.slice(2);
  const svg = fs.readFileSync(svgFile, 'utf8');
  if (!svg.includes('width="256" height="256"')) {
    throw new Error(`${svgFile}: the root element needs width="256" height="256" (the size is replaced per picture)`);
  }
  const browser = await chromium.launch();
  const page = await browser.newPage();
  for (const size of sizes.map(Number)) {
    await page.setViewportSize({ width: size, height: size });
    await page.setContent(`<html><body style="margin:0;background:transparent">${svg.replace('width="256" height="256"', `width="${size}" height="${size}"`)}</body></html>`);
    await page.screenshot({ path: `${outPrefix}${size}.png`, omitBackground: true, clip: { x: 0, y: 0, width: size, height: size } });
  }
  await browser.close();
})().catch(error => { console.error(error.message || error); process.exit(1); });
