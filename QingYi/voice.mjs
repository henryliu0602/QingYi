// Only local resources. This isolated worker is created on a pronunciation
// click, never for page translation. Disposing the worker releases ORT's heap.
import * as ort from './voice/ort.wasm.bundle.min.mjs';

ort.env.wasm.numThreads = 1;
ort.env.wasm.proxy = false;
const folder = new URL('voice/', import.meta.url);
ort.env.wasm.wasmPaths = folder.href;
const voices = {gb:'bm_lewis.bin', us:'af_heart.bin'};
// Apply the speed during synthesis so each voice keeps its original pitch.
const speeds = {gb:1.0, us:0.9};
let ready;
async function data(name) {
  const r = await fetch(new URL(name, folder));
  if (!r.ok) throw Error('Missing local speech resource');
  return r.arrayBuffer();
}

async function init() {
  const [model, tokens, gb, us] = await Promise.all(
    ['model.onnx', 'tokenizer.json', voices.gb, voices.us].map(data));
  const session = await ort.InferenceSession.create(model, {
    executionProviders:['wasm'], graphOptimizationLevel:'all'
  });
  return {session, vocab:JSON.parse(new TextDecoder().decode(tokens)).model.vocab,
    gb:new Float32Array(gb), us:new Float32Array(us)};
}

function encode(samples) {
  let peak=0;
  for (const x of samples) peak=Math.max(peak,Math.abs(x));
  if (!(peak>0.0001) || !Number.isFinite(peak)) throw Error('Invalid waveform');
  const threshold = peak*0.001;
  let i=0, end=samples.length;
  while (i<end && Math.abs(samples[i])<threshold) i++;
  while (end>i && Math.abs(samples[end-1])<threshold) end--;
  i=Math.max(0,i-1200);
  end=Math.min(samples.length,end+2400);
  const pcm=new Int16Array(end-i);
  const scale=0.86*32767/peak;
  for (let j=0; j<pcm.length; j++) pcm[j]=Math.round(samples[i+j]*scale);
  // Extension runtime messages use JSON. Send bounded chunks of PCM16.
  const bytes=new Uint8Array(pcm.buffer);
  let s='';
  for (let k=0;k<bytes.length;k+=8192) s+=String.fromCharCode(...bytes.subarray(k,k+8192));
  return btoa(s);
}
async function generate(phones, accent) {
  const engine=await (ready ||= init());
  const ids=Array.from(phones+'.',p=>engine.vocab[p]);
  if (ids.length>180 || ids.some(id=>!Number.isInteger(id))) throw Error('Invalid phonemes');
  const start=(ids.length-1)*256;
  const voice=engine[accent].subarray(start,start+256);
  const inputs={
    input_ids:new ort.Tensor('int64', BigInt64Array.from([0,...ids,0],BigInt), [1,ids.length+2]),
    style:new ort.Tensor('float32', voice, [1,256]),
    speed:new ort.Tensor('float32', Float32Array.of(speeds[accent]), [1])
  };
  const results=await engine.session.run(inputs);
  try {return encode(results.waveform.data);}
  finally { for (const t of Object.values(results)) t.dispose(); }
}

let active=false, latest;
self.onmessage = async ({data})=>{
  if (latest) self.postMessage({id:latest.id, cancelled:true});
  latest=data;
  if (active) return;
  active=true;
  while (latest) {
    const {id,phones,accent}=latest;
    latest=null;
    try {self.postMessage({id, pcm:await generate(phones,accent)});}
    catch (e) {
      console.warn('QingYi local audio:', e.message);
      self.postMessage({id,error:'本地发音引擎启动失败'});
      ready=null;
    }
  }
  active=false;
};
