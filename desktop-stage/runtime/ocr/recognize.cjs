'use strict';
const fs = require('node:fs');
const path = require('node:path');
const { paper, screen } = require('./paper.cjs');
const { layout } = require('./layout.cjs');
const { detect } = require('./detect.cjs');
const languages = Object.freeze({
  en:'eng', ja:'jpn', ko:'kor', zh:'chi_sim', ru:'rus', ar:'ara',
  de:'deu', fr:'fra', es:'spa', it:'ita', pt:'por', vi:'vie'
});
const script = {
  ja:/[ぁ-ヿｦ-ﾟ]/u, ko:/\p{Script=Hangul}/u, zh:/\p{Script=Han}/u,
  ru:/\p{Script=Cyrillic}/u, ar:/\p{Script=Arabic}/u
};
class UserError extends Error {}
const empty = () => new UserError('未识别到清晰文字，请框紧文字、换用清晰图片或指定原文语言。');

// Parse a grayscale P5 buffer from the app. Padding lets tightly selected
// words retain their outer strokes. No image is ever written to the host disk.
function prepare(encoded) {
  const bytes = Buffer.from(encoded,'base64');
  const match = /^P5\s+(\d+)\s+(\d+)\s+255(?:\r\n|\s)/.exec(bytes.toString('latin1',0,96));
  if (!match) throw new UserError('图片格式有误，请重新框选。');
  const w = +match[1], h = +match[2];
  if (w < 3 || h < 3 || w*h !== bytes.length-match[0].length) throw empty();
  if (w*h > 16000000 || w>24000 || h>24000) throw new UserError('选区太大，请缩小范围后重试。');
  const src = bytes.subarray(match[0].length);
  const hist = new Uint32Array(256);
  for (let i=0;i<src.length;i++) hist[src[i]]++;
  const skip = Math.min(125, Math.max(1, Math.floor(w*h*0.0004)));
  let dark=0, light=255, n=0;
  while ((n+=hist[dark])<skip) dark++;
  n=0;
  while ((n+=hist[light])<skip) light--;
  if (light-dark<10) throw empty();
  let darkCount=0;
  for (let i=0; i<(dark+light)/2; i++) darkCount += hist[i];
  const invert = darkCount > w*h/2;
  const lut = new Uint8Array(256);
  for (let i=0;i<256;i++) {
    const value = Math.max(0,Math.min(255,Math.round((i-dark)*255/(light-dark))));
    lut[i] = invert ? 255-value : value;
  }
  const scale = w<=1800 && h<=96 ? (h<=25 && w<=700 ? 3 : h<53 ? 2 : 1) :
    ((w*h < 640000 && w<1500 && h<700) || (!invert && w*h<=2650000 && w<=2500 && h<2400) ? 2 : 1);
  const pad = 14, width=w*scale+pad*2, height=h*scale+pad*2;
  const header = Buffer.from('P5\n'+width+' '+height+'\n255\n');
  const data = Buffer.alloc(header.length+width*height,255);
  header.copy(data);
  const start=header.length+pad*width+pad;
  for (let y=0; y<h; y++) {
    const row=start+y*scale*width;
    for (let x=0; x<w; x++) {
      const p=row+x*scale, current=lut[src[y*w+x]];
      data[p]=current;
      if (scale>1) {
        const right=lut[src[y*w+Math.min(w-1,x+1)]];
        data[p+1]=Math.round((current*(scale-1)+right)/scale);
        if (scale===3) data[p+2]=Math.round((current+right*2)/3);
      }
    }
  }
  if (scale>1) {
    for (let y=0; y<h; y++) {
      const row=start+y*scale*width, next=y===h-1 ? row : row+scale*width;
      for (let x=0; x<w*scale; x++) {
        const a=data[row+x], b=data[next+x];
        data[row+width+x]=Math.round((a*(scale-1)+b)/scale);
        if (scale===3) data[row+width*2+x]=Math.round((a+b*2)/3);
      }
    }
  }
  return {data,width,height,scale,pad,w,h,invert,complex:w>=360 && h>=175};
}

let core, api, active;
async function moduleForOCR() {
  if (core) return core;
  for (const name of ['tesseract-core-simd-lstm','tesseract-core-lstm']) {
    try {
      const wasmBinary = fs.readFileSync(path.join(__dirname,name+'.wasm'));
      if (!WebAssembly.validate(wasmBinary)) continue;
      core = await require('./'+name+'.js')({wasmBinary, TesseractProgress(){}, print(){}, printErr(){}});
      return core;
    } catch { /* Older CPUs can use the scalar build. */ }
  }
  throw new UserError('无法启动离线识别引擎，请重新完整解压应用。');
}

function setModel(lang) {
  if (api && lang===active) return;
  if (api) { api.End(); core.destroy(api); api=null; active=null; }
  const name = languages[lang]+'.traineddata';
  try {
    core.FS.writeFile(name, fs.readFileSync(path.join(__dirname,'..','tessdata',name)));
    api = new core.TessBaseAPI();
    if (api.Init(null,languages[lang],1,null)!==0) throw Error();
    active=lang;
    api.SetVariable('user_defined_dpi','300');
    api.SetVariable('debug_file','/dev/null');
  } catch {
    throw new UserError('无法读取该语言的识别包，请重新完整解压应用。');
  } finally {
    // Tesseract has copied the trained data to its own structures.
    try { core.FS.unlink(name); } catch {}
  }
}

function readOnce(frame,lang,mode=frame.complex ? 11 : 6) {
  setModel(lang);
  core.FS.writeFile('/input',frame.data);
  try {
    api.SetVariable('tessedit_pageseg_mode',String(mode));
    if (api.SetImageFile(1,0)!==0) throw empty();
    api.SetSourceResolution(300);
    api.Recognize(null);
    let source = api.GetUTF8Text().normalize('NFC').replace(/[\u0000-\u0009\u000b-\u001f]/g,' ')
      .replace(/[ \u00a0]+/gu,' ').replace(/ *\n */g,'\n').replace(/\n{3,}/g,'\n\n').trim();
    if (lang==='ja' || lang==='zh') {
      source=source.replace(/(?<=[\p{Script=Han}ぁ-ヿ。！？、，：；]) +(?=[\p{Script=Han}ぁ-ヿ。！？、，：；])/gu,'');
    }
    const confidence = Math.max(0,Math.min(100,api.MeanTextConf()|0));
    const tsv = frame.complex && mode!==7 && api.GetTSVText(0);
    const paperBlocks = tsv && frame.complex ? paper(tsv,frame,lang) : null;
    const autoPlace = !!(paperBlocks && paperBlocks.length);
    const blocks = autoPlace ? paperBlocks : (tsv ? screen(tsv,frame,lang) : null);
    const spatial = autoPlace ? blocks.map(b=>b.source).join('\n') : (tsv && layout(tsv,lang));
    return {source:spatial||source,code:lang,confidence,structured:!!spatial,blocks,autoPlace};
  } finally {
    api.Clear();
    core.FS.unlink('/input');
  }
}

const readable = str => /[\p{L}\p{N}]/u.test(str);
function bestImage(frame,lang) {
  const main=readOnce(frame,lang);
  if (main.confidence>=55 && readable(main.source)) return main;
  const alt=readOnce(frame,lang,frame.complex ? 3 : frame.width/frame.height>3 ? 7 : 11);
  return readable(alt.source) && (!readable(main.source) || alt.confidence>main.confidence) ? alt : main;
}

async function recognize(encoded,lang) {
  const frame = prepare(encoded);
  await moduleForOCR();
  let out;
  if (lang !== 'auto') out = bestImage(frame,lang);
  else {
    out = readOnce(frame,'en');
    if (readable(out.source)) {
      const candidate = detect(out.source);
      if (candidate!=='en' && !script[candidate]) {
        const alt = readOnce(frame,candidate);
        out = alt.confidence+5 >= out.confidence && readable(alt.source) ? alt : {...out,code:candidate};
      }
    }
    if (out.confidence < 74 || !readable(out.source)) {
      let bestScore = readable(out.source) ? out.confidence : -1;
      // Probe only the first rows on large documents. Bound the work required
      // to disambiguate scripts, then reread the full image with the winner.
      const height = Math.min(frame.height,Math.max(160,Math.floor(470000/frame.width)));
      const probe = height===frame.height ? frame : {
        width:frame.width, height,
        data:Buffer.concat([Buffer.from('P5\n'+frame.width+' '+height+'\n255\n'),
          frame.data.subarray(frame.data.length-frame.width*frame.height,
            frame.data.length-frame.width*(frame.height-height))])
      };
      let winner;
      for (const code of ['ja','ko','ru','ar','zh']) {
        const alt = readOnce(probe,code);
        if (!script[code].test(alt.source)) continue;
        const score = alt.confidence+(code==='ja' || code==='ko' ? 8 : 2);
        if (score>bestScore) {
          bestScore=score;
          winner=alt;
        }
        if (bestScore>=93) break;
      }
      if (winner) out = probe===frame ? winner : bestImage(frame,winner.code);
      else if (out.confidence<50) out = bestImage(frame,out.code);
    }
  }
  if (!readable(out.source) || (out.confidence<12 && out.source.length<=3)) throw empty();
  return out;
}
module.exports = {recognize,detect,languages,UserError};
