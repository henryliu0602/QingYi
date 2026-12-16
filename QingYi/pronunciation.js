(() => {
  'use strict';
  const css = [
    '.word-readings{margin:10px 0 0}.word-top{display:flex;align-items:baseline;gap:6px;flex-wrap:wrap}',
    '.headword{font:650 22px/1.2 system-ui,sans-serif;letter-spacing:-.35px;overflow-wrap:anywhere}',
    '.voice-status{margin-left:auto;font-size:12px;color:var(--teal)}',
    '.voice-pair{display:flex;gap:7px;flex-wrap:wrap;margin-top:10px}',
    '.accent{display:flex;align-items:center;flex:1 1 max-content;gap:5px;padding:4px 8px 4px 4px;border-radius:10px;',
    'cursor:pointer;min-width:0;background:var(--muted);border:1px solid transparent}',
    '.accent:has([aria-pressed=true]){border-color:var(--teal)}',
    '.speak{display:inline-flex;align-items:center;justify-content:center;gap:4px;flex:none;',
    'padding:5px 7px;font-size:13px;font-weight:650;min-height:32px;line-height:1.3}',
    '.accent:hover .speak,.speak[aria-pressed=true]{color:var(--bg);background:var(--teal)}',
    '.speak svg{width:17px;height:17px}.speak[aria-pressed=true] svg{display:none}',
    '.speak[aria-pressed=true]::after{content:"";background:currentColor;width:10px;height:10px;border-radius:2px;margin:0 3.5px}',
    '.ipa{font:16px/1.45 "Segoe UI","Lucida Sans Unicode","DejaVu Sans",sans-serif;overflow-wrap:anywhere}',
    '.ipa.unknown{font:12px/1.45 system-ui,sans-serif;color:var(--sub)}',
    '.word-readings:not([hidden])+.out{margin:10px 0 12px}',
    '.voice-status.issue{color:var(--sub);max-width:100%}'
  ].join('');

  function normalize(raw) {
    if (!raw || raw.length>88) return '';
    const word=raw.trim().replace(/[’‘]/g,"'").replace(/[‐‑]/g,'-')
      .replace(/^[\s“"‘'「【《（(\[]+|[\s”"’'」】》）)\]。！？?！!.,;:，；：]+$/gu,'');
    return word.length<=80 && /^[A-Za-z]+(?:[-'][A-Za-z]+)*$/.test(word)?word:'';
  }
  function speaker() {
    const ns='http://www.w3.org/2000/svg';
    const icon=document.createElementNS(ns,'svg');
    icon.setAttribute('aria-hidden','true');
    icon.setAttribute('viewBox','0 0 24 24');
    const p=document.createElementNS(ns,'path');
    p.setAttribute('d','M3 9h4l5-4v14l-5-4H3z M15.5 8.5a5 5 0 0 1 0 7 M18.5 5.5a9 9 0 0 1 0 13');
    for(const [key,value] of Object.entries({stroke:'currentColor',fill:'none',
      'stroke-linejoin':'round','stroke-linecap':'round','stroke-width':1.9})) p.setAttribute(key,value);
    icon.append(p);
    return icon;
  }

  function create(make,button,place) {
    const panel=make('section','word-readings');
    panel.hidden=true;
    panel.setAttribute('aria-label','英语单词与发音');
    const top=make('div','word-top'), title=make('span','headword'), status=make('span','voice-status');
    const pair=make('div','voice-pair');
    title.lang='en';
    status.setAttribute('role','status');
    top.append(title,status);
    panel.append(top,pair);
    let player=null;
    function hint(label='',issue=false) {
      status.textContent=label;
      status.classList.toggle('issue',issue);
      if (panel.isConnected) place();
    }
    function stop() {
      const old=player;
      player=null;
      if (!old) return;
      old.btn.setAttribute('aria-pressed','false');
      if (old.audio) old.audio.close().catch(()=>{});
      if (old.utterance && speechSynthesis.speaking) speechSynthesis.cancel();
      hint();
    }
    function clear() {
      stop();
      panel.hidden=true;
      pair.replaceChildren();
      title.textContent='';
      status.textContent='';
    }
    // If this entry lacks one regional reading, only an exact *local*
    // system voice may substitute. Never send a selection to a network TTS.
    function nativeVoice(job,word,accent,label) {
      const locale=accent==='gb'?'en-GB':'en-US';
      const synth=window.speechSynthesis;
      const voice=synth?.getVoices().find(v=>v.localService &&
        v.lang.replace('_','-').toLowerCase()===locale.toLowerCase());
      if (!voice || synth.speaking || synth.pending) return false;
      const u=job.utterance=new SpeechSynthesisUtterance(word);
      u.lang=locale;
      u.voice=voice;
      u.rate=.88;
      u.onend=()=>{if (player===job) {job.utterance=null;stop();}};
      u.onerror=()=>{if (player===job) {job.utterance=null;stop();hint('系统语音不可用',true);}};
      hint('系统'+label+'朗读中');
      synth.speak(u);
      return true;
    }
    async function play(btn,word,accent,label,known) {
      const same=player?.btn===btn;
      stop();
      if (same) return;
      const job=player={btn};
      btn.setAttribute('aria-pressed','true');
      try {
        if (!known) {
          if (!nativeVoice(job,word,accent,label)) {
            stop();
            hint('暂无该读音，可在系统中添加'+label+'语音',true);
          }
          return;
        }
        hint('正在准备'+label+'…');
        // Acquire audio on the user's click, before waiting for the model.
        const ctx=job.audio=new AudioContext();
        const resumed=ctx.resume().catch(()=>{});
        const result=await chrome.runtime.sendMessage({cmd:'word-audio',word,accent});
        if (player!==job) return;
        if (result?.cancelled) {stop();return;}
        if (!result?.pcm) throw Error('No audio');
        const bytes=Uint8Array.from(atob(result.pcm),c=>c.charCodeAt(0));
        const pcm=new Int16Array(bytes.buffer);
        const audio=ctx.createBuffer(1,pcm.length,24000);
        const samples=audio.getChannelData(0);
        for (let i=0;i<pcm.length;i++) samples[i]=pcm[i]/32768;
        const source=ctx.createBufferSource();
        source.buffer=audio;
        source.connect(ctx.destination);
        await Promise.race([resumed,new Promise(resolve=>setTimeout(resolve,1500))]);
        if (player!==job) return;
        if (ctx.state!=='running') throw Error('Audio suspended');
        source.onended=()=>{if (player===job) stop();};
        hint('正在播放'+label);
        source.start();
      } catch {
        if (player!==job) return;
        if (known && nativeVoice(job,word,accent,label)) return;
        stop();
        hint('发音暂不可用，请刷新网页重试',true);
      }
    }
    function render(word,ipa) {
      title.textContent=word;
      for(const [i,accent,label] of [[0,'gb','英音'],[1,'us','美音']]) {
        const line=make('div','accent');
        const trigger=()=>void play(btn,word,accent,label,!!ipa[i]);
        const btn=button(label,'speak',trigger,'播放'+label+' · '+word);
        btn.dataset.accent=accent;
        btn.setAttribute('aria-pressed','false');
        btn.append(speaker());
        const text=make('span','ipa',ipa[i]?'/'+ipa[i]+'/':'暂无音标');
        if (!ipa[i]) text.classList.add('unknown');
        line.addEventListener('click',event=>{
          if (!event.isTrusted || btn.contains(event.target)) return;
          const selected=line.getRootNode().getSelection?.();
          if (selected && !selected.isCollapsed && line.contains(selected.anchorNode)) return;
          trigger();
        });
        line.append(btn,text);
        pair.append(line);
      }
      panel.hidden=false;
      place();
    }
    return {panel,clear,render};
  }
  globalThis.QYPronunciation=Object.freeze({css,normalize,create});
})();
