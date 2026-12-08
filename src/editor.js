/* ---------------- editor ----------------
   Markdown on the left (with colour highlighting), the formatted page live on the right.
   Toolbar buttons write the Markdown for you. Edits go through execCommand('insertText')
   so Ctrl+Z / Ctrl+Y keep working. */
let editing = false;
let edTimer = 0, edPersistTimer = 0;
const ta = $('#ed-text');
const hl = $('#ed-hl');
const HL_LIMIT = 300000;   // above this the colour layer is skipped to keep typing fast

const MERMAID_TEMPLATES = {
  flowchart: 'flowchart LR\n    A[Start] --> B{Choice?}\n    B -- Yes --> C[Do this]\n    B -- No --> D[Do that]',
  sequence: 'sequenceDiagram\n    Alice->>Bob: Hello Bob\n    Bob-->>Alice: Hi Alice',
  pie: 'pie title Time spent\n    "Work" : 8\n    "Family" : 6\n    "Sleep" : 8\n    "Other" : 2',
  gantt: 'gantt\n    title Plan\n    dateFormat YYYY-MM-DD\n    section Build\n    First task :a1, 2026-01-05, 7d\n    Second task :after a1, 5d',
  mindmap: 'mindmap\n  root((Topic))\n    Idea one\n    Idea two\n      Detail',
};
const CODE_LANGS = ['', 'python', 'javascript', 'typescript', 'bash', 'powershell', 'sql', 'json', 'yaml', 'html', 'css', 'csharp', 'java', 'go'];

function edReplace(start, end, text, selStart, selEnd) {
  ta.focus();
  ta.setSelectionRange(start, end);
  // insertText keeps the browser's undo history; setRangeText is the fallback
  if (!document.execCommand('insertText', false, text)) {
    ta.setRangeText(text, start, end, 'end');
    ta.dispatchEvent(new Event('input', { bubbles: true }));
  }
  ta.setSelectionRange(selStart, selEnd);
}

function wrapSel(before, after = before, placeholder = 'text') {
  const v = ta.value, s = ta.selectionStart, e = ta.selectionEnd, sel = v.slice(s, e);
  // already wrapped: unwrap (markers just outside, or inside, the selection)
  if (v.slice(s - before.length, s) === before && v.slice(e, e + after.length) === after) {
    return edReplace(s - before.length, e + after.length, sel, s - before.length, e - before.length);
  }
  if (sel.length >= before.length + after.length && sel.startsWith(before) && sel.endsWith(after)) {
    const inner = sel.slice(before.length, sel.length - after.length);
    return edReplace(s, e, inner, s, s + inner.length);
  }
  const text = sel || placeholder;
  const lead = /^\s*/.exec(text)[0], trail = /\s*$/.exec(text)[0], core = text.trim() || placeholder;
  const at = s + lead.length + before.length;
  edReplace(s, e, lead + before + core + after + (text.trim() ? trail : ''), at, at + core.length);
}

function lineSpan() {
  const v = ta.value;
  const s = v.lastIndexOf('\n', ta.selectionStart - 1) + 1;
  let endAt = ta.selectionEnd;
  if (endAt > ta.selectionStart && v[endAt - 1] === '\n') endAt--;
  let e = v.indexOf('\n', endAt);
  if (e < 0) e = v.length;
  return [s, e];
}

// apply (or remove, when every line already has it) a marker at the start of each selected line
const LIST_MARK = /^(\s*)(?:[-*+]\s+\[[ xX]\]\s+|[-*+]\s+|\d+[.)]\s+)/;
function prefixLines(kind) {
  const [s, e] = lineSpan();
  const lines = ta.value.slice(s, e).split('\n');
  const tests = { ul: /^\s*[-*+]\s+(?!\[[ xX]\])/, ol: /^\s*\d+[.)]\s+/, task: /^\s*[-*+]\s+\[[ xX]\]\s+/, quote: /^\s*>\s?/ };
  const used = lines.filter(l => l.trim());
  const all = used.length > 0 && used.every(l => tests[kind].test(l));
  let n = 0;
  const out = lines.map(l => {
    if (!l.trim() && lines.length > 1) return l;
    if (kind === 'quote') return all ? l.replace(/^(\s*)>\s?/, '$1') : '> ' + l;
    const ind = /^\s*/.exec(l)[0];
    const body = l.replace(LIST_MARK, '').trimStart();
    if (all) return ind + body;
    n++;
    return ind + (kind === 'ul' ? '- ' : kind === 'ol' ? n + '. ' : '- [ ] ') + body;
  }).join('\n');
  edReplace(s, e, out, s + out.length, s + out.length);
}

function setHeading(level) {
  const [s, e] = lineSpan();
  const lines = ta.value.slice(s, e).split('\n');
  const want = level ? '#'.repeat(level) + ' ' : '';
  const same = level && lines.every(l => l.startsWith(want) && l[level] === ' ');
  const out = lines.map(l => (same ? '' : want) + l.replace(/^#{1,6}\s+/, '')).join('\n');
  edReplace(s, e, out, s + out.length, s + out.length);
}

// put a block on its own lines, with a blank line around it
function insertBlock(block, selFrom = block.length, selTo = selFrom) {
  const v = ta.value, s = ta.selectionStart, e = ta.selectionEnd;
  const before = v.slice(0, s), after = v.slice(e);
  const pre = before === '' || before.endsWith('\n\n') ? '' : before.endsWith('\n') ? '\n' : '\n\n';
  const post = after === '' ? '\n' : after.startsWith('\n\n') ? '' : after.startsWith('\n') ? '\n' : '\n\n';
  edReplace(s, e, pre + block + post, s + pre.length + selFrom, s + pre.length + selTo);
}

function selectedText() { return ta.value.slice(ta.selectionStart, ta.selectionEnd); }

const ED = {
  undo: () => { ta.focus(); document.execCommand('undo'); },
  redo: () => { ta.focus(); document.execCommand('redo'); },
  p: () => setHeading(0), h1: () => setHeading(1), h2: () => setHeading(2), h3: () => setHeading(3), h4: () => setHeading(4),
  bold: () => wrapSel('**', '**', 'bold text'),
  italic: () => wrapSel('*', '*', 'italic text'),
  strike: () => wrapSel('~~', '~~', 'crossed-out text'),
  mark: () => wrapSel('==', '==', 'highlighted text'),
  code: () => wrapSel('`', '`', 'code'),
  link: () => {
    const sel = selectedText(), s = ta.selectionStart;
    if (/^https?:\/\/\S+$/.test(sel.trim())) { const t = `[link text](${sel.trim()})`; return edReplace(s, ta.selectionEnd, t, s + 1, s + 10); }
    const label = sel || 'link text', t = `[${label}](https://)`;
    edReplace(s, ta.selectionEnd, t, s + label.length + 3, s + label.length + 11);
  },
  image: () => { const s = ta.selectionStart, alt = selectedText() || 'description'; const t = `![${alt}](picture.png)`; edReplace(s, ta.selectionEnd, t, s + alt.length + 4, s + t.length - 1); },
  ul: () => prefixLines('ul'), ol: () => prefixLines('ol'), task: () => prefixLines('task'), quote: () => prefixLines('quote'),
  callout: kind => {
    const sel = selectedText().replace(/\n+$/, '');
    const head = `> [!${kind.toUpperCase()}]\n`;
    if (sel) return insertBlock(head + sel.split('\n').map(l => '> ' + l).join('\n'));
    const body = { note: 'Something the reader should notice.', tip: 'A helpful hint.', important: 'Something people must know.', warning: 'Something that needs attention.', caution: 'Something risky.' }[kind];
    insertBlock(head + '> ' + body, head.length + 2, head.length + 2 + body.length);
  },
  fold: () => { const t = '> [!NOTE]- Click to open\n> Hidden until opened.'; insertBlock(t, 10, 24); },
  table: () => { const t = '| Column | Column | Column |\n|---|---|---|\n| Text | Text | Text |\n| Text | Text | Text |\n'; insertBlock(t.trimEnd(), 2, 8); },
  codeblock: lang => {
    const sel = selectedText().replace(/\n+$/, '');
    const fence = '```';
    if (sel) return insertBlock(`${fence}${lang}\n${sel}\n${fence}`);
    const t = `${fence}${lang}\ncode goes here\n${fence}`;
    insertBlock(t, fence.length + lang.length + 1, fence.length + lang.length + 15);
  },
  diagram: kind => { const body = MERMAID_TEMPLATES[kind]; insertBlock('```mermaid\n' + body + '\n```', 11, 11 + body.length); },
  mathInline: () => wrapSel('$', '$', 'x^2'),
  mathBlock: () => { const body = '\\int_0^1 x^2 \\, dx = \\frac{1}{3}'; insertBlock('$$\n' + body + '\n$$', 3, 3 + body.length); },
  footnote: () => {
    const v = ta.value;
    let n = 1;
    while (v.includes(`[^${n}]`)) n++;
    const ref = `[^${n}]`, s = ta.selectionEnd;
    edReplace(s, s, ref, s + ref.length, s + ref.length);
    const v2 = ta.value, def = `[^${n}]: Footnote text.`;
    const pre = v2.endsWith('\n\n') ? '' : v2.endsWith('\n') ? '\n' : '\n\n';
    edReplace(v2.length, v2.length, pre + def + '\n', v2.length + pre.length + ref.length + 2, v2.length + pre.length + def.length);
  },
  details: () => { const t = '<details>\n<summary>Click to show more</summary>\n\nHidden text.\n\n</details>'; insertBlock(t, 19, 37); },
  hr: () => insertBlock('---'),
  frontmatter: () => {
    if (/^---\n/.test(ta.value)) return toast('This document already has front matter at the top.');
    const t = '---\ntitle: Title\ntags: [one, two]\n---\n\n';
    edReplace(0, 0, t, 11, 16);
  },
};

function hlInline(h) {
  return h
    .replace(/(`+)([^`]+?)\1/g, '<span class="t-code">$&</span>')
    .replace(/\*\*[^*\n]+?\*\*/g, '<span class="t-b">$&</span>')
    .replace(/(^|[^*\w])(\*[^*\s][^*\n]*?\*)(?!\*)/g, '$1<span class="t-i">$2</span>')
    .replace(/~~[^~\n]+?~~/g, '<span class="t-s">$&</span>')
    .replace(/==[^=\n]+?==/g, '<span class="t-m">$&</span>')
    .replace(/!?\[[^\]\n]*\]\([^)\n]*\)/g, '<span class="t-a">$&</span>')
    .replace(/\$[^$\n]+\$/g, '<span class="t-math">$&</span>');
}
function highlightMd(src) {
  let fence = null;
  const out = src.split('\n').map(line => {
    const h = esc(line);
    const f = /^\s*(```+|~~~+)/.exec(line);
    if (fence) { if (f && f[1][0] === fence[0] && f[1].length >= fence.length) fence = null; return `<span class="t-fence">${h}</span>`; }
    if (f) { fence = f[1]; return `<span class="t-fence">${h}</span>`; }
    if (/^#{1,6}\s/.test(line)) return `<span class="t-h">${h}</span>`;
    if (/^\s*>/.test(line)) return `<span class="t-q">${hlInline(h).replace(/\[![A-Za-z]+\][+-]?/, '<span class="t-call">$&</span>')}</span>`;
    if (/^\s*([-*+]|\d+[.)])\s/.test(line)) {
      const m = /^(\s*(?:[-*+]|\d+[.)])\s(?:\[[ xX]\]\s)?)/.exec(h);
      return `<span class="t-li">${m[1]}</span>` + hlInline(h.slice(m[1].length));
    }
    if (/^\s*\|/.test(line)) return h.replace(/\|/g, '<span class="t-pipe">|</span>');
    if (/^(---|\*\*\*|___)\s*$/.test(line)) return `<span class="t-hr">${h}</span>`;
    return hlInline(h);
  });
  return out.join('\n') + '\n​';   // keeps the last empty line as tall as the textarea's
}

function paintEditor() {
  const big = ta.value.length > HL_LIMIT;
  root.classList.toggle('ed-plain', big);
  hl.innerHTML = big ? '' : highlightMd(ta.value);
  if (big) hl.textContent = ta.value + '\n​';
}

function setDirty(doc, dirty) {
  doc.dirty = dirty;
  if (doc === current) $('#dirty-chip').hidden = !dirty;
}

function startEditing() {
  if (!current) return;
  if (current.kind === 'html') return toast("This document came from a web page, so it can't be edited as Markdown.");
  editing = true;
  closeSearch();
  setSource(false);
  root.classList.add('editing');
  $('#editor').hidden = false;
  ta.value = current.text;
  paintEditor();
  for (const b of $$('[data-act="edit"]')) b.classList.add('on');
  applySidebar();
  ta.focus();
  ta.setSelectionRange(0, 0);
}

function stopEditing() {
  if (!editing) return;
  editing = false;
  root.classList.remove('editing', 'ed-preview');
  $('#editor').hidden = true;
  for (const b of $$('[data-act="edit"]')) b.classList.remove('on');
  applySidebar();
  if (current) renderCurrent({ keepScroll: true });
}

ta.addEventListener('input', () => {
  const doc = current;
  if (!doc) return;
  doc.text = ta.value;
  setDirty(doc, true);
  paintEditor();
  clearTimeout(edTimer);
  edTimer = setTimeout(() => { if (doc === current) renderCurrent({ keepScroll: true }); }, $('#doc .mermaid-block') ? 700 : 250);
  clearTimeout(edPersistTimer);
  edPersistTimer = setTimeout(persistDocs, 1000);
});

// the formatted page follows the Markdown as you scroll
$('#ed-scroll').addEventListener('scroll', () => {
  const sc = $('#ed-scroll');
  const ratio = sc.scrollTop / Math.max(1, sc.scrollHeight - sc.clientHeight);
  scrollTo(0, ratio * (document.documentElement.scrollHeight - innerHeight));
}, { passive: true });

ta.addEventListener('keydown', e => {
  const mod = e.ctrlKey || e.metaKey;
  const k = e.key.toLowerCase();
  if (mod && !e.altKey) {
    const keys = { b: 'bold', i: 'italic', k: 'link', e: 'code' };
    if (keys[k] && !e.shiftKey) { e.preventDefault(); return ED[keys[k]](); }
    if (k === 'h' && e.shiftKey) { e.preventDefault(); return ED.mark(); }
    if (k === 'x' && e.shiftKey) { e.preventDefault(); return ED.strike(); }
    return;
  }
  if (e.key === 'Escape') { e.preventDefault(); return stopEditing(); }
  if (e.key === 'Tab') {
    // indent / outdent the selected lines (lists nest this way)
    e.preventDefault();
    const [s, en] = lineSpan();
    const lines = ta.value.slice(s, en).split('\n');
    const out = lines.map(l => (e.shiftKey ? l.replace(/^( {1,2}|\t)/, '') : '  ' + l)).join('\n');
    if (ta.selectionStart === ta.selectionEnd && !e.shiftKey && !LIST_MARK.test(lines[0])) {
      const p = ta.selectionStart; return edReplace(p, p, '  ', p + 2, p + 2);
    }
    return edReplace(s, en, out, s, s + out.length);
  }
  if (e.key === 'Enter' && !e.shiftKey && ta.selectionStart === ta.selectionEnd) {
    // carry a list on to the next line; Enter on an empty item ends the list
    const v = ta.value, p = ta.selectionStart;
    const ls = v.lastIndexOf('\n', p - 1) + 1;
    const line = v.slice(ls, p);
    const m = /^(\s*)([-*+] \[[ xX]\] |[-*+] |(\d+)([.)]) |> )/.exec(line);
    if (!m) return;
    e.preventDefault();
    if (line.trim() === m[2].trim()) return edReplace(ls, p, '', ls, ls);
    let next = m[2];
    if (m[3]) next = (+m[3] + 1) + m[4] + ' ';
    else if (/\[[xX]\]/.test(next)) next = next.replace(/\[[xX]\]/, '[ ]');
    const ins = '\n' + m[1] + next;
    edReplace(p, p, ins, p + ins.length, p + ins.length);
  }
});

// toolbar: buttons keep the text selection (mousedown would otherwise take focus)
function openMenu(id, anchor, beside) {
  const menu = document.getElementById(id);
  const r = anchor.getBoundingClientRect();
  menu.style.left = Math.max(4, Math.min(beside ? r.right + 4 : r.left, innerWidth - 250)) + 'px';
  menu.style.top = (beside ? r.top : r.bottom + 4) + 'px';
  menu.hidden = false;
}
const edArea = $('#editor');   // the toolbar and its drop-down menus
edArea.addEventListener('mousedown', e => { if (e.target.closest('#ed-bar button, .ed-menu button')) e.preventDefault(); });
edArea.addEventListener('click', e => {
  const drop = e.target.closest('[data-drop]');
  if (drop) {
    const wasOpen = !document.getElementById(drop.dataset.drop).hidden;
    for (const m of $$('.ed-menu')) m.hidden = true;
    if (!wasOpen) openMenu(drop.dataset.drop, drop, false);
    return;
  }
  const sub = e.target.closest('[data-drop-sub]');
  if (sub) { openMenu(sub.dataset.dropSub, sub, true); return; }
  const b = e.target.closest('[data-ed]');
  if (!b) return;
  for (const m of $$('.ed-menu')) m.hidden = true;
  const [cmd, arg] = b.dataset.ed.split(':');
  if (ED[cmd]) ED[cmd](arg);
});
document.addEventListener('click', e => { if (!e.target.closest('#ed-bar, .ed-menu')) for (const m of $$('.ed-menu')) m.hidden = true; });

// fill the language list once
$('#ed-menu-code').innerHTML = CODE_LANGS.map(l => `<button data-ed="codeblock:${l}">${l || 'Plain text'}</button>`).join('');

function mdName(doc) {
  const n = doc.name || 'document.md';
  return /\.(md|markdown|mdown|mkd|mkdn|mdwn|mdx|txt)$/i.test(n) ? n : n.replace(/\.[^.]+$/, '') + '.md';
}

async function writeHandle(handle, text) {
  if (handle.queryPermission && (await handle.queryPermission({ mode: 'readwrite' })) !== 'granted') {
    if ((await handle.requestPermission({ mode: 'readwrite' })) !== 'granted') throw new Error('permission was refused');
  }
  const w = await handle.createWritable();
  await w.write(text);
  await w.close();
  return handle.getFile();
}

async function saveDoc() {
  const doc = current;
  if (!doc || doc.kind === 'html') return;
  if (editing) doc.text = ta.value;
  if (HOST) return hostSave(doc);
  if (doc.handle && doc.handle.createWritable) {
    try {
      const f = await writeHandle(doc.handle, doc.text);
      doc.lastModified = f.lastModified;
      setDirty(doc, false);
      persistDocs();
      return toast('Saved.');
    } catch (err) {
      if (err && err.name === 'AbortError') return;
      toast(`Couldn't save to the original file (${err.message}). Choose where to save a copy.`, 'error');
    }
  }
  if (window.showSaveFilePicker) {
    try {
      const h = await showSaveFilePicker({ suggestedName: mdName(doc), types: [{ description: 'Markdown', accept: { 'text/markdown': ['.md', '.markdown', '.txt'] } }] });
      const f = await writeHandle(h, doc.text);
      Object.assign(doc, { handle: h, name: h.name, path: h.name, lastModified: f.lastModified, pasted: false, fileBase: undefined });
      setDirty(doc, false);
      renderFiles();
      updateLive();
      persistDocs();
      return toast('Saved.');
    } catch (err) {
      if (err && err.name === 'AbortError') return;
    }
  }
  download(mdName(doc), doc.text, 'text/markdown');
  setDirty(doc, false);
  persistDocs();
  toast('Saved to your Downloads folder.');
}

function newDoc() {
  const doc = upsertDoc({ name: 'Untitled.md', path: 'Untitled.md', text: '# Untitled\n\n', kind: 'md', handle: null, lastModified: Date.now(), pasted: true });
  openDoc(doc.id);
  renderFiles();
  startEditing();
  ta.setSelectionRange(2, 10);
}

addEventListener('beforeunload', e => {
  // with "remember documents" off, unsaved edits would be lost
  if (!S.remember && docs.some(d => d.dirty)) { e.preventDefault(); e.returnValue = ''; }
});
