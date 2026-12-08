/* ---------------- Windows app (SuperMarkdownWindow.exe, Edge WebView2) ---------------- */
// Inside the Windows app the page asks its host to open files, save them in place and watch
// them for changes. In a normal browser HOST is null and none of this runs.
const HOST = window.chrome && window.chrome.webview ? window.chrome.webview : null;
const hostWait = new Map();
let hostSeq = 0;

function hostCall(msg) {
  return new Promise((resolve, reject) => {
    const id = ++hostSeq;
    hostWait.set(id, { resolve, reject });
    HOST.postMessage(Object.assign({ id }, msg));
  });
}

function b64bytes(b64) {
  const bin = atob(b64);
  const bytes = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
  return bytes;
}

const samePath = (a, b) => !!a && !!b && a.toLowerCase() === b.toLowerCase();

// f = { name, path, base, data (base64 bytes), mtime } from the host
function hostDoc(f) {
  return upsertDoc({ name: f.name, path: f.path, hostPath: f.path, fileBase: f.base, text: decode(b64bytes(f.data)),
    kind: kindFor(f.name), handle: null, lastModified: f.mtime, pasted: false });
}

function hostShow(files) {
  let first = null;
  for (const f of files || []) { const d = hostDoc(f); first = first || d; }
  if (!first) return;
  renderFiles();
  openDoc(first.id);
  persistDocs();
}

async function hostOpen() {
  try { hostShow((await hostCall({ type: 'open' })).files); }
  catch (err) { toast(`Couldn't open the file: ${err.message}`, 'error'); }
}

// save in place; untitled or pasted documents ask where to save first
async function hostSave(doc, { quiet = false } = {}) {
  try {
    const r = doc.hostPath
      ? await hostCall({ type: 'save', path: doc.hostPath, text: doc.text })
      : await hostCall({ type: 'saveAs', name: mdName(doc), text: doc.text });
    if (r.cancelled) return false;
    const renamed = doc.name !== r.name;
    Object.assign(doc, { hostPath: r.path, path: r.path, name: r.name, fileBase: r.base, lastModified: r.mtime, pasted: false });
    setDirty(doc, false);
    renderFiles();
    updateLive();
    persistDocs();
    if (renamed && doc === current) renderCurrent({ keepScroll: true });
    if (!quiet) toast('Saved.');
    return true;
  } catch (err) {
    toast(`Couldn't save ${doc.name}: ${err.message}`, 'error');
    return false;
  }
}

async function hostReload(doc) {
  try {
    const f = await hostCall({ type: 'read', path: doc.hostPath });
    doc.text = decode(b64bytes(f.data));
    doc.lastModified = f.mtime;
    setDirty(doc, false);
    if (doc === current) { if (editing) { ta.value = doc.text; paintEditor(); } renderCurrent({ keepScroll: true }); }
    persistDocs();
    toast('Reloaded.');
  } catch (err) { toast(`Couldn't reload: ${err.message}`, 'error'); }
}

// the file changed on disk (another program saved it)
function hostChanged(m) {
  const doc = docs.find(d => samePath(d.hostPath, m.path));
  if (!doc || !S.watch) return;
  const text = decode(b64bytes(m.data));
  if (text === doc.text) return;
  if (doc.dirty) return toast(`${doc.name} changed on disk. Your unsaved edits are kept.`);
  doc.text = text;
  doc.lastModified = m.mtime;
  if (doc === current) { if (editing) { ta.value = text; paintEditor(); } renderCurrent({ keepScroll: true }); }
  persistDocs();
}

// watch every file this window knows, and pick up changes made while it was closed
async function hostWatchAll() {
  for (const doc of docs.filter(d => d.hostPath)) {
    try {
      const f = await hostCall({ type: 'watch', path: doc.hostPath });
      hostChanged(Object.assign({ path: doc.hostPath }, f));
    } catch { /* moved or deleted: keep the saved copy */ }
  }
  updateLive();
}

if (HOST) {
  HOST.addEventListener('message', e => {
    const m = e.data || {};
    if (m.id && hostWait.has(m.id)) {
      const w = hostWait.get(m.id);
      hostWait.delete(m.id);
      return m.error ? w.reject(new Error(m.error)) : w.resolve(m);
    }
    if (m.type === 'changed') hostChanged(m);
    if (m.type === 'show') hostShow(m.files);
  });
  // used by the window when it closes
  window.smdHostDirty = () => {
    if (editing && current) current.text = ta.value;
    persistDocs();   // the window may close before the editor's 1-second save timer runs
    return docs.filter(d => d.dirty).map(d => d.name);
  };
  window.smdHostSaveAll = async () => {
    if (editing && current) current.text = ta.value;
    let left = 0;
    for (const d of docs.filter(x => x.dirty)) if (!(await hostSave(d, { quiet: true }))) left++;
    HOST.postMessage({ type: 'savedAll', left });
  };
  setTimeout(hostWatchAll, 0);   // after boot() has loaded the documents
}
