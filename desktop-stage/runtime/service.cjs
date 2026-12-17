// The desktop process exchanges one UTF-8 JSON object per line over private pipes.
// No screen or clipboard access, network services, image files or translation logs.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const readline = require('node:readline');
const { recognize, detect, languages, UserError } = require('./ocr/recognize.cjs');

// Run the same packaged worker as the browser extension. Only local files from
// src/ are accepted, even if an input resembles a URL or a filesystem path.
const root = path.join(__dirname, 'src');
function read(name) {
  if (typeof name !== 'string' || !/^[a-z0-9_.-]+(?:\/[a-z0-9_.-]+)*$/i.test(name) ||
      name.split('/').includes('..')) throw Error('Unexpected resource');
  return fs.readFileSync(path.join(root, name));
}
globalThis.self = globalThis;
self.location = { href: 'https://extension.invalid/engine.js' };
globalThis.fetch = async name => new Response(read(name));
globalThis.importScripts = (...files) => {
  for (const name of files) vm.runInThisContext(read(name).toString('utf8'), { filename:name });
};
importScripts('engine.js');

function parts(input, preserve) {
  const result = [];
  for (let line of input.split(/([\n\t]+)/)) {
    while (line.length > 600) {
      const prefix = line.slice(0, 600);
      let split = 0;
      for (const m of prefix.matchAll(/[.!?。！？؟]\s*/gu)) split = m.index + m[0].length;
      if (split < 260) split = prefix.lastIndexOf(' ') + 1;
      if (split < 260) split = 600;
      if (/[\ud800-\udbff]/.test(line[split-1])) split--;
      result.push(line.slice(0,split),preserve?' ':'\n');
      line = line.slice(split);
    }
    result.push(line);
  }
  return result;
}

// Join OCR line wrapping in a sentence. Retain paragraphs, section headings,
// lists, and the user's line breaks when translating manually corrected text.
function unwrap(text, code) {
  const asian = code === 'ja' || code === 'zh';
  let out = '';
  for (const line of text.split('\n')) {
    if (!out || !line || /[\n.!?:。！？：؟]$/.test(out) || /^(\d+[.)、]|[•·-])\s*/.test(line))
      out += (out ? '\n' : '') + line;
    else if (/\p{Ll}-$/u.test(out) && /^\p{Ll}/u.test(line)) out = out.slice(0,-1) + line;
    else out += (asian ? '' : ' ') + line;
  }
  return out;
}

function forModel(s, code) {
  // Without a vocative comma the compact English model can omit the entire
  // addressee in short greetings. Keep the original text untouched in the UI.
  s = s.trim();
  return code === 'en' ? s.replace(/^(hello|hi)\s+(?=[\p{L}\p{M}'’-]+[.!?]*$)/iu,'$1, ') : s;
}

// Short UI labels lack the context a sentence model uses to distinguish
// actions, controls, audio and keyboard names. Only apply to detected UI rows.
const labels=new Map(Object.entries({
  open:'打开',close:'关闭',change:'更改',cancel:'取消',apply:'应用',save:'保存',back:'返回',
  appearance:'外观',application:'应用',shortcuts:'快捷键',general:'通用',enter:'Enter',
  'keyboard shortcuts':'键盘快捷键',notifications:'通知',volume:'音量',voice:'语音',
  'system default':'系统默认',queue:'排队', 'send immediately':'立即发送',
  'queued messages':'排队消息','global permissions':'全局权限', 'not set':'未设置',
  'request review':'请求审核', 'not in project':'未归入项目'
}));
function formatControls(source, translation) {
  const rows=source.split('\n'), out=translation.split('\n');
  return out.map((line,i)=>{
    const detail=rows.length===out.length&&i>0&&rows[i-1].length<65&&
      !/[.!?]$/.test(rows[i-1])&&!rows[i].includes('\t')&&/[.!?]$/.test(rows[i]);
    return (detail?'　':'')+line.replace(/\t/g,'  ·  ').replace(/(?<=[\p{Script=Han}]),/gu,'，');
  }).join('\n');
}

async function translateText(source, code, fromImage, controls, preserve) {
  if (code === 'zh' || !/\p{L}/u.test(source)) return source;
  const lines = parts(fromImage ? unwrap(source, code) : source,preserve);
  const indexes = [], brands=new Map();
  for (let i = 0; i < lines.length; i++) {
    if (!/\p{L}/u.test(lines[i])) continue;
    if(preserve && code==='en'){
      const heading=lines[i].trim().match(/^(?:(\d+(?:\.\d+)*)\s+)?(introduction|abstract|references|keywords|conclusions?|acknowledgments|original research)$/i);
      if(heading){
        const section={'introduction':'引言','abstract':'摘要','references':'参考文献','keywords':'关键词',
          'conclusion':'结论','conclusions':'结论','acknowledgments':'致谢','original research':'原创研究'};
        lines[i]=(heading[1]?heading[1]+'   ':'')+section[heading[2].toLowerCase()];continue;
      }
      lines[i]=lines[i].replace(/\banti-overturn(?:ing)?\b/gi,'resistant to tipping over')
        .replace(/\blong-battery-life\b/gi,'long battery life');
    }
    if(controls && code==='en') {
      const term=labels.get(lines[i].trim().toLowerCase());
      if(term){lines[i]=term;continue;}
      if(/^(?:(?:Ctrl|Alt|Shift|Win)\+)+[a-z0-9]+$/i.test(lines[i]))continue;
      lines[i]=lines[i].replace(/\bchat composer\b/gi,'chat input box')
        .replace(/\bConfigure (global )?allowed and denied\b/gi,'Configure $1rules to allow or deny')
        .replace(/\bwhen (.+?) (?:are|is) sent\b/gi,'when to send $1');
      // Preserve the proper name in software credits and possessives. The
      // compact model otherwise treats many product names as ordinary nouns.
      if(!lines[i].includes('QYZ')){
        const name=lines[i].match(/(?<=\bPowered by )[A-Z][\w.-]*(?: [A-Z][\w-]*)*|\b[A-Z][\w-]{2,}(?=['’]s\b)/u)?.[0]?.replace(/\.$/,'');
        if(name){brands.set(i,name);lines[i]=lines[i].replace(name,'QYZ');}
      }
    }
    indexes.push(i);
  }
  for (let offset = 0; offset < indexes.length; offset += 8) {
    const batch = indexes.slice(offset, offset + 8);
    let translations;
    try { translations = await run(code, batch.map(i => forModel(lines[i],code))); }
    catch { throw new UserError('离线翻译模型无法加载，请检查应用是否已完整解压。'); }
    for (const [j,i] of batch.entries()) {
      if (!translations[j]) throw new UserError('这段文字暂时无法翻译，请尝试缩小选区。');
      let result=translations[j];
      if(preserve && result.includes('\uFFFD')){
        // Retry short sentence units when the model emitted an invalid byte sequence.
        const sentences=lines[i].split(/(?<=[.!?])\s+(?=\p{Lu})/u);
        if(sentences.length>1){
          try{
            const retry=await run(code,sentences);
            if(retry.length===sentences.length&&retry.every(x=>x&&!x.includes('\uFFFD')))result=retry.join('');
          }catch{}
        }
      }
      if(brands.has(i)) {
        const name=brands.get(i);
        if(!result.includes('QYZ')) result+='（'+name+'）';
        else result=result.replace(/由\s*QYZ\s*提供动力/g,'由 QYZ 提供支持').replace(/QYZ的/g,'QYZ 的').replaceAll('QYZ',name);
      }
      lines[i] = result;
    }
  }
  return lines.join('').trim();
}

async function handle(msg) {
  if (msg.accent === 'uk' || msg.accent === 'us') {
    const entry = await require('./word.cjs').word(msg.text, msg.accent);
    return {entry};
  }
  const requested = msg.code || 'auto';
  if (requested !== 'auto' && !Object.hasOwn(languages, requested)) throw new UserError('请选择支持的原文语言。');
  const fromImage = typeof msg.image === 'string';
  let source, code, confidence, blocks, structured;
  if (fromImage) {
    ({source, code, confidence, blocks, structured} = await recognize(msg.image, requested));
  } else {
    source = typeof msg.text === 'string' ? msg.text.replace(/\r\n?/g,'\n').trim() : '';
    if (!source) throw new UserError('请先输入原文或选择图片。');
    confidence = 100;
    code = requested === 'auto' ? detect(source) : requested;
  }
  if (source.length > 12000) throw new UserError('文字超过 12,000 个字符，请分段翻译或缩小选区。');
  const token = source.replace(/[’]/g, "'").replace(/^[“"'(\[]+|[”"')\].,:;!?]+$/g, '');
  let entry = null;
  if ((requested === 'auto' || requested === 'en') && /^[A-Za-z]+(?:[-'][A-Za-z]+)*$/.test(token) && token.length<=80) {
    try { entry = await require('./word.cjs').word(token); } catch {}
    if (entry && requested === 'auto' && !/^(bonjour|salut|merci|hola|gracias|ciao|danke|hallo|guten|obrigado|grazie)$/i.test(token)) code='en';
    if (code!=='en') entry=null;
  }
  const controls=structured && source.split('\n').filter(line=>line.includes('\t')).length>=2;
  let translation = await translateText(source, code, fromImage && !structured, controls, !!blocks);
  if (controls) translation=formatControls(source,translation);
  else if (structured) translation=translation.replace(/\t/g,'  ·  ');
  if(blocks){
    const values=translation.split('\n');
    if(values.length===blocks.length) {
      blocks.forEach((b,i)=>{
        let line=values[i];
        if(code==='en' && /\b(robot|camera|motion|vision|coordinates?|stereo|sensor|pendulum)\b/i.test(b.source)){
          line=line.replace(/全球坐标/g,'全局坐标').replace(/立体声匹配/g,'立体匹配').replace(/摄像机姿势|相机姿势|相机摆合/g,'相机位姿')
            .replace(/外向矩阵|外向的矩阵/g,'外参矩阵').replace(/(?:厚重|沉重)的?吊坠|重的吊坠/g,'重摆')
            .replace(/球形壳不可避免/g,'球壳不可避免');
        }
        b.text=line.replace(/(?<=[\p{Script=Han}]),/gu,'，').replace(/(?<=[\p{Script=Han}]):/gu,'：').replace(/(?<=[\p{Script=Han}])\.$/u,'。');
      });
      translation=blocks.map(b=>b.text).join('\n');
    } else blocks=null;
  }
  return { source, translation, code, confidence, entry, blocks };
}

async function main() {
  process.stdout.on('error', () => process.exit(0));
  const stream = readline.createInterface({ input:process.stdin, crlfDelay:Infinity });
  for await (const line of stream) {
    let id = 0, result;
    try {
      if (line.length > 23000000) throw new UserError('选区过大，请缩小范围后重试。');
      const msg = JSON.parse(line.replace(/^\ufeff/,''));
      if (!Number.isSafeInteger(msg?.id)) throw new UserError('无法读取请求，请重试。');
      id = msg.id;
      result = await handle(msg);
    } catch (error) {
      result = { error: error instanceof UserError ? error.message : '处理失败，请重新框选或指定原文语言。' };
    }
    process.stdout.write(JSON.stringify({id,...result})+'\n');
  }
}

if (require.main === module) main().catch(() => { process.exitCode = 1; });
