'use strict';
// Report paragraph bounds in fractions of the original crop. OCR padding,
// downsampling and Windows display scaling should not move the translation.
const median=a=>a.sort((x,y)=>x-y)[a.length>>1]||0;
const clamp=(v,min,max)=>Math.max(min,Math.min(max,v));
function paper(tsv,frame,lang) {
  if (!frame.w || !frame.complex || lang==='zh') return;
  const {w,h,pad,scale}=frame;
  const byId=new Map();
  for(const record of tsv.split('\n')){
    const f=record.split('\t');
    if(f[0]!=='5'||!f[11]?.trim())continue;
    const key=f.slice(1,5).join('/');
    if(!byId.has(key))byId.set(key,[]);
    const x=(+f[6]-pad)/scale, y=(+f[7]-pad)/scale;
    byId.get(key).push({x,y,r:x+f[8]/scale,b:y+f[9]/scale,t:f[11].trim(),c:+f[10]});
  }
  const asian=lang==='ja';
  const rows=[];
  function line(words){
    if(!words.length)return;
    if(words.some(a=>/^\|$/.test(a.t)) && words.some(a=>/\d{4}/.test(a.t))){
      let part=[];
      for(const a of words){if(a.t==='|'){line(part);part=[];}else part.push(a);}
      line(part);return;
    }
    const x=Math.min(...words.map(a=>a.x)),r=Math.max(...words.map(a=>a.r));
    const y=Math.min(...words.map(a=>a.y)),b=Math.max(...words.map(a=>a.b));
    const text=words.map(a=>a.t).join(asian?'':' ').normalize('NFC').replace(/[\u0000-\u001f]/g,' ').trim();
    const quality=median(words.map(a=>a.c));
    rows.push({x,r,y,b,mid:(y+b)/2,high:b-y,text,quality});
  }
  for(const words of byId.values()){
    let group=[];
    const gap=Math.max(14,median(words.map(a=>a.b-a.y))*1.8);
    for(const a of words){
      if(group.length&&a.x-group.at(-1).r>gap){line(group);group=[];}
      group.push(a);
    }
    line(group);
  }
  const body=rows.filter(a=>a.text.length>=(asian?14:32)&&a.quality>50&&a.r-a.x>10*a.high);
  if(body.length<3)return;
  const em=median(body.map(a=>a.high));
  const join=asian?'':' ';
  // Regroup fragments on one baseline, without crossing a column gutter.
  const lines=[];
  for(const a of rows.sort((a,b)=>a.x-b.x)){
    const prev=lines.find(t=>Math.abs(t.mid-a.mid)<Math.min(t.high,a.high)*.45 &&
       a.x>=t.r-2 && a.x-t.r<=Math.min(1.52*em,1.55*Math.max(t.high,a.high)));
    if(prev) {
      if(/\d{4}/.test(prev.text)&&/\d{4}/.test(a.text)) { lines.push({...a});continue; }
      prev.text+=join+a.text;
      prev.r=a.r;prev.y=Math.min(a.y,prev.y);prev.b=Math.max(a.b,prev.b);
      prev.high=prev.b-prev.y;prev.mid=(prev.y+prev.b)/2;
      prev.quality=Math.max(prev.quality,a.quality);
    }else lines.push({...a});
  }
  // Large isolated operators, equations, figure markers, email, links, logos
  // and author lists are safer to leave on the underlying page.
  function keep(a){
    const t=a.text;
    if(a.quality<46 || a.high<5 || a.high>em*3.5 || !/\p{L}/u.test(t))return false;
    if(/@|https?:|www\.|10[.,]\d{4,}\s*\/|[=∫∑√±≈∂→]|(?:^|\s)\(\d{1,3}\)$/.test(t))return false;
    if(!asian && (t.match(/\p{L}{3,}/gu)||[]).length<1)return false;
    if((t.match(/[+×~_^{}\\<>]/g)||[]).length>1)return false;
    if(!asian && a.high>em*1.45 && t.length<22 && !/^[a-z]+[.?!]?$/.test(t))return false;
    if(t.length<34 && /^[A-Z][a-z]+\s+[A-Z][a-z]+[,.®© ]*$/.test(t))return false;
    if(a.y<h*.094 && h>em*48 && a.x>w*.36 && t.length<44 && !/^\d/.test(t))return false;
    if(a.y>h*.973 && h>em*48 && (t.length<44||/\d+\.\d+|www\.|\w+\.co/i.test(t)))return false;
    if(/(?:\w+\.)+(?:com|edu|co)\b|©\s*\d{4}|[\w.-]+\/\d{4,}/i.test(t))return false;
    if((t.match(/\b[A-Z][a-z]+\s+[A-Z][a-z]+\b/g)||[]).length>=2&&/[©®|]/.test(t))return false;
    if(!asian&&/^[A-Z0-9 ]{2,6}$/.test(t))return false;
    return true;
  }
  const paragraphs=[];
  for(const a of lines.sort((a,b)=>a.y-b.y||a.x-b.x)){
    if(!keep(a))continue;
    if((a.text.match(/[©®|]/g)||[]).length>1 && !/\d{4}/.test(a.text))continue;
    const title=(a.high>=1.42*em && a.text.length>22) ||
      /^(\d+(?:\.\d+)*\s*[|.]\s*)?[A-Z][A-Z\s-]{4,}$/.test(a.text) ||
      /^(?:\d+(?:\.\d+)+(?:\s*[|.])?\s+.{3,45}|abstract|keywords|references|acknowledg[e]?ments?|correspondence|funding information)$/i.test(a.text);
    const short=a.text.length<(asian?11:25);
    let best;
    for (let i=paragraphs.length-1;i>=0;i--){
      const g=paragraphs[i],p=g.last;
      if(a.y-p.b>em*3 || a.mid<=p.mid+.55*p.high)continue;
      const step=a.mid-p.mid;
      const wrap=a.x>=g.x-2.6*em && a.x<=g.x+em*.88 && a.x<p.r;
      const common=step<1.98*Math.max(a.high,p.high) && a.y-p.b<=Math.max(1.06*em,.84*p.high);
      const continuation=/^\p{Ll}/u.test(a.text)&&!/[.?!:]$/.test(p.text);
      if(!common||!wrap||title||g.title&&(!continuation||g.last.high<em*1.36))continue;
      if(p.text.length< (asian?10:23) && !continuation)continue;
      if(a.high<.55*p.high || a.high>1.7*p.high)continue;
      if(!continuation&&a.x-p.x>em*.9&&/[.!?:]$/.test(p.text))continue;
      if(!best||Math.abs(a.x-g.x)<Math.abs(a.x-best.x))best=g;
    }
    if(!best){
      paragraphs.push({x:a.x,y:a.y,r:a.r,b:a.b,last:a,lines:[a],title,short,text:a.text});
    }else{
      const g=best;
      g.text=/\p{Ll}-$/u.test(g.text)&&/^\p{Ll}/u.test(a.text)?g.text.slice(0,-1)+a.text:g.text+join+a.text;
      g.x=Math.min(g.x,a.x);g.r=Math.max(g.r,a.r);g.b=Math.max(g.b,a.b);g.last=a;g.lines.push(a);
    }
  }
  if(!paragraphs.some(p=>p.lines.length>=3))return;
  const result=[];
  for(const p of paragraphs){
    let text=p.text.trim().replace(/^\s*[|‘]\s*/,'').replace(/^(\d+(?:\.\d+)*)\s*\|\s*/, '$1  ');
    if(!text)continue;
    if(/^[A-Z][a-z]+\s+[A-Z][a-z]+(?:\s*[|©®]\s*|,)/.test(text)&&text.includes('|'))continue;
    let lineHeight=median(p.lines.map(a=>a.high));
    const count=p.lines.length,step=count>1?(p.last.mid-p.lines[0].mid)/(count-1):lineHeight*1.22;
    const large=p.title&&lineHeight>em*1.3;
    const size=clamp(step*(large ? .76 : .78),lineHeight*.89,lineHeight*1.27);
    const margin=Math.min(2,Math.max(.8,step*.078));
    const x=clamp(p.x-margin,0,w),y=clamp(p.y-margin,0,h);
    const right=clamp(p.r+margin,x,w),bottom=clamp(p.b+margin,y,h);
    if(right<=x||bottom<=y)continue;
    // Never let an uncertain rectangle erase text in another column.
    if(result.some(z=>Math.min(z.bottom,bottom)-Math.max(z.top,y)>margin*2.5 &&
       Math.min(z.right,right)-Math.max(z.left,x)>margin*2.5))continue;
    result.push({left:x,top:y,right,bottom,text,heading:p.title||large,step,size,count});
  }
  // Use a stable column order for the copy action, independently of placement.
  function order(list,depth=0){
    if(list.length<2||depth>12)return list;
    for(const [axis,end] of [['left','right'],['top','bottom']]){
      const arr=list.slice().sort((a,b)=>a[axis]-b[axis]);
      let edge=arr[0][end],best=axis==='left'?em*.5:0,at=0;
      for(let i=1;i<arr.length;i++){
        let gap=arr[i][axis]-edge;
        if(gap>best){best=gap;at=i;}
        edge=Math.max(edge,arr[i][end]);
      }
      if(at)return [...order(arr.slice(0,at),depth+1),...order(arr.slice(at),depth+1)];
    }
    return list;
  }
  return order(result).map(p=>({x:p.left/w,y:p.top/h,w:(p.right-p.left)/w,h:(p.bottom-p.top)/h,
    size:p.size/h,step:p.step/h,heading:p.heading,source:p.text,lines:p.count}));
}

// Generic desktop UI / local page spatial layout (Tier 2).
// Preserves original layout, skips icons and low-confidence cross-script garble,
// and never merges separate sidebar items with distant main-area text.
const SHORT_WORDS = new Set([
  'in','on','at','to','of','by','up','no','ok','go','do','it','is','we','he',
  'me','my','us','or','if','as','an','be','so','ai','ui','id','os','vs','hi'
]);
function screen(tsv, frame, lang) {
  if (!frame || !frame.w || !frame.h || lang === 'zh') return null;
  const {w, h, pad, scale} = frame;
  const byId = new Map();
  const allRaw = [];
  for (const record of tsv.split('\n')) {
    const f = record.split('\t');
    if (f[0] !== '5' || !f[11]?.trim()) continue;
    const key = f.slice(1, 5).join('/');
    if (!byId.has(key)) byId.set(key, []);
    const x = (+f[6] - pad) / scale, y = (+f[7] - pad) / scale;
    const word = {x, y, r: x + f[8] / scale, b: y + f[9] / scale, high: f[9] / scale, t: f[11].trim(), c: +f[10]};
    byId.get(key).push(word);
    allRaw.push(word);
  }
  if (!allRaw.length) return null;
  const highHeights = allRaw.filter(a => a.c >= 65 && a.high > 3).map(a => a.high);
  const allHeights = allRaw.filter(a => a.high > 3).map(a => a.high);
  const em = Math.max(8, median((highHeights.length >= 3 ? highHeights : allHeights).slice()) || 14);
  const asian = lang === 'ja';
  const nonLatin = asian || lang === 'ko' || lang === 'ru' || lang === 'ar';
  const join = asian ? '' : ' ';

  const isIconToken = tok => {
    const t = tok.t;
    if (asian && /[。！？、，：；]/.test(t)) return false;
    if (!/[\p{L}\p{N}]/u.test(t)) return true;
    if (/^[+@>•·©®|<>\\/~^*_#]+$/u.test(t)) return true;
    if (!nonLatin && tok.c < 75 && !/^[A-Za-z]{2,}$/.test(t)) return true;
    if (!nonLatin && tok.c < 62 && /^[^A-Za-z]+$/.test(t)) return true;
    return false;
  };

  function buildSpan(words) {
    let list = words.slice();
    while (list.length > 1 && isIconToken(list[0])) list.shift();
    while (list.length > 1 && isIconToken(list.at(-1))) list.pop();
    if (!list.length) return null;
    const meanConf = list.reduce((s, a) => s + a.c, 0) / list.length;
    const maxConf = Math.max(...list.map(a => a.c));
    let text = list.map(a => a.t).join(join).normalize('NFC').replace(/[\u0000-\u001f]/g, ' ').trim();
    if (asian) text = text.replace(/(?<=[\p{Script=Han}ぁ-ヿ。！？、，：；]) +(?=[\p{Script=Han}ぁ-ヿ。！？、，：；])/gu, '');
    if (!text || !/\p{L}/u.test(text)) return null;
    if (/^(?:https?:\/\/|www\.|mailto:)\S+$/i.test(text) || /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(text)) return null;
    if (!nonLatin) {
      if (meanConf < 60 || maxConf < 74) return null;
      if (/^\d+[smhdwy]$/i.test(text)) return null;
      if (!/[A-Za-z]{2,}/.test(text)) return null;
      if (list.length === 1 && text.length <= 2 && !SHORT_WORDS.has(text.toLowerCase())) return null;
      if (list.length === 1 && /^\d+$/.test(text)) return null;
      // Filter short random all-caps garble often produced by Chinese glyphs under eng model.
      if (list.length <= 2 && text.length <= 5 && /^[A-Z0-9]+$/.test(text) && meanConf < 80) return null;
      // Drop pure non-dictionary CJK-misread shapes like "RADS PARES" / "MURR SS SES" if weak.
      if (list.length >= 2 && list.every(a => a.t.length <= 5 && /^[A-Z]+$/.test(a.t)) && meanConf < 85) return null;
    } else {
      if (meanConf < 52) return null;
    }
    const x = Math.min(...list.map(a => a.x)), r = Math.max(...list.map(a => a.r));
    const y = Math.min(...list.map(a => a.y)), b = Math.max(...list.map(a => a.b));
    const high = Math.max(4, b - y);
    return {x, r, y, b, mid: (y + b) / 2, high, text, meanConf, maxConf};
  }

  const spans = [];
  for (const words of byId.values()) {
    words.sort((a, b) => a.x - b.x);
    let chunk = [];
    for (const word of words) {
      const prev = chunk.at(-1);
      if (prev && word.x - prev.r > Math.max(1.35 * Math.max(prev.high, word.high), 1.4 * em)) {
        const span = buildSpan(chunk);
        if (span) spans.push(span);
        chunk = [];
      }
      chunk.push(word);
    }
    const span = buildSpan(chunk);
    if (span) spans.push(span);
  }
  if (!spans.length) return null;

  // Conservative vertical merging: only wrap continuous body lines, never
  // merge separate UI menu items, buttons, timestamps, or cards.
  const paragraphs = [];
  for (const a of spans.sort((u, v) => u.y - v.y || u.x - v.x)) {
    let best = null;
    for (let i = paragraphs.length - 1; i >= 0; i--) {
      const g = paragraphs[i], p = g.last;
      if (a.y - p.b > Math.max(a.high, p.high) * 0.85) continue;
      if (a.mid <= p.mid + 0.55 * p.high) continue;
      const gapY = a.y - p.b;
      if (gapY < -0.2 * p.high || gapY > 0.72 * Math.max(a.high, p.high)) continue;
      if (a.high < 0.78 * p.high || a.high > 1.28 * p.high) continue;
      if (Math.abs(a.x - g.x) > 1.2 * Math.max(a.high, p.high)) continue;
      const overlap = Math.min(a.r, p.r) - Math.max(a.x, p.x);
      const minW = Math.min(a.r - a.x, p.r - p.x);
      if (overlap <= 0.35 * minW) continue;
      const prevIsBody = p.r - p.x > 10 * p.high && p.text.length >= 24 && !/[.!?:。！？：]$/.test(p.text);
      const isCont = /^\p{Ll}/u.test(a.text) && !/[.!?:。！？：]$/.test(p.text);
      if (!prevIsBody && !isCont) continue;
      if (!best || Math.abs(a.x - g.x) < Math.abs(a.x - best.x)) best = g;
    }
    if (!best) {
      paragraphs.push({x: a.x, y: a.y, r: a.r, b: a.b, last: a, lines: [a], text: a.text});
    } else {
      best.text = /\p{Ll}-$/u.test(best.text) && /^\p{Ll}/u.test(a.text)
        ? best.text.slice(0, -1) + a.text : best.text + join + a.text;
      best.x = Math.min(best.x, a.x);
      best.r = Math.max(best.r, a.r);
      best.b = Math.max(best.b, a.b);
      best.last = a;
      best.lines.push(a);
    }
  }

  const result = [];
  for (const p of paragraphs) {
    const lineHeight = median(p.lines.map(a => a.high));
    const count = p.lines.length;
    const step = count > 1 ? (p.last.mid - p.lines[0].mid) / (count - 1) : lineHeight * 1.28;
    const padX = Math.max(2, lineHeight * 0.16);
    const padY = Math.max(2, lineHeight * 0.24);
    const left = clamp(p.x - padX, 0, w);
    const top = clamp(p.y - padY, 0, h);
    let right = clamp(p.r + padX, left, w);
    const bottom = clamp(p.b + padY, top, h);
    // Allow single-line UI labels to expand slightly into free space on the right,
    // stopping safely before any neighbouring OCR token on the same horizontal band.
    if (count === 1) {
      const want = Math.min(lineHeight * 3.0, (p.r - p.x) * 0.38);
      let limit = clamp(right + want, right, w);
      const clearance = Math.max(4, lineHeight * 0.45);
      for (const tok of allRaw) {
        if (tok.x < p.r - 1) continue;
        if (tok.b <= top || tok.y >= bottom) continue;
        limit = Math.min(limit, tok.x - clearance);
      }
      if (limit > right) right = limit;
    }
    if (right <= left + 2 || bottom <= top + 2) continue;
    if (result.some(z => Math.min(z.bottom, bottom) - Math.max(z.top, top) > 2 &&
        Math.min(z.right, right) - Math.max(z.left, left) > 2)) continue;
    const heading = lineHeight >= em * 1.32;
    const size = clamp(count > 1 ? step * 0.8 : lineHeight * 0.96, 8, Math.max(10, lineHeight * 1.18));
    result.push({left, top, right, bottom, text: p.text, heading, step, size, count});
  }
  if (!result.length) return null;

  function order(list, depth = 0) {
    if (list.length < 2 || depth > 12) return list;
    for (const [axis, end] of [['left', 'right'], ['top', 'bottom']]) {
      const arr = list.slice().sort((a, b) => a[axis] - b[axis]);
      let edge = arr[0][end], best = axis === 'left' ? em * 1.5 : 0, at = 0;
      for (let i = 1; i < arr.length; i++) {
        const gap = arr[i][axis] - edge;
        if (gap > best) { best = gap; at = i; }
        edge = Math.max(edge, arr[i][end]);
      }
      if (at) return [...order(arr.slice(0, at), depth + 1), ...order(arr.slice(at), depth + 1)];
    }
    return list;
  }
  return order(result).map(p => ({
    x: p.left / w, y: p.top / h, w: (p.right - p.left) / w, h: (p.bottom - p.top) / h,
    size: p.size / h, step: p.step / h, heading: p.heading, source: p.text, lines: p.count
  }));
}
module.exports = {paper, screen};
