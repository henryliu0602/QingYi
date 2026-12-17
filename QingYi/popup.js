(() => {
  'use strict';
  const $ = id => document.getElementById(id);
  const defaults = { hold: false, autoDelay: 0, source: 'auto', installed: [] };
  const available = new Set();
  let tabId, poll, generation = 0;

  function warn(message) {
    $('alert').textContent = message;
    $('alert').hidden = !message;
  }

  function labelHold(){
    $('holdAction').textContent=$('hold').checked?'关闭划词':'开启划词';
    $('holdAction').disabled=$('hold').disabled;
  }
  $('holdAction').addEventListener('click',()=>$('hold').click());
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
    $('delay').value = [0,300,500,800,1200].includes(saved.autoDelay) ? saved.autoDelay : 0;
    $('hold').checked = saved.hold;
    $('hold').disabled = false;
    labelHold();
    $('delay').disabled = !saved.hold;
  }

  async function saveSetting(event) {
    const field = event.target;
    if (field.id === 'hold') { $('delay').disabled = !field.checked; labelHold(); }
    const value = field.id === 'hold' ? field.checked :
      field.id === 'delay' ? Number(field.value) : field.value;
    try {
      await chrome.storage.local.set({[field.id==='delay'?'autoDelay':field.id]: value});
      warn('');
    } catch {
      if (field.id==='hold') {
        field.checked=!field.checked;labelHold();
        $('delay').disabled=!field.checked;
      }
      warn('设置保存失败，请重新打开轻译后重试。');
    }
  }

  function display(state) {
    const running = state?.phase === 'running';
    const active = running || state?.phase === 'done';
    $('page').disabled = !state;
    $('page').dataset.active=active?'1':'0';
    $('selection').disabled = !state?.selected;
    $('selection').title = state && !state.selected ? '请先在网页中选中文字' : '';
    $('pageLabel').textContent = running ? '关闭并恢复原文' : active ? '关闭整页翻译' : '翻译整页';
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
    const [list, saved] = await Promise.all([chrome.commands.getAll(), chrome.storage.local.get({webKeys:{}})]);
    const native = QYKeys.nativeKeys(list);
    const fields = {page:$('recordPage'), selection:$('recordSelection')};
    let active = saved.webKeys, draft = {...active}, recording;
    const value = (item, action) => QYKeys.effective(native, item, action);
    const hint = '点击键位后按组合键。Esc 取消，退格键停用。';
    function render(message = hint, warning = false) {
      for (const action of QYKeys.actions) {
        const current = value(active,action);
        const label = $(action+'Key');
        label.textContent = current || '未设置';
        label.classList.toggle('unset',!current);
        fields[action].textContent = recording===action ? '请按键…' : value(draft,action) || '未设置';
        fields[action].setAttribute('aria-pressed',String(recording===action));
      }
      $('keyHelp').textContent = message;
      $('keyHelp').classList.toggle('invalid',warning);
      $('keyHint').textContent = $('keyPanel').hidden ? '改键' : '取消';
      $('editKeys').setAttribute('aria-expanded', String(!$('keyPanel').hidden));
    }
    $('editKeys').disabled = false;
    $('editKeys').addEventListener('click',()=>{
      $('keyPanel').hidden = !$('keyPanel').hidden;
      draft = {...active};
      recording = null;
      render();
      if (!$('keyPanel').hidden) $('keyPanel').scrollIntoView?.({block:'nearest'});
    });
    for (const action of QYKeys.actions) {
      const field = fields[action];
      field.addEventListener('click',()=>{
        recording = action;
        field.focus();
        render('按 Ctrl 或 Alt 加字母、数字，也可用 F1 到 F11。');
      });
      field.addEventListener('blur',()=>{
        if (recording === action) { recording = null; render(); }
      });
      field.addEventListener('keydown',event=>{
        if (recording!==action || event.key==='Tab' || event.isComposing) return;
        event.preventDefault();
        event.stopPropagation();
        if (event.repeat || ['Control','Shift','Alt','Meta'].includes(event.key)) return;
        if (event.key==='Escape') { recording = null; render(); return; }
        const key = QYKeys.chord(event);
        if (event.key==='Backspace') draft[action]='';
        else if (!key || /^(Ctrl\+(A|C|V|X|Z|L|N|T|W|R|F)|Alt\+F4)$/.test(key)) {
          render('请换一个组合键，例如 Alt+Shift+K。',true);
          return;
        } else draft[action] = key;
        recording = null;
        render('点击「保存」后生效。');
      });
    }
    $('defaultKeys').addEventListener('click',()=>{
      draft = {};
      render('保存后将使用浏览器扩展页设置的快捷键。');
    });
    $('saveKeys').addEventListener('click',async()=>{
      if (value(draft,'page') && value(draft,'page')===value(draft,'selection')) {
        render('两个操作的快捷键相同，请换一个。',true);
        return;
      }
      try {
        const next = {...draft};
        await chrome.storage.local.set({webKeys:next});
        active = next;
        $('keyPanel').hidden = true;
        render();
        $('keyHint').textContent = '已保存 · 改键';
        $('editKeys').focus();
      } catch {
        render('保存失败，请重新打开轻译后重试。',true);
      }
    });
    render();
  }

  for (const id of ['source', 'hold', 'delay']) $(id).addEventListener('change', saveSetting);
  chrome.storage.onChanged.addListener((changes,area)=>{
    if (area==='local' && changes.hold) {
      $('hold').checked=!!changes.hold.newValue;labelHold();
      $('delay').disabled=!$('hold').checked;
    }
  });
  for (const id of ['page', 'selection']) $(id).addEventListener('click', () => send(id==='page'&&$('page').dataset.active==='1'?'restore':id));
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
  if (['1.0.0','1.1.0','1.2.0','1.2.1','1.3.0'].includes(chrome.runtime.getManifest().version)) {
    $('update').hidden = false;
    $('reload').addEventListener('click', () => chrome.runtime.reload());
  }
  initSettings().catch(() => warn('暂时无法读取轻译设置。'));
  shortcuts().catch(() => warn('暂时无法加载快捷键设置，请重新加载轻译。'));
  chrome.tabs.query({active: true, currentWindow: true}).then(([tab]) => {
    tabId = tab.id;
    return send('status');
  }).catch(() => display(null));
})();
