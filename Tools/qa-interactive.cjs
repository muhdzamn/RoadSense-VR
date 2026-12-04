'use strict';
const { chromium } = require('playwright-core');
const fs = require('node:fs');
const path = require('node:path');
const browserName = process.argv[2] || 'chrome';
const url = process.argv[3] || 'http://127.0.0.1:8090/';
const hardware = process.argv.includes('--hardware');
const suffix = hardware ? '-hardware' : '';
const executables = { chrome: 'C:/Program Files/Google/Chrome/Application/chrome.exe', edge: 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe' };
const output = path.resolve('Logs/WebGLRelease');
fs.mkdirSync(output, { recursive: true });

(async () => {
  const evidence = { browser: browserName, steps: [], console: [], pageErrors: [], requestFailures: [] };
  let browser;
  const shot = async (page, name) => {
    await page.screenshot({ path: path.join(output, `${browserName}${suffix}-${name}.png`) });
    evidence.steps.push(name);
  };
  const click = async (page, x, y) => { await page.mouse.click(x, y); await page.waitForTimeout(1500); };
  const clickCanvas = async (page, xFraction, yFraction) => {
    const box = await page.locator('#unity-canvas').boundingBox();
    await click(page, box.x + box.width * xFraction, box.y + box.height * yFraction);
  };
  const hold = async (page, key, ms) => { await page.keyboard.down(key); await page.waitForTimeout(ms); await page.keyboard.up(key); };
  try {
    browser = await chromium.launch({ executablePath: executables[browserName], headless: true, args: hardware ? ['--use-angle=d3d11'] : ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--disable-dev-shm-usage'] });
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1 });
    page.on('console', message => { if (message.type() === 'error' || message.type() === 'warning') evidence.console.push({ type: message.type(), text: message.text() }); });
    page.on('pageerror', error => evidence.pageErrors.push(String(error)));
    page.on('requestfailed', request => evidence.requestFailures.push({ url: request.url(), error: request.failure()?.errorText }));
    await page.goto(url, { waitUntil: 'domcontentloaded' });
    await page.waitForFunction(() => !!window.roadSenseUnity, { timeout: 240000 });
    await page.waitForTimeout(2000);
    await shot(page, 'qa-menu');
    await clickCanvas(page, .5, .674); // Free Play
    await shot(page, 'qa-free-play');
    await hold(page, 'w', 2500);
    await hold(page, 'd', 700);
    await hold(page, 'Space', 1600);
    await shot(page, 'qa-driving');
    await page.keyboard.press('c'); await page.waitForTimeout(1000);
    await shot(page, 'qa-camera');
    await page.keyboard.press('Escape'); await page.waitForTimeout(1200);
    await shot(page, 'qa-settings');
    await clickCanvas(page, .5, .420); // Change Scenario
    await shot(page, 'qa-after-settings');
    await clickCanvas(page, .5, .418); // Reverse Parking
    await page.waitForTimeout(1500);
    await shot(page, 'qa-reverse-spawn');
    await hold(page, 'w', 1800);
    await hold(page, 'Space', 3500);
    await page.waitForTimeout(20000);
    await shot(page, 'qa-reverse-result');
    await clickCanvas(page, .39, .728); // Try Again
    await shot(page, 'qa-reverse-retry');
    await hold(page, 'w', 1800);
    await hold(page, 'Space', 3500);
    await page.waitForTimeout(20000);
    await shot(page, 'qa-reverse-retry-result');
    await clickCanvas(page, .61, .728); // Result: Change Scenario
    await shot(page, 'qa-reverse-return');
    await clickCanvas(page, .5, .588); // Pedestrian Crossing
    await page.waitForTimeout(1500);
    await hold(page, 'w', 5000);
    await page.waitForTimeout(1500);
    await shot(page, 'qa-pedestrian-result');
    await clickCanvas(page, .61, .728);
    await shot(page, 'qa-second-return');
    await clickCanvas(page, .5, .503); // Emergency Braking
    await page.waitForTimeout(1500);
    await shot(page, 'qa-emergency-spawn');
    await hold(page, 'w', 3000);
    await page.waitForTimeout(25000);
    await shot(page, 'qa-emergency-result');
    await clickCanvas(page, .61, .728);
    await shot(page, 'qa-third-return');
    await page.reload({ waitUntil: 'domcontentloaded' });
    await page.waitForFunction(() => !!window.roadSenseUnity, { timeout: 240000 });
    await page.waitForTimeout(10000);
    await shot(page, 'qa-refresh');
    evidence.completed = true;
  } catch (error) {
    evidence.completed = false; evidence.error = String(error && error.stack || error);
  } finally {
    if (browser) await browser.close();
    fs.writeFileSync(path.join(output, `browser-${browserName}${suffix}-interactive.json`), JSON.stringify(evidence, null, 2));
    console.log(JSON.stringify(evidence, null, 2));
    if (!evidence.completed) process.exitCode = 1;
  }
})();
