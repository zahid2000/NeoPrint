// ---------------------------------------------------------------------------
// A picture of every screen of the mobile app (T-521): the app's web build,
// at a phone's size (390 x 844, 2x), against the development stack, signed in
// as the development user. The screens are opened by their route (#/...),
// those that need an object open on the first one the user has (a kiosk, an
// order, a payment, a file).
//
//   cd mobile && flutter build web --dart-define=NEOPRINT_API_URL=http://localhost:5080/
//   cd admin && node e2e/mobile-screens.mjs <folder>
//
// The build is served by this script on localhost:5301 (the API lets any
// localhost port in, in Development). Pictures show what the stack holds;
// keep the folder out of the repository. Nothing is changed on the stack.
//
// Not here, because a browser cannot show them: the camera and the document
// scanner (the phone's own), the system file picker, and screens that open
// only with an object in hand (a picked file before upload, a kiosk session
// from its QR code). The widget-test pictures cover some of them
// (mobile/test/screens).
// ---------------------------------------------------------------------------
import { createServer } from 'node:http';
import { existsSync, mkdirSync, readFileSync, statSync } from 'node:fs';
import { extname, join, resolve } from 'node:path';

import { launchBrowser } from './pages.mjs';

const api = process.env.NEOPRINT_API ?? 'http://localhost:5080';
// The development seed's account (docs/DEV_ENVIRONMENT.md section 4); never a real one.
const email = process.env.NEOPRINT_DEV_USER_EMAIL ?? 'dev-user@neoprint.local';
const password = process.env.NEOPRINT_DEV_PASSWORD ?? 'DevTest!2026';
const build = resolve('../mobile/build/web');
const port = 5301;
// The app's lock, for this browser only; it is gone when the script ends.
const pin = '4729';

const folder = process.argv.slice(2).find((arg) => !arg.startsWith('--'));
if (!folder) throw new Error('usage: node e2e/mobile-screens.mjs <folder>');
if (!existsSync(join(build, 'index.html'))) throw new Error(`No web build in ${build} - see the top of this file.`);
const out = resolve(folder);
mkdirSync(out, { recursive: true });

const types = {
  '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.json': 'application/json',
  '.wasm': 'application/wasm', '.png': 'image/png', '.otf': 'font/otf', '.ttf': 'font/ttf', '.css': 'text/css', '.svg': 'image/svg+xml',
};
const server = createServer((request, response) => {
  let path = join(build, decodeURIComponent(request.url.split('?')[0]));
  if (!path.startsWith(build) || !existsSync(path) || statSync(path).isDirectory()) path = join(build, 'index.html');
  response.writeHead(200, { 'Content-Type': types[extname(path)] ?? 'application/octet-stream' });
  response.end(readFileSync(path));
}).listen(port);

async function get(token, path) {
  const response = await fetch(`${api}/${path}`, { headers: { Authorization: `Bearer ${token}` } });
  if (!response.ok) return [];
  const body = await response.json();
  return Array.isArray(body) ? body : (body.items ?? []);
}

const login = await fetch(`${api}/api/auth/login`, {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ email, password }),
});
if (!login.ok) throw new Error(`Could not sign in as ${email}: ${login.status}.`);
const token = (await login.json()).accessToken;
const [kiosk] = await get(token, 'api/kiosks');
const jobs = await get(token, 'api/print-jobs/my');
const job = jobs[0];

const browser = await launchBrowser();
const context = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, locale: 'az', serviceWorkers: 'block' });
const page = await context.newPage();
const failures = [];
page.on('pageerror', (error) => failures.push(`${page.url()}: ${String(error).slice(0, 200)}`));

let counter = 0;
const shots = [];
async function shoot(name) {
  await page.waitForTimeout(2500);
  const file = join(out, `${String(++counter).padStart(2, '0')}-${name}.png`);
  await page.screenshot({ path: file });
  shots.push(file);
  console.log(`  ${file.split(/[\\/]/).pop()}  (${new URL(page.url()).hash || '/'})`);
}

const skipped = [];
async function go(route, name) {
  await page.evaluate((hash) => { window.location.hash = hash; }, route);
  await page.waitForTimeout(1500);
  const landed = decodeURIComponent(new URL(page.url()).hash.slice(1));
  // A screen with nothing to show for this account sends it elsewhere (a paid order to its progress, no pending consent home).
  if (landed !== route) {
    skipped.push(`${route} → ${landed}`);
    return;
  }
  await shoot(name);
}

/** Flutter draws on a canvas; its accessibility tree is what a script can find and press. */
async function semantics() {
  await page.evaluate(() => document.querySelector('flt-semantics-placeholder')?.click());
  await page.waitForTimeout(500);
}

async function press(label) {
  await semantics();
  const target = page.locator('flt-semantics[role=button], flt-semantics[role=link], flt-semantics').filter({ hasText: label }).last();
  if (!(await target.count())) return false;
  await target.click({ force: true });
  return true;
}

try {
  // Signed out.
  await page.goto(`http://localhost:${port}/`, { waitUntil: 'networkidle' });
  await shoot('sign-in');
  await go('/register', 'register');
  await go('/sign-in', 'sign-in-again');

  // Signing in.
  await semantics();
  // One text field is live at a time: press it, then type.
  await page.locator('input[aria-label=Email]').click({ force: true });
  await page.keyboard.type(email, { delay: 20 });
  await semantics();
  await page.locator('input[aria-label=Şifrə]').click({ force: true });
  await page.keyboard.type(password, { delay: 20 });
  await press('Daxil ol');
  await page.waitForFunction(() => !location.hash.startsWith('#/sign-in'), null, { timeout: 30_000 });
  await page.waitForTimeout(3000);

  // A new sign-in asks for the app's PIN first (twice), and nothing else opens until it is set.
  if (new URL(page.url()).hash.startsWith('#/pin/setup')) {
    await shoot('pin-setup');
    for (const round of ['pin-confirm', null]) {
      for (const digit of pin) {
        await semantics();
        await page.locator('flt-semantics[role=button]').filter({ hasText: new RegExp(`^${digit}$`) }).first().click({ force: true });
        await page.waitForTimeout(250);
      }
      if (round) await shoot(round);
    }
    await page.waitForFunction(() => !location.hash.startsWith('#/pin'), null, { timeout: 20_000 });
  }

  const routes = [
    ['/home', 'home'],
    ['/files', 'files'],
    ['/print', 'print'],
    ['/print/choose', 'print-choose'],
    ['/print/kiosks', 'print-kiosks'],
    ['/print/scheduled', 'print-scheduled'],
    ['/schedule/new', 'schedule-new'],
    ['/wallet', 'wallet'],
    ['/wallet-history', 'wallet-history'],
    ['/profile', 'profile'],
    ['/jobs', 'jobs'],
    job && [`/job/${job.jobCode}`, 'job-progress'],
    job?.paymentId && [`/pay/${job.paymentId}`, 'pay'],
    ['/kiosks', 'kiosks'],
    kiosk && [`/kiosk/${kiosk.code}`, 'kiosk-detail'],
    kiosk && [`/kiosk-queue/${kiosk.id}`, 'kiosk-queue'],
    ['/scan', 'scan-qr'],
    ['/receipts', 'receipts'],
    ['/claims', 'claims'],
    ['/notifications', 'notifications'],
    ['/my-qr', 'my-qr'],
    ['/prepared', 'prepared'],
    ['/shares', 'shares'],
    ['/shares/send', 'shares-send'],
    ['/referral', 'referral'],
    ['/settings', 'settings'],
    ['/security', 'security'],
    ['/contact', 'contact'],
    ['/legal', 'legal'],
    ['/legal/terms', 'legal-terms'],
    ['/legal/privacy', 'legal-privacy'],
    ['/legal/scannotice', 'legal-scan-notice'],
    ['/privacy/export', 'privacy-export'],
    ['/privacy/delete', 'privacy-delete'],
    ['/consents', 'consents'],
    ['/camera', 'camera'],
    ['/scanner', 'document-scanner'],
  ].filter(Boolean);

  for (const [route, name] of routes) await go(route, name);

  // A file's preview opens from the list, with the file in hand.
  await go('/files', 'files-again');
  if ((await get(token, 'api/files')).length) {
    // The first row, under the search field and the filters (CSS pixels of the 390-wide phone).
    await page.mouse.click(150, 209);
    await page.waitForTimeout(1500);
    if (new URL(page.url()).hash.startsWith('#/file/')) await shoot('file-preview');
    else skipped.push('/file/:id (the first row did not open)');
  }
} catch (error) {
  await page.screenshot({ path: join(out, 'failed.png') }).catch(() => undefined);
  throw error;
} finally {
  await browser.close();
  server.close();
}

console.log(`\n${shots.length} pictures in ${out}`);
if (skipped.length) {
  console.log('Not pictured (sent elsewhere):');
  skipped.forEach((line) => console.log(`  ${line}`));
}
if (failures.length) {
  console.log('Problems:');
  failures.forEach((line) => console.log(`  ${line}`));
}
