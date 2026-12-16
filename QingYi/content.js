(() => {
  'use strict';
  if (globalThis.qyIsReady) return;
  globalThis.qyIsReady = true;
  const topFrame = window === window.top;
  const prefs = {hold:true, delay:500, source:'auto', installed:[]};
  const settingsReady = chrome.storage.local.get(prefs).then(v=>Object.assign(prefs,v)).catch(()=>prefs);
  let lastPageKey = -Infinity, lastSelectionKey = -Infinity, readings;
  chrome.storage.onChanged.addListener((changes,area)=>{
    if (area !== 'local') return;
    for (const key in prefs) if (changes[key]) prefs[key] = changes[key].newValue;
    if (!prefs.hold) cancelPress();
  });

  let host, shadow, card, ribbon, press, timer, sequence=0, pageJob, pageProblem;
  const style = [
    ':host {color-scheme:light dark}',
    '* {box-sizing:border-box} [hidden]{display:none!important}',
    '.box{--fg:#162b35;--sub:#627279;--line:#dbe5e3;--bg:#fffffd;--teal:#086b61;--muted:#eef7f4;',
    'position:fixed;z-index:2147483647;pointer-events:auto;color:var(--fg);background:var(--bg);',
    'font:14px/1.55 system-ui,"Microsoft YaHei",sans-serif;text-align:left;direction:ltr;user-select:text;',
    'border:1px solid var(--line);box-shadow:0 8px 34px #0a243628,0 2px 6px #0a243610;border-radius:15px}',
    'button,select{background:none;border:0;color:var(--teal);font:inherit;cursor:pointer;padding:5px 8px;border-radius:7px}',
    'button:hover,select:hover{background:var(--muted)}button:focus-visible,select:focus-visible{outline:2px solid var(--teal)}',
    'select{color:var(--sub);max-width:130px;padding:3px;font-size:12px}option{background:var(--bg);color:var(--fg)}',
    '.row{display:flex;align-items:center;gap:6px;flex-wrap:wrap}.spacer{flex:1}',
    '.brand{display:inline-flex;align-items:center;gap:7px;color:var(--teal);font-weight:700;font-size:14px}',
    '.dot{background:var(--teal);width:7px;height:7px;display:inline-block;border-radius:100%}',
    '.small{color:var(--sub);font-size:12px}.close{font-size:21px;line-height:1;color:var(--sub);padding:3px 7px}',
    '.card{width:min(368px,calc(100vw - 20px));padding:12px 15px 9px;max-height:calc(100vh - 20px);overflow:auto;overscroll-behavior:contain}',
    '.out{white-space:pre-wrap;overflow-wrap:anywhere;font-size:17px;line-height:1.7;max-height:42vh;overflow:auto;margin:12px 0 13px}',
    '.foot{border-top:1px solid var(--line);padding-top:7px;font-size:13px}.copy{font-weight:600}',
    '.ribbon{right:16px;bottom:18px;padding:8px 10px 8px 14px;max-width:calc(100vw - 32px);font-size:13px;gap:9px}',
    '.ribbon button:not(.close){background:var(--muted)}.issue{color:#ae6025}',
    globalThis.QYPronunciation?.css || '',
    '@media(prefers-color-scheme:dark){.box{--fg:#eaf3f3;--sub:#b5c7ca;--line:#3a4e53;--bg:#17272c;--teal:#83e2ce;--muted:#254540}.issue{color:#ffca88}}'
  ].join('');
  function make(tag, cls, label) {
    const el = document.createElement(tag);
    if (cls) el.className = cls;
    if (label) el.textContent = label;
    return el;
  }
  function button(label, cls, action, title) {
    const el = make('button',cls,label);
    el.type='button';
    if (title) {el.title=title;el.setAttribute('aria-label',title);}
    el.addEventListener('click',e=>{if (e.isTrusted) action(e);});
    return el;
  }
  function brand() {
    const el=make('span','brand');
    el.append(make('i','dot'),'轻译');
    return el;
  }
  function mount() {
    if (host?.isConnected) return;
    if (!host) {
      host=make('div');
      host.setAttribute('data-qy-ui','');
      host.setAttribute('translate','no');
      host.style.cssText='all:initial!important;position:fixed!important;inset:0!important;z-index:2147483647!important;pointer-events:none!important;display:block!important;visibility:visible!important;';
      shadow=host.attachShadow({mode:'closed'});
      const sheet = new CSSStyleSheet();
      sheet.replaceSync(style);
      shadow.adoptedStyleSheets=[sheet];
    }
    document.documentElement.append(host);
  }
  function unmount() {
    if (!ribbon && !card) host?.remove();
  }
  function closeCard() {
    sequence++;
    readings?.clear();
    readings=null;
    card?.remove();
    card=null;
    unmount();
  }
  function manage() {chrome.runtime.sendMessage({cmd:'manage'}).catch(()=>{});}
  function textRange() {
    const field = document.activeElement;
    if (field?.matches('input,textarea')) {
      if (field.matches('input[type=password i]') || field.selectionStart == null ||
          field.selectionEnd <= field.selectionStart) return null;
      return {text:field.value.slice(field.selectionStart,field.selectionEnd).trim(),
              rect:field.getBoundingClientRect(),lang:field.closest('[lang]')?.lang || ''};
    }
    const s = getSelection();
    if (!s?.rangeCount || s.isCollapsed) return null;
    const range = s.getRangeAt(0);
    const anchor=range.startContainer;
    const parent=anchor.nodeType===1 ? anchor : anchor.parentElement;
    if (!parent || host?.contains(parent)) return null;
    const text=s.toString().trim();
    if (!text) return null;
    return {text,rect:range.getBoundingClientRect(),lang:parent.closest('[lang]')?.lang || ''};
  }

  function place(rect) {
    if (!card) return;
    const width=card.offsetWidth,height=card.offsetHeight;
    const x=Math.max(10,Math.min(rect.left,innerWidth-width-10));
    let y=rect.bottom+10;
    if (y+height>innerHeight-10) y=rect.top-height-10;
    if (y<10 && rect.bottom+height<innerHeight) y=rect.bottom+6;
    if (y<10 && rect.right+width+20<=innerWidth) {
      card.style.left = Math.max(10,rect.right+10)+'px';
      card.style.top = Math.max(10,Math.min(rect.top,innerHeight-height-10))+'px';
      return;
    }
    card.style.left=x+'px';
    card.style.top=Math.max(10,Math.min(y,innerHeight-height-10))+'px';
  }
  async function translate(texts,langs,source) {
    if (!chrome.runtime?.id) throw Error('扩展已更新，请刷新网页。');
    const result = await chrome.runtime.sendMessage({cmd:'translate',texts,langs,source});
    if (!result || result.error) throw Error(result?.error || '请刷新网页后重试。');
    return result;
  }
  function usefulError(err) {
    return /[\u4e00-\u9fff]/.test(err.message) ? err.message : '无法连接轻译，请刷新网页后重试。';
  }
  function show(selection) {
    closeCard();
    mount();
    card=make('div','box card');
    card.setAttribute('role','dialog');
    card.setAttribute('aria-label','轻译划词翻译');
    const header=make('div','row');
    const select=make('select');
    select.setAttribute('aria-label','选择原文语言并重新翻译');
    select.add(new Option('自动识别','auto'));
    for (const code of new Set(QYBundled.concat(prefs.installed))) {
      if (QYLanguages[code]) select.add(new Option(QYLanguages[code],code));
    }
    select.value=prefs.source;
    if (!select.value) select.value='auto';
    header.append(brand(),make('span','spacer'),select,make('span','small','→ 简体中文'),
      button('×','close',closeCard,'关闭翻译'));
    const out=make('div','out');
    out.setAttribute('role','status');
    const foot=make('div','row foot');
    const note=make('span','small');
    const copy=button('复制译文','copy',async()=>{
      try {
        await navigator.clipboard.writeText(out.textContent);
        copy.textContent='已复制';
      } catch {
        const selection=shadow.getSelection?.() || getSelection();
        const range=document.createRange();
        range.selectNodeContents(out);
        selection.removeAllRanges();selection.addRange(range);
        copy.textContent=document.execCommand('copy')?'已复制':'请按 Ctrl+C';
      }
      setTimeout(()=>copy.textContent='复制译文',1500);
    });
    const packs=button('离线语言包','',manage);
    const retry=button('重试','',()=>update());
    foot.append(note,make('span','spacer'),packs,retry,copy);
    // A tab opened before reloading an unpacked extension may still have
    // the previous manifest's script list. Keep translation available.
    const pronunciation=readings=globalThis.QYPronunciation?.create(make,button,()=>place(selection.rect));
    card.append(header);
    if (pronunciation) card.append(pronunciation.panel);
    card.append(out,foot);
    shadow.append(card);
    async function update() {
      const id=++sequence;
      pronunciation?.clear();
      copy.hidden=packs.hidden=retry.hidden=true;
      select.options[0].text='自动识别';
      note.textContent='本机离线';
      out.textContent='正在翻译…';
      out.classList.remove('issue');
      place(selection.rect);
      try {
        if (!selection.text) throw Error('请先在网页上选中文字。');
        if (selection.text.length>12000) throw Error('已选超过 12000 个字符，请缩短选区或使用整页翻译。');
        let source=select.value;
        const word=globalThis.QYPronunciation?.normalize(selection.text);
        if (word && (source==='auto' || source==='en')) {
          const info=await chrome.runtime.sendMessage({cmd:'word-info',word,source,lang:selection.lang}).catch(()=>null);
          if (id!==sequence) return;
          if (info?.ipa) {
            pronunciation.render(word,info.ipa);
            source='en';
          }
        }
        const res = await translate([selection.text],[selection.lang],source);
        if (id!==sequence) return;
        const code=res.codes[0], name=QYLanguages[code];
        if (name) select.options[0].text='自动 · '+name;
        if (res.missing?.length) {
          packs.hidden=!name;
          out.textContent=name ? '尚未安装'+name+'。联网下载语言包后即可离线翻译。' :
            '未能确定可用的原文语言。请在上方手动选择语种。';
          note.textContent='保留原文';
        } else {
          out.textContent=res.values[0] || '未能译出，请尝试选择其他原文语言。';
          copy.hidden=!res.values[0];
          if (code==='zh') note.textContent='已是中文或无需翻译';
        }
      } catch(err) {
        if (id!==sequence) return;
        out.textContent=usefulError(err);
        out.classList.add('issue');
        retry.hidden=!selection.text || selection.text.length>12000;
      }
      place(selection.rect);
    }
    select.addEventListener('change',update);
    void update();
  }

  // A stationary hold over an existing selection and a slow drag both work.
  // No default event is cancelled, so quick selection, copying and dragging still work.
  function cancelPress(){clearTimeout(timer);press=null;}
  function finishHold(ended) {
    if (!press || !prefs.hold || !chrome.runtime?.id) return;
    if (performance.now()-press.start < prefs.delay-5) return;
    const current=textRange() || (press.distance < 6 ? press.previous : null);
    if (current?.text && current.text!==press.last) {
      press.last=current.text;
      show(current);
    }
    if (ended) cancelPress();
  }
  window.addEventListener('mousedown',e=>{
    if (!e.isTrusted || e.target===host) return;
    cancelPress();
    if (e.button===2) return;
    if (card) closeCard();
    if (!prefs.hold || e.button!==0 || e.altKey || e.ctrlKey || e.metaKey ||
        e.target.closest?.('input,textarea,select,[contenteditable]:not([contenteditable="false"]),[role="textbox"]')) return;
    let previous=textRange();
    if (previous) {
      const r=previous.rect;
      if (e.clientX<r.left || e.clientX>r.right || e.clientY<r.top || e.clientY>r.bottom) previous=null;
    }
    press={x:e.clientX,y:e.clientY,start:performance.now(),distance:0,previous};
    timer=setTimeout(()=>finishHold(false),prefs.delay+5);
  },true);
  window.addEventListener('mousemove',e=>{
    if (!press || !e.isTrusted) return;
    if (!(e.buttons&1)) {cancelPress();return;}
    press.distance=Math.hypot(e.clientX-press.x,e.clientY-press.y);
    if (press.distance>4) {
      clearTimeout(timer);
      timer=setTimeout(()=>finishHold(false),Math.max(135,prefs.delay-(performance.now()-press.start)+5));
    }
  },true);
  window.addEventListener('mouseup',e=>{
    if (!e.isTrusted || !press || e.button!==0) return;
    finishHold(true);
    cancelPress();
  },true);
  window.addEventListener('dragstart',cancelPress,true);
  window.addEventListener('blur',cancelPress);
  window.addEventListener('keydown',e=>{
    if (e.key==='Escape') {cancelPress();closeCard();}
    if (e.isTrusted && !e.repeat && !e.isComposing && e.altKey && !e.shiftKey &&
        !e.ctrlKey && !e.metaKey && chrome.runtime?.id) {
      if (e.code==='KeyJ') chrome.runtime.sendMessage({cmd:'page-key'}).catch(()=>{});
      if (e.code==='KeyS' && textRange()) chrome.runtime.sendMessage({cmd:'selection-key'}).catch(()=>{});
    }
  },true);
  window.addEventListener('resize',()=>{if(card) closeCard();});
  window.addEventListener('pagehide',closeCard);
  window.addEventListener('scroll',e=>{if(card && e.target!==host && !press) closeCard();},{capture:true,passive:true});

  function renderProgress(state) {
    if (state.phase==='restored') {
      ribbon?.remove();ribbon=null;
      unmount();return;
    }
    if (pageJob?.quiet) return;
    mount();
    if (!ribbon) {
      ribbon=make('div','box row ribbon');
      const status=make('span','status');
      status.setAttribute('role','status');
      ribbon.append(brand(),status,button('语言包','manage',manage),
        button('恢复原文','restore',restore),button('×','close',()=>{
          if (pageJob) pageJob.quiet=true;
          ribbon.remove();ribbon=null;unmount();
        },'隐藏进度，可从扩展菜单恢复原文'));
      shadow.append(ribbon);
    }
    const running=state.phase==='running';
    let label= running ? '翻译中 '+state.done+' / '+state.total : state.total ?
      '已处理 '+state.done+' 段' : '没有找到需要翻译的文字';
    if (state.failed) label+='，'+state.failed+' 段未译';
    if (pageProblem) label+=' · '+pageProblem;
    const status=ribbon.querySelector('.status');
    status.textContent=label;
    status.classList.toggle('issue',!!state.failed);
    ribbon.querySelector('.restore').textContent=running?'停止并还原':'恢复原文';
    ribbon.querySelector('.manage').hidden=!state.failed;
  }
  function restore() {
    closeCard();
    pageJob?.controller.abort();
    pageJob=null;
    QYPage.restore();
    pageProblem='';
  }
  function togglePage(hotkey) {
    if (!topFrame) return;
    if (hotkey) {
      const now=performance.now();
      if (now-lastPageKey < 380) return;
      lastPageKey=now;
    }
    if (pageJob) { restore();return; }
    closeCard();
    pageProblem='';
    const job=pageJob={controller:new AbortController(),source:prefs.source};
    renderProgress({phase:'running',total:0,done:0,failed:0});
    void QYPage.start({
      signal:job.controller.signal,
      onStatus:renderProgress,
      translate:async (texts,langs)=>{
        try {
          const res=await translate(texts,langs,job.source);
          if (pageJob===job && res.missing.length) {
            const name=QYLanguages[res.missing[0]];
            pageProblem=name ? '缺少'+name+'包' : '部分语种暂不支持';
          }
          return res.values;
        } catch(err) {
          if (pageJob===job) pageProblem=usefulError(err);
          throw err;
        }
      }
    }).catch(()=>{
      if (pageJob!==job) return;
      pageProblem='无法读取网页正文，请刷新重试，或使用「文本翻译」';
      renderProgress({phase:'done',total:1,done:1,failed:1});
    });
  }
  chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
    if (sender.id!==chrome.runtime.id || !['page','status','selection'].includes(msg.cmd)) return;
    if (msg.hotkey && msg.cmd==='selection' && (!document.hasFocus() ||
          document.activeElement?.tagName==='IFRAME')) return;
    if (msg.hotkey && msg.cmd==='selection') {
      const now=performance.now();
      if (now-lastSelectionKey<380) return;
      lastSelectionKey=now;
    }
    settingsReady.then(()=>{
      const selected=textRange();
      if (msg.cmd==='page') togglePage(msg.hotkey);
      if (msg.cmd==='selection') show(selected || {text:'',rect:{left:18,top:10,bottom:10}});
      reply({...QYPage.status(),selected:!!selected?.text});
    });
    return true;
  });
})();
