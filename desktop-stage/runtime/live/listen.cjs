'use strict';
// stdin: uint32 session + little-endian float32 mono at 16 kHz, in 20 ms blocks, no recordings.
// stdout: incremental English. Translation runs separately so it can't stall ASR.
const { OnlineRecognizer } = require('./node_modules/sherpa-onnx-node/streaming-asr.js');
const rec = new OnlineRecognizer({
  featConfig: {sampleRate:16000, featureDim:80},
  modelConfig: {
    transducer:{encoder:'encoder.onnx',decoder:'decoder.onnx',joiner:'joiner.onnx'},
    tokens:'tokens.txt', modelType:'zipformer2', numThreads:2, provider:'cpu', debug:false
  },
  decodingMethod:'greedy_search',
  enableEndpoint:true,
  rule1MinTrailingSilence:2.2, rule2MinTrailingSilence:0.44, rule3MinUtteranceLength:35
});
let stream=null, session=0, seq=0, last='', offset=0, silent=0;
const send = msg => process.stdout.write(JSON.stringify(msg)+'\n');
function emit(raw, final) {
  const text=raw.replace(/^[,.;:!?，。！？、\s]+/u,'').trim();
  if (/[a-z]/i.test(text) && (text!==last || final)) {
    send({session,seq,text,final}); last=text;
  }
  if (final) { ++seq; last=''; }
}
function decode() {
  rec.decode(stream);
  const line=rec.getResult(stream).text.trim().replace(/\s+/gu,' ')
    .replace(/ ([,.;:!?])/g,'$1').replace(/，/g,', ').replace(/。/g,'. ').trim();
  const end=rec.isEndpoint(stream);
  // Split for display without resetting the recognizer mid-word. Keep acoustic
  // context across long turns and commit punctuation only after the next word.
  let tail=line.slice(offset);
  const boundary=tail.match(/^(.{3,}?[.!?])\s+(?=[A-Z])/);
  let cut=boundary ? boundary[1].length : 0;
  if (!cut && tail.length>108) {
    const clause=Math.max(tail.lastIndexOf(', ',95),tail.lastIndexOf('; ',95));
    const conjunction=Math.max(...[' and ',' but ',' so ',' which ',' because ',' while ']
      .map(word=>tail.lastIndexOf(word,92)));
    cut=clause>42 ? clause+1 : conjunction>43 ? conjunction : tail.lastIndexOf(' ',91);
    if(cut<1)cut=91;
  }
  if (cut) { emit(tail.slice(0,cut),true); offset+=cut; tail=tail.slice(cut); }
  emit(tail,end);
  if (end) { rec.reset(stream); offset=0; }
}
let pending=Buffer.alloc(0);
const frame=new Float32Array(320);
const bytes=Buffer.from(frame.buffer);
process.stdin.on('data', chunk=>{
  const buf=pending.length ? Buffer.concat([pending,chunk]) : chunk;
  let pos=0;
  while(pos+4+bytes.length<=buf.length){
    const incoming=buf.readUInt32LE(pos);pos+=4;
    if(!incoming || session!==incoming){
      session=incoming; stream=session ? rec.createStream() : null;
      seq=offset=silent=0;last='';
      if(!session){frame.fill(0);pos+=bytes.length;continue;}
    }
    buf.copy(bytes,0,pos,pos+bytes.length); pos+=bytes.length;
    // Process trailing silence to finalize the caption, then sleep on digital silence.
    if(frame.some(v=>Math.abs(v)>0.00001))silent=0;
    else if(++silent>125)continue;
    stream.acceptWaveform({samples:frame,sampleRate:16000});
    while(rec.isReady(stream))decode();
  }
  pending=buf.subarray(pos);
});
process.stdout.on('error',()=>process.exit(0));
send({ready:true});
