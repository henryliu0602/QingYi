'use strict';
let worker, nextId = 0, idleTimer;
const pending = new Map();

function dispose(reason) {
  worker?.terminate();
  worker = null;
  for (const job of pending.values()) {
    clearTimeout(job.timer);
    job.reply({error:reason});
  }
  pending.clear();
}
function startWorker() {
  worker = new Worker('engine.js');
  worker.onmessage = ({data}) => {
    const job = pending.get(data.id);
    if (!job) return;
    clearTimeout(job.timer);
    pending.delete(data.id);
    job.reply(data);
    if (data.error) dispose(data.error);
    if (!pending.size) idleTimer = setTimeout(()=>dispose(), 90000);
  };
  worker.onerror = () => dispose('翻译线程启动失败。请重新加载扩展。');
}
chrome.runtime.onMessage.addListener((msg, sender, reply) => {
  if (msg.cmd === 'ping' && sender.id === chrome.runtime.id && !sender.tab) {
    reply({ok: true});
    return;
  }
  if (msg.cmd !== 'infer' || sender.id !== chrome.runtime.id || sender.tab) return;
  clearTimeout(idleTimer);
  if (!worker) startWorker();
  const id = ++nextId;
  const timer = setTimeout(()=>dispose('翻译超时，请缩短文字并重试。'), 85000);
  pending.set(id,{reply,timer});
  worker.postMessage({id,code:msg.code,texts:msg.texts});
  return true;
});
