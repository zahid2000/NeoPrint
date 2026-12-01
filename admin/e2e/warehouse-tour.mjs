// ---------------------------------------------------------------------------
// The warehouse, every screen of it (T-520): the admin panel's "Anbar" (items,
// a new item, a movement, the movements), the kiosk's "Sərf" tab, and the
// operator panel's refill, "Toner dəyişdirildi", "Anbar" and "Özümə götürürəm".
// A picture of each, for the owner's walk-through, and the checks that tie the
// refill to the shelf: the reams that leave the warehouse follow from the
// sheets that went into the tray, and a shelf that falls under its minimum
// raises its incident at once.
//
//   node e2e/warehouse-tour.mjs ../docs/screenshots/step-8/t520      # from admin/
//
// Brings its own kiosk and items and takes them away at the end (T-266).
// Needs Chrome or Edge.
// ---------------------------------------------------------------------------
import { randomUUID } from 'node:crypto';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

import { makeKiosk, purgeItem, purgeKiosk } from './dev-data.mjs';
import { launchBrowser } from './pages.mjs';

const base = process.env.ADMIN_URL ?? 'http://localhost:8080';
const api = process.env.NEOPRINT_API ?? 'http://localhost:5080';
// The development seed's password (docs/DEV_ENVIRONMENT.md section 4); never a real one.
const password = process.env.NEOPRINT_DEV_PASSWORD ?? 'DevTest!2026';
const shots = process.argv[2] ? resolve(process.argv[2]) : null;
const failures = [];
const check = (ok, text) => {
  console.log(`${ok ? 'ok    ' : 'WRONG '} ${text}`);
  if (!ok) failures.push(text);
};

async function signIn(email) {
  const response = await fetch(`${api}/api/auth/admin/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email, password }),
  });
  if (!response.ok) throw new Error(`sign-in ${email}: ${response.status}`);
  return (await response.json()).accessToken;
}

const root = await signIn('dev-superadmin@neoprint.local');
const call = async (method, path, body) => {
  const response = await fetch(`${api}${path}`, {
    method,
    headers: { Authorization: `Bearer ${root}`, 'Content-Type': 'application/json', 'Idempotency-Key': randomUUID() },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${method} ${path}: ${response.status} ${(await response.text()).slice(0, 200)}`);
  return response.status === 204 ? null : response.json();
};
const itemNow = async (id) => (await call('GET', '/api/admin/inventory/items?includeInactive=true')).find((row) => row.id === id);
const lowIncident = async (id) =>
  (await call('GET', '/api/admin/incidents?status=Open&pageSize=100')).items?.find((row) => row.entityId === id) ?? null;

const run = Date.now().toString(36).slice(-4).toUpperCase();
const kiosk = await makeKiosk(call, `E2E anbar ${run}`);
const items = [];

function takeAway() {
  for (const item of items) purgeItem(api, item.id);
  purgeKiosk(api, kiosk.id, [kiosk.deviceId]);
}

let paper;
let toner;
try {
  // The tray counted at 120 of 500: room for 380 sheets.
  await call('POST', `/api/admin/kiosks/${kiosk.id}/paper/refill`, { paper: 'A4', mode: 'Exact', sheets: 120 });
  paper = await call('POST', '/api/admin/inventory/items', {
    sku: `T520-A4-${run}`,
    name: `A4 kağız ${run}`,
    type: 'PaperA4Ream',
    compatiblePrinterModels: [],
    unit: 'ream',
    sheetsPerUnit: 500,
    minStock: 3,
    location: 'Rəf 1',
    isActive: true,
    initialStock: 4,
  });
  items.push(paper);
  toner = await call('POST', '/api/admin/inventory/items', {
    sku: `T520-TNR-${run}`,
    name: `Toner qara ${run}`,
    type: 'Toner',
    compatiblePrinterModels: [],
    unit: 'piece',
    sheetsPerUnit: null,
    minStock: 1,
    location: 'Rəf 2',
    isActive: true,
    initialStock: 2,
  });
  items.push(toner);
} catch (error) {
  takeAway();
  throw error;
}

const browser = await launchBrowser();
const consoleErrors = [];
const watch = (page, label) => {
  page.on('console', (message) => message.type() === 'error' && consoleErrors.push(`${label}: ${message.text()}`));
  page.on('pageerror', (error) => consoleErrors.push(`${label}: ${error.message}`));
};
const shot = async (page, file, fullPage = false) => {
  if (shots) {
    mkdirSync(shots, { recursive: true });
    await page.waitForTimeout(600);
    await page.screenshot({ path: join(shots, `${file}.png`), fullPage });
  }
};

try {
  // --- Admin panel, desktop ------------------------------------------------------------------
  const desk = await browser.newContext({ viewport: { width: 1440, height: 900 }, serviceWorkers: 'block' });
  const tab = await desk.newPage();
  watch(tab, 'desktop');
  await tab.goto(`${base}/login`, { waitUntil: 'networkidle' });
  await tab.fill('input[type="email"]', 'dev-superadmin@neoprint.local');
  await tab.fill('input[type="password"]', password);
  await tab.click('button[type="submit"]');
  await tab.waitForURL((url) => !url.pathname.startsWith('/login'), { timeout: 20_000 });

  await tab.goto(`${base}/inventory`, { waitUntil: 'networkidle' });
  await shot(tab, 'a01-items');

  const dialog = tab.locator('mat-dialog-container');
  await tab.getByRole('button', { name: 'Yeni məhsul' }).click();
  await dialog.waitFor();
  await shot(tab, 'a02-new-item');
  await dialog.getByRole('button', { name: 'Ləğv et' }).click();
  await dialog.waitFor({ state: 'detached' });

  const row = tab.locator('tr.mat-mdc-row', { hasText: paper.name });
  await row.getByRole('button', { name: 'Hərəkət' }).click();
  await dialog.waitFor();
  await shot(tab, 'a03-movement');
  await dialog.getByRole('button', { name: 'Ləğv et' }).click();
  await dialog.waitFor({ state: 'detached' });

  await tab.goto(`${base}/kiosks/${kiosk.id}`, { waitUntil: 'networkidle' });
  await tab.getByRole('tab', { name: 'Sərf' }).click();
  await tab.waitForLoadState('networkidle');
  await shot(tab, 'a04-kiosk-supplies');

  // --- Operator panel, phone -----------------------------------------------------------------
  const phone = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, serviceWorkers: 'block' });
  const page = await phone.newPage();
  watch(page, 'phone');
  await page.goto(`${base}/login`, { waitUntil: 'networkidle' });
  await page.locator('input[type=email]').fill('dev-operator@neoprint.local');
  await page.locator('input[type=password]').fill(password);
  await page.locator('button[type=submit]').click();
  await page.waitForURL(/\/operator$/, { timeout: 20_000 });

  const card = page.locator(`article[data-kiosk="${kiosk.code}"]`);
  await card.waitFor({ timeout: 20_000 });
  await shot(page, 'o01-kiosks');

  // "Kağız doldur", "Tam doldur": 380 sheets go in - one ream of 500 leaves the shelf.
  await card.locator('button.op-primary').click();
  const box = page.locator('mat-dialog-container');
  await box.waitFor();
  await box.locator('mat-select').click();
  await page.locator('mat-option', { hasText: paper.name }).click();
  await shot(page, 'o02-refill-full');
  const fullText = (await box.innerText()).replace(/\s+/g, ' ');
  check(fullText.includes('Lotoka 380 vərəq əlavə olunur: 120 → 500'), `"Tam doldur" says how many sheets go in: "${fullText.slice(0, 400)}"`);
  check((await box.locator('[data-field="quantity"]').inputValue()) === '1', 'and counts them as one ream');
  check(fullText.includes('380 vərəq ≈ 1 bağlama'), 'the hint says how the ream follows from the sheets');

  // "Əlavə et" 120 sheets: still one ream opened.
  await box.locator('mat-button-toggle', { hasText: 'Əlavə et' }).click();
  await box.getByLabel('Vərəq', { exact: true }).fill('120');
  await page.waitForTimeout(200);
  check((await box.locator('[data-field="quantity"]').inputValue()) === '1', '"Əlavə et" 120 sheets: one ream opened');
  await shot(page, 'o03-refill-add');

  // A full tray filled again: nothing leaves the shelf, and the dialog says so.
  await box.locator('mat-button-toggle', { hasText: 'Dəqiq say' }).click();
  await box.getByLabel('Vərəq', { exact: true }).fill('100');
  await page.waitForTimeout(200);
  check(await box.locator('[data-quantity-none]').isVisible(), 'a count that found fewer sheets takes nothing from the shelf');
  await shot(page, 'o03b-refill-count');
  await box.locator('mat-button-toggle', { hasText: 'Tam doldur' }).click();

  await box.locator('mat-dialog-actions button').last().click();
  await box.waitFor({ state: 'detached' });
  await page.waitForTimeout(1000);

  let shelf = await itemNow(paper.id);
  check(shelf.stock === 3, `"Tam doldur" of 380 sheets takes one ream: 4 → ${shelf.stock}`);
  const supplies = await call('GET', `/api/admin/kiosks/${kiosk.id}/supplies`);
  check(supplies.paper.A4.current === 500, `the tray is full: ${supplies.paper.A4.current}/500`);

  // "Toner dəyişdirildi" from the kiosk's page: the shelf falls under its minimum (2 → 1 is not, 1 → 0 is).
  await page.goto(`${base}/operator/kiosks/${kiosk.id}`, { waitUntil: 'networkidle' });
  await shot(page, 'o04-kiosk', true);
  await page.getByRole('button', { name: 'Toner dəyişdirildi' }).click();
  await box.waitFor();
  await page.waitForTimeout(600);
  await box.locator('mat-form-field', { hasText: 'Anbardan çıxılacaq məhsul' }).locator('mat-select').click({ force: true });
  await page.locator('mat-option', { hasText: toner.name }).click();
  await shot(page, 'o05-replaced');
  await box.locator('mat-dialog-actions button').last().click();
  await box.waitFor({ state: 'detached' });
  await page.waitForTimeout(1000);
  check((await itemNow(toner.id)).stock === 1, 'the toner left the shelf: 2 → 1');
  check((await lowIncident(toner.id)) === null, '1 is not under the minimum of 1: no incident');

  // "Özümə götürürəm": one more ream - 3 → 2, under the minimum of 3, at once.
  await page.goto(`${base}/operator/inventory`, { waitUntil: 'networkidle' });
  await shot(page, 'o06-inventory', true);
  await page.locator('article', { hasText: paper.name }).getByRole('button', { name: 'Özümə götürürəm' }).click();
  await box.waitFor();
  await shot(page, 'o07-take');
  await box.locator('mat-dialog-actions button').last().click();
  await box.waitFor({ state: 'detached' });
  await page.waitForTimeout(1000);
  shelf = await itemNow(paper.id);
  check(shelf.stock === 2, `"Özümə götürürəm" took one ream: 3 → ${shelf.stock}`);
  check((await lowIncident(paper.id)) !== null, 'under the minimum: the "running low" incident is open at once');

  // Back on the admin panel: what moved, and why the item is low.
  await tab.goto(`${base}/inventory`, { waitUntil: 'networkidle' });
  await shot(tab, 'a05-items-after');
  await tab.getByRole('tab', { name: 'Hərəkətlər' }).click();
  await tab.waitForLoadState('networkidle');
  await shot(tab, 'a06-movements');
  const moved = (await tab.locator('tr.mat-mdc-row', { hasText: paper.name }).allInnerTexts()).map((text) => text.replace(/\s+/g, ' '));
  check(moved.some((text) => text.includes('Kioskda işləndi') && text.includes(kiosk.code)), `the refill's ream is written with its kiosk: ${moved.join(' || ')}`);

  await tab.goto(`${base}/kiosks/${kiosk.id}`, { waitUntil: 'networkidle' });
  await tab.getByRole('tab', { name: 'Sərf' }).click();
  await tab.waitForLoadState('networkidle');
  await shot(tab, 'a07-kiosk-supplies-after', true);
  await phone.close();
  await desk.close();
} finally {
  await browser.close();
  takeAway();
}

check(consoleErrors.length === 0, `no console error${consoleErrors.length ? `: ${consoleErrors.join(' | ')}` : ''}`);
console.log(failures.length ? `\n${failures.length} check(s) failed.` : '\nEvery check passed.');
process.exit(failures.length ? 1 : 0);
