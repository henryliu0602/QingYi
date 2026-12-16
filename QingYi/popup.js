(() => {
  'use strict';
  const $ = id => document.getElementById(id);
  const defaults = { hold: true, delay: 500, source: 'auto', installed: [] };
  const available = new Set();
  let tabId, poll, generation = 0;

  function warn(message) {
    $('alert').textContent = message;
    $('alert').hidden = !message;
  }

  async function initSettings() {
    const saved = await chrome.storage.local.get(defaults);
    const names = globalThis.QYLanguages;
    for (const code of [...globalThis.QYBundled, ...saved.installed]) {
      if (Object.hasOwn(names, code)) available.add(code);
    }
    for (const code of available) $('source').add(new Option(names[code], code));
    $('count').textContent = '已安装 ' + available.size + ' 种';
    $('source').value = available.has(saved.source) ? saved.source : 'auto';
    $('source').disabled = false;
    $('delay').value = [300, 500, 800, 1200].includes(saved.delay) ? saved.delay : 500;
    $('hold').checked = saved.hold;
    $('hold').disabled = false;
    $('delay').disabled = !saved.hold;
  }

  async function saveSetting(event) {
    const field = event.target;
    if (field.id === 'hold') $('delay').disabled = !field.checked;
    const value = field.id === 'hold' ? field.checked :
      field.id === 'delay' ? Number(field.value) : field.value;
    try {
      await chrome.storage.local.set({[field.id]: value});
      warn('');
    } catch {
      warn('设置保存失败，请重新打开轻译后重试。');
    }
  }

  function display(state) {
    const running = state?.phase === 'running';
    const active = running || state?.phase === 'done';
    $('page').disabled = !state;
    $('selection').disabled = !state?.selected;
    $('selection').title = state && !state.selected ? '请先在网页中选中文字' : '';
    $('pageLabel').textContent = running ? '停止并恢复原文' : active ? '恢复原文' : '翻译整页';
    $('restoreIcon').toggleAttribute('hidden', !active);
    $('documentIcon').toggleAttribute('hidden', active);
    $('report').hidden = !!state && !active;
    $('report').classList.toggle('warning', !state || !!state.failed);
    $('progress').hidden = !running;
    if (!state) {
      $('status').textContent = '无法连接此页。请刷新普通网页，或将文字粘贴到下方的「文本翻译」中。';
      return;
    }
    const {total, done, failed} = state;
    let text = '';
    if (running) {
      text = total ? '正在翻译 ' + done + ' / ' + total + ' 段' : '正在查找网页文字…';
      $('progress').max = total || 1;
      if (total) $('progress').value = done;
      else $('progress').removeAttribute('value');
    } else if (active) {
      text = total ? '已处理 ' + done + ' 段' : '没有找到可翻译的网页文字。';
    }
    if (failed) text += '，' + failed + ' 段未译';
    $('status').textContent = text;
  }

  async function send(cmd) {
    const request = ++generation;
    clearTimeout(poll);
    if (cmd !== 'status') {
      $('page').disabled = true;
      $('selection').disabled = true;
    }
    try {
      const state = await chrome.tabs.sendMessage(tabId, {cmd}, {frameId: 0});
      if (request !== generation) return;
      if (cmd === 'selection' && state) {
        window.close();
        return;
      }
      display(state);
      if (state?.phase === 'running' || state?.phase === 'done') {
        poll = setTimeout(() => send('status'), state.phase === 'running' ? 400 : 1500);
      }
    } catch {
      if (request === generation) display(null);
    }
  }

  async function shortcuts() {
    const list = await chrome.commands.getAll();
    for (const [name, keyId] of [['translate-page', 'pageKey'], ['selection', 'selectionKey']]) {
      const shortcut = list.find(item => item.name === name)?.shortcut;
      const key = $(keyId);
      key.classList.toggle('unset', !shortcut);
      key.textContent = shortcut?.replaceAll('+', ' + ') || '未设快捷键';
      if (!shortcut) $('keyHint').hidden = false;
    }
  }

  for (const id of ['source', 'hold', 'delay']) $(id).addEventListener('change', saveSetting);
  for (const id of ['page', 'selection']) $(id).addEventListener('click', () => send(id));
  async function openTab(section) {
    try {
      await chrome.tabs.create({url: chrome.runtime.getURL('options.html#' + section)});
      window.close();
    } catch {
      warn('无法打开轻译页面，请重试。');
    }
  }
  $('text').addEventListener('click', () => openTab('text'));
  $('manage').addEventListener('click', () => openTab('packs'));
  $('version').textContent = 'v' + chrome.runtime.getManifest().version;
  if (['1.0.0','1.1.0','1.2.0'].includes(chrome.runtime.getManifest().version)) {
    $('update').hidden = false;
    $('reload').addEventListener('click', () => chrome.runtime.reload());
  }
  initSettings().catch(() => warn('暂时无法读取轻译设置。'));
  shortcuts().catch(() => {});
  chrome.tabs.query({active: true, currentWindow: true}).then(([tab]) => {
    tabId = tab.id;
    return send('status');
  }).catch(() => display(null));
})();
