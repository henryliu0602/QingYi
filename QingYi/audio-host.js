// The translation worker and speech worker have independent lifetimes.
(() => {
  let worker, idle, seq=0;
  const requests=new Map();
  const cache=new Map();
  function shutdown() {
    clearTimeout(idle);
    worker?.terminate();
    worker=null;
    for (const {reply,timer} of requests.values()) {
      clearTimeout(timer);
      reply({error:'本地发音引擎暂不可用'});
    }
    requests.clear();
    cache.clear();
  }
  function create() {
    worker=new Worker('voice.mjs',{type:'module'});
    worker.onerror=shutdown;
    worker.onmessageerror=shutdown;
    worker.onmessage=({data})=>{
      const job=requests.get(data.id);
      if (!job) return;
      requests.delete(data.id);
      clearTimeout(job.timer);
      if (data.pcm) {
        if (cache.size>=16) cache.delete(cache.keys().next().value);
        cache.set(job.key,data.pcm);
      }
      job.reply(data);
      if (!requests.size) idle=setTimeout(shutdown,60000);
    };
  }
  chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
    if (msg.cmd!=='synthesize' || sender.id!==chrome.runtime.id || sender.tab) return;
    const {phones,accent}=msg;
    if (typeof phones!=='string'|| !phones || phones.length>170 || !['gb','us'].includes(accent)) return;
    const key=accent+'|'+phones;
    if (cache.has(key)) {reply({pcm:cache.get(key)});return;}
    clearTimeout(idle);
    if (!worker) create();
    const id=++seq;
    requests.set(id,{key,reply,timer:setTimeout(shutdown,22000)});
    worker.postMessage({id,phones,accent});
    return true;
  });
})();
