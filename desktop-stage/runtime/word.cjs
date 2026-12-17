// Adapt the packaged browser dictionary and speech worker for the desktop app.
// The translator keeps its own globals (including self, fetch and importScripts).
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const {fileURLToPath} = require('node:url');
const {Worker, parentPort, workerData} = require('node:worker_threads');
const root = path.join(__dirname, 'src');

function dictionary() {
  const context = vm.createContext({
    fetch: async name => {
      if (!/^words\/[a-z]\.json$/.test(name)) throw Error('Invalid dictionary');
      const data = await fs.promises.readFile(path.join(root, name), 'utf8');
      return {ok:true, json:async () => JSON.parse(data)};
    },
    chrome:{runtime:{getURL:name => name, sendMessage:msg => msg}},
    openEngine:async () => {}
  });
  for (const name of ['words/forms.js', 'lookup.js']) {
    vm.runInContext(fs.readFileSync(path.join(root, name), 'utf8'), context, {filename:name});
  }
  return context.QYLookup;
}

// Load the original voice.mjs only for a pronunciation request. Its ORT heap
// and resource handler are private to this worker and released after inactivity.
async function voiceHost() {
  globalThis.self = globalThis;
  globalThis.postMessage = msg => parentPort.postMessage(msg);
  globalThis.fetch = async url => {
    if (!(url instanceof URL) || url.protocol !== 'file:' || url.host)
      throw Error('Only packaged speech assets can be loaded');
    const file = fileURLToPath(url);
    if (path.dirname(file) !== path.join(root, 'voice') ||
        !['model.onnx', 'tokenizer.json', 'bm_lewis.bin', 'af_heart.bin'].includes(path.basename(file)))
      throw Error('Invalid speech asset');
    const bytes = await fs.promises.readFile(file);
    return {ok:true, arrayBuffer:async () => bytes.byteOffset === 0 && bytes.length === bytes.buffer.byteLength
      ? bytes.buffer : bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength)};
  };
  await import('./src/voice.mjs');
  parentPort.on('message', data => self.onmessage({data}));
}

function wav(pcm) {
  const bytes = Buffer.from(pcm, 'base64');
  if (!bytes.length || bytes.length % 2) throw Error('Invalid PCM data');
  const header = Buffer.alloc(44);
  header.write('RIFF', 0);
  header.writeUInt32LE(36 + bytes.length, 4);
  header.write('WAVEfmt ', 8);
  header.writeUInt32LE(16, 16);
  header.writeUInt16LE(1, 20); // PCM
  header.writeUInt16LE(1, 22); // mono
  header.writeUInt32LE(24000, 24);
  header.writeUInt32LE(48000, 28);
  header.writeUInt16LE(2, 32);
  header.writeUInt16LE(16, 34);
  header.write('data', 36);
  header.writeUInt32LE(bytes.length, 40);
  return Buffer.concat([header, bytes]).toString('base64');
}

let lookup, worker, idle, pending, serial = 0;
let queue = Promise.resolve();
const cache = new Map();
function shutdown() {
  clearTimeout(idle);
  if (worker) worker.terminate();
  worker = null;
  pending?.reject(Error('Speech worker unavailable'));
  pending = null;
  cache.clear();
}
function createWorker() {
  const w = new Worker(__filename, {workerData:'voice'});
  const onStop = () => { if (w === worker) shutdown(); };
  w.on('exit', onStop);
  w.on('error', onStop);
  w.on('messageerror', onStop);
  w.on('message', msg => {
    if (worker !== w || msg.id !== pending?.id) return;
    if (!msg.pcm) return shutdown();
    clearTimeout(idle);
    pending.resolve(msg.pcm);
    pending = null;
    w.unref();
    idle = setTimeout(shutdown, 60000).unref();
  });
  return w;
}

async function pronounce({phones, accent}) {
  const key = accent + '|' + phones;
  if (cache.has(key)) return cache.get(key);
  clearTimeout(idle);
  worker ||= createWorker();
  worker.ref();
  const pcm = await new Promise((resolve, reject) => {
    const id = ++serial;
    pending = {id, resolve, reject};
    idle = setTimeout(shutdown, 30000);
    worker.postMessage({id, phones, accent});
  });
  const data = wav(pcm);
  if (cache.size >= 16) cache.delete(cache.keys().next().value);
  cache.set(key, data);
  return data;
}

async function word(text, accent) {
  if (typeof text !== 'string' || text.length > 80 || !/^[A-Za-z]+(?:[-'][A-Za-z]+)*$/.test(text)) return null;
  if (accent && accent !== 'uk' && accent !== 'us') return null;
  lookup ||= dictionary();
  const info = await lookup({cmd:'word-info', word:text, source:'en'});
  const [uk, us] = info?.ipa || [];
  if (!uk && !us) return null;
  const result = {word:text, uk:uk || '', us:us || ''};
  if (accent && result[accent]) {
    const data = await lookup({cmd:'word-audio', word:text, accent:accent === 'uk' ? 'gb' : 'us'});
    if (data?.phones) {
      // voice.mjs replaces queued clicks. Serialize callers so each gets its own WAV.
      const job = queue.then(() => pronounce(data));
      queue = job.catch(() => {});
      result.wav = await job;
    }
  }
  return result;
}

if (parentPort && workerData === 'voice') voiceHost();
module.exports = {word};
