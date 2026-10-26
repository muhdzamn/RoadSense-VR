'use strict';
const { chromium } = require('playwright-core');
const fs = require('node:fs');
const path = require('node:path');

const browserName = process.argv[2] || 'chrome';
const url = process.argv[3] || 'http://127.0.0.1:8090/';
const hardware = process.argv.includes('--hardware');
const executables = {
  chrome: 'C:/Program Files/Google/Chrome/Application/chrome.exe',
  edge: 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'
};
const outputDirectory = path.resolve('Logs/WebGLRelease');
const suffix = hardware ? '-hardware' : '';
fs.mkdirSync(outputDirectory, { recursive: true });

(async () => {
  const evidence = { browser: browserName, url, console: [], pageErrors: [], requestFailures: [], httpErrors: [] };
  let browser;
  try {
    browser = await chromium.launch({
      executablePath: executables[browserName],
      headless: true,
      args: hardware ? ['--use-angle=d3d11'] : ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--disable-dev-shm-usage']
    });
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1 });
    page.on('console', message => evidence.console.push({ type: message.type(), text: message.text() }));
    page.on('pageerror', error => evidence.pageErrors.push(String(error)));
    page.on('requestfailed', request => evidence.requestFailures.push({ url: request.url(), error: request.failure()?.errorText }));
    page.on('response', response => { if (response.status() >= 400) evidence.httpErrors.push({ url: response.url(), status: response.status() }); });
    const started = Date.now();
    await page.goto(url, { waitUntil: 'domcontentloaded', timeout: 60000 });
    await page.screenshot({ path: path.join(outputDirectory, `${browserName}${suffix}-loading.png`) });
    await page.waitForFunction(() => !!window.roadSenseUnity, { timeout: 240000 });
    evidence.startupMs = Date.now() - started;
    await page.waitForTimeout(3000);
    await page.screenshot({ path: path.join(outputDirectory, `${browserName}${suffix}-start.png`) });
    evidence.canvas = await page.locator('#unity-canvas').evaluate(canvas => ({ width: canvas.width, height: canvas.height, focused: document.activeElement === canvas }));
    evidence.metrics = await page.evaluate(async () => {
      const canvas = document.getElementById('unity-canvas');
      const gl = canvas.getContext('webgl2');
      let renderer = '';
      if (gl) {
        const extension = gl.getExtension('WEBGL_debug_renderer_info');
        renderer = extension ? gl.getParameter(extension.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER);
      }
      const frames = await new Promise(resolve => {
        let count = 0; const start = performance.now();
        function frame(now) { count++; if (now - start >= 5000) resolve({ count, elapsedMs: now - start }); else requestAnimationFrame(frame); }
        requestAnimationFrame(frame);
      });
      return {
        renderer,
        fps: frames.count * 1000 / frames.elapsedMs,
        usedJSHeapBytes: performance.memory ? performance.memory.usedJSHeapSize : null,
        totalJSHeapBytes: performance.memory ? performance.memory.totalJSHeapSize : null
      };
    });
    evidence.startupPassed = true;
  } catch (error) {
    evidence.startupPassed = false;
    evidence.error = String(error && error.stack || error);
  } finally {
    if (browser) await browser.close();
    fs.writeFileSync(path.join(outputDirectory, `browser-${browserName}${suffix}-startup.json`), JSON.stringify(evidence, null, 2));
    console.log(JSON.stringify(evidence, null, 2));
    if (!evidence.startupPassed) process.exitCode = 1;
  }
})();
