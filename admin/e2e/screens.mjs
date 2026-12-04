// ---------------------------------------------------------------------------
// A picture of every page of the web panel on the development stack (T-521):
// the sign-in page, every admin page and the detail pages a list leads to (a
// kiosk with each of its tabs, a printer, a print job, a payment, a customer),
// and the operator panel at a phone's size.
//
//   docker compose up -d
//   cd admin && node e2e/screens.mjs <folder>            # in az
//   cd admin && node e2e/screens.mjs <folder> --lang=en
//
// Pictures go to <folder>/admin and <folder>/operator, numbered in the menu's
// order. They show whatever the stack holds - e-mails, host names - so keep
// the folder out of the repository (it is public). Nothing is changed on the
// stack: the script only opens pages.
//
// One page every five seconds: a full reload restores the session and opens
// the live connection again, and the API allows 120 requests a minute per
// caller (see e2e/walk.mjs).
// ---------------------------------------------------------------------------
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

import { languageKey, launchBrowser, menuRoutes } from './pages.mjs';

const base = process.env.ADMIN_URL ?? 'http://localhost:8080';
const api = process.env.NEOPRINT_API ?? 'http://localhost:5080';
// The development seed's accounts (docs/DEV_ENVIRONMENT.md section 4); never real ones.
const password = process.env.NEOPRINT_DEV_PASSWORD ?? 'DevTest!2026';
const adminEmail = process.env.NEOPRINT_DEV_SUPERADMIN_EMAIL ?? 'dev-superadmin@neoprint.local';
const operatorEmail = process.env.NEOPRINT_DEV_OPERATOR_EMAIL ?? 'dev-operator@neoprint.local';

const folder = process.argv.slice(2).find((arg) => !arg.startsWith('--'));
if (!folder) throw new Error('usage: node e2e/screens.mjs <folder> [--lang=az|en|ru]');
const language = process.argv.find((arg) => arg.startsWith('--lang='))?.split('=')[1] ?? 'az';
const out = resolve(folder);
const pageMs = 5000;

async function token(email) {
  const response = await fetch(`${api}/api/auth/admin/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email, password }),
  });
  if (!response.ok) throw new Error(`Could not sign in as ${email}: ${response.status}.`);
  return (await response.json()).accessToken;
}

async function first(bearer, path) {
  const response = await fetch(`${api}${path}`, { headers: { Authorization: `Bearer ${bearer}` } });
  if (!response.ok) return null;
  const body = await response.json();
  const rows = Array.isArray(body) ? body : (body.items ?? body.rows ?? body.data ?? []);
  return rows[0] ?? null;
}

const root = await token(adminEmail);
const kiosk = await first(root, '/api/admin/kiosks');
const job = await first(root, '/api/admin/print-jobs');
const payment = await first(root, '/api/admin/payments');
const customer = await first(root, '/api/admin/users');
const printer = kiosk ? await first(root, `/api/admin/kiosks/${kiosk.id}/printers`) : null;

const browser = await launchBrowser();
const shots = [];
const failures = [];

async function session(viewport) {
  const context = await browser.newContext({ viewport, locale: language, serviceWorkers: 'block' });
  await context.addInitScript(([key, value]) => localStorage.setItem(key, value), [languageKey, language]);
  const page = await context.newPage();
  page.on('pageerror', (error) => failures.push(`${page.url()}: ${String(error).slice(0, 200)}`));
  return { context, page };
}

async function signIn(page, email, landing) {
  await page.goto(`${base}/login`, { waitUntil: 'networkidle' });
  await page.locator('input[type=email]').fill(email);
  await page.locator('input[type=password]').fill(password);
  await page.locator('button[type=submit]').click();
  await page.waitForURL(landing, { timeout: 20_000 });
}

let counter = 0;
async function shoot(page, dir, name) {
  mkdirSync(join(out, dir), { recursive: true });
  const file = join(out, dir, `${String(++counter).padStart(2, '0')}-${name}.png`);
  await page.waitForTimeout(900);
  await page.screenshot({ path: file, fullPage: true });
  shots.push(file);
  console.log(`  ${dir}/${file.split(/[\\/]/).pop()}`);
}

async function open(page, path, dir, name) {
  const started = Date.now();
  await page.goto(`${base}/${path}`, { waitUntil: 'networkidle', timeout: 30_000 }).catch((error) => failures.push(`${path}: ${String(error).split('\n')[0]}`));
  await shoot(page, dir, name);
  await page.waitForTimeout(Math.max(0, pageMs - (Date.now() - started)));
}

try {
  // --- Admin panel ---------------------------------------------------------
  console.log('admin');
  const admin = await session({ width: 1440, height: 900 });
  await admin.page.goto(`${base}/login`, { waitUntil: 'networkidle' });
  await shoot(admin.page, 'admin', 'login');
  await signIn(admin.page, adminEmail, (url) => !url.pathname.startsWith('/login'));

  const pages = [...menuRoutes];
  pages.splice(pages.indexOf('system-jobs') + 1, 0, 'system-monitoring');
  pages.splice(pages.indexOf('settings') + 1, 0, 'kiosk-screen');

  for (const route of pages) {
    await open(admin.page, route, 'admin', route ? route.replace(/\//g, '-') : 'dashboard');

    if (route === 'kiosks' && kiosk) {
      await open(admin.page, `kiosks/${kiosk.id}`, 'admin', 'kiosk-detail');
      const tabs = admin.page.locator('[role=tab]');
      const count = await tabs.count();
      for (let index = 1; index < count; index++) {
        const label = (await tabs.nth(index).innerText()).trim().toLowerCase().replace(/[^\p{L}\p{N}]+/gu, '-').replace(/^-|-$/g, '');
        await tabs.nth(index).click();
        await admin.page.waitForLoadState('networkidle').catch(() => undefined);
        await shoot(admin.page, 'admin', `kiosk-detail-${String(index + 1).padStart(2, '0')}-${label}`);
        await admin.page.waitForTimeout(1500);
      }
      if (printer?.name) await open(admin.page, `kiosks/${kiosk.id}/printers/${encodeURIComponent(printer.name)}`, 'admin', 'kiosk-printer');
    }
    if (route === 'print-jobs' && job) await open(admin.page, `print-jobs/${job.id}`, 'admin', 'print-job-detail');
    if (route === 'payments' && payment) await open(admin.page, `payments/${payment.id}`, 'admin', 'payment-detail');
    if (route === 'customers' && customer) await open(admin.page, `customers/${customer.id}`, 'admin', 'customer-detail');
  }
  await admin.context.close();

  // --- Operator panel, at a phone's size -----------------------------------
  console.log('operator');
  counter = 0;
  const operator = await session({ width: 390, height: 844 });
  await signIn(operator.page, operatorEmail, /\/operator$/);
  await operator.page.waitForLoadState('networkidle');
  await shoot(operator.page, 'operator', 'kiosks');

  const card = operator.page.locator('a[href*="/operator/kiosks/"]').first();
  if (await card.count()) {
    const href = await card.getAttribute('href');
    await open(operator.page, href.replace(/^\//, ''), 'operator', 'kiosk');
  } else if (kiosk) {
    await open(operator.page, `operator/kiosks/${kiosk.id}`, 'operator', 'kiosk');
  }

  for (const route of ['tasks', 'incidents', 'inventory', 'scan', 'kiosk-login', 'activate']) {
    await open(operator.page, `operator/${route}`, 'operator', route);
  }
  await operator.context.close();
} finally {
  await browser.close();
}

console.log(`\n${shots.length} pictures in ${out}`);
if (failures.length) {
  console.log('Problems:');
  failures.forEach((line) => console.log(`  ${line}`));
}
