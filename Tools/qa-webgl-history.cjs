'use strict';
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright-core');
const integration = 'C:/Users/zamqt/RoadSenseIntegration';
const adminRequire = require('node:module').createRequire(path.join(integration, 'functions/package.json'));
const { WebSocket } = require('node:module').createRequire(path.join(integration, 'websocket-backend/package.json'))('ws');
const { initializeApp, deleteApp } = adminRequire('firebase-admin/app');
const { getAuth } = adminRequire('firebase-admin/auth');
const { getFirestore } = adminRequire('firebase-admin/firestore');

if (process.env.GCLOUD_PROJECT !== 'demo-roadsense' ||
    process.env.FIREBASE_AUTH_EMULATOR_HOST !== '127.0.0.1:9099' ||
    process.env.FIRESTORE_EMULATOR_HOST !== '127.0.0.1:8080') {
  throw new Error('Refusing to run WebGL history QA outside the local demo emulators.');
}
const url = process.argv[2] || 'http://127.0.0.1:8091/';
const output = path.resolve('Logs/WebGLRelease');
fs.mkdirSync(output, { recursive: true });
const app = initializeApp({ projectId: 'demo-roadsense' });
const auth = getAuth(app);
const db = getFirestore(app);

async function createLinkCode(uid) {
  const customToken = await auth.createCustomToken(uid);
  const response = await fetch('http://127.0.0.1:9099/identitytoolkit.googleapis.com/v1/accounts:signInWithCustomToken?key=local-emulator', {
    method: 'POST', headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ token: customToken, returnSecureToken: true })
  });
  if (!response.ok) throw new Error(`Local Auth token exchange failed (${response.status}).`);
  const idToken = (await response.json()).idToken;
  return new Promise((resolve, reject) => {
    const socket = new WebSocket('ws://127.0.0.1:8086/ws');
    const timeout = setTimeout(() => { socket.terminate(); reject(new Error('Timed out creating Unity link.')); }, 15000);
    socket.on('open', () => socket.send(JSON.stringify({ type: 'authenticate', token: idToken })));
    socket.on('message', data => {
      const message = JSON.parse(data.toString('utf8'));
      if (message.type === 'authenticated') socket.send(JSON.stringify({ type: 'createUnityLink' }));
      if (message.type === 'unityLink') {
        clearTimeout(timeout); socket.close(); resolve(message.linkCode);
      }
      if (message.type === 'error') {
        clearTimeout(timeout); socket.close(); reject(new Error(`Backend link rejected: ${message.code || 'error'}`));
      }
    });
    socket.on('error', () => { clearTimeout(timeout); reject(new Error('Backend WebSocket connection failed.')); });
  });
}

(async () => {
  const uid = 'webgl-release-qa';
  const evidence = { url, uid, localEmulatorsOnly: true, console: [], pageErrors: [], requestFailures: [], steps: [] };
  let browser;
  const shot = async (page, name) => {
    await page.screenshot({ path: path.join(output, `chrome-hardware-${name}.png`) });
    evidence.steps.push(name);
  };
  const clickCanvas = async (page, xf, yf) => {
    const box = await page.locator('#unity-canvas').boundingBox();
    await page.mouse.click(box.x + box.width * xf, box.y + box.height * yf);
    await page.waitForTimeout(1200);
  };
  const hold = async (page, key, ms) => {
    await page.keyboard.down(key); await page.waitForTimeout(ms); await page.keyboard.up(key);
  };
  try {
    try { await auth.getUser(uid); }
    catch (error) {
      if (error.code !== 'auth/user-not-found') throw error;
      await auth.createUser({ uid, email: 'webgl-release-qa@example.test', emailVerified: true, displayName: 'WebGL Release QA' });
    }
    await auth.updateUser(uid, { emailVerified: true, disabled: false });
    const history = db.collection('users').doc(uid).collection('trainingHistory');
    const before = await history.get();
    const beforeIds = new Set(before.docs.map(document => document.id));
    const code = await createLinkCode(uid);
    evidence.linkCreated = true;

    browser = await chromium.launch({
      executablePath: 'C:/Program Files/Google/Chrome/Application/chrome.exe',
      headless: true, args: ['--use-angle=d3d11']
    });
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1 });
    page.on('console', message => { if (message.type() === 'error' || message.type() === 'warning') evidence.console.push({ type: message.type(), text: message.text() }); });
    page.on('pageerror', error => evidence.pageErrors.push(String(error)));
    page.on('requestfailed', request => evidence.requestFailures.push({ url: request.url(), error: request.failure()?.errorText }));
    await page.goto(url, { waitUntil: 'domcontentloaded' });
    await page.waitForFunction(() => !!window.roadSenseUnity, { timeout: 240000 });
    await page.waitForTimeout(2500);
    await page.keyboard.press('F2'); await page.waitForTimeout(700);
    await shot(page, 'qa-history-panel');
    const box = await page.locator('#unity-canvas').boundingBox();
    await page.mouse.click(box.x + box.width - 152, box.y + 104);
    await page.keyboard.type(code, { delay: 8 });
    await shot(page, 'qa-history-code-entered');
    await page.mouse.click(box.x + box.width - 207, box.y + 143);
    await page.waitForTimeout(4000);
    await shot(page, 'qa-history-connected');
    await page.keyboard.press('F2'); await page.waitForTimeout(500);

    await clickCanvas(page, .5, .418); // Reverse Parking
    await page.waitForTimeout(1500);
    await hold(page, 'w', 1800);
    await hold(page, 'Space', 3500);
    await page.waitForTimeout(20000);
    await shot(page, 'qa-history-result');

    let saved;
    for (let attempt = 0; attempt < 20 && !saved; attempt++) {
      const snapshot = await history.get();
      saved = snapshot.docs.map(document => ({ id: document.id, ...document.data() }))
        .find(record => !beforeIds.has(record.id) && record.scenarioName === 'Reverse Parking');
      if (!saved) await page.waitForTimeout(1000);
    }
    if (!saved) throw new Error('No new Reverse Parking history record arrived from WebGL.');
    evidence.savedRecord = {
      id: saved.id, scenarioName: saved.scenarioName, result: saved.result,
      duration: saved.duration, source: saved.source,
      hasServerDate: !!saved.date && typeof saved.date.toDate === 'function',
      optionalScoresPresent: ['score', 'rulesScore', 'controlScore', 'parkingScore', 'safetyScore'].filter(key => saved[key] !== undefined)
    };
    evidence.saved = saved.result === 'FAIL' && saved.source === 'RoadSense-VR-Unity' && evidence.savedRecord.hasServerDate;
    if (!evidence.saved) throw new Error('Saved history record did not match the actual scenario result.');
    await shot(page, 'qa-history-saved');
    evidence.completed = true;
  } catch (error) {
    evidence.completed = false; evidence.error = String(error && error.stack || error);
  } finally {
    if (browser) await browser.close();
    await deleteApp(app);
    fs.writeFileSync(path.join(output, 'browser-chrome-hardware-history.json'), JSON.stringify(evidence, null, 2));
    console.log(JSON.stringify(evidence, null, 2));
    if (!evidence.completed) process.exitCode = 1;
  }
})();
