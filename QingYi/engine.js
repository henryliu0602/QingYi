'use strict';
importScripts('languages.js', 'packs.js', 'vendor/bergamot-translator.js');
const registry = fetch('catalog.json').then(r => r.json());
let runtime, service, target, pivot, pivotLang;
async function init() {
  const wasmBinary = await (await fetch('vendor/bergamot.wasm')).arrayBuffer();
  runtime = await new Promise((resolve, reject) => {
    const m = loadBergamot({
      wasmBinary, INITIAL_MEMORY:41943040, print(){}, printErr(){},
      onAbort(){reject(Error('引擎初始化失败'));},
      onRuntimeInitialized(){queueMicrotask(() => resolve(m));}
    });
  });
  service = new runtime.BlockingService({cacheSize:0});
}

async function model(code) {
  const catalog = await registry;
  if (!Object.hasOwn(catalog, code)) throw Error('没有此语言包');
  const specs = catalog[code].files;
  const packaged = QYBundled.includes(code);
  const downloaded = packaged ? null : await QYPacks.store(code, 'get');
  const memory = {};
  const vocab = new runtime.AlignedMemoryList();
  try {
    for (const [key,file] of Object.entries(specs)) {
      const bytes = packaged ? await (await fetch('models/'+code+'/'+key)).arrayBuffer() : downloaded?.[key];
      await QYPacks.check(bytes, file);
      const data = memory[key] = new runtime.AlignedMemory(bytes.byteLength, key === 'model' ? 256 : 64);
      data.getByteArrayView().set(new Uint8Array(bytes));
    }
    for (const data of memory.vocab ? [memory.vocab] : [memory.srcvocab,memory.trgvocab]) {
      vocab.push_back(data);
    }
    const settings = [
      'beam-size: 1','normalize: 1.0','word-penalty: 0','max-length-break: 128',
      'mini-batch-words: 1024','workspace: 128','max-length-factor: 2.0',
      'skip-cost: true','cpu-threads: 0','quiet: true','quiet-translation: true',
      'gemm-precision: int8shiftAlphaAll','alignment: soft'
    ].join('\n')+'\n';
    return new runtime.TranslationModel(code,code==='en'?'zh-Hans':'en',settings,
      memory.model,memory.lex,vocab,null);
  } finally {
    vocab.delete();
    Object.values(memory).forEach(m=>m.delete());
  }
}

// Only the English-to-Chinese decoder and one source language are resident.
async function run(code, texts) {
  if (!runtime) await init();
  if (!target) target = await model('en');
  if (code !== 'en' && pivotLang !== code) {
    pivot?.delete();
    pivot = pivotLang = null;
    pivot = await model(code);
    pivotLang = code;
  }
  const messages = new runtime.VectorString(), opts = new runtime.VectorResponseOptions();
  let result;
  try {
    for (const text of texts) {
      messages.push_back(text);
      opts.push_back({qualityScores:false,alignment:true,html:false});
    }
    result = code === 'en' ? service.translate(target,messages,opts) :
      service.translateViaPivoting(pivot,target,messages,opts);
    return texts.map((_,i) => {
      const reply = result.get(i);
      try {return reply.getTranslatedText().trim() || null;}
      finally {reply.delete?.();}
    });
  } finally {
    result?.delete();
    messages.delete();
    opts.delete();
  }
}

let chain = Promise.resolve();
self.onmessage = ({data:{code,texts,id}}) => {
  chain = chain.then(async () => {
    try {self.postMessage({id,values:await run(code,texts)});}
    catch (err) {
      self.postMessage({id,error:'无法加载或运行离线模型，请检查语言包后重试。'});
    }
  });
};
