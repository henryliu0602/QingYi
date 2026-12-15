(() => {
  'use strict';
  const $ = id => document.getElementById(id);
  const bundled = new Set(QYBundled);
  const rows = new Map();
  const english = new Intl.DisplayNames(['en'], {type: 'language'});
  const mb = bytes => (bytes / 1e6).toFixed(1) + ' MB';
  const extension = 'https://firefox-settings-attachments.cdn.mozilla.net/';
  let busy = false, current = null, revision = 0, missing = null;
  const installed = async () => (await chrome.storage.local.get({installed: []})).installed;

  function filterRows() {
    const query = $('query').value.trim().toLowerCase();
    const filter = $('filter').value;
    let count = 0;
    for (const row of rows.values()) {
      row.item.hidden = (filter !== 'all' && row.kind !== filter) || !row.search.includes(query);
      if (!row.item.hidden) count++;
    }
    $('empty').hidden = count !== 0;
    $('list').hidden = count === 0;
  }

  function refresh(extra) {
    const ready = new Set([...bundled, ...extra]);
    const source = $('source').value;
    let sum = 0, count = 0;
    $('source').replaceChildren(new Option('自动识别', 'auto'));
    for (const [code, row] of rows) {
      const present = ready.has(code);
      row.kind = bundled.has(code) ? 'bundled' : present ? 'installed' : 'available';
      row.item.querySelector('.bundled').hidden = !bundled.has(code);
      row.action.hidden = bundled.has(code);
      row.action.textContent = present ? '移除' : '下载';
      row.action.classList.toggle('remove', present);
      row.action.setAttribute('aria-label', row.action.textContent + QYLanguages[code] + '语言包');
      row.action.disabled = busy;
      if (present) {
        count++;
        sum += row.size;
        $('source').add(new Option(QYLanguages[code], code));
      }
    }
    $('summary').textContent = '已安装 ' + count + ' 种 · ' + mb(sum);
    $('source').value = ready.has(source) ? source : 'auto';
    if (source !== $('source').value) reset();
    if (missing && ready.has(missing)) reset();
    filterRows();
  }

  function notify(message, retry = null) {
    $('task').hidden = !message;
    $('task').classList.toggle('warning', !!retry);
    $('message').textContent = message;
    $('retry').hidden = !retry;
    $('retry').onclick = retry;
    $('cancel').hidden = $('progress').hidden = true;
  }

  async function download(file, controller, progress) {
    let timer;
    const tick = () => {
      clearTimeout(timer);
      timer = setTimeout(() => controller.abort('timeout'), 45000);
    };
    try {
      tick();
      const response = await fetch(extension + file.location, {
        signal: controller.signal, credentials: 'omit', referrerPolicy: 'no-referrer',
        redirect: 'error', cache: 'no-store'
      });
      if (!response.ok || !response.body) throw Error('网络异常');
      const reader = response.body.getReader();
      const buffer = new Uint8Array(file.size);
      let offset = 0;
      while (true) {
        const {done, value} = await reader.read();
        if (done) break;
        tick();
        if (offset + value.length > file.size) {
          await reader.cancel();
          throw Error('文件大小不符');
        }
        buffer.set(value, offset);
        offset += value.length;
        progress(offset);
      }
      clearTimeout(timer);
      return await QYPacks.check(buffer.buffer, file);
    } finally { clearTimeout(timer); }
  }

  async function install(code, extra, local) {
    const row = rows.get(code);
    const data = {};
    const controller = current = new AbortController();
    const name = QYLanguages[code];
    let done = 0;
    const progress = offset => {
      const percent = Math.floor((done + offset) / row.size * 100);
      $('progress').value = percent;
      $('message').textContent = '正在下载' + name + ' · ' + percent + '%';
    };
    if (local) {
      notify('正在校验' + name + '语言包…');
      let pos = 6;
      for (const key of Object.keys(row.files).sort()) {
        const file = row.files[key];
        data[key] = await QYPacks.check(await local.slice(pos, pos + file.size).arrayBuffer(), file);
        pos += file.size;
      }
    } else {
      progress(0);
      $('cancel').hidden = $('progress').hidden = false;
      for (const [key, file] of Object.entries(row.files)) {
        data[key] = await download(file, controller, progress);
        controller.signal.throwIfAborted();
        done += file.size;
      }
    }
    notify('正在保存' + name + '语言包…');
    await QYPacks.store(code, 'put', data);
    try {
      await chrome.storage.local.set({installed: [...extra, code]});
    } catch (error) {
      await QYPacks.store(code, 'delete');
      throw error;
    }
    notify(name + '已就绪，可以离线翻译。');
  }

  async function remove(code, extra) {
    const {source} = await chrome.storage.local.get({source: 'auto'});
    const settings = {installed: extra.filter(x => x !== code)};
    if (source === code) settings.source = 'auto';
    await chrome.storage.local.set(settings);
    try {
      await QYPacks.store(code, 'delete');
    } catch (error) {
      await chrome.storage.local.set({installed: extra, source});
      throw error;
    }
    notify('已移除' + QYLanguages[code] + '语言包。');
  }

  async function change(code, removing, local) {
    if (busy || bundled.has(code)) return;
    if (removing && !confirm('移除' + QYLanguages[code] + '语言包？再次使用时需要联网下载。')) return;
    busy = true;
    for (const row of rows.values()) row.action.disabled = true;
    $('importPack').disabled = true;
    const retry = () => change(code, removing, local);
    notify('正在准备…');
    try {
      await navigator.locks.request('qingyi-pack-changes', {ifAvailable: true}, async lock => {
        if (!lock) return notify('其他页面正在管理语言包，请稍后重试。', retry);
        const extra = await installed();
        if (extra.includes(code) !== removing) return notify('语言包状态已更新。');
        if (removing) await remove(code, extra);
        else await install(code, extra, local);
      });
    } catch (error) {
      if (current?.signal.reason === 'cancelled') notify('已取消下载。');
      else {
        const hint = removing ? '移除失败，请重试。' :
          error?.name === 'QuotaExceededError' ? '存储空间不足，清理空间后重试。' :
          /校验|大小/.test(error?.message) ? '文件校验失败，请重新下载。' :
          local ? '导入失败，请重新选择语言包。' :
          '下载失败。可用安装指南旁的备用助手下载，输入代码 ' + code + '，再导入语言包。';
        notify(QYLanguages[code] + ' · ' + hint, retry);
      }
    } finally {
      current = null;
      busy = false;
      $('importPack').disabled = false;
      for (const row of rows.values()) row.action.disabled = false;
      refresh(await installed());
    }
  }

  async function init() {
    const catalog = await (await fetch('catalog.json')).json();
    const optional = Object.keys(QYLanguages).filter(c => !bundled.has(c))
      .sort((a,b) => QYLanguages[a].localeCompare(QYLanguages[b], 'zh-CN'));
    for (const code of [...bundled, ...optional]) {
      const item = $('row').content.firstElementChild.cloneNode(true);
      const files = catalog[code].files;
      const size = Object.values(files).reduce((total,f) => total + f.size, 0);
      const action = item.querySelector('.action');
      item.querySelector('.code').textContent = code;
      item.querySelector('.language').textContent = QYLanguages[code];
      item.querySelector('.size').textContent = mb(size);
      const search = [code, QYLanguages[code], english.of(code)].join(' ').toLowerCase();
      rows.set(code, {item, action, search, size, files});
      action.onclick = () => change(code, rows.get(code).kind === 'installed');
      $('list').append(item);
    }
    chrome.storage.onChanged.addListener((changes, area) => {
      if (area === 'local' && changes.installed) refresh(changes.installed.newValue || []);
    });
    refresh(await installed());
  }

  function reset() {
    revision++;
    missing = null;
    const text = $('input').value;
    const over = text.length > 5000;
    $('length').textContent = text.length.toLocaleString('zh-CN') + ' / 5,000';
    $('length').classList.toggle('over', over);
    $('output').textContent = over ? '请分段翻译，每次最多 5,000 个字符。' : '';
    $('output').classList.toggle('warning', over);
    $('translate').disabled = !text.trim() || over;
    $('clear').disabled = !text;
    $('copy').disabled = $('locate').hidden = true;
    $('copy').textContent = '复制译文';
    $('direction').textContent = '简体中文';
  }

  async function translate() {
    if ($('translate').disabled) return;
    reset();
    const request = revision;
    const source = $('source').value;
    $('translate').disabled = true;
    $('output').textContent = '正在本机翻译…';
    let result;
    try {
      result = await chrome.runtime.sendMessage({cmd: 'translate', texts: [$('input').value], langs: [''], source});
    } catch {}
    if (request !== revision) return;
    $('translate').disabled = false;
    const code = result?.codes?.[0];
    const value = result?.values?.[0];
    if (value) {
      $('output').textContent = value;
      $('direction').textContent = code === 'zh' ? '原文无需翻译' : (QYLanguages[code] || '原文') + ' → 简体中文';
      $('copy').disabled = false;
    } else {
      $('output').classList.add('warning');
      missing = result?.missing?.[0];
      if (missing && rows.has(missing)) {
        $('output').textContent = '还没有安装' + QYLanguages[missing] + '语言包。请下载后再翻译，或手动选择原文语言。';
        $('locate').hidden = false;
      } else {
        $('output').textContent = result?.error || (missing ? '暂不支持此语言，请检查原文语言。' : '暂时无法翻译，请刷新页面后重试。');
      }
    }
  }

  $('source').onchange = $('input').oninput = reset;
  $('translate').onclick = translate;
  document.addEventListener('keydown', e => {
    if ((e.ctrlKey || e.metaKey) && e.key === 'Enter' && !e.isComposing && !e.repeat &&
        !e.target.closest('#packs')) {
      e.preventDefault();
      if (!$('input').value.trim()) $('input').focus();
      else translate();
    }
  });
  $('clear').onclick = () => { $('input').value = ''; reset(); $('input').focus(); };
  $('copy').onclick = async () => {
    const request = revision;
    try {
      await navigator.clipboard.writeText($('output').textContent);
      if (request === revision) $('copy').textContent = '已复制';
    } catch { if (request === revision) $('copy').textContent = '请手动复制'; }
  };
  $('locate').onclick = () => {
    $('filter').value = 'all';
    $('query').value = QYLanguages[missing];
    filterRows();
    rows.get(missing)?.action.focus();
  };
  $('query').oninput = $('filter').onchange = filterRows;
  $('importPack').onclick = () => $('packFile').click();
  $('packFile').onchange = async () => {
    const file = $('packFile').files[0];
    $('packFile').value = '';
    if (!file || busy) return;
    try {
      const head = await file.slice(0, 6).text();
      const code = head.slice(4);
      if (!head.startsWith('QY01') || !rows.has(code) || file.size !== rows.get(code).size + 6) {
        return notify('文件格式不符，请重新选择备用助手生成的 .qypack 文件。');
      }
      if (rows.get(code).kind !== 'available') return notify(QYLanguages[code] + '已安装。');
      await change(code, false, file);
    } catch { notify('无法读取所选文件。'); }
  };
  $('cancel').onclick = () => current?.abort('cancelled');
  function focusSection() {
    const packs = location.hash === '#packs';
    const target = $(packs ? 'query' : 'input');
    target.focus({preventScroll:true});
    if (matchMedia('(max-width:810px)').matches) $(packs ? 'packs' : 'text').scrollIntoView();
    else scrollTo(0,0);
  }
  window.addEventListener('hashchange', focusSection);
  init().then(focusSection).catch(() => notify('无法读取本地语言包，请刷新页面后重试。', () => location.reload()));
})();
