(() => {
  'use strict';
  if (globalThis.qyIsReady) return;
  globalThis.qyIsReady = true;
  const topFrame = window === window.top;
  const prefs = {hold:false, autoDelay:0, source:'auto', installed:[], webKeys:{}};
  const settingsReady = chrome.storage.local.get(prefs).then(v=>Object.assign(prefs,v)).catch(()=>prefs);
  let nativeKeys = QYKeys.fallback;
  async function sendRuntime(msg) {
    for (let attempt = 0; attempt < 2; attempt++) {
      if (!chrome.runtime?.id) return null;
      try {
        return await chrome.runtime.sendMessage(msg);
      } catch (err) {
        if (attempt === 1) throw err;
        await new Promise(resolve => setTimeout(resolve, 120));
      }
    }
    return null;
  }
  function refreshNativeKeys() {
    sendRuntime({cmd:'keys'}).then(keys => {
      if (keys && typeof keys === 'object') nativeKeys = keys;
    }).catch(() => {});
  }
  refreshNativeKeys();
  let readings;
  chrome.storage.onChanged.addListener((changes,area)=>{
    if (area !== 'local') return;
    for (const key in prefs) if (changes[key]) prefs[key] = changes[key].newValue;
    if (changes.hold || changes.autoDelay) cancelPress();
    if (!prefs.hold && automatic) closeCard();
  });

  let host, shadow, card, highlight, ribbon, press, sequence=0, pageJob, pageProblem, lastHotkeyAt=0;
  let automatic=false, selectionColors, toast, toastTimer, swap, reflow;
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
    '.mark{position:fixed;pointer-events:none;user-select:none;background:rgba(135,176,235,.11);border-radius:3px;box-shadow:inset 0 -1px #89afdf4a}',
    '.card{display:flex;flex-direction:column;width:min(390px,calc(100vw - 16px));padding:14px 17px 12px;overflow:auto;overscroll-behavior:contain;',
    'background:linear-gradient(155deg,var(--muted),transparent 53%) var(--bg);border-color:color-mix(in srgb,var(--teal) 24%,var(--bg));',
    'box-shadow:0 12px 38px #002f3430,0 2px 8px #002f3415;border-radius:19px;scrollbar-width:thin}',
    '.card .brand{font-size:15px;letter-spacing:.5px}.card .dot{width:22px;height:22px;border-radius:8px;background:linear-gradient(137deg,#0dbc9d,#006c62);',
    'display:grid;place-items:center;color:white;font:700 15px/1 system-ui}.card .dot::after{content:"译";font-size:13px}',
    '.card select{color:var(--teal);font-weight:600}.card .close:hover{background:var(--line)}',
    '.card>*{flex:none}.out{flex:0 1 auto;min-height:31px;white-space:pre-wrap;overflow-wrap:anywhere;font-size:18px;line-height:31px;overflow:auto;margin:15px 0 16px;scrollbar-width:thin}',
    '.box.auto-status{left:50%;top:16px;transform:translateX(-50%);pointer-events:none;user-select:none;padding:8px 15px;color:var(--teal);font-size:13px;white-space:nowrap}',
    '.box.swap{font-weight:600;font-size:13px;padding:6px 15px;line-height:20px;color:var(--bg);background:var(--teal);border-radius:20px;user-select:none}',
    '.box.swap:hover{filter:brightness(1.1)}.pages{display:flex;align-items:center;gap:5px;color:var(--sub);font-size:12px;font-variant-numeric:tabular-nums}',
    '.pages button{padding:5px;color:var(--teal);background:var(--muted)}.pages button:disabled{opacity:.45;cursor:default}',
    '.foot:has(.pages:not([hidden])) .small,.inside .foot .small{display:none}.inside .foot{padding-right:81px}.foot{margin-top:auto}.pin{font-weight:600;background:var(--muted)}',
    '@media(max-height:360px),(max-width:360px){.card{padding:8px 10px}.out{margin:7px 0}.card .brand,.card .foot .small{display:none}.foot{padding-top:5px}}',
    '.out.pending{font-size:14px;color:var(--teal)}.out.pending::before,.foot .small::before{content:"";display:inline-block;vertical-align:2px;width:7px;height:7px;border-radius:50%;margin-right:7px;background:#0aae8d}',
    '.foot{border-top:1px solid var(--line);padding-top:10px;font-size:13px}.foot .small::before{height:6px;width:6px}',
    '.card .copy{font-weight:600;border-radius:9px;background:var(--teal);color:var(--bg);padding:6px 13px}.card .copy:hover{filter:brightness(1.13)}',
    '@media(prefers-reduced-motion:no-preference){.card,.mark{animation:appear .16s ease-out}.out.pending::before{animation:pulse .8s ease-in-out infinite alternate}button{transition:background-color .14s,filter .14s}}',
    '@keyframes appear{from{opacity:.15;transform:translateY(3px)}}@keyframes pulse{to{opacity:.35;box-shadow:0 0 0 5px #0aae8d42}}',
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
    if (!ribbon && !card && !toast) host?.remove();
  }
  function notifyAuto(enabled) {
    mount();
    clearTimeout(toastTimer);
    toast?.remove();
    toast=make('div','box auto-status',enabled?'自动划词已开启':'自动划词已关闭');
    toast.setAttribute('role','status');
    shadow.append(toast);
    toastTimer=setTimeout(()=>{toast?.remove();toast=null;unmount();},1350);
  }
  function closeCard() {
    sequence++;
    automatic=false;
    swap?.remove();
    swap=null;
    reflow=null;
    readings?.clear();
    readings=null;
    card?.remove();
    highlight?.remove();
    highlight=null;
    if (selectionColors) {
      try {document.adoptedStyleSheets=document.adoptedStyleSheets.filter(s=>s!==selectionColors);} catch {}
      selectionColors=null;
    }
    card=null;
    unmount();
  }
  function manage() {chrome.runtime.sendMessage({cmd:'manage'}).catch(()=>{});}
  function parentAcrossShadow(el) {
    if (!el) return null;
    if (el.parentElement) return el.parentElement;
    const root = el.getRootNode?.();
    return root && root.nodeType === 11 ? (root.host || null) : null;
  }
  function closestAcrossShadow(el, selector) {
    for (let cur = el; cur; cur = parentAcrossShadow(cur)) {
      if (cur.matches?.(selector)) return cur;
    }
    return null;
  }
  function deepActive() {
    let el = document.activeElement;
    while (el && el !== host) {
      const sr = el.shadowRoot;
      if (!sr?.activeElement || sr.activeElement === el) break;
      el = sr.activeElement;
    }
    return el;
  }
  function shadowRootsFor(e) {
    const seen = new Set();
    if (e?.composedPath) {
      for (const node of e.composedPath()) {
        if (node && node.nodeType === 11 && node.host && node.host !== host) seen.add(node);
      }
    }
    const activeChain = [];
    let el = document.activeElement;
    while (el && el !== host) {
      const sr = el.shadowRoot;
      if (!sr) break;
      activeChain.push(sr);
      if (!sr.activeElement || sr.activeElement === el) break;
      el = sr.activeElement;
    }
    for (let i = activeChain.length - 1; i >= 0; i--) seen.add(activeChain[i]);
    return [...seen];
  }
  function selectionFrom(s) {
    if (!s?.rangeCount || s.isCollapsed) return null;
    const range = s.getRangeAt(0);
    const text = s.toString().trim();
    if (!text) return null;
    return {range, text};
  }
  function composedSelection(s, roots) {
    if (typeof s?.getComposedRanges !== 'function') return null;
    let ranges = null;
    try { ranges = roots.length ? s.getComposedRanges({shadowRoots: roots}) : s.getComposedRanges(); } catch {}
    if (!ranges?.length) {
      try { ranges = roots.length ? s.getComposedRanges(...roots) : s.getComposedRanges(); } catch {}
    }
    const sr = ranges?.[0];
    if (!sr || sr.collapsed) return null;
    if (sr.startContainer?.getRootNode?.() !== sr.endContainer?.getRootNode?.()) return null;
    try {
      const range = document.createRange();
      range.setStart(sr.startContainer, sr.startOffset);
      range.setEnd(sr.endContainer, sr.endOffset);
      const text = range.toString().trim();
      if (!text) return null;
      return {range, text};
    } catch { return null; }
  }
  function allOpenShadows() {
    const roots = [];
    if (!document.body) return roots;
    const stack = [document.body];
    while (stack.length && roots.length < 512) {
      const node = stack.pop();
      if (!node || node === host) continue;
      if (node.nodeType === 1) {
        if (node.shadowRoot) {
          roots.push(node.shadowRoot);
          stack.push(node.shadowRoot);
        }
        for (let child = node.firstElementChild; child; child = child.nextElementSibling) stack.push(child);
      } else if (node.nodeType === 11) {
        for (let child = node.firstElementChild; child; child = child.nextElementSibling) stack.push(child);
      }
    }
    return roots.reverse();
  }
  function textRange(e) {
    const field = deepActive();
    if (field?.matches?.('input,textarea')) {
      if (field.matches('input[type=password i]') || field.selectionStart == null ||
          field.selectionEnd <= field.selectionStart) return null;
      return {text:field.value.slice(field.selectionStart,field.selectionEnd).trim(),
              rect:field.getBoundingClientRect(),lang:closestAcrossShadow(field,'[lang]')?.getAttribute?.('lang') || ''};
    }
    const roots = shadowRootsFor(e);
    let found = null;
    for (const sr of roots) {
      if (typeof sr.getSelection === 'function') {
        found = selectionFrom(sr.getSelection());
        if (found) break;
      }
    }
    if (!found) {
      const s = getSelection();
      found = selectionFrom(s);
      if (found) {
        const sc = found.range.startContainer;
        const innerSr = sc?.nodeType === 1 ? sc.shadowRoot : null;
        if (innerSr && typeof innerSr.getSelection === 'function') {
          found = selectionFrom(innerSr.getSelection()) || found;
        }
      }
      if (!found) {
        const allRoots = roots.length ? roots : allOpenShadows();
        for (const sr of allRoots) {
          if (typeof sr.getSelection === 'function') {
            found = selectionFrom(sr.getSelection());
            if (found) break;
          }
        }
        if (!found) found = composedSelection(s, allRoots);
      }
    }
    if (!found) return null;
    const {range, text} = found;
    const anchor=range.startContainer;
    const parent=anchor.nodeType===1 ? anchor : (anchor.parentElement || anchor.parentNode?.host);
    if (!parent || host?.contains(parent) || closestAcrossShadow(parent,'[data-qy-ui]')) return null;
    return {text,rect:range.getBoundingClientRect(),range:range.cloneRange(),
            lang:closestAcrossShadow(parent,'[lang]')?.getAttribute?.('lang') || ''};
  }

  function markSelection(selection) {
    // Highlight in the isolated overlay. Never wrap text nodes or change the native selection.
    if (!selection.range || selection.text.length>12000) return;
    // Preserve the actual browser range and clipboard semantics while softening
    // its native fill. Remove the temporary rule on close or on the next selection.
    if (!selectionColors && document.adoptedStyleSheets) {
      try {
        const colors=new CSSStyleSheet();
        colors.replaceSync('::selection{background-color:#e7f0ff;color:#193354;text-shadow:none}');
        document.adoptedStyleSheets=[...document.adoptedStyleSheets,colors];
        selectionColors=colors;
      } catch {}
    }
    const rects=selection.range.getClientRects();
    highlight=make('div');
    highlight.setAttribute('aria-hidden','true');
    const seen=new Set();
    for (let i=0;i<rects.length;i++) {
      const r=rects[i];
      if (r.width<1 || r.height<1 || r.bottom<0 || r.right<0 || r.top>innerHeight || r.left>innerWidth) continue;
      // Ranges may include a paragraph's entire rectangle before its individual lines.
      const next=rects[i+1];
      if (next && next.left>=r.left && next.right<=r.right && next.top>=r.top && next.bottom<=r.bottom &&
          (r.height>next.height+2 || r.width>next.width+2)) continue;
      const signature=[r.x,r.y,r.width,r.height].map(Math.round).join('/');
      if (seen.has(signature)) continue;
      seen.add(signature);
      const mark=make('i','mark');
      Object.assign(mark.style,{left:(r.left-1)+'px',top:(r.top-1)+'px',width:(r.width+2)+'px',height:(r.height+2)+'px'});
      highlight.append(mark);
      if (seen.size>=280) break;
    }
    shadow.append(highlight);
  }

  function place(rect,forced) {
    const gap=8, width=Math.max(1,innerWidth-2*gap),height=Math.max(1,innerHeight-2*gap);
    const above=rect.top-2*gap, below=innerHeight-rect.bottom-2*gap;
    const base=Math.min(width,Math.max(390,Math.min(670,Math.ceil(rect.width||0))));
    const clamp=(x,limit)=>Math.max(gap,Math.min(x,limit-gap));
    const move=(x,y)=>{
      card.style.left=clamp(x,innerWidth-card.offsetWidth)+'px';
      card.style.top=clamp(y,innerHeight-card.offsetHeight)+'px';
    };
    const size=w=>{
      card.style.width=w+'px';
      return card.offsetHeight;
    };
    card.style.maxHeight='none';
    card.style.minHeight='0';
    card.classList.remove('inside');
    swap.hidden=true;
    let reserve=42;
    let overlayWidth=0;
    // Measure the actual translation and pronunciation controls at progressively wider sizes.
    for (const w of new Set([base,Math.min(width,base+185),Math.min(width,920),width])) {
      const h=size(w);
      if (!overlayWidth && h<=height-reserve) overlayWidth=w;
      if (!forced && h<=below) return move(rect.left,rect.bottom+gap);
      if (!forced && h<=above) return move(rect.left,rect.top-h-gap);
    }
    const left=rect.left-2*gap, right=innerWidth-rect.right-2*gap;
    const room=Math.floor(Math.max(left,right));
    if (!forced && room>=320) {
      for (const w of new Set([Math.min(room,base),room])) {
        if (size(w)<=height) return move(right>=left?rect.right+gap:rect.left-gap-w,rect.top);
      }
    }
    // The floating switch is a sibling and stays at the same coordinates in both views.
    swap.hidden=false;
    let w=Math.min(width,Math.max(overlayWidth||width,Math.ceil(rect.width||0)+10));
    if (size(w)>height-reserve || rect.height+8>height-reserve ||
        (Math.max(above,below)<reserve && rect.height>height*.7)) {
      reserve=0;
      card.classList.add('inside');
    }
    const available=Math.max(1,height-reserve);
    if (size(w)>available && w<width) w=width;
    card.style.maxHeight=available+'px';
    card.style.minHeight=Math.min(available,Math.ceil(rect.height||0)+8)+'px';
    const h=size(w);
    const x=clamp(rect.left-5,innerWidth-card.offsetWidth);
    const switchAbove=!!reserve && below<reserve && above>below;
    const y=clamp(rect.top-4-(switchAbove?reserve:0),innerHeight-h-reserve);
    move(x,y+(switchAbove?reserve:0));
    swap.style.left=clamp(x+card.offsetWidth-swap.offsetWidth-(reserve?0:15),innerWidth-swap.offsetWidth)+'px';
    swap.style.top=clamp(switchAbove?y:y+h+(reserve?gap:-swap.offsetHeight-12),innerHeight-swap.offsetHeight)+'px';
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
  function show(selection, auto=false) {
    closeCard();
    if (QYChinese(selection?.text)) return;
    automatic=auto;
    chrome.runtime.sendMessage({cmd:'selection-open'}).catch(()=>{});
    mount();
    markSelection(selection);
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
    const pages=make('div','pages');
    pages.hidden=true;
    const step=()=>Math.max(31,Math.floor(out.clientHeight/31)*31);
    const prev=button('上页','prev',()=>{out.scrollTop-=step();},'上一页译文');
    const next=button('下页','next',()=>{out.scrollTop+=step();},'下一页译文');
    const counter=make('span');
    pages.append(prev,counter,next);
    function syncPages() {
      if (pages.hidden) return;
      const end=Math.max(0,out.scrollHeight-out.clientHeight);
      const count=Math.ceil(end/step())+1;
      prev.disabled=out.scrollTop<=1;
      next.disabled=out.scrollTop>=end-1;
      counter.textContent=(next.disabled?count:Math.floor(out.scrollTop/step())+1)+' / '+count;
    }
    out.addEventListener('scroll',syncPages);
    let forced=false;
    const pin=button('叠放','pin',()=>{
      forced=!forced;
      pin.textContent=forced?'贴边':'叠放';
      layout();
    },'切换贴边或叠放');
    const disable=button('关闭划词','disable-auto',async()=>{
      try {await chrome.storage.local.set({hold:false});closeCard();notifyAuto(false);}
      catch {disable.textContent='请重试';}
    },'关闭浏览器自动划词，直到下次手动开启');
    disable.hidden=!auto;
    foot.append(note,pages,make('span','spacer'),packs,retry,disable,pin,copy);
    function layout() {
      if (!card || !swap || card.hidden) return;
      const top=out.scrollTop;
      pages.hidden=true;
      pin.hidden=false;
      place(selection.rect,forced);
      pin.hidden=!forced && !swap.hidden;
      if (out.scrollHeight>out.clientHeight+1 && swap.hidden) {
        // A font or subpixel wrap can change the measured height after layout.
        place(selection.rect,true);
        pin.hidden=!forced && !swap.hidden;
      }
      pages.hidden=!(out.scrollHeight>out.clientHeight+1);
      out.scrollTop=top;
      syncPages();
    }
    swap=button('看原文','box swap',()=>{
      card.hidden=!card.hidden;
      swap.textContent=card.hidden?'看译文':'看原文';
      swap.setAttribute('aria-expanded',String(!card.hidden));
      if (!card.hidden) layout();
    });
    swap.hidden=true;
    swap.setAttribute('aria-expanded','true');
    swap.addEventListener('mousedown',e=>e.preventDefault());
    reflow=()=>{
      if (selection.range) {
        selection.rect=selection.range.getBoundingClientRect();
        highlight?.remove();
        markSelection(selection);
      }
      if (card.hidden) {
        swap.style.left=Math.min(parseFloat(swap.style.left),Math.max(0,innerWidth-swap.offsetWidth-8))+'px';
        swap.style.top=Math.min(parseFloat(swap.style.top),Math.max(0,innerHeight-swap.offsetHeight-8))+'px';
      } else layout();
    };
    // A tab opened before reloading an unpacked extension may still have
    // the previous manifest's script list. Keep translation available.
    const pronunciation=readings=globalThis.QYPronunciation?.create(make,button,layout);
    card.append(header);
    if (pronunciation) card.append(pronunciation.panel);
    card.append(out,foot);
    shadow.append(card,swap);
    async function update() {
      const id=++sequence;
      pronunciation?.clear();
      copy.hidden=packs.hidden=retry.hidden=true;
      select.options[0].text='自动识别';
      note.textContent='本机离线';
      out.textContent='正在翻译…';
      out.classList.add('pending');
      out.setAttribute('aria-busy','true');
      out.classList.remove('issue');
      layout();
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
          if (code==='zh') {closeCard();return;}
        }
      } catch(err) {
        if (id!==sequence) return;
        out.textContent=usefulError(err);
        out.classList.add('issue');
        retry.hidden=!selection.text || selection.text.length>12000;
      }
      out.classList.remove('pending');
      out.setAttribute('aria-busy','false');
      layout();
    }
    select.addEventListener('change',update);
    void update();
  }

  // Translate once, on release. Never read editable controls for automatic lookup.
  function cancelPress(){press=null;}
  const editable='input,textarea,select,[contenteditable]:not([contenteditable="false"]),[role="textbox"]';
  function eventTarget(e) {
    const path = e?.composedPath?.();
    if (path?.length) {
      for (const node of path) if (node?.nodeType === 1) return node;
    }
    return e?.target;
  }
  function excluded(target) {
    if (!target) return false;
    for (let cur = target; cur; cur = parentAcrossShadow(cur)) {
      if (cur === host || cur.isContentEditable || cur.matches?.(editable)) return true;
    }
    return false;
  }
  window.addEventListener('mousedown',e=>{
    if (!e.isTrusted || e.target===host) return;
    cancelPress();
    if (e.button===2) return;
    if (card) closeCard();
    const target = eventTarget(e);
    if (!prefs.hold || e.button!==0 || e.altKey || e.ctrlKey || e.metaKey || excluded(target)) return;
    let previous=prefs.autoDelay && !excluded(deepActive()) ? textRange(e) : null;
    if (previous) {
      const r=previous.rect;
      if (e.clientX<r.left || e.clientX>r.right || e.clientY<r.top || e.clientY>r.bottom) previous=null;
    }
    press={x:e.clientX,y:e.clientY,start:performance.now(),detail:e.detail,previous};
  },true);
  window.addEventListener('mouseup',e=>{
    if (!e.isTrusted || !press || e.button!==0) return;
    const down=press;
    cancelPress();
    const target = eventTarget(e);
    if (!prefs.hold || !chrome.runtime?.id || excluded(target) || excluded(deepActive()) ||
        performance.now()-down.start<prefs.autoDelay-5) return;
    const moved=Math.hypot(e.clientX-down.x,e.clientY-down.y);
    if (!moved && down.detail<2 && e.detail<2 && !down.previous) return;
    const selection=textRange(e) || (moved<6 ? down.previous : null);
    if (!selection?.text || !selection.range) return;
    for(const node of [selection.range.startContainer,selection.range.endContainer]) {
      const el = node ? (node.nodeType===1 ? node : (node.parentElement || node.parentNode?.host)) : null;
      if (el && excluded(el)) return;
    }
    show(selection,true);
  },true);
  window.addEventListener('pointercancel',cancelPress,true);
  window.addEventListener('dragstart',cancelPress,true);
  function leaveSelection() {
    cancelPress();
    if (card || highlight || swap) closeCard();
  }
  window.addEventListener('blur',leaveSelection);
  document.addEventListener('visibilitychange',()=>{if (document.hidden) leaveSelection(); else refreshNativeKeys();});
  window.addEventListener('popstate',leaveSelection);
  window.addEventListener('hashchange',leaveSelection);
  window.navigation?.addEventListener('currententrychange',leaveSelection);
  window.addEventListener('keydown',e=>{
    if (e.key==='Escape') {cancelPress();if(card)closeCard();else if(pageJob)restore();}
    if (!e.isTrusted || e.repeat || e.isComposing || !chrome.runtime?.id) return;
    const key=QYKeys.chord(e);
    const action=QYKeys.resolve(nativeKeys,prefs.webKeys,key,true);
    if (!action) return;
    e.preventDefault();
    sendRuntime({cmd:'web-key',key}).catch(()=>{});
  },true);
  window.addEventListener('resize',()=>{if(card) reflow?.();});
  window.addEventListener('pagehide',leaveSelection);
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
          restore();
        },'关闭整页翻译，恢复原文'));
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
    ribbon.querySelector('.restore').textContent=running?'关闭并还原':'关闭整页翻译';
    ribbon.querySelector('.manage').hidden=!state.failed;
  }
  function restore() {
    closeCard();
    pageJob?.controller.abort();
    pageJob=null;
    QYPage.restore();
    pageProblem='';
  }
  function togglePage(hotkey = false) {
    if (!topFrame) return;
    const now = Date.now();
    if (hotkey && now - lastHotkeyAt < 280) return;
    lastHotkeyAt = now;
    if (pageJob) { restore(); return; }
    if (!document.body) {
      document.addEventListener('DOMContentLoaded', () => togglePage(false), {once: true});
      return;
    }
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
    if (sender.id!==chrome.runtime.id) return;
    if (msg.cmd==='selection-dismiss') {leaveSelection();reply(true);return;}
    if (msg.cmd==='auto-status' && topFrame) {
      notifyAuto(msg.enabled);
      reply(true);
      return;
    }
    if (!['page','status','selection','restore'].includes(msg.cmd)) return;
    settingsReady.then(()=>{
      const selected=textRange();
      if (msg.cmd==='page') togglePage(!!msg.hotkey);
      if (msg.cmd==='restore') restore();
      if (msg.cmd==='selection') show(selected || {text:'',rect:{left:18,top:10,bottom:10}});
      reply({...QYPage.status(),selected:!!selected?.text && !QYChinese(selected.text)});
    });
    return true;
  });
})();
