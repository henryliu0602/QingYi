'use strict';
// Project browser integration smoke test. Use the locally installed Playwright runtime,
// a fresh test profile and a single synthetic origin, never an existing user profile.
const path=require('node:path'), fs=require('node:fs'),assert=require('node:assert/strict');
const {chromium}=require(process.env.QY_PLAYWRIGHT || 'playwright');
const out=path.resolve(__dirname,'../output/playwright-140');
fs.mkdirSync(out,{recursive:true});
const ext=path.resolve(__dirname,'../desktop-stage/runtime/src');
const binary=path.join(process.env['ProgramFiles(x86)'],'Microsoft/Edge/Application/msedge.exe');
(async()=>{
 const browser=await chromium.launchPersistentContext('',{
   executablePath:binary, headless:true, viewport:{width:980,height:695},
   args:['--load-extension='+ext,'--disable-extensions-except='+ext,'--disable-background-networking',
    '--disable-sync','--no-first-run','--disable-default-apps','--disable-component-update','--no-default-browser-check'],
   ignoreDefaultArgs:['--disable-extensions']});
 try{
  browser.setDefaultTimeout(14000);
  const worker=browser.serviceWorkers()[0]||await browser.waitForEvent('serviceworker',{timeout:10000});
  const url=new URL('popup.html',worker.url()).href;
  const web=await browser.newPage();
  await web.route('https://qy-test.invalid/**',route=>route.fulfill({contentType:'text/html; charset=utf-8',
      body:'<!doctype html><html lang="en"><style>body{margin:80px;font:26px/1.8 Segoe UI;color:#143840}p{margin:24px}body{background:#fafdfc}</style><p>Where is the nearest train station?</p><p>Please show me the map.</p><p>water</p></html>'}));
  await web.goto('https://qy-test.invalid/');
  await browser.setOffline(true);
  const popup=await browser.newPage();
  await web.bringToFront();
  await popup.goto(url);
  popup.on('pageerror',err=>console.log('popup',err.message));
  const button=id=>popup.locator('#'+id);
  await popup.waitForFunction(()=>!document.querySelector('#page').disabled);
  console.log('PASS extension menu reaches the active document');
  assert.equal(await button('hold').isChecked(),false);
  await web.bringToFront();
  await web.keyboard.press('Alt+s');
  await popup.waitForFunction(()=>document.querySelector('#hold').checked);
  await web.waitForTimeout(1550);
  assert.equal(await button('hold').isChecked(),true);
  const ui=web.locator('[data-qy-ui]');
  await ui.waitFor({state:'detached'});
  // A fast drag should translate automatically, without waiting or pressing a key.
  const drag=async(x,y,end,downY=y)=>{
    await web.evaluate(()=>getSelection().removeAllRanges());
    await web.mouse.move(x,y);await web.mouse.down();
    await web.mouse.move(end,downY,{steps:5});await web.mouse.up();
  };
  const chinese='过去 24 小时美股与纳斯达克走势，单列 SpaceX、FDA 审批及 NBI/XBI 动态。';
  await web.evaluate(t=>{const p=document.querySelector('p');p.textContent=t;p.lang='zh';},chinese);
  await drag(104,101,655);
  await web.waitForTimeout(400);
  assert.equal(await ui.count(),0);
  await web.evaluate(()=>{const p=document.querySelector('p');p.textContent='Where is the nearest train station?';p.lang='en';});
  assert.equal(await button('holdAction').innerText(),'关闭划词');
  await button('holdAction').click();
  await popup.waitForFunction(()=>!document.querySelector('#hold').checked);
  await button('holdAction').click();
  await popup.waitForFunction(()=>document.querySelector('#hold').checked);
  await web.bringToFront();
  console.log('PASS Chinese + English names ignored and explicit off/on');
  await drag(104,101,532);
  await ui.waitFor();
  await web.waitForTimeout(1250);
  await web.screenshot({path:path.join(out,'auto-sentence.png')});
  await web.mouse.click(311,258);
  await popup.waitForFunction(()=>!document.querySelector('#hold').checked);
  await ui.waitFor({state:'detached'});
  await drag(104,101,532);
  await web.waitForTimeout(360);
  assert.equal(await ui.count(),0);
  await button('holdAction').click();
  await popup.waitForFunction(()=>document.querySelector('#hold').checked);
  await popup.screenshot({path:path.join(out,'browser-toggle.png'),clip:{x:0,y:0,width:366,height:480}});
  await web.bringToFront();
  await drag(104,101,532);
  await ui.waitFor();
  console.log('PASS actual mouse click on card disables future lookups');
  await web.evaluate(()=>history.pushState({},'', '/new-document'));
  await ui.waitFor({state:'detached'});
  await drag(104,101,532);
  await ui.waitFor();
  await web.evaluate(()=>new Promise(resolve=>{addEventListener('hashchange',()=>resolve(),{once:true});location.hash='chapter-2';}));
  await ui.waitFor({state:'detached'});
  await drag(104,101,532);
  await ui.waitFor();
  await popup.bringToFront();
  await ui.waitFor({state:'detached'});
  await web.bringToFront();
  console.log('PASS SPA navigation, fragment and tab change dismiss selection');
  await drag(104,101,532);
  await ui.waitFor();
  await web.keyboard.press('Escape');
  await ui.waitFor({state:'detached'});
  await web.locator('p').nth(2).dblclick({position:{x:30,y:22}});
  await ui.waitFor();
  await web.waitForTimeout(900);
  await web.screenshot({path:path.join(out,'word-on-page.png')});
  await web.keyboard.press('Alt+s');
  await popup.waitForFunction(()=>!document.querySelector('#hold').checked);
  await ui.waitFor({state:'detached'});
  await drag(104,101,532);
  await web.waitForTimeout(400);
  assert.equal(await ui.count(),0);
  console.log('PASS Alt+S without selection, auto drag and double-click, second press disables and dismisses');
  await popup.bringToFront();
  await button('editKeys').click();
  await button('recordPage').click();await popup.keyboard.press('Alt+Shift+K');
  await button('recordSelection').click();await popup.keyboard.press('Alt+Shift+U');
  await popup.screenshot({path:path.join(out,'web-keys.png'),clip:{x:0,y:0,width:366,height:695}});
  await button('saveKeys').click();await button('keyPanel').waitFor({state:'hidden'});
  await popup.reload();
  await popup.waitForFunction(()=>document.querySelector('#pageKey').textContent.includes('K'));
  console.log('PASS saved and reloaded',await button('pageKey').textContent(),await button('selectionKey').textContent());
  await web.bringToFront();
  await web.keyboard.press('Alt+j');
  await web.waitForTimeout(600);
  assert.match(await web.locator('p').first().innerText(),/train station/);
  await web.keyboard.press('Alt+Shift+K');
  await web.locator('p').first().filter({hasText:'火车站'}).waitFor();
  await web.evaluate(()=>{const p=document.createElement('p');p.textContent='Thank you for your help.';document.body.appendChild(p);});
  await web.locator('p').last().filter({hasText:/谢/}).waitFor();
  console.log('PASS custom page shortcut, delayed content, old shortcut suppressed');
  await web.keyboard.press('Alt+Shift+K');
  await web.locator('p').first().filter({hasText:'train station'}).waitFor();
  assert.match(await web.locator('p').last().innerText(),/Thank you/);
  console.log('PASS restore');
  await web.mouse.click(8,8);
  await web.keyboard.press('Alt+Shift+U');
  await popup.waitForFunction(()=>document.querySelector('#hold').checked);
  await ui.waitFor({state:'detached'});
  await web.locator('p').nth(2).dblclick({position:{x:30,y:22}});
  await ui.waitFor();
  await web.keyboard.press('Escape');
  await ui.waitFor({state:'detached'});
  console.log('PASS custom selection key toggles automatic mode');
  await web.bringToFront();
  await popup.reload();
  await popup.waitForFunction(()=>!document.querySelector('#page').disabled);
  await web.evaluate(t=>{const c=document.createElement('p');c.id='cn';c.textContent=t;document.body.append(c)},chinese);
  await button('page').click();
  await web.locator('p').first().filter({hasText:'火车站'}).waitFor();
  await popup.waitForFunction(()=>document.querySelector('#pageLabel').textContent==='关闭整页翻译');
  assert.equal(await web.locator('#cn').textContent(),chinese);
  await button('page').click();
  await web.locator('p').first().filter({hasText:'train station'}).waitFor();
  assert.equal(await web.locator('#cn').textContent(),chinese);
  console.log('PASS menu full-page translation and restore');
  await web.bringToFront();
  await web.setViewportSize({width:720,height:410});
  await web.evaluate(()=>{
    document.body.style.cssText='margin:20px; font:22px/40px Segoe UI;';
    document.body.innerHTML='<article style="height:352px;display:flex;flex-direction:column;justify-content:space-between"><div>Where is the nearest train station?</div><div>Please show me the map.</div><div>How much is a ticket?</div></article>';
  });
  await drag(21,43,677,350);
  await ui.waitFor();
  await web.waitForTimeout(1600);
  await web.screenshot({path:path.join(out,'auto-overlay.png')});
  // Hit-test the live surface, including the separate return button.
  const controls=()=>web.evaluate(()=>{
    const blocks=[];
    for(let y=1;y<innerHeight;y+=3){
      let x1=0,x2=0;
      for(let x=1;x<innerWidth;x+=4){
        if(document.elementFromPoint(x,y)?.hasAttribute('data-qy-ui')){
          if(!x1)x1=x;x2=x;
        }
      }
      if(x2){
        let b=blocks.at(-1);if(!b||b.bottom<y-4){b={y,x1,x2};blocks.push(b);}
        b.bottom=y;
      }
    }
    return blocks;
  });
  const regions=await controls();
  console.log('Overlay hit regions',regions);
  const toggle=regions.find(r=>r.bottom-r.y<55&&r.x2-r.x1>40);
  const rect=regions[0];
  const clickSwap=()=>toggle?web.mouse.click((toggle.x1+toggle.x2)/2,(toggle.y+toggle.bottom)/2):
    web.mouse.click(rect.x2-40,rect.bottom-25);
  await clickSwap();
  await web.waitForTimeout(250);
  const remaining=await controls();
  assert.equal(remaining.length,1);
  assert.ok(remaining[0].bottom-remaining[0].y<50);
  await web.screenshot({path:path.join(out,'auto-original.png')});
  await clickSwap();
  await web.waitForTimeout(250);
  assert.equal((await controls()).length,regions.length);
  console.log('PASS mouse reveal original and translation in place');
 }finally{await browser.close();}
})().catch(err=>{console.error(err);process.exitCode=1;});
