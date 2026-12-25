'use strict';
// No browser process, user profile, clipboard or network. Simulate page + worker + popup.
const fs = require('node:fs'), vm = require('node:vm'), path = require('node:path');
const assert = require('node:assert/strict');
const src=process.argv[2]?path.resolve(process.argv[2]):path.resolve(__dirname,'../desktop-stage/runtime/src');
const read=f=>fs.readFileSync(path.join(src,f),'utf8');
const manifest=JSON.parse(read('manifest.json'));
assert.equal(manifest.version,'1.4.0');
assert.equal(manifest.content_scripts[0].run_at,'document_end');
assert.deepEqual(manifest.permissions,['storage','contextMenus','offscreen']);
const run=(ctx,file)=>vm.runInContext(read(file),ctx,{filename:file});
const tick=()=>new Promise(resolve=>setImmediate(resolve));
class Element {
  constructor() {
    this.offsetHeight=176;this.offsetWidth=390;this.events={}; this.style={}; this.children=[]; this.options=[]; this.dataset={};
    this.classList={toggle(){},add(){},remove(){}};
  }
  addEventListener(name,fn){this.events[name]=fn;}
  append(...items){this.children.push(...items);}
  replaceChildren(...items){this.children=items;}
  add(option){this.options.push(option);}
  remove(){this.removed=true;}
  toggleAttribute(){}
  setAttribute(key,value){this[key]=value;}
  focus(){}
  matches(){return false;}
  contains(){return false;}
  closest(){return null;}
  attachShadow(){return shadow;}
}
const shadow=new Element();
const ui={};
for (const [_,id] of read('popup.html').matchAll(/\bid="(\w+)"/g)) ui[id]=Object.assign(new Element(),{id});
ui.keyPanel.hidden=true;
const commands=[{name:'translate-page',shortcut:'Alt+J'},{name:'selection',shortcut:'Alt+S'}];
const state={};
const ignore={addListener(){}};
let command, workerMessage, pageMessage, translations=0;
const listeners=[];
const sender={id:'test',tab:{id:4},frameId:2};
const sent=[];
const chrome={
  commands:{getAll:async()=>commands,onCommand:{addListener:f=>command=f}},
  action:{setBadgeText:async()=>{},setTitle:async()=>{}},
  runtime:{id:sender.id,getManifest:()=>manifest,onInstalled:ignore,onMessage:{addListener:f=>workerMessage=f}},
  contextMenus:{onClicked:ignore},
  tabs:{query:async()=>[sender.tab],sendMessage:async(id,msg,target)=>{sent.push({id,msg,target});return {phase:'idle'};}},
  storage:{
    local:{get:async defaults=>({...defaults,...state}),set:async data=>{
      Object.assign(state,data);
      for(const notify of listeners)notify(Object.fromEntries(Object.keys(data).map(k=>[k,{newValue:data[k]}])),'local');
    }},
    onChanged:{addListener:f=>listeners.push(f)}
  }
};
const worker=vm.createContext({chrome,importScripts:(...scripts)=>scripts.forEach(f=>run(worker,f))});
run(worker,'background.js');
const Option=class {constructor(text,value){Object.assign(this,{text,value});}};
const popup=vm.createContext({chrome,document:{getElementById:id=>ui[id]},window:{},Option,clearTimeout,setTimeout});
for (const [_,file] of read('popup.html').matchAll(/<script src="([^"]+)"/g)) run(popup,file);
const rect={top:10,bottom:30,left:100,right:210,width:110,height:20,x:100,y:10};
const range={startContainer:{nodeType:1,closest:()=>null},cloneRange(){return this;},
  getClientRects:()=>[rect],getBoundingClientRect:()=>rect};
const pageChrome={...chrome,runtime:{...chrome.runtime,onMessage:{addListener:f=>pageMessage=f},
  sendMessage:async msg=>{
    if(msg.cmd==='translate'){translations++;return {codes:['en'],values:['你好，世界！']};}
    return new Promise(resolve=>workerMessage(msg,sender,resolve));
  }}};
const window=new Element();window.top=window;
const page=vm.createContext({
  chrome:pageChrome,window,Option,innerHeight:700,innerWidth:900,performance,clearTimeout,setTimeout,
  document:{addEventListener(){},hasFocus:()=>true,activeElement:new Element(),createElement:()=>new Element(),documentElement:new Element()},
  getSelection:()=>({rangeCount:1,getRangeAt:()=>range,toString:()=>'Hello world!'}),
  CSSStyleSheet:class {replaceSync(){}}, QYPage:{status:()=>({phase:'idle'})}
});
for(const file of manifest.content_scripts[0].js) if(file!=='page.js') run(page,file);
const event=(code,mods={})=>({isTrusted:true,key:code,code,preventDefault(){this.cancelled=true;},stopPropagation(){},...mods});
const click=id=>ui[id].events.click();
function record(id,e){click(id);ui[id].events.keydown(e);}
(async()=>{
  await tick();
  assert.equal(ui.pageKey.textContent,'Alt+J');
  assert.equal(ui.selectionKey.textContent,'Alt+S');
  sent.length=0;
  click('editKeys');
  record('recordPage',event('KeyK',{altKey:true,shiftKey:true}));
  record('recordSelection',event('KeyK',{altKey:true,shiftKey:true}));
  await click('saveKeys');
  assert.match(ui.keyHelp.textContent,/相同/);
  assert.equal(state.webKeys,undefined);
  record('recordSelection',event('KeyB',{ctrlKey:true,shiftKey:true}));
  await click('saveKeys');
  assert.equal(state.webKeys.page,'Alt+Shift+K');
  assert.equal(state.webKeys.selection,'Ctrl+Shift+B');
  await command('translate-page',sender.tab);
  window.events.keydown(event('KeyS',{altKey:true}));
  window.events.keydown(event('KeyK',{altKey:true,shiftKey:true,repeat:true}));
  window.events.keydown(event('KeyK',{altKey:true,shiftKey:true,isComposing:true}));
  window.events.keydown(event('KeyK',{altKey:true,shiftKey:true,isTrusted:false}));
  await tick();
  assert.equal(sent.length,0);
  const trigger=event('KeyK',{altKey:true,shiftKey:true});
  window.events.keydown(trigger);
  window.events.keydown(event('KeyB',{ctrlKey:true,shiftKey:true}));
  await tick();
  assert.ok(trigger.cancelled);
  assert.deepEqual(sent.map(s=>[s.msg.cmd,s.target.frameId]),[['page',0],['auto-status',0]]);
  assert.equal(state.hold,true);assert.equal(ui.hold.checked,true);
  assert.equal(translations,0);
  window.events.keydown(event('KeyB',{ctrlKey:true,shiftKey:true}));
  await tick();assert.equal(state.hold,true);
  const mouse=(detail,x)=>({isTrusted:true,button:0,detail,clientX:x,clientY:18,target:new Element()});
  const drag=()=>{window.events.mousedown(mouse(1,102));window.events.mouseup(mouse(1,179));};
  drag();await tick();
  assert.equal(translations,1);
  assert.equal(shadow.children[0].children[0].className,'mark');
  window.events.keydown(event('Escape'));
  assert.ok(shadow.children[0].removed);
  window.events.mousedown(mouse(2,110));window.events.mouseup(mouse(2,110));
  await tick();assert.equal(translations,2);
  ui.hold.checked=false;await ui.hold.events.change({target:ui.hold});
  assert.equal(state.hold,false);
  drag();await tick();assert.equal(translations,2);
  assert.ok(shadow.children.filter(x=>x.className==='box card').every(x=>x.removed));
  click('editKeys');
  record('recordPage',event('KeyS',{altKey:true}));
  record('recordSelection',event('Backspace'));
  await click('saveKeys');
  await command('selection',sender.tab);
  assert.equal(sent.at(-1).msg.cmd,'page');
  click('editKeys'); click('defaultKeys'); await click('saveKeys');
  assert.equal(ui.pageKey.textContent,'Alt+J');
  await new Promise(resolve=>setTimeout(resolve,400));
  await command('selection',sender.tab);
  assert.equal(sent.at(-1).msg.cmd,'auto-status');assert.equal(state.hold,true);
  // Test fallback when native shortcut binding is empty (conflict in browser)
  const nativeEmpty = [{name:'translate-page',shortcut:''},{name:'selection',shortcut:''}];
  const prevGetAll = chrome.commands.getAll;
  chrome.commands.getAll = async () => nativeEmpty;
  state.webKeys = {};
  const beforeFallback = sent.length;
  await new Promise(resolve => workerMessage({cmd:'web-key',key:'Alt+J'}, sender, resolve));
  assert.equal(sent.length, beforeFallback + 1);
  assert.equal(sent.at(-1).msg.cmd, 'page');
  // Explicit disable via empty string override must stay disabled
  state.webKeys = {page:''};
  await new Promise(resolve => workerMessage({cmd:'web-key',key:'Alt+J'}, sender, resolve));
  assert.equal(sent.length, beforeFallback + 1);
  // Cross-origin deduplication (native + frame within 850ms)
  chrome.commands.getAll = prevGetAll;
  state.webKeys = {};
  await new Promise(resolve => setTimeout(resolve, 900));
  const beforeDedup = sent.length;
  await command('translate-page', sender.tab);
  await new Promise(resolve => setTimeout(resolve, 500));
  await new Promise(resolve => workerMessage({cmd:'web-key',key:'Alt+J'}, sender, resolve));
  assert.equal(sent.length, beforeDedup + 1);
  // Offscreen ping probe
  let offscreenListener;
  const offCtx = vm.createContext({
    chrome:{runtime:{id:'test',onMessage:{addListener:f=>offscreenListener=f}}},
    Worker:class{}, clearTimeout, setTimeout
  });
  run(offCtx, 'offscreen.js');
  let pingReply;
  offscreenListener({cmd:'ping'}, {id:'test'}, r => pingReply = r);
  assert.equal(pingReply?.ok, true);
  console.log('PASS popup recording, conflict, save, old-key suppression, live remap, frame routing, deduplication, auto toggle, immediate drag, double-click, selection overlay, Escape, disable, reset, run_at=document_end, fallback Alt+J, explicit disable, 850ms dedup and offscreen ping');
})().catch(e=>{console.error(e);process.exitCode=1;});
