// Checks the core of the phone upload page's document scan (T-505,
// backend/src/NeoPrint.Api/PublicPages/phone-scan.js) against the same
// OpenCV.js the API image serves: a page is found in a picture, its corners
// come in order, a slanted page is straightened, an empty picture finds
// nothing, and the PDF of the pages is well formed.
//
//   node tools/phone-scan-test/check.mjs [path/to/opencv.js]
//
// Without a path, OpenCV.js is downloaded once into the system temp folder
// and checked against the pin the backend Dockerfile uses.
import { createHash } from 'node:crypto';
import { existsSync, readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const repo = resolve(here, '..', '..');
const require = createRequire(import.meta.url);

function pin() {
  const dockerfile = readFileSync(join(repo, 'backend', 'Dockerfile'), 'utf8');
  const version = /ARG OPENCV_JS_VERSION=(\S+)/.exec(dockerfile)?.[1];
  const sha = /ARG OPENCV_JS_SHA256=(\S+)/.exec(dockerfile)?.[1];
  if (!version || !sha) throw new Error('backend/Dockerfile has no OPENCV_JS_VERSION / OPENCV_JS_SHA256');
  return { version, sha };
}

async function openCvFile() {
  if (process.argv[2]) return resolve(process.argv[2]);
  const { version, sha } = pin();
  const folder = join(tmpdir(), 'neoprint-opencv-js');
  const file = join(folder, `opencv-${version}.js`);
  const sum = (bytes) => createHash('sha256').update(bytes).digest('hex');
  if (existsSync(file) && sum(readFileSync(file)) === sha) return file;
  const response = await fetch(`https://docs.opencv.org/${version}/opencv.js`);
  if (!response.ok) throw new Error(`OpenCV.js ${version}: HTTP ${response.status}`);
  const bytes = Buffer.from(await response.arrayBuffer());
  if (sum(bytes) !== sha) throw new Error(`OpenCV.js ${version}: SHA-256 ${sum(bytes)} is not the pinned ${sha}`);
  mkdirSync(folder, { recursive: true });
  writeFileSync(file, bytes);
  return file;
}

let failed = 0;
function check(name, ok, detail = '') {
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}${ok || !detail ? '' : ` - ${detail}`}`);
  if (!ok) failed++;
}

const core = require(join(repo, 'backend', 'src', 'NeoPrint.Api', 'PublicPages', 'phone-scan.js'));
const { cv } = await core.ready(require(await openCvFile()));

/** A dark, grainy table with a light page on it at the given corners. */
function picture(width, height, corners) {
  const mat = new cv.Mat(height, width, cv.CV_8UC4, new cv.Scalar(60, 55, 50, 255));
  // Deterministic grain, so the edges are not trivially clean.
  let seed = 7;
  const data = mat.data;
  for (let i = 0; i < data.length; i += 4) {
    seed = (seed * 1103515245 + 12345) & 0x7fffffff;
    const noise = (seed % 21) - 10;
    data[i] += noise; data[i + 1] += noise; data[i + 2] += noise;
  }
  if (corners) {
    const points = cv.matFromArray(4, 1, cv.CV_32SC2, corners.flatMap((p) => [p.x, p.y]));
    const shapes = new cv.MatVector();
    shapes.push_back(points);
    cv.fillPoly(mat, shapes, new cv.Scalar(235, 235, 230, 255));
    // Some "text" on the page.
    for (let line = 0; line < 6; line++) {
      const y = Math.round(corners[0].y + (corners[3].y - corners[0].y) * (0.25 + line * 0.1));
      const x0 = Math.round(Math.max(corners[0].x, corners[3].x) + 30);
      cv.line(mat, new cv.Point(x0, y), new cv.Point(x0 + 120, y), new cv.Scalar(40, 40, 40, 255), 3);
    }
    points.delete(); shapes.delete();
  }
  return mat;
}

function near(found, expected, tolerance) {
  return found && found.every((p, i) => Math.hypot(p.x - expected[i].x, p.y - expected[i].y) <= tolerance);
}

const show = (corners) => JSON.stringify(corners && corners.map((p) => [Math.round(p.x), Math.round(p.y)]));

// A page held straight.
{
  const page = [{ x: 80, y: 50 }, { x: 400, y: 60 }, { x: 390, y: 450 }, { x: 70, y: 440 }];
  const mat = picture(480, 500, page);
  const found = core.findPage(cv, mat);
  check('a page held straight is found at its corners', near(found, page, 6), show(found));
  mat.delete();
}

// A page photographed at a slant: narrower at the top.
{
  const page = [{ x: 150, y: 60 }, { x: 330, y: 70 }, { x: 440, y: 330 }, { x: 40, y: 320 }];
  const mat = picture(480, 360, page);
  const found = core.findPage(cv, mat);
  check('a slanted page is found at its corners', near(found, page, 6), show(found));

  // Straightened: the page's own shape, light all over, no table left.
  if (found) {
    const flat = core.straighten(cv, mat, found);
    const size = core.pageSize(found);
    check('the straightened page has the size of its sides', flat.cols === size.width && flat.rows === size.height, `${flat.cols}x${flat.rows}`);
    const inner = flat.roi(new cv.Rect(5, 5, flat.cols - 10, flat.rows - 10));
    const mean = cv.mean(inner);
    check('the straightened page is the page, not the table', mean[0] > 180, `mean ${mean[0].toFixed(0)}`);
    inner.delete(); flat.delete();
  }
  mat.delete();
}

// Nothing to find.
{
  const mat = picture(480, 360, null);
  check('an empty table finds no page', core.findPage(cv, mat) === null);
  mat.delete();
}

// A page too small to be the document.
{
  const page = [{ x: 200, y: 150 }, { x: 260, y: 150 }, { x: 260, y: 210 }, { x: 200, y: 210 }];
  const mat = picture(480, 360, page);
  check('a small card is not taken for the page', core.findPage(cv, mat) === null);
  mat.delete();
}

// Corners: in order whatever order they come in, and a crossed shape is refused.
{
  const tl = { x: 10, y: 10 }, tr = { x: 100, y: 12 }, br = { x: 98, y: 90 }, bl = { x: 12, y: 88 };
  check('corners come clockwise from the top left', show(core.orderCorners([br, tl, bl, tr])) === show([tl, tr, br, bl]));
  check('a page shape is usable', core.isUsable([tl, tr, br, bl], 110, 100));
  check('a crossed shape is not usable', !core.isUsable([tl, br, tr, bl], 110, 100));
  check('a sliver is not usable', !core.isUsable([tl, { x: 12, y: 10 }, { x: 12, y: 90 }, bl], 110, 100));
  const page = core.pageSize([{ x: 0, y: 0 }, { x: 3000, y: 0 }, { x: 3000, y: 4000 }, { x: 0, y: 4000 }]);
  check('a large page is kept to PAGE_SIDE', page.height === core.PAGE_SIDE && page.width === 1800, JSON.stringify(page));
}

// The PDF: every cross-reference points at its object, the pages are counted, the pictures are whole.
{
  const jpeg = (n) => Uint8Array.from([0xff, 0xd8, ...Array.from({ length: n }, (_, i) => i & 0xff), 0xff, 0xd9]);
  const pdf = Buffer.from(core.buildPdf([
    { jpeg: jpeg(300), width: 1700, height: 2400 },
    { jpeg: jpeg(500), width: 2400, height: 1700 },
  ]));
  const text = pdf.toString('latin1');
  check('the PDF starts and ends as a PDF', text.startsWith('%PDF-1.4\n') && text.endsWith('%%EOF\n'));
  const startxref = Number(/startxref\n(\d+)\n%%EOF\n$/.exec(text)?.[1]);
  check('startxref points at the cross-reference table', text.slice(startxref, startxref + 5) === 'xref\n');
  const entries = [...text.slice(startxref).matchAll(/^(\d{10}) 00000 n $/gm)].map((m) => Number(m[1]));
  check('the table has every object', entries.length === 8, `${entries.length}`);
  check('every entry points at its object', entries.every((offset, i) => text.startsWith(`${i + 1} 0 obj\n`, offset)));
  check('both pages are counted', /\/Count 2 >>/.test(text));
  const short = ((1700 * 842) / 2400).toFixed(2);
  check('a portrait page is A4 tall', text.includes(`/MediaBox [0 0 ${short} 842.00]`), /\/MediaBox \[[^\]]+\]/.exec(text)?.[0]);
  check('a landscape page is A4 wide', text.includes(`/MediaBox [0 0 842.00 ${short}]`));
  const lengths = [...text.matchAll(/\/DCTDecode \/Length (\d+) >>\nstream\n/g)];
  check('each picture is in whole', lengths.length === 2 && lengths.every((m) => {
    const start = m.index + m[0].length;
    const length = Number(m[1]);
    return pdf[start] === 0xff && pdf[start + 1] === 0xd8 && pdf[start + length - 2] === 0xff && pdf[start + length - 1] === 0xd9
      && text.startsWith('\nendstream', start + length);
  }));
}

if (failed) {
  console.error(`${failed} check(s) failed`);
  process.exit(1);
}
console.log('phone scan core: all checks passed');
