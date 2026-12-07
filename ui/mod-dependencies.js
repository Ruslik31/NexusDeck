'use strict';

window.DeckDependencies = (() => {
 const bridge = window.chrome?.webview, MAX_BATCH = 40, MAX_ROWS = 120;
 let active = null, serial = 0;
 const build = (tag, css, text) => {
  const node = document.createElement(tag);
  if (css) node.className = css;
  if (text != null) node.textContent = text;
  return node;
 };
 const button = (text, css, click) => {
  const node = build('button', css, text);
  node.type = 'button';
  node.addEventListener('click', click);
  return node;
 };
 const batchLimit = plan => Math.max(1,Math.min(MAX_BATCH,Number(plan?.queueLimit) || MAX_BATCH));
 const clean = (value, limit) => typeof value === 'string' ? value.trim().slice(0, limit) : '';
 const kinds = new Set(['nexus', 'external', 'dlc']);
 const displayDate = seconds => {
  if (typeof formatDate === 'function') return formatDate(seconds,'');
  const unix = Number(seconds);
  if (!Number.isFinite(unix) || unix <= 0) return '';
  const date = new Date(unix * 1000);
  return Number.isNaN(+date) ? '' : date.toLocaleDateString(DeckLocale.language, {year:'numeric', month:'short', day:'numeric'});
 };
 function safeUrl(raw, files = false) {
  try {
   const url = new URL(raw);
   if (!['https:', 'http:'].includes(url.protocol) || url.username || url.password) return '';
   if (files && /^(?:www\.)?nexusmods\.com$/i.test(url.hostname)) url.searchParams.set('tab', 'files');
   return url.href;
  } catch { return ''; }
 }
 function openLink(url) {
  if (!url) return;
  if (typeof offerDeckLink === 'function') offerDeckLink(url);
  else bridge?.postMessage({action:'openDescriptionLink',value:url});
 }
 function rowInfo(row) {
  const url = safeUrl(row?.url);
  const uid = clean(row?.uid, 160);
  const kind = kinds.has(row?.kind) ? row.kind : (uid || /\/\/(?:www\.)?nexusmods\.com\//i.test(url) ? 'nexus' : 'external');
  return {
   uid, url, kind,
   notes: clean(row?.notes, 4000) || clean(row?.note, 4000),
   version: clean(row?.version, 100),
   name: clean(row?.name, 320) || t("Без названия"),
   fileId: row?.fileId ?? 0,
   date: displayDate(row?.date ?? row?.uploadedAt),
   bytes: typeof displayBytes === 'function' ? displayBytes(Number(row?.bytes)) : '',
   downloaded: row?.downloaded === true,
   recommended: row?.recommended !== false && row?.optional !== true,
   available: kind === 'nexus' && !!uid && row?.available === true,
  };
 }
 function openButton(row) {
  if (!row.url) return null;
  const onNexus = row.kind === 'nexus';
  return button(onNexus ? t("Версии на Nexus ↗") : t("Открыть ссылку ↗"), 'secondary nd-dep-link',
   () => openLink(safeUrl(row.url, onNexus)));
 }
 function badge(text, variant = '') { return build('span', 'nd-dep-badge ' + variant, text); }
 function rowDetails(row, showAvailability = false) {
  const copy = build('div','nd-dep-copy'), title = build('div','nd-dep-name');
  title.append(build('strong','',row.name));
  if (row.kind === 'external') title.append(badge(t("Внешняя зависимость")));
  if (row.kind === 'dlc') title.append(badge(t("DLC / компонент игры")));
  if (!row.recommended) title.append(badge(t("Необязательная / по условию")));
  if (row.downloaded) title.append(badge(t("Файл уже скачан"), 'nd-dep-local'));
  if (showAvailability && row.kind === 'nexus' && !row.available) title.append(badge(t("Проверь на Nexus")));
  copy.append(title);
  const metadata = [row.version ? t("Версия ") + row.version : '', row.date, row.bytes].filter(Boolean).join(' · ');
  if (metadata) copy.append(build('small','nd-dep-meta',metadata));
  if (row.notes) copy.append(build('p', 'nd-dep-note', row.notes));
  if (showAvailability && row.kind !== 'nexus') copy.append(build('small','nd-dep-meta',
   row.kind === 'dlc' ? t("Проверь, что компонент доступен в твоей игре.") : t("Deck не скачивает этот файл. Проверь источник и указания автора.")));
  return copy;
 }
 function renderRequirements(root, rows) {
  if (!root || typeof root.replaceChildren !== 'function') return;
  root.replaceChildren();
  const entries = Array.isArray(rows) ? rows.slice(0, MAX_ROWS).filter(x=>x && typeof x === 'object').map(rowInfo) : [];
  if (!entries.length) {
   root.append(build('p','',t("В требованиях на Nexus ничего не указано.")));
   return;
  }
  const list = build('ul','nd-dep-requirements');
  for (const row of entries) {
   const item = build('li','nd-dep-row');
   item.append(rowDetails(row));
   const link = openButton(row);
   if (link) item.append(link);
   list.append(item);
  }
  root.append(list);
 }
 function dispose(job) {
  if (active !== job) return;
  active = null;
  clearTimeout(job.timer);
  job.dialog.remove();
  if (job.anchor?.isConnected && typeof job.anchor.focus === 'function') job.anchor.focus({preventScroll:true});
  job.resolve();
 }
 function close(job) {
  if (active !== job) return;
  if (job.dialog.open) job.dialog.close();
  dispose(job);
 }
 function status(job, text = '', error = false) {
  job.feedback.textContent = text;
  job.feedback.classList.toggle('nd-dep-error', error);
 }
 function setBusy(job, busy) {
  job.closeButton.disabled = busy && !job.timedOut;
  job.dialog.setAttribute('aria-busy',String(busy));
  for (const control of job.controls) control.disabled = busy || control.dataset.ndDisabled === 'true';
 }
 function renderError(job, text, chooseUrl = '') {
  job.promptText.textContent = t("Чтобы начать скачивание, нужен план загрузки.");
  job.controls = [];
  const actions = build('div','nd-dep-footer');
  actions.append(button(t("Повторить"),'secondary',() => {
   const {uid,fileId} = job;
   close(job);
   void prompt(uid,fileId);
  }));
  const filesUrl = safeUrl(chooseUrl,true);
  if (filesUrl) actions.append(button(t("Выбрать файл на Nexus ↗"),'primary',() => openLink(filesUrl)));
  job.content.replaceChildren(actions);
  setBusy(job,false);
  status(job,text,true);
 }
 function queue(job, selected, includeMain) {
  if (active !== job || job.pending || !job.plan) return;
  const actual = [...new Set(selected)].filter(uid=>job.choices.has(uid) && !job.queued.has(uid));
  includeMain = includeMain && job.mainAvailable && !job.mainQueued;
  if (!actual.length && !includeMain) return;
  const limit = batchLimit(job.plan);
  if (actual.length + Number(includeMain) > limit) {
   status(job,t("За один раз можно поставить в очередь не больше {0} файлов. Сними несколько отметок.",catNum.format(limit)),true);
   return;
  }
  job.pending = {actual, includeMain};
  status(job,t("Ставлю файлы в очередь…"));
  setBusy(job,true);
  try { bridge.postMessage({action:'dependencyFetch',value:job.id,selected:actual,includeMain}); }
  catch {
   job.pending = null;
   setBusy(job,false);
   status(job,t("Deck не принял запрос. Попробуй ещё раз."),true);
   return;
  }
  job.timer = setTimeout(() => {
   if (active !== job || !job.pending) return;
   job.timedOut = true;
   setBusy(job,true);
   status(job,t("Не дождался ответа Deck. Можешь закрыть окно и проверить очередь, чтобы не добавить файл дважды."),true);
  },30000);
 }
 function renderPlan(job, plan) {
  const old = job.choices, choices = new Map(), wasInitial = !job.plan;
  const main = rowInfo({...plan.main, kind:'nexus', uid:plan.main?.uid || job.uid});
  const rows = Array.isArray(plan.requirements) ? plan.requirements.slice(0, MAX_ROWS).filter(x=>x && typeof x === 'object').map(rowInfo) : [];
  const children = [], controls = [];
  job.plan = plan;
  job.mainAvailable = Number(main.fileId) > 0 && plan.main?.available !== false;
  job.title.textContent = main.name === 'Без названия' ? t("Загрузка мода") : t("Загрузка: ") + main.name;
  job.promptText.textContent = rows.length
   ? t("Проверь требования автора. Для зависимостей Deck попробует взять последний основной файл. Скачивание не устанавливает моды.")
   : t("В требованиях на Nexus ничего не указано. Скачивание не устанавливает мод.");
  const unlisted = Math.max(0,Number(plan.unlisted) || 0);
  if (unlisted) {
   job.promptText.textContent = rows.length
    ? job.promptText.textContent + t(" Не удалось показать требования: ") + unlisted + t(". Сверь полный список на Nexus.")
    : t("Не удалось показать требования: ") + unlisted + t(". Сверь список на Nexus перед скачиванием.");
  }
  const mainRow = build('div','nd-dep-row nd-dep-main');
  const mainInfo = rowDetails(main);
  mainInfo.prepend(build('small','nd-dep-meta',Number(job.fileId) > 0 ? t("Выбранный файл") : t("Основной файл")));
  const filename = clean(plan.main?.fileName,320);
  if (filename && filename !== main.name) mainInfo.append(build('small','nd-dep-meta',filename));
  if (job.mainQueued) mainInfo.append(badge(t("В очереди"),'nd-dep-local'));
  else if (!job.mainAvailable) mainInfo.append(badge(t("Основной файл недоступен")));
  mainRow.append(mainInfo);
  const mainLink = openButton(main);
  if (mainLink) mainRow.append(mainLink);
  children.push(mainRow);
  if (rows.length) {
   const list = build('ul','nd-dep-requirements');
   for (const row of rows) {
    const item = build('li','nd-dep-row');
    const info = rowDetails(row,true), actions = build('div','nd-dep-row-actions');
    const link = openButton(row);
    if (row.available && !choices.has(row.uid)) {
     const label = build('label','nd-dep-check');
     const pick = build('input');
     pick.type = 'checkbox';
     pick.setAttribute('aria-label',t("Выбрать: ") + row.name);
     pick.checked = !job.queued.has(row.uid) && (old.has(row.uid)
      ? old.get(row.uid).pick.checked
      : wasInitial && !row.downloaded && row.recommended);
     pick.dataset.ndDisabled = job.queued.has(row.uid) ? 'true' : 'false';
     pick.addEventListener('change',()=>sync());
     label.append(pick,build('span','',t("Включить в загрузку")));
     const single = button(job.queued.has(row.uid) ? t("В очереди") : row.downloaded ? t("Скачать ещё раз") : t("Скачать отдельно"),
      'secondary',() => queue(job,[row.uid],false));
     single.setAttribute('aria-label',single.textContent + ': ' + row.name);
     single.dataset.ndDisabled = pick.dataset.ndDisabled;
     controls.push(pick,single);
     choices.set(row.uid,{pick});
     actions.append(label,single);
    }
    if (link) actions.append(link);
    if (job.queued.has(row.uid)) info.append(badge(t("В очереди"),'nd-dep-local'));
    item.append(info);
    if (actions.childElementCount) item.append(actions);
    list.append(item);
   }
   children.push(list);
  }
  const footer = build('div','nd-dep-footer'), summary = build('small','nd-dep-meta');
  const limit = batchLimit(plan);
  const mainOnly = button(t("Скачать только мод"),'secondary',() => queue(job,[],true));
  const batch = button(t("Скачать мод"),'primary',() => queue(job,picked(),true));
  function picked() { return [...choices].filter(([uid,{pick}]) => pick.checked && !job.queued.has(uid)).map(([uid]) => uid); }
  function sync() {
   const n = picked().length, mainPossible = job.mainAvailable && !job.mainQueued;
   const tooMany = n + Number(mainPossible) > limit;
   batch.textContent = n ? (mainPossible ? t("Скачать мод и выбранные (") + n + ')' : t("Скачать выбранные (") + n + ')') : t("Скачать мод");
   batch.dataset.ndDisabled = String(tooMany || !mainPossible && n === 0);
   batch.hidden = !mainPossible && n === 0;
   mainOnly.dataset.ndDisabled = String(!mainPossible);
   mainOnly.hidden = !mainPossible || n === 0;
   summary.textContent = tooMany ? t("Сними несколько отметок: лимит {0} файлов за раз.",catNum.format(limit)) : '';
   setBusy(job,!!job.pending);
  }
  footer.append(summary,mainOnly,batch);
  controls.push(mainOnly,batch);
  job.content.replaceChildren(...children,footer);
  job.controls = controls;
  job.choices = choices;
  sync();
  if (wasInitial) job.closeButton.focus();
 }
 function prompt(uid, fileId = 0) {
  uid = clean(uid,160);
  if (!uid) return Promise.resolve();
  if (active) {
   active.closeButton.focus();
   return active.promise;
  }
  const id = 'deps-' + Date.now().toString(36) + '-' + ++serial;
  const dialog = build('dialog','nd-dep-dialog'), anchor = document.activeElement;
  const header = build('div','nd-dep-header'), content = build('div','nd-dep-content');
  const title = build('h2','nd-dep-title',t("Загрузка мода")), promptText = build('p','nd-dep-intro',t("Проверяю требования и основной файл…"));
  const feedback = build('div','nd-dep-feedback');
  let resolve;
  const promise = new Promise(done => { resolve = done; });
  const job = {id,uid,fileId,dialog,anchor,title,promptText,content,feedback,controls:[],choices:new Map(),
   queued:new Set(),mainQueued:false,plan:null,pending:null,timer:null,promise,resolve};
  const closeButton = job.closeButton = button(t("Закрыть"),'secondary nd-dep-close',() => close(job));
  closeButton.autofocus = true;
  feedback.setAttribute('role','status');
  feedback.setAttribute('aria-live','polite');
  title.id = id + '-title';
  dialog.setAttribute('aria-labelledby', title.id);
  dialog.addEventListener('cancel',e => {
   e.preventDefault();
   if (!job.pending || job.timedOut) close(job);
  });
  dialog.addEventListener('close', () => dispose(job));
  header.append(title,closeButton);
  dialog.append(header,promptText,feedback,content);
  active = job;
  document.body.append(dialog);
  dialog.showModal();
  if (!bridge) {
   renderError(job,t("Загрузки доступны только в приложении Nexus Deck."));
   return promise;
  }
  try {
   bridge.postMessage({action:'dependencyPlan',value:id,uid,fileId:String(fileId || 0)});
   job.timer = setTimeout(() => {
    if (active === job && !job.plan) renderError(job,t("Не дождался ответа Nexus. Попробуй ещё раз."));
   },22000);
  } catch { renderError(job,t("Не удалось запросить список требований.")); }
  return promise;
 }
 bridge?.addEventListener('message',e => {
  const job = active, data = e.data;
  if (!job || !data || String(data.id) !== job.id) return;
  if (data.type === 'dependencyPlan') {
   if (job.plan || (data.uid && data.uid !== job.uid)) return;
   clearTimeout(job.timer);
   if (data.error || !data.main) { renderError(job,clean(data.error,2000) || t("Nexus не вернул данные о загрузке."),data.choose ? data.url : ''); return; }
   status(job);
   renderPlan(job,data);
  } else if (data.type === 'dependencyQueued' && job.pending) {
   clearTimeout(job.timer);
   const {actual,includeMain} = job.pending;
   job.pending = null;
   job.timedOut = false;
   const count = Number(data.count) || 0;
   const rejected = Array.isArray(data.rejected) ? data.rejected.map(x=>clean(x,400)).filter(Boolean) : [];
   const error = clean(data.error,2000);
   const mainUid = clean(data.mainUid,160) || job.uid;
   const exact = Array.isArray(data.queued) || Array.isArray(data.already);
   const acknowledged = exact
    ? [...(data.queued || []), ...(data.already || [])]
    : !error && !rejected.length && count === actual.length + Number(includeMain)
     ? [...actual, ...(includeMain ? [mainUid] : [])] : [];
   for (const uid of acknowledged) if (actual.includes(uid)) job.queued.add(uid);
   if (includeMain && acknowledged.includes(mainUid)) job.mainQueued = true;
   const complete = !error && !rejected.length && actual.every(uid=>job.queued.has(uid)) && (!includeMain || job.mainQueued);
   if (complete && includeMain) {
    close(job);
    if (typeof notice === 'function') notice(count ? t("Новых файлов в очереди: ") + count : t("Основной файл уже в очереди."));
    return;
   }
   renderPlan(job,job.plan);
   job.closeButton.focus();
   if (complete) {
    status(job,count ? t("Новых файлов в очереди: ") + count : t("Выбранный файл уже в очереди."));
   } else {
    const prefix = count ? t("Новых файлов в очереди: ") + count + '. ' : '';
    status(job,prefix + ([error,...rejected].filter(Boolean).join('\n') || t("Не удалось добавить все файлы. Проверь очередь загрузок.")),true);
   }
  }
 });
 return Object.freeze({prompt,renderRequirements});
})();
