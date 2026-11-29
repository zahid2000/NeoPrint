// The document scan of the phone upload page (T-505, docs/PHONE_UPLOAD.md,
// docs/DESIGN_SYSTEM.md §5.7). Loaded only when "Sənədi skan et" is tapped,
// together with OpenCV.js from our own server; the camera picture never
// leaves the phone - only the finished PDF is uploaded, as any other file.
//
// The core (finding the page, its corners, the straightened picture, the
// PDF) runs in Node too: tools/phone-scan-test checks it against OpenCV.js.
(function (root) {
  'use strict';

  // ------------------------------------------------------------------ core

  var core = {};

  /** Longest side of the picture the page is looked for in, while aiming. */
  core.DETECT_SIDE = 480;

  /** Longest side of a straightened page: about 200 dpi on A4. */
  core.PAGE_SIDE = 2400;

  /** Longest side of a PDF page in points: A4's height. */
  core.PDF_SIDE = 842;

  function distance(a, b) { return Math.hypot(a.x - b.x, a.y - b.y); }

  /** The four corners clockwise from the top left, whatever order they came in. */
  core.orderCorners = function (points) {
    var bySum = points.slice().sort(function (a, b) { return (a.x + a.y) - (b.x + b.y); });
    var byDiff = points.slice().sort(function (a, b) { return (a.y - a.x) - (b.y - b.x); });
    return [bySum[0], byDiff[0], bySum[3], byDiff[3]];
  };

  /**
   * Whether four corners (clockwise from the top left) make a page that can
   * be straightened: they go round one way with no side crossing another,
   * and every side is at least 5% of the picture across - as on the phone
   * app's editor (mobile scan_processing.dart).
   */
  core.isUsable = function (corners, width, height) {
    var sign = 0;
    var least = 0.05 * Math.min(width, height);
    for (var i = 0; i < 4; i++) {
      var a = corners[i], b = corners[(i + 1) % 4], c = corners[(i + 2) % 4];
      if (distance(a, b) < least) { return false; }
      var cross = (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
      if (Math.abs(cross) < 1e-6) { return false; }
      var s = cross > 0 ? 1 : -1;
      if (sign !== 0 && s !== sign) { return false; }
      sign = s;
    }
    return true;
  };

  /** The corners when nothing was found: the picture less a margin. */
  core.defaultCorners = function (width, height) {
    var mx = width * 0.08, my = height * 0.08;
    return [
      { x: mx, y: my }, { x: width - mx, y: my },
      { x: width - mx, y: height - my }, { x: mx, y: height - my },
    ];
  };

  /** The straightened page's size in pixels: its sides as photographed, at most PAGE_SIDE. */
  core.pageSize = function (corners) {
    var width = Math.max(distance(corners[0], corners[1]), distance(corners[3], corners[2]));
    var height = Math.max(distance(corners[0], corners[3]), distance(corners[1], corners[2]));
    var scale = Math.min(1, core.PAGE_SIDE / Math.max(width, height));
    return { width: Math.max(1, Math.round(width * scale)), height: Math.max(1, Math.round(height * scale)) };
  };

  function quadOf(cv, contour) {
    var approx = new cv.Mat();
    try {
      var perimeter = cv.arcLength(contour, true);
      // From tight to loose: a page's corners rounded by the camera still come out as four.
      for (var eps = 0.02; eps <= 0.08; eps += 0.02) {
        cv.approxPolyDP(contour, approx, eps * perimeter, true);
        if (approx.rows === 4) {
          if (!cv.isContourConvex(approx)) { return null; }
          var points = [];
          for (var i = 0; i < 4; i++) { points.push({ x: approx.data32S[i * 2], y: approx.data32S[i * 2 + 1] }); }
          return points;
        }
        if (approx.rows < 4) { return null; }
      }
      return null;
    } finally {
      approx.delete();
    }
  }

  /** The line (point, unit direction) through points, least squares across it. */
  function fitLine(points) {
    var n = points.length, mx = 0, my = 0;
    points.forEach(function (p) { mx += p.x; my += p.y; });
    mx /= n; my /= n;
    var sxx = 0, syy = 0, sxy = 0;
    points.forEach(function (p) { var dx = p.x - mx, dy = p.y - my; sxx += dx * dx; syy += dy * dy; sxy += dx * dy; });
    var angle = 0.5 * Math.atan2(2 * sxy, sxx - syy);
    return { x: mx, y: my, dx: Math.cos(angle), dy: Math.sin(angle) };
  }

  function cross(a, b) {
    var det = a.dx * b.dy - a.dy * b.dx;
    if (Math.abs(det) < 1e-9) { return null; }
    var s = ((b.x - a.x) * b.dy - (b.y - a.y) * b.dx) / det;
    return { x: a.x + a.dx * s, y: a.y + a.dy * s };
  }

  /**
   * Sharper corners: a line through the outline's points along each side
   * (its middle part, away from the corners the blur rounds), the corners
   * where they meet. A side with too few points keeps the rough corners.
   */
  core.refineCorners = function (outline, corners) {
    var lines = [];
    for (var i = 0; i < 4; i++) {
      var a = corners[i], b = corners[(i + 1) % 4];
      var length = distance(a, b);
      var ux = (b.x - a.x) / length, uy = (b.y - a.y) / length;
      var near = outline.filter(function (p) {
        var t = ((p.x - a.x) * ux + (p.y - a.y) * uy) / length;
        var off = Math.abs((p.x - a.x) * uy - (p.y - a.y) * ux);
        return t > 0.15 && t < 0.85 && off < Math.max(4, 0.03 * length);
      });
      if (near.length < 2) { return corners; }
      lines.push(fitLine(near));
    }
    var refined = [];
    for (var k = 0; k < 4; k++) {
      var point = cross(lines[(k + 3) % 4], lines[k]);
      if (!point || distance(point, corners[k]) > 0.1 * distance(corners[k], corners[(k + 2) % 4])) { return corners; }
      refined.push(point);
    }
    return refined;
  };

  function pointsOf(contour) {
    var out = [];
    for (var i = 0; i < contour.rows; i++) { out.push({ x: contour.data32S[i * 2], y: contour.data32S[i * 2 + 1] }); }
    return out;
  }

  /**
   * The page in an RGBA picture (a cv.Mat): its four corners clockwise from
   * the top left, in the picture's pixels, or null when no page fills at
   * least a fifth of it. Edges (Canny, thresholds from the picture's own
   * brightness), gaps closed, the largest convex four-sided outline wins.
   */
  core.findPage = function (cv, rgba) {
    var gray = new cv.Mat(), edges = new cv.Mat(), hierarchy = new cv.Mat();
    var contours = new cv.MatVector();
    var kernel = cv.getStructuringElement(cv.MORPH_RECT, new cv.Size(3, 3));
    try {
      cv.cvtColor(rgba, gray, cv.COLOR_RGBA2GRAY);
      cv.GaussianBlur(gray, gray, new cv.Size(5, 5), 0);
      var mean = cv.mean(gray)[0];
      cv.Canny(gray, edges, Math.max(10, 0.66 * mean), Math.min(255, Math.max(40, 1.33 * mean)));
      cv.morphologyEx(edges, edges, cv.MORPH_CLOSE, kernel);
      cv.dilate(edges, edges, kernel);
      cv.findContours(edges, contours, hierarchy, cv.RETR_LIST, cv.CHAIN_APPROX_SIMPLE);

      var area = rgba.cols * rgba.rows;
      var best = null, bestArea = 0.2 * area;
      for (var i = 0; i < contours.size(); i++) {
        var contour = contours.get(i);
        try {
          if (cv.contourArea(contour) < bestArea) { continue; }
          var hull = new cv.Mat();
          try {
            cv.convexHull(contour, hull, false, true);
            var points = quadOf(cv, hull);
            if (!points) { continue; }
            var corners = core.orderCorners(points);
            var quad = cv.matFromArray(4, 1, cv.CV_32SC2, flat(corners).map(Math.round));
            var quadArea = cv.contourArea(quad);
            quad.delete();
            // Not the picture's own border: that is not a page.
            if (quadArea > bestArea && quadArea < 0.98 * area && core.isUsable(corners, rgba.cols, rgba.rows)) {
              best = core.refineCorners(pointsOf(contour), corners);
              bestArea = quadArea;
            }
          } finally {
            hull.delete();
          }
        } finally {
          contour.delete();
        }
      }
      return best;
    } finally {
      gray.delete(); edges.delete(); hierarchy.delete(); contours.delete(); kernel.delete();
    }
  };

  function flat(corners) {
    var out = [];
    corners.forEach(function (p) { out.push(p.x, p.y); });
    return out;
  }

  /** The page cut out along the corners and straightened (a new RGBA cv.Mat; the caller deletes it). */
  core.straighten = function (cv, rgba, corners) {
    var size = core.pageSize(corners);
    var from = cv.matFromArray(4, 1, cv.CV_32FC2, flat(corners));
    var to = cv.matFromArray(4, 1, cv.CV_32FC2, [0, 0, size.width, 0, size.width, size.height, 0, size.height]);
    var transform = cv.getPerspectiveTransform(from, to);
    var page = new cv.Mat();
    try {
      cv.warpPerspective(rgba, page, transform, new cv.Size(size.width, size.height), cv.INTER_LINEAR, cv.BORDER_REPLICATE, new cv.Scalar());
      return page;
    } finally {
      from.delete(); to.delete(); transform.delete();
    }
  };

  /** Moves the shown corners a part of the way to the newly found ones, so the outline does not jitter. */
  core.smooth = function (shown, found, weight) {
    if (!shown || !found) { return found; }
    return found.map(function (p, i) {
      if (distance(p, shown[i]) > 60) { return p; }
      return { x: shown[i].x + (p.x - shown[i].x) * weight, y: shown[i].y + (p.y - shown[i].y) * weight };
    });
  };

  function ascii(text) {
    var bytes = new Uint8Array(text.length);
    for (var i = 0; i < text.length; i++) { bytes[i] = text.charCodeAt(i) & 0xff; }
    return bytes;
  }

  /**
   * One PDF of JPEG pages ({ jpeg: Uint8Array, width, height } in pixels),
   * each page the picture's shape with its longer side PDF_SIDE points. The
   * pictures go in as they are (DCTDecode); nothing else is written.
   */
  core.buildPdf = function (pages) {
    var chunks = [], offsets = [], length = 0;
    function put(part) {
      var bytes = typeof part === 'string' ? ascii(part) : part;
      chunks.push(bytes);
      length += bytes.length;
    }
    function object(number, body) {
      offsets[number] = length;
      put(number + ' 0 obj\n');
      body();
      put('\nendobj\n');
    }

    var count = pages.length;
    // 1 catalog, 2 page tree, then per page: page, its content, its picture.
    var kids = [];
    for (var k = 0; k < count; k++) { kids.push((3 + k * 3) + ' 0 R'); }

    put('%PDF-1.4\n%âãÏÓ\n');
    object(1, function () { put('<< /Type /Catalog /Pages 2 0 R >>'); });
    object(2, function () { put('<< /Type /Pages /Kids [' + kids.join(' ') + '] /Count ' + count + ' >>'); });
    pages.forEach(function (page, i) {
      var pageNo = 3 + i * 3, contentNo = pageNo + 1, imageNo = pageNo + 2;
      var scale = core.PDF_SIDE / Math.max(page.width, page.height);
      var w = (page.width * scale).toFixed(2), h = (page.height * scale).toFixed(2);
      var draw = 'q ' + w + ' 0 0 ' + h + ' 0 0 cm /Im0 Do Q';
      object(pageNo, function () {
        put('<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ' + w + ' ' + h + '] /Resources << /XObject << /Im0 ' + imageNo + ' 0 R >> >> /Contents ' + contentNo + ' 0 R >>');
      });
      object(contentNo, function () { put('<< /Length ' + draw.length + ' >>\nstream\n' + draw + '\nendstream'); });
      object(imageNo, function () {
        put('<< /Type /XObject /Subtype /Image /Width ' + page.width + ' /Height ' + page.height +
          ' /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length ' + page.jpeg.length + ' >>\nstream\n');
        put(page.jpeg);
        put('\nendstream');
      });
    });

    var size = 3 + count * 3;
    var xref = length;
    put('xref\n0 ' + size + '\n0000000000 65535 f \n');
    for (var n = 1; n < size; n++) { put(String(offsets[n]).padStart(10, '0') + ' 00000 n \n'); }
    put('trailer\n<< /Size ' + size + ' /Root 1 0 R >>\nstartxref\n' + xref + '\n%%EOF\n');

    var out = new Uint8Array(length), at = 0;
    chunks.forEach(function (bytes) { out.set(bytes, at); at += bytes.length; });
    return out;
  };

  /** Waits for OpenCV.js: its module is a thenable that resolves to itself, so it is unwrapped by hand. */
  core.ready = function (cv) {
    return new Promise(function (resolve, reject) {
      if (!cv) { reject(new Error('OpenCV.js is not loaded')); return; }
      if (cv.Mat) { resolve({ cv: cv }); return; }
      if (typeof cv.then === 'function') { cv.then(function (module) { resolve({ cv: module }); }); return; }
      cv.onRuntimeInitialized = function () { resolve({ cv: cv }); };
    });
  };

  if (typeof module === 'object' && module.exports) {
    module.exports = core;
    return;
  }

  // -------------------------------------------------------------------- UI

  var MAX_PAGES = 20;
  /** The round marks on the found page's corners while aiming (T-510), CSS pixels. */
  var CORNER_MARK_RADIUS = 12;
  var cvLoading = null;

  function loadScript(src) {
    return new Promise(function (resolve, reject) {
      var script = document.createElement('script');
      script.src = src;
      script.async = true;
      script.onload = resolve;
      script.onerror = function () { reject(new Error('not loaded: ' + src)); };
      document.head.appendChild(script);
    });
  }

  function loadCv(src) {
    if (!cvLoading) {
      // Kept in a box to the end: returned bare from a then(), the module would be unwrapped forever.
      cvLoading = loadScript(src).then(function () { return core.ready(root.cv); });
      cvLoading.catch(function () { cvLoading = null; });
    }
    return cvLoading;
  }

  function el(tag, className, text) {
    var node = document.createElement(tag);
    if (className) { node.className = className; }
    if (text !== undefined) { node.textContent = text; }
    return node;
  }

  function fill(text, values) {
    return text.replace(/\{(\w+)\}/g, function (_, name) { return values[name]; });
  }

  function stamp() {
    var d = new Date();
    var two = function (n) { return String(n).padStart(2, '0'); };
    return d.getFullYear() + '-' + two(d.getMonth() + 1) + '-' + two(d.getDate()) + '-' + two(d.getHours()) + two(d.getMinutes());
  }

  /**
   * Opens the scan over the page. options: texts (the page's), cvUrl,
   * maxPages, onDone(file) with the finished PDF, onClose() when left
   * without one.
   */
  function open(options) {
    var t = options.texts;
    var maxPages = Math.min(MAX_PAGES, options.maxPages || MAX_PAGES);
    var cv = null, stream = null, timer = 0, shown = null, closing = false, ended = false;
    var pages = [];

    var overlay = el('div', 'scan');
    overlay.setAttribute('role', 'dialog');
    overlay.setAttribute('aria-modal', 'true');
    overlay.setAttribute('aria-label', t.scan);

    var top = el('div', 'scan__top');
    var close = el('button', 'scan__close', '✕');
    close.type = 'button';
    close.setAttribute('aria-label', t.scanClose);
    var status = el('p', 'scan__status', t.scanLoading);
    status.setAttribute('aria-live', 'polite');
    top.appendChild(status);
    top.appendChild(close);

    var stage = el('div', 'scan__stage');
    var video = el('video', 'scan__video');
    video.setAttribute('playsinline', '');
    video.setAttribute('autoplay', '');
    video.muted = true;
    var outline = el('canvas', 'scan__outline');
    outline.setAttribute('aria-hidden', 'true');
    stage.appendChild(video);
    stage.appendChild(outline);

    var bottom = el('div', 'scan__bottom');
    var thumbs = el('ul', 'scan__thumbs');
    var actions = el('div', 'scan__actions');
    var finish = el('button', 'secondary scan__finish');
    finish.type = 'button';
    var shoot = el('button', 'scan__shoot');
    shoot.type = 'button';
    shoot.setAttribute('aria-label', t.scanShoot);
    shoot.appendChild(el('span', 'scan__shoot-ring'));
    actions.appendChild(finish);
    actions.appendChild(shoot);
    bottom.appendChild(thumbs);
    bottom.appendChild(actions);

    // The corner editor, over the camera while a shot is checked.
    var edit = el('div', 'scan__edit');
    edit.hidden = true;
    var editStage = el('div', 'scan__edit-stage');
    var shotView = el('canvas', 'scan__shot');
    editStage.appendChild(shotView);
    var editBar = el('div', 'scan__edit-bar');
    var retake = el('button', 'secondary', t.scanRetake);
    retake.type = 'button';
    var save = el('button', 'primary', t.scanSave);
    save.type = 'button';
    editBar.appendChild(retake);
    editBar.appendChild(save);
    edit.appendChild(editStage);
    edit.appendChild(editBar);

    overlay.appendChild(top);
    overlay.appendChild(stage);
    overlay.appendChild(bottom);
    overlay.appendChild(edit);
    document.body.appendChild(overlay);
    document.body.classList.add('scanning');

    var small = document.createElement('canvas');
    var shot = document.createElement('canvas');
    var corners = null;
    var handles = [];

    function setStatus(text, tone) {
      status.textContent = text;
      status.className = 'scan__status' + (tone ? ' scan__status--' + tone : '');
    }

    function renderBar() {
      finish.textContent = fill(t.scanFinish, { n: pages.length });
      finish.disabled = pages.length === 0;
      shoot.disabled = !cv || !stream || pages.length >= maxPages;
      thumbs.textContent = '';
      pages.forEach(function (page, i) {
        var item = el('li', 'scan__thumb');
        var img = el('img');
        img.src = page.url;
        img.alt = fill(t.scanPage, { n: i + 1 });
        var remove = el('button', 'scan__thumb-remove', '✕');
        remove.type = 'button';
        remove.setAttribute('aria-label', fill(t.scanRemovePage, { n: i + 1 }));
        remove.addEventListener('click', function () {
          URL.revokeObjectURL(page.url);
          pages.splice(i, 1);
          closing = false;
          renderBar();
          aimStatus();
        });
        item.appendChild(img);
        item.appendChild(remove);
        thumbs.appendChild(item);
      });
    }

    function aimStatus() {
      if (pages.length >= maxPages) { setStatus(fill(t.scanMaxPages, { max: maxPages }), 'warning'); return; }
      setStatus(shown ? t.scanFound : t.scanAim, shown ? 'success' : '');
    }

    // The video's box inside the stage (object-fit: contain).
    function videoBox() {
      var w = stage.clientWidth, h = stage.clientHeight;
      var vw = video.videoWidth || 1, vh = video.videoHeight || 1;
      var scale = Math.min(w / vw, h / vh);
      return { scale: scale, x: (w - vw * scale) / 2, y: (h - vh * scale) / 2, width: w, height: h };
    }

    function token(name) {
      return getComputedStyle(document.documentElement).getPropertyValue(name).trim();
    }

    function brand() {
      return token('--brand-500');
    }

    function drawOutline() {
      var box = videoBox();
      var ratio = window.devicePixelRatio || 1;
      outline.width = Math.round(box.width * ratio);
      outline.height = Math.round(box.height * ratio);
      var g = outline.getContext('2d');
      g.setTransform(ratio, 0, 0, ratio, 0, 0);
      g.clearRect(0, 0, box.width, box.height);
      if (!shown) { return; }
      g.beginPath();
      shown.forEach(function (p, i) {
        var x = box.x + p.x * box.scale, y = box.y + p.y * box.scale;
        if (i === 0) { g.moveTo(x, y); } else { g.lineTo(x, y); }
      });
      g.closePath();
      // No frame line (T-510): the page is tinted and its corners carry round marks, as in Adobe Scan.
      g.globalAlpha = 0.2;
      g.fillStyle = brand();
      g.fill();
      g.globalAlpha = 1;
      shown.forEach(function (p) {
        g.beginPath();
        g.arc(box.x + p.x * box.scale, box.y + p.y * box.scale, CORNER_MARK_RADIUS, 0, Math.PI * 2);
        g.fillStyle = token('--neutral-0');
        g.fill();
        g.lineWidth = 4;
        g.strokeStyle = brand();
        g.stroke();
      });
    }

    function detect() {
      if (!cv || !video.videoWidth || !edit.hidden) { return; }
      var vw = video.videoWidth, vh = video.videoHeight;
      var scale = Math.min(1, core.DETECT_SIDE / Math.max(vw, vh));
      small.width = Math.round(vw * scale);
      small.height = Math.round(vh * scale);
      var g = small.getContext('2d', { willReadFrequently: true });
      g.drawImage(video, 0, 0, small.width, small.height);
      var mat = cv.matFromImageData(g.getImageData(0, 0, small.width, small.height));
      try {
        var found = core.findPage(cv, mat);
        found = found && found.map(function (p) { return { x: p.x / scale, y: p.y / scale }; });
        shown = core.smooth(shown, found, 0.5);
      } catch (e) {
        shown = null;
      } finally {
        mat.delete();
      }
      drawOutline();
      if (!closing) { aimStatus(); }
    }

    function stopCamera() {
      clearInterval(timer);
      timer = 0;
      if (stream) { stream.getTracks().forEach(function (track) { track.stop(); }); }
      stream = null;
    }

    function end(file) {
      if (ended) { return; }
      ended = true;
      stopCamera();
      window.removeEventListener('resize', onResize);
      pages.forEach(function (page) { URL.revokeObjectURL(page.url); });
      document.body.classList.remove('scanning');
      overlay.remove();
      if (file) { options.onDone(file); } else if (options.onClose) { options.onClose(); }
    }

    function fail(text) {
      stopCamera();
      shown = null;
      drawOutline();
      setStatus(text, 'danger');
      renderBar();
    }

    // ---- the corner editor

    function shotBox() {
      var w = editStage.clientWidth, h = editStage.clientHeight;
      var scale = Math.min(w / shot.width, h / shot.height);
      return { scale: scale, x: (w - shot.width * scale) / 2, y: (h - shot.height * scale) / 2, width: w, height: h };
    }

    function drawShot() {
      var box = shotBox();
      var ratio = window.devicePixelRatio || 1;
      shotView.width = Math.round(box.width * ratio);
      shotView.height = Math.round(box.height * ratio);
      var g = shotView.getContext('2d');
      g.setTransform(ratio, 0, 0, ratio, 0, 0);
      g.clearRect(0, 0, box.width, box.height);
      g.drawImage(shot, box.x, box.y, shot.width * box.scale, shot.height * box.scale);
      g.beginPath();
      corners.forEach(function (p, i) {
        var x = box.x + p.x * box.scale, y = box.y + p.y * box.scale;
        if (i === 0) { g.moveTo(x, y); } else { g.lineTo(x, y); }
      });
      g.closePath();
      g.lineWidth = 3;
      var usable = core.isUsable(corners, shot.width, shot.height);
      g.strokeStyle = usable ? brand() : getComputedStyle(document.documentElement).getPropertyValue('--danger-500').trim();
      g.stroke();
      handles.forEach(function (handle, i) {
        handle.style.left = (box.x + corners[i].x * box.scale) + 'px';
        handle.style.top = (box.y + corners[i].y * box.scale) + 'px';
      });
      save.disabled = !usable;
      setStatus(usable ? t.scanEditHint : t.scanBadShape, usable ? '' : 'danger');
    }

    function makeHandles() {
      handles.forEach(function (handle) { handle.remove(); });
      handles = [0, 1, 2, 3].map(function (i) {
        var handle = el('button', 'scan__handle');
        handle.type = 'button';
        handle.setAttribute('aria-label', fill(t.scanCorner, { n: i + 1 }));
        var dragging = false;
        handle.addEventListener('pointerdown', function (event) {
          dragging = true;
          handle.setPointerCapture(event.pointerId);
          event.preventDefault();
        });
        handle.addEventListener('pointermove', function (event) {
          if (!dragging) { return; }
          var box = shotBox();
          var rect = editStage.getBoundingClientRect();
          var x = (event.clientX - rect.left - box.x) / box.scale;
          var y = (event.clientY - rect.top - box.y) / box.scale;
          corners[i] = { x: Math.max(0, Math.min(shot.width, x)), y: Math.max(0, Math.min(shot.height, y)) };
          drawShot();
        });
        var stop = function () { dragging = false; };
        handle.addEventListener('pointerup', stop);
        handle.addEventListener('pointercancel', stop);
        // Without a finger: the arrow keys move the corner.
        handle.addEventListener('keydown', function (event) {
          var step = Math.max(shot.width, shot.height) / 100;
          var moves = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] };
          var move = moves[event.key];
          if (!move) { return; }
          event.preventDefault();
          corners[i] = {
            x: Math.max(0, Math.min(shot.width, corners[i].x + move[0])),
            y: Math.max(0, Math.min(shot.height, corners[i].y + move[1])),
          };
          drawShot();
        });
        editStage.appendChild(handle);
        return handle;
      });
    }

    function takeShot() {
      if (!cv || !video.videoWidth || pages.length >= maxPages) { return; }
      shot.width = video.videoWidth;
      shot.height = video.videoHeight;
      shot.getContext('2d').drawImage(video, 0, 0);
      corners = shown && core.isUsable(shown, shot.width, shot.height)
        ? shown.map(function (p) { return { x: p.x, y: p.y }; })
        : core.defaultCorners(shot.width, shot.height);
      clearInterval(timer);
      timer = 0;
      edit.hidden = false;
      makeHandles();
      drawShot();
      save.focus();
    }

    function backToCamera() {
      edit.hidden = true;
      handles.forEach(function (handle) { handle.remove(); });
      handles = [];
      if (stream && !timer) { timer = setInterval(detect, 200); }
      renderBar();
      aimStatus();
    }

    function keepPage() {
      if (!core.isUsable(corners, shot.width, shot.height)) { return; }
      save.disabled = true;
      var rgba = cv.imread(shot);
      var page;
      try {
        page = core.straighten(cv, rgba, corners);
      } finally {
        rgba.delete();
      }
      var out = document.createElement('canvas');
      cv.imshow(out, page);
      page.delete();
      out.toBlob(function (blob) {
        if (!blob) { save.disabled = false; return; }
        pages.push({ blob: blob, width: out.width, height: out.height, url: URL.createObjectURL(blob) });
        backToCamera();
      }, 'image/jpeg', 0.85);
    }

    async function done() {
      if (pages.length === 0) { return; }
      finish.disabled = true;
      shoot.disabled = true;
      setStatus(t.scanBuilding, '');
      try {
        var parts = await Promise.all(pages.map(async function (page) {
          return { jpeg: new Uint8Array(await page.blob.arrayBuffer()), width: page.width, height: page.height };
        }));
        var pdf = core.buildPdf(parts);
        end(new File([pdf], t.scanFileName + '-' + stamp() + '.pdf', { type: 'application/pdf' }));
      } catch (e) {
        setStatus(t.scanFailed, 'danger');
        renderBar();
      }
    }

    function onResize() {
      if (edit.hidden) { drawOutline(); } else { drawShot(); }
    }

    close.addEventListener('click', function () {
      // Pages already taken are not thrown away on one tap.
      if (pages.length > 0 && !closing) {
        closing = true;
        setStatus(fill(t.scanCloseConfirm, { n: pages.length }), 'warning');
        return;
      }
      end(null);
    });
    shoot.addEventListener('click', takeShot);
    finish.addEventListener('click', done);
    retake.addEventListener('click', backToCamera);
    save.addEventListener('click', keepPage);
    window.addEventListener('resize', onResize);
    renderBar();
    close.focus();

    var camera = navigator.mediaDevices.getUserMedia({
      audio: false,
      video: { facingMode: { ideal: 'environment' }, width: { ideal: 2560 }, height: { ideal: 1440 } },
    });

    Promise.all([
      camera.then(function (s) {
        if (ended) { s.getTracks().forEach(function (track) { track.stop(); }); return; }
        stream = s;
        video.srcObject = s;
        return video.play();
      }).catch(function (error) {
        var name = error && error.name;
        throw { reason: name === 'NotAllowedError' || name === 'SecurityError' ? t.scanDenied : name === 'NotFoundError' || name === 'OverconstrainedError' ? t.scanNoCamera : t.scanFailed };
      }),
      loadCv(options.cvUrl).then(function (box) { cv = box.cv; }).catch(function () { throw { reason: t.scanFailed }; }),
    ]).then(function () {
      if (ended) { return; }
      renderBar();
      aimStatus();
      timer = setInterval(detect, 200);
    }).catch(function (problem) {
      if (!ended) { fail(problem && problem.reason ? problem.reason : t.scanFailed); }
    });
  }

  root.NeoPrintScan = { open: open, core: core };
})(typeof self !== 'undefined' ? self : this);
