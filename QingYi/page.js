// Whole-page translator. Keep the page's DOM and event listeners intact by
// changing only Text.data. The restoration map and cache are local to the tab.
(() => {
  'use strict';
  if (globalThis.QYPage) return;

  const IGNORE = [
    '[data-qy-ui]', '[hidden]', '[inert]', '[aria-hidden="true" i]',
    '.notranslate', '[translate="no" i]', 'script', 'style', 'noscript',
    'template', 'iframe', 'object', 'canvas', 'svg', 'math', 'audio', 'video',
    'pre', 'code', 'samp', 'kbd', 'var', 'input', 'textarea', 'select', 'option',
    '[contenteditable]:not([contenteditable="false" i])', '[role="textbox"]',
    '[role="searchbox"]', '[role="combobox"]', '.material-icons',
    '[class*="material-symbols-"]'
  ].join(',');
  const MAX_PART = 1200;
  const OBSERVER_OPTS = {
    subtree: true, childList: true, characterData: true,
    attributeFilter: ['class', 'style', 'hidden', 'inert', 'aria-hidden', 'open', 'contenteditable', 'translate']
  };
  const idle = () => ({phase: 'restored', total: 0, done: 0, failed: 0});
  let active = null;

  function getShadow(el) {
    if (!el || el.nodeType !== Node.ELEMENT_NODE || el.matches?.('[data-qy-ui]')) return null;
    if (el.shadowRoot) return el.shadowRoot;
    try {
      return globalThis.chrome?.dom?.openOrClosedShadowRoot?.(el) || null;
    } catch {
      return null;
    }
  }

  function rootOf(node) {
    if (typeof node.getRootNode === 'function') return node.getRootNode();
    let cur = node;
    while (cur.parentNode) cur = cur.parentNode;
    return cur;
  }

  function parentEl(node) {
    if (!node) return null;
    if (node.parentElement) return node.parentElement;
    if (node.nodeType === Node.DOCUMENT_FRAGMENT_NODE && node.host) return node.host;
    const parent = node.parentNode;
    if (parent && parent.nodeType === Node.DOCUMENT_FRAGMENT_NODE && parent.host) return parent.host;
    const root = rootOf(node);
    if (root && root !== node && root.nodeType === Node.DOCUMENT_FRAGMENT_NODE && root.host) return root.host;
    return null;
  }

  function inBody(node) {
    if (!node || !document.body) return false;
    let cur = node;
    while (cur) {
      if (cur === document.body || document.body.contains(cur)) return true;
      if (cur.nodeType === Node.DOCUMENT_FRAGMENT_NODE && cur.host) {
        cur = cur.host;
        continue;
      }
      const root = rootOf(cur);
      if (!root || root === cur || root === document) return false;
      cur = root.host || null;
    }
    return false;
  }

  function closestLang(element) {
    for (let e = element; e; e = parentEl(e)) {
      const lang = e.getAttribute?.('lang')?.trim();
      if (lang) return lang;
    }
    return '';
  }

  function translatable(text) {
    return !QYChinese(text) && /(?!\p{Script=Han})\p{L}/u.test(text) &&
      !/^(?:(?:[a-z][\w+.-]*:\/\/|www\.|mailto:|data:)\S+|[^\s@]+@[^\s@]+\.[^\s@]+|[A-Za-z0-9+/=_-]{150,})$/i.test(text);
  }

  function visible(element, memo) {
    // Cache only per scan, since an accordion or tab can become visible later.
    const path = [];
    let show = true;
    for (let e = element; e; e = parentEl(e)) {
      if (memo.has(e)) { show = memo.get(e); break; }
      path.push(e);
      if (e.matches(IGNORE) || e.isContentEditable ||
          (e.parentElement?.matches('details:not([open])') && !e.matches('summary'))) {
        show = false;
        break;
      }
      const css = getComputedStyle(e);
      if (css.display === 'none' || css.visibility === 'hidden' ||
          css.visibility === 'collapse' || css.contentVisibility === 'hidden' ||
          css.opacity === '0') {
        show = false;
        break;
      }
    }
    for (const e of path) memo.set(e, show);
    return show;
  }

  function eligible(node, memo) {
    const p = parentEl(node);
    return !!(p && inBody(node) && !p.matches('details:not([open])') && visible(p, memo));
  }

  function observeRoot(s, root) {
    if (!root || s.observed.has(root)) return;
    s.observed.add(root);
    s.observer.observe(root, OBSERVER_OPTS);
  }

  // Retain original offsets so translation never erases surrounding whitespace.
  function split(raw, lang) {
    const parts = [];
    for (let i = 0; i < raw.length;) {
      let end = Math.min(i + MAX_PART, raw.length);
      if (end < raw.length) {
        const chunk = raw.slice(i, end);
        let boundary = 0;
        for (const m of chunk.matchAll(/[。！？.!?]\s*|\n+/gu)) boundary = m.index + m[0].length;
        if (boundary < MAX_PART / 2) boundary = chunk.lastIndexOf(' ') + 1;
        if (boundary >= MAX_PART / 2) end = i + boundary;
        if (/[\uD800-\uDBFF]/.test(raw[end - 1])) end--;
      }
      const segment = raw.slice(i, end);
      const text = segment.trim();
      if (translatable(text)) {
        const start = i + segment.indexOf(text);
        parts.push({text, lang, key: lang + '\x00' + text, start, end: start + text.length});
      }
      i = end;
    }
    return parts;
  }

  function collect(s) {
    const near = [], far = [], memo = new Map();
    function read(node) {
      const raw = node.data;
      const known = s.known.get(node);
      const parent = parentEl(node);
      if (known?.output === raw || !eligible(node, memo) || !translatable(raw.trim())) return;
      if (raw.length<32 && parent.matches('a,b,span,strong,em,i') && parent.parentElement &&
          parent.parentElement.matches('p,li,td,blockquote,h1,h2,h3,h4') && QYChinese(parent.parentElement.textContent)) return;
      const lang = closestLang(parent);
      const parts = split(raw, lang);
      if (!parts.length) return;
      if (!known) s.refs.add(new WeakRef(node));
      s.known.set(node, {raw, output: raw});
      const rect = parent.getBoundingClientRect();
      const nearby = rect.bottom > 0 && rect.top < innerHeight && rect.right > 0 && rect.left < innerWidth;
      (nearby ? near : far).push({node, raw, parts, cursor: 0});
    }
    function scan(startNode) {
      const stack = [startNode];
      while (stack.length) {
        const node = stack.pop();
        if (!node) continue;
        if (node.nodeType === Node.TEXT_NODE) {
          read(node);
          continue;
        }
        if (node.nodeType === Node.DOCUMENT_FRAGMENT_NODE) {
          observeRoot(s, node);
          for (let child = node.lastChild; child; child = child.previousSibling) stack.push(child);
          continue;
        }
        if (node.nodeType !== Node.ELEMENT_NODE) continue;
        if (!visible(node, memo)) continue;
        if (!(node.tagName === 'SLOT' && node.assignedNodes?.({flatten: true}).length)) {
          for (let child = node.lastChild; child; child = child.previousSibling) stack.push(child);
        }
        const sr = getShadow(node);
        if (sr) stack.push(sr);
      }
    }
    for (const root of s.roots) {
      if (!inBody(root)) continue;
      let ancestor = parentEl(root);
      while (ancestor && !s.roots.has(ancestor)) ancestor = parentEl(ancestor);
      if (ancestor) continue;
      scan(root);
    }
    s.roots.clear();
    return near.concat(far);
  }

  function finish(s, job, allowed) {
    const {node, raw, parts} = job;
    s.state.done++;
    if (!allowed || node.data !== raw || job.cursor !== parts.length) {
      // A tab may hide the node during translation and show it again later.
      s.known.get(node).output = null;
      if (allowed) s.roots.add(node);
      return;
    }
    if (parts.some(p => !p.value)) { s.state.failed++; return; }
    let output = '', position = 0;
    for (const part of parts) {
      output += raw.slice(position, part.start) + part.value;
      position = part.end;
    }
    output += raw.slice(position);
    s.known.get(node).output = output;
    if (output !== raw) node.data = output;
  }

  function report(s, phase) {
    s.state.phase = phase;
    s.onStatus?.({...s.state});
  }

  async function drain(s) {
    if (active !== s || s.busy) return;
    s.busy = true;
    const jobs = collect(s);
    if (!jobs.length && s.state.phase === 'done') { s.busy = false; return; }
    s.state.total += jobs.length;
    report(s, 'running');
    let index = 0;
    try {
      while (index < jobs.length && active === s) {
        const batch = new Map(), complete = [], memo = new Map();
        let size = 0;
        while (index < jobs.length && complete.length < 150) {
          const job = jobs[index];
          if (job.node.data !== job.raw || !eligible(job.node, memo)) {
            complete.push(job);
            index++;
            continue;
          }
          const part = job.parts[job.cursor];
          if (s.cache.has(part.key)) part.value = s.cache.get(part.key);
          else {
            if (!batch.has(part.key)) {
              if (batch.size >= 18 || size + part.text.length > 2600) break;
              size += part.text.length;
              batch.set(part.key, []);
            }
            batch.get(part.key).push(part);
          }
          if (++job.cursor === job.parts.length) { complete.push(job); index++; }
        }
        if (batch.size) {
          const groups = [...batch.values()];
          const values = await s.translate(groups.map(g => g[0].text), groups.map(g => g[0].lang));
          if (active !== s) return;
          groups.forEach((group, i) => {
            const value = typeof values?.[i] === 'string' ? values[i].trim() : '';
            for (const part of group) part.value = value;
            if (value) {
              if (s.cache.size >= 1024) s.cache.delete(s.cache.keys().next().value);
              s.cache.set(group[0].key, value);
            }
          });
        }
        // Check again after awaiting the network. Read layout before writing.
        memo.clear();
        const allowed = complete.map(j => eligible(j.node, memo));
        complete.forEach((job, i) => finish(s, job, allowed[i]));
        if (index < jobs.length) {
          report(s, 'running');
          await new Promise(resolve => setTimeout(resolve, 0));
        }
      }
    } catch {
      if (active !== s) return;
      // A rejected batch is a transport failure. Avoid retrying every page node.
      s.state.failed += s.state.total - s.state.done;
      s.state.done = s.state.total;
      s.observer.disconnect();
      s.roots.clear();
    }
    if (active !== s) return;
    s.busy = false;
    report(s, 'done');
    if (s.roots.size) schedule(s);
  }

  function schedule(s) {
    if (s.busy || s.timer || active !== s) return;
    s.timer = setTimeout(() => { s.timer = null; void drain(s); }, 160);
  }

  function restore() {
    const s = active;
    if (!s) return idle();
    active = null;
    s.signal?.removeEventListener('abort', restore);
    s.observer.disconnect();
    clearTimeout(s.timer);
    for (const ref of s.refs) {
      const node = ref.deref();
      if (!node) continue;
      const {raw, output} = s.known.get(node);
      if (node.data === output && raw !== output) node.data = raw;
    }
    s.state = idle();
    report(s, 'restored');
    return {...s.state};
  }

  async function start({translate, onStatus, signal}) {
    restore();
    if (signal?.aborted || !document.body) return idle();
    const s = active = {
      translate, onStatus, signal, roots: new Set([document.body]), state: idle(),
      refs: new Set(), known: new WeakMap(), cache: new Map(), observed: new WeakSet()
    };
    s.observer = new MutationObserver(changes => {
      if (active !== s) return;
      for (const change of changes) {
        const nodes = change.type === 'childList' ? change.addedNodes : [change.target];
        for (const node of nodes) {
          if (node.nodeType === Node.TEXT_NODE && s.known.get(node)?.output === node.data) continue;
          if (node.nodeType === Node.ELEMENT_NODE && node.matches('[data-qy-ui]')) continue;
          s.roots.add(node === document.documentElement ? document.body : node);
        }
      }
      if (s.roots.size) schedule(s);
    });
    observeRoot(s, document.documentElement);
    signal?.addEventListener('abort', restore, {once: true});
    await drain(s);
    return {...s.state};
  }

  globalThis.QYPage = Object.freeze({start, restore, status: () => active ? {...active.state} : idle()});
})();
