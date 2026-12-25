'use strict';
importScripts('languages.js','words/forms.js','lookup.js','shortcuts.js');

chrome.runtime.onInstalled.addListener(() => {
  chrome.contextMenus.removeAll(() => {
    const documentUrlPatterns = ['http://*/*','https://*/*','file:///*'];
    chrome.contextMenus.create({id:'stop-auto',title:'轻译 · 关闭自动划词',contexts:['page','selection'],documentUrlPatterns});
    chrome.contextMenus.create({id:'restore',title:'轻译 · 关闭整页翻译并还原',contexts:['page','selection'],documentUrlPatterns});
    chrome.contextMenus.create({id:'selection',title:'轻译 · 翻译选中文字',contexts:['selection'],documentUrlPatterns});
    chrome.contextMenus.create({id:'page',title:'轻译 · 翻译整页 / 恢复原文',contexts:['page','link','image','selection'],documentUrlPatterns});
  });
});
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
async function send(tab, cmd, frameId, hotkey = false) {
  if (!Number.isInteger(tab?.id)) return;
  const tabId = tab.id;
  const target = frameId == null ? {} : {frameId};
  const maxAttempts = cmd === 'page' ? 5 : 2;
  const delay = cmd === 'page' ? 180 : 120;
  let lastErr;
  for (let attempt = 0; attempt < maxAttempts; attempt++) {
    try {
      await chrome.tabs.sendMessage(tabId, {cmd, hotkey}, target);
      await chrome.action.setBadgeText({tabId, text: ''});
      await chrome.action.setTitle({tabId, title: '轻译'});
      return;
    } catch (err) {
      lastErr = err;
      if (attempt === maxAttempts - 1) break;
      if (cmd === 'page') {
        try {
          const info = await chrome.tabs.get?.(tabId);
          if (info?.status === 'loading') await sleep(delay);
        } catch {}
      }
      await sleep(delay);
    }
  }
  if (cmd !== 'page') return;
  await Promise.allSettled([
    chrome.action.setBadgeText({tabId, text: '!'}),
    chrome.action.setTitle({tabId, title: '轻译无法访问此页。请刷新普通网页，或打开「文本翻译」。'})
  ]);
  void lastErr;
}
chrome.contextMenus.onClicked.addListener((info,tab)=>{
  if (info.menuItemId==='stop-auto') {
    chrome.storage.local.set({hold:false}).then(()=>chrome.tabs.sendMessage(tab.id,{cmd:'auto-status',enabled:false},{frameId:0})).catch(()=>{});
    return;
  }
  send(tab,info.menuItemId,info.menuItemId === 'selection' ? info.frameId : 0);
});
let previousKey;
const inFlight = new Set();
async function runShortcut(tab, action, origin) {
  if (!Number.isInteger(tab?.id) || !['page','selection'].includes(action)) return;
  const lockKey = tab.id + ':' + action;
  if (inFlight.has(lockKey)) return;
  // One keypress can arrive both as a native command and via the focused frame.
  const now = Date.now();
  if (previousKey?.tab === tab.id && previousKey.action === action &&
      now - previousKey.time < (origin === previousKey.origin ? 90 : 850)) return;
  previousKey = {tab: tab.id, time: now, action, origin};
  inFlight.add(lockKey);
  try {
    if (action === 'page') return await send(tab, 'page', 0, true);
    const {hold} = await chrome.storage.local.get({hold: false});
    const enabled = !hold;
    await chrome.storage.local.set({hold: enabled});
    try {
      await chrome.tabs.sendMessage(tab.id, {cmd: 'auto-status', enabled}, {frameId: 0});
    } catch {
      await chrome.action.setTitle({tabId: tab.id, title: '轻译 · 自动划词已' + (enabled ? '开启' : '关闭') + '，请在普通网页使用'});
    }
  } finally {
    inFlight.delete(lockKey);
  }
}
chrome.commands.onCommand.addListener(async (command,tab)=>{
  const cmd = command === 'translate-page' ? 'page' : command;
  if (cmd !== 'page' && cmd !== 'selection') return;
  if (!Number.isInteger(tab?.id)) {
    tab = (await chrome.tabs.query({active:true,lastFocusedWindow:true}))[0]
      || (await chrome.tabs.query({active:true,currentWindow:true}))[0];
  }
  const {webKeys}=await chrome.storage.local.get({webKeys:{}});
  // The browser can consume its original chord before the tab receives keydown.
  // Honor an override or a swapped assignment even along this route.
  const native=QYKeys.nativeKeys(await chrome.commands.getAll());
  const action=QYKeys.resolve(native,webKeys,native[cmd]);
  await runShortcut(tab,action,'native');
});

let creating;
async function openEngine() {
  if (!chrome.offscreen || !chrome.runtime.getContexts) return;
  if (creating) return creating;
  creating = (async () => {
    const contexts = await chrome.runtime.getContexts({contextTypes:['OFFSCREEN_DOCUMENT']});
    if (!contexts.length) {
      try {
        await chrome.offscreen.createDocument({
          url:'offscreen.html',reasons:['WORKERS'],
          justification:'通过独立的 Web Worker 运行离线翻译与英文单词发音模型，以免阻塞网页。'
        });
      } catch {}
    }
    for (let i = 0; i < 6; i++) {
      try {
        const pong = await chrome.runtime.sendMessage({cmd:'ping'});
        if (pong?.ok) return;
      } catch {}
      await sleep(60);
    }
  })();
  try { await creating; } finally { creating = null; }
}
function normalize(s) {
  const tag = (s || '').toLowerCase().split(/[-_]/)[0];
  return ({iw:'he',in:'id',fil:'tl',no:'nb'})[tag] || tag;
}
const scripts = [
  [/[ぁ-ヿｦ-ﾟ]/u,'ja'], [/[\u1100-\u11ff\u3131-\u318e가-힣]/u,'ko'],
  [/\p{Script=Thai}/u,'th'], [/\p{Script=Greek}/u,'el'], [/\p{Script=Hebrew}/u,'he'],
  [/\p{Script=Bengali}/u,'bn'], [/\p{Script=Tamil}/u,'ta'], [/\p{Script=Telugu}/u,'te'],
  [/\p{Script=Kannada}/u,'kn'], [/\p{Script=Malayalam}/u,'ml'], [/\p{Script=Gujarati}/u,'gu']
];
const common = [
  [/^(example|open|close|new|save|cancel|thanks|very|help|next|previous|buy|learn more|back|more|view|support|continue|share|add|delete|edit|copy|shop|pricing|products|services|documentation|sign out|email|menu|news|privacy policy|terms of use)$/i,'en'],
  [/^(hello|welcome|hello world|hi|home|read more|sign in|log in|sign up|download|search|settings|privacy|about us|thank you|contact us|how are you|good (morning|afternoon|evening|night))\b/i,'en'],
  [/^(bonjour|merci|bonsoir|bienvenue|salut|au revoir|comment allez)/i,'fr'],
  [/^(hola|gracias|buen[oa]s? |bienvenid|adiós|¿|¡)/i,'es'],
  [/^(hallo|danke|vielen dank|guten |willkommen|auf wiedersehen)/i,'de'],
  [/^(ciao|grazie|buongiorno|buonasera|benvenut)/i,'it'],
  [/^(olá|obrigad[oa]|muito obrigad|bom dia|boa (tarde|noite))/i,'pt'],
  [/^(xin chào|cảm ơn|chào )/i,'vi']
];
async function identify(text,hint,source) {
  if (source !== 'auto' && Object.hasOwn(QYLanguages,source)) return source;
  const lang = normalize(hint);
  for (const [pattern,code] of scripts) if (pattern.test(text)) return code;
  const han = text.match(/\p{Script=Han}/gu)?.length || 0;
  if (han && han * 2 >= (text.match(/\p{L}/gu)?.length || 0)) return lang === 'ja' ? 'ja' : 'zh';
  if (!/\p{L}/u.test(text)) return 'zh';
  const cyrillic = /\p{Script=Cyrillic}/u.test(text);
  const arabic = /\p{Script=Arabic}/u.test(text);
  const devanagari = /\p{Script=Devanagari}/u.test(text);
  if (cyrillic && /[іїєґ]/i.test(text)) return 'uk';
  const latin = /\p{Script=Latin}/u.test(text);
  const short = text.length < 32;
  if (latin && !cyrillic && !arabic) {
    for (const [pattern,code] of common) if (pattern.test(text.trim())) return code;
  }
  const candidates = cyrillic ? ['ru','uk','sr','be','bg'] : arabic ? ['ar','fa','ug','ur'] :
    devanagari ? ['hi','mr'] : null;
  const validHint = candidates ? candidates.includes(lang) :
    latin && Object.hasOwn(QYLanguages,lang) && !scripts.some(([,code])=>code===lang) &&
    !['ru','uk','be','bg','ar','fa','ug','ur','hi','mr'].includes(lang);
  let detected;
  try {
    const r = await chrome.i18n.detectLanguage(text.slice(0,1400));
    const lead = r.languages.find(a=>!['und','un'].includes(a.language));
    if (lead && lead.percentage >= 50 && (r.isReliable || !short || lead.percentage >= 85)) {
      detected = normalize(lead.language);
    }
  } catch {}
  if (candidates) {
    if (validHint && short) return lang;
    return candidates.includes(detected) ? detected : validHint ? lang : candidates[0];
  }
  if (validHint && (short || !detected)) return lang;
  // Script detection handles these languages above. A one-word Latin
  // selection can otherwise be reported as e.g. Korean or Cyrillic.
  if (latin && short && /^[a-zA-Z -]+$/.test(text.trim()) &&
      (!['en','it','de','fr','pt','es','vi'].includes(detected) || text.trim().length<=4)) return 'en';
  if (detected && detected !== 'zh' && (Object.hasOwn(QYLanguages,detected) || !short)) return detected;
  if (validHint) return lang;
  return latin ? 'en' : 'unknown';
}

// Preserve paragraph separators, keep each inference batch small, and map
// every translated piece back to the request that owns it.
function split(s) {
  const parts = [];
  for (let line of s.split(/(\r\n|\r|\n)/)) {
    while (line.length>1050) {
      const start = line.slice(0,1050);
      let n = 0;
      for (const match of start.matchAll(/[.!?。！？]\s*/gu)) n = match.index + match[0].length;
      if (n < 500) n = start.lastIndexOf(' ')+1;
      if (n < 500) n = 1050;
      if (/[\uD800-\uDBFF]/.test(line[n-1])) n--;
      parts.push(line.slice(0,n));
      line = line.slice(n);
    }
    parts.push(line);
  }
  return parts;
}
async function inferWithRetry(code, texts) {
  for (let attempt = 0; attempt < 2; attempt++) {
    try {
      const result = await chrome.runtime.sendMessage({cmd:'infer',code,texts});
      if (result) return result;
    } catch {}
    if (attempt === 0) await openEngine();
  }
  return null;
}
async function translate({texts,langs,source}) {
  if (!Array.isArray(texts) || texts.length > 20 || texts.some(s=>typeof s !== 'string') ||
      texts.join('').length>12000) return {error:'请将所选文字缩短至 12000 个字符以内。'};
  const {installed} = await chrome.storage.local.get({installed:[]});
  const available = new Set(QYBundled.concat(installed));
  const groups = new Map(), missing = new Set(), codes = [], rows = [];
  const hints = Array.isArray(langs) ? langs : [];
  const guesses = await Promise.all(texts.map((s,i)=>identify(s,hints[i],source)));
  for (const [i,text] of texts.entries()) {
    const code = guesses[i];
    codes.push(code);
    if (code==='zh') { rows.push([ {value:text} ]); continue; }
    if (!available.has(code)) { missing.add(code);rows.push([]);continue; }
    if (!groups.has(code)) groups.set(code,[]);
    const row = split(text).map(s => {
      const part = {raw:s.trim(),value:s};
      if (/\p{L}/u.test(part.raw)) {
        part.value = null;
        part.before = s.slice(0,s.indexOf(part.raw));
        part.after = s.slice(s.indexOf(part.raw)+part.raw.length);
        groups.get(code).push(part);
      }
      return part;
    });
    rows.push(row);
  }
  if (groups.size) await openEngine();
  for (const [code,group] of groups) {
    for (let i=0;i<group.length;) {
      let size = 0;
      const batch = [];
      while (i<group.length && batch.length<18 && size+group[i].raw.length<=2600) {
        size += group[i].raw.length;
        batch.push(group[i++]);
      }
      const result = await inferWithRetry(code, batch.map(p=>p.raw));
      if (!result?.values) throw Error(result?.error || '离线引擎暂时不可用。');
      batch.forEach((part,j)=>{
        if (result.values[j]) {
          const value=result.values[j].replace(/(\p{Script=Han})[ \t]*([,!?;:])[ \t]*/gu,
            (_,han,mark)=>han+({',':'，','!':'！','?':'？',';':'；',':':'：'})[mark]);
          part.value = part.before+value+part.after;
        }
      });
    }
  }
  return {values:rows.map(r=>r.length && r.every(p=>p.value!=null) ? r.map(p=>p.value).join('') : null),
          codes,missing:[...missing]};
}
// Chromium may keep background pages visible (for example in split view).
// Track only the last tab id with an open lookup in each window.
const lookupTabs=new Map();
chrome.tabs.onActivated?.addListener(({tabId,windowId})=>{
  const old=lookupTabs.get(windowId);
  if (old==null || old===tabId) return;
  lookupTabs.delete(windowId);
  chrome.tabs.sendMessage(old,{cmd:'selection-dismiss'}).catch(()=>{});
});
chrome.tabs.onRemoved?.addListener((id,{windowId})=>{
  if (lookupTabs.get(windowId)===id) lookupTabs.delete(windowId);
});
chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
  if (sender.id !== chrome.runtime.id) return;
  if (msg.cmd==='selection-open' && sender.tab) {
    lookupTabs.set(sender.tab.windowId,sender.tab.id);
    reply(true);
    return;
  }
  if (msg.cmd==='word-info' || msg.cmd==='word-audio') {
    QYLookup(msg).then(reply,()=>reply({error:'无法读取本地发音文件'}));
    return true;
  }
  if (msg.cmd==='keys') {
    chrome.commands.getAll().then(commands=>reply(QYKeys.nativeKeys(commands)),()=>reply(QYKeys.fallback));
    return true;
  }
  if (['web-key','page-key','selection-key'].includes(msg.cmd) && sender.tab) {
    // Keep supporting older tabs while the user refreshes after updating.
    const key=msg.cmd==='web-key'?msg.key:msg.cmd==='page-key'?'Alt+J':'Alt+S';
    Promise.all([chrome.commands.getAll(),chrome.storage.local.get({webKeys:{}})]).then(([commands,{webKeys}])=>{
      const action=QYKeys.resolve(QYKeys.nativeKeys(commands),webKeys,key,true);
      return runShortcut(sender.tab,action,'frame');
    }).then(()=>reply(true),()=>reply(false));
    return true;
  }
  if (msg.cmd==='manage') {
    chrome.tabs.create({url:chrome.runtime.getURL('options.html#packs')}).then(()=>reply(true),()=>reply(false));
    return true;
  }
  if (msg.cmd!=='translate') return;
  translate(msg).then(reply, err=>reply({error:/[\u4e00-\u9fff]/.test(err.message) ?
    err.message:'本地翻译暂时不可用，请刷新网页后重试。'}));
  return true;
});
