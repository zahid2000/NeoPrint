// The phone upload page (T-504, docs/PHONE_UPLOAD.md, docs/DESIGN_SYSTEM.md §5.7).
// Opened from the kiosk's QR; nobody signs in. Everything it may do goes
// through /api/phone-uploads/{key}: list, add, remove, send. No framework,
// nothing loaded from elsewhere. "Sənədi skan et" (T-505) loads
// phone-scan.js and OpenCV.js from this server only when tapped.
(function () {
  'use strict';

  var TEXTS = {
    az: {
      title: 'Faylları kioska göndərin',
      loading: 'Yüklənir…',
      left: 'Bu səhifə {time} dəqiqə açıqdır',
      add: 'Fayl əlavə et',
      limits: 'Ən çox {max} fayl, hər biri ən çox {mb} MB',
      empty: 'Hələ fayl yoxdur. "Fayl əlavə et"ə toxunun.',
      send: 'Çapa göndər ({n})',
      sendWhy: 'Göndərmək üçün ən azı bir fayl əlavə edin.',
      sendWait: 'Fayllar yüklənir, bir az gözləyin.',
      remove: 'Sil',
      retry: 'Yenidən cəhd et',
      uploading: 'Yüklənir {p}%',
      tooMany: 'Ən çox {max} fayl göndərmək olar.',
      tooLarge: 'Fayl {mb} MB-dan böyükdür.',
      type: 'Bu fayl növü çap olunmur: PDF, şəkil, Word, Excel, PowerPoint və ya mətn faylı göndərin.',
      network: 'Yüklənmədi — internet bağlantısını yoxlayıb yenidən cəhd edin.',
      sentTitle: 'Fayllar kioskun ekranındadır',
      sentText: 'Çap seçimlərini və ödənişi kioskda edin. Bu səhifəni bağlaya bilərsiniz.',
      goneTitle: 'Bu link artıq işləmir',
      goneText: 'Vaxtı bitib, fayllar göndərilib və ya kiosk ləğv edib. Kioskda "Telefondan yüklə"yə yenidən toxunun.',
      scan: 'Sənədi skan et',
      scanLoading: 'Skaner hazırlanır…',
      scanAim: 'Sənədi kameranın qarşısında tutun',
      scanFound: 'Sənəd tapıldı — "Çək"ə toxunun',
      scanShoot: 'Çək',
      scanFinish: 'Bitir ({n} səhifə)',
      scanClose: 'Bağla',
      scanCloseConfirm: 'Çəkilmiş {n} səhifə silinəcək. Bağlamaq üçün yenidən toxunun.',
      scanRetake: 'Yenidən çək',
      scanSave: 'Saxla',
      scanEditHint: 'Lazım olsa, dairələri sənədin künclərinə sürüşdürün',
      scanBadShape: 'Künclər sənədin künclərində olmalıdır — dairəni sürüşdürün',
      scanCorner: 'Künc {n} — sürüşdürün',
      scanPage: 'Səhifə {n}',
      scanRemovePage: 'Səhifəni sil: {n}',
      scanMaxPages: 'Bir skanda ən çox {max} səhifə olar — "Bitir"ə toxunun',
      scanBuilding: 'PDF hazırlanır…',
      scanDenied: 'Kameraya icazə verilmədi — brauzerin ayarlarından icazə verin və ya "Fayl əlavə et" ilə şəkil seçin.',
      scanNoCamera: 'Kamera tapılmadı — "Fayl əlavə et" ilə şəkil seçin.',
      scanFailed: 'Skaner açılmadı — internet bağlantısını yoxlayıb yenidən cəhd edin və ya "Fayl əlavə et" ilə şəkil seçin.',
      scanFileName: 'skan',
    },
    en: {
      title: 'Send your files to the kiosk',
      loading: 'Loading…',
      left: 'This page stays open for {time} min',
      add: 'Add a file',
      limits: 'At most {max} files, each up to {mb} MB',
      empty: 'No files yet. Tap "Add a file".',
      send: 'Send to print ({n})',
      sendWhy: 'Add at least one file to send.',
      sendWait: 'Files are uploading, wait a moment.',
      remove: 'Remove',
      retry: 'Try again',
      uploading: 'Uploading {p}%',
      tooMany: 'At most {max} files can be sent.',
      tooLarge: 'The file is larger than {mb} MB.',
      type: 'This kind of file cannot be printed: send a PDF, a picture, Word, Excel, PowerPoint or a text file.',
      network: 'Not uploaded — check the internet connection and try again.',
      sentTitle: 'Your files are on the kiosk screen',
      sentText: 'Choose the print options and pay at the kiosk. You can close this page.',
      goneTitle: 'This link no longer works',
      goneText: 'Its time ran out, the files were sent, or the kiosk cancelled. Tap "Upload from phone" on the kiosk again.',
      scan: 'Scan a document',
      scanLoading: 'Getting the scanner ready…',
      scanAim: 'Hold the document in front of the camera',
      scanFound: 'Document found — tap "Take"',
      scanShoot: 'Take',
      scanFinish: 'Finish ({n} pages)',
      scanClose: 'Close',
      scanCloseConfirm: 'The {n} pages taken will be deleted. Tap again to close.',
      scanRetake: 'Take again',
      scanSave: 'Keep',
      scanEditHint: 'If needed, drag the circles onto the corners of the document',
      scanBadShape: 'The corners must be on the corners of the document — drag a circle',
      scanCorner: 'Corner {n} — drag',
      scanPage: 'Page {n}',
      scanRemovePage: 'Delete page {n}',
      scanMaxPages: 'One scan has at most {max} pages — tap "Finish"',
      scanBuilding: 'Making the PDF…',
      scanDenied: 'The camera was not allowed — allow it in the browser settings or choose a picture with "Add a file".',
      scanNoCamera: 'No camera found — choose a picture with "Add a file".',
      scanFailed: 'The scanner did not open — check the internet connection and try again, or choose a picture with "Add a file".',
      scanFileName: 'scan',
    },
    ru: {
      title: 'Отправьте файлы на киоск',
      loading: 'Загрузка…',
      left: 'Страница открыта ещё {time} мин',
      add: 'Добавить файл',
      limits: 'Не больше {max} файлов, каждый до {mb} МБ',
      empty: 'Файлов пока нет. Нажмите «Добавить файл».',
      send: 'Отправить на печать ({n})',
      sendWhy: 'Чтобы отправить, добавьте хотя бы один файл.',
      sendWait: 'Файлы загружаются, подождите.',
      remove: 'Удалить',
      retry: 'Повторить',
      uploading: 'Загрузка {p}%',
      tooMany: 'Можно отправить не больше {max} файлов.',
      tooLarge: 'Файл больше {mb} МБ.',
      type: 'Этот тип файла не печатается: отправьте PDF, изображение, Word, Excel, PowerPoint или текстовый файл.',
      network: 'Не загружено — проверьте интернет и повторите.',
      sentTitle: 'Файлы на экране киоска',
      sentText: 'Выберите параметры печати и оплатите на киоске. Эту страницу можно закрыть.',
      goneTitle: 'Эта ссылка больше не работает',
      goneText: 'Время вышло, файлы отправлены или киоск отменил. Снова нажмите «Загрузить с телефона» на киоске.',
      scan: 'Сканировать документ',
      scanLoading: 'Сканер готовится…',
      scanAim: 'Держите документ перед камерой',
      scanFound: 'Документ найден — нажмите «Снять»',
      scanShoot: 'Снять',
      scanFinish: 'Готово ({n} стр.)',
      scanClose: 'Закрыть',
      scanCloseConfirm: 'Снятые страницы ({n}) будут удалены. Нажмите ещё раз, чтобы закрыть.',
      scanRetake: 'Переснять',
      scanSave: 'Сохранить',
      scanEditHint: 'При необходимости перетащите кружки на углы документа',
      scanBadShape: 'Углы должны быть на углах документа — перетащите кружок',
      scanCorner: 'Угол {n} — перетащите',
      scanPage: 'Страница {n}',
      scanRemovePage: 'Удалить страницу {n}',
      scanMaxPages: 'В одном скане не больше {max} страниц — нажмите «Готово»',
      scanBuilding: 'PDF создаётся…',
      scanDenied: 'Доступ к камере не разрешён — разрешите его в настройках браузера или выберите изображение через «Добавить файл».',
      scanNoCamera: 'Камера не найдена — выберите изображение через «Добавить файл».',
      scanFailed: 'Сканер не открылся — проверьте интернет и повторите или выберите изображение через «Добавить файл».',
      scanFileName: 'scan',
    },
  };

  var token = decodeURIComponent(location.pathname.split('/').filter(Boolean).pop() || '');
  var api = '/api/phone-uploads/' + encodeURIComponent(token);
  var asked = new URLSearchParams(location.search).get('lang');
  var lang = asked && TEXTS[asked] ? asked : /^ru/i.test(navigator.language) ? 'ru' : /^en/i.test(navigator.language) ? 'en' : 'az';
  var t = TEXTS[lang];
  document.documentElement.lang = lang;

  var state = { session: null, items: [], skew: 0, busy: 0, closed: false };
  var $ = function (id) { return document.getElementById(id); };

  function fill(text, values) {
    return text.replace(/\{(\w+)\}/g, function (_, name) { return values[name]; });
  }

  function mb(bytes) { return Math.floor(bytes / (1024 * 1024)); }

  function size(bytes) {
    return bytes >= 1024 * 1024 ? (bytes / (1024 * 1024)).toFixed(1) + ' MB' : Math.max(1, Math.round(bytes / 1024)) + ' KB';
  }

  function request(method, path, body) {
    return fetch(api + path, { method: method, body: body, headers: { 'Accept-Language': lang }, cache: 'no-store' });
  }

  async function problem(response) {
    try {
      var body = await response.json();
      return { code: body.code || '', detail: body.detail || t.network };
    } catch (e) {
      return { code: '', detail: t.network };
    }
  }

  function show(id) {
    ['loading', 'open', 'done', 'gone'].forEach(function (name) { $(name).hidden = name !== id; });
  }

  function gone() {
    state.closed = true;
    show('gone');
  }

  async function load() {
    $('title').textContent = t.title;
    $('loading').textContent = t.loading;
    $('add-label').textContent = t.add;
    $('scan-label').textContent = t.scan;
    $('gone-title').textContent = t.goneTitle;
    $('gone-text').textContent = t.goneText;
    $('done-title').textContent = t.sentTitle;
    $('done-text').textContent = t.sentText;
    try {
      var response = await request('GET', '');
      if (!response.ok) { gone(); return; }
      var server = Date.parse(response.headers.get('Date') || '');
      if (!isNaN(server)) { state.skew = server - Date.now(); }
      state.session = await response.json();
      state.items = state.session.files.map(function (file) { return { id: file.id, name: file.name, size: file.size, done: true }; });
      $('file').accept = state.session.extensions.map(function (ext) { return '.' + ext; }).join(',');
      $('limits').textContent = fill(t.limits, { max: state.session.maxFiles, mb: mb(state.session.maxBytes) });
      show('open');
      render();
      tick();
      setInterval(tick, 1000);
    } catch (e) {
      $('loading').textContent = t.network;
    }
  }

  function tick() {
    if (!state.session || state.closed) { return; }
    var left = Date.parse(state.session.expiresAt) - (Date.now() + state.skew);
    if (left <= 0) { gone(); return; }
    var seconds = Math.floor(left / 1000);
    $('left').textContent = fill(t.left, { time: Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0') });
  }

  function render() {
    var list = $('files');
    list.textContent = '';
    if (state.items.length === 0) {
      var empty = document.createElement('li');
      empty.className = 'empty';
      empty.textContent = t.empty;
      list.appendChild(empty);
    }
    state.items.forEach(function (item) {
      var row = document.createElement('li');
      row.className = 'file' + (item.error ? ' file--error' : item.done ? ' file--done' : '');
      var icon = document.createElement('span');
      icon.className = 'file__icon';
      icon.setAttribute('aria-hidden', 'true');
      icon.textContent = item.error ? '!' : item.done ? '✓' : '…';
      var text = document.createElement('div');
      text.className = 'file__text';
      var name = document.createElement('p');
      name.className = 'file__name';
      name.textContent = item.name;
      var detail = document.createElement('p');
      detail.className = 'file__detail';
      detail.textContent = item.error ? item.error : item.done ? size(item.size) : fill(t.uploading, { p: item.progress || 0 });
      text.appendChild(name);
      text.appendChild(detail);
      if (!item.done && !item.error) {
        var bar = document.createElement('progress');
        bar.max = 100;
        bar.value = item.progress || 0;
        text.appendChild(bar);
      }
      row.appendChild(icon);
      row.appendChild(text);
      if (item.done || item.error) {
        var remove = document.createElement('button');
        remove.type = 'button';
        remove.className = 'file__remove';
        remove.setAttribute('aria-label', t.remove + ': ' + item.name);
        remove.textContent = '✕';
        remove.addEventListener('click', function () { removeItem(item); });
        row.appendChild(remove);
      }
      list.appendChild(row);
    });

    var ready = state.items.filter(function (item) { return item.done; }).length;
    var send = $('send');
    send.textContent = fill(t.send, { n: ready });
    send.disabled = ready === 0 || state.busy > 0;
    $('send-why').textContent = state.busy > 0 ? t.sendWait : ready === 0 ? t.sendWhy : '';
    $('add').disabled = ready + state.busy >= state.session.maxFiles;
    $('scan').disabled = $('add').disabled;
  }

  function upload(item) {
    return new Promise(function (resolve) {
      var form = new FormData();
      form.append('file', item.file, item.name);
      var xhr = new XMLHttpRequest();
      xhr.open('POST', api + '/files');
      xhr.setRequestHeader('Accept-Language', lang);
      xhr.upload.onprogress = function (event) {
        if (event.lengthComputable) { item.progress = Math.round((event.loaded / event.total) * 100); render(); }
      };
      xhr.onload = function () {
        if (xhr.status === 200) {
          var file = JSON.parse(xhr.responseText);
          item.id = file.id;
          item.size = file.size;
          item.done = true;
        } else {
          var body = {};
          try { body = JSON.parse(xhr.responseText); } catch (e) { /* not ours */ }
          if (body.code === 'phoneUpload.gone') { gone(); }
          item.error = body.detail || t.network;
          item.retry = !body.code;
        }
        resolve();
      };
      xhr.onerror = function () { item.error = t.network; item.retry = true; resolve(); };
      xhr.send(form);
    });
  }

  async function addFiles(files) {
    for (var i = 0; i < files.length; i++) {
      var file = files[i];
      var item = { name: file.name, size: file.size, file: file, progress: 0 };
      var ext = (file.name.split('.').pop() || '').toLowerCase();
      var taken = state.items.filter(function (it) { return it.done; }).length + state.busy;
      if (taken >= state.session.maxFiles) {
        item.error = fill(t.tooMany, { max: state.session.maxFiles });
      } else if (state.session.extensions.indexOf(ext) < 0) {
        item.error = t.type;
      } else if (file.size > state.session.maxBytes) {
        item.error = fill(t.tooLarge, { mb: mb(state.session.maxBytes) });
      }
      state.items.push(item);
      if (item.error) { render(); continue; }
      state.busy++;
      render();
      await upload(item);
      state.busy--;
      if (state.closed) { return; }
      render();
    }
  }

  async function removeItem(item) {
    if (item.done && item.id) {
      var response = await request('DELETE', '/files/' + item.id);
      if (!response.ok) {
        var p = await problem(response);
        if (p.code === 'phoneUpload.gone') { gone(); return; }
      }
    }
    state.items = state.items.filter(function (it) { return it !== item; });
    render();
  }

  async function send() {
    $('send').disabled = true;
    var response = await request('POST', '/send');
    if (response.ok) {
      state.closed = true;
      show('done');
      return;
    }
    var p = await problem(response);
    if (p.code === 'phoneUpload.gone') { gone(); return; }
    $('send-why').textContent = p.detail;
    render();
  }

  $('add').addEventListener('click', function () { $('file').click(); });
  $('file').addEventListener('change', function (event) {
    var files = Array.prototype.slice.call(event.target.files || []);
    event.target.value = '';
    addFiles(files);
  });
  $('send').addEventListener('click', send);

  // The scan (T-505): offered when the server has OpenCV.js and the browser
  // has a camera and WebAssembly; otherwise there is only "Fayl əlavə et".
  var openCv = document.body.getAttribute('data-scan');
  var canScan = !!openCv && typeof WebAssembly === 'object' && !!(navigator.mediaDevices && navigator.mediaDevices.getUserMedia);
  var scanLoading = null;
  $('scan').hidden = !canScan;
  $('scan').addEventListener('click', function () {
    if (!canScan || state.closed) { return; }
    $('scan').disabled = true;
    if (!scanLoading) {
      scanLoading = new Promise(function (resolve, reject) {
        var script = document.createElement('script');
        script.src = '/u/assets/phone-scan.js';
        script.onload = resolve;
        script.onerror = reject;
        document.head.appendChild(script);
      });
      scanLoading.catch(function () { scanLoading = null; });
    }
    scanLoading.then(function () {
      window.NeoPrintScan.open({
        texts: t,
        cvUrl: openCv,
        onDone: function (file) { render(); addFiles([file]); },
        onClose: function () { render(); },
      });
    }, function () {
      render();
      $('send-why').textContent = t.scanFailed;
    });
  });

  load();
})();
