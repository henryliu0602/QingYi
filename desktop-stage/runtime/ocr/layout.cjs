'use strict';

// Keep coordinates until we know the reading order. Sparse OCR often reports a
// label, a paragraph in the next column and then the rest of the first column.
function layout(tsv, lang) {
  const lines = new Map();
  for (const line of tsv.split('\n')) {
    const f = line.split('\t');
    if (f[0] !== '5' || !f[11]?.trim()) continue;
    const key = f.slice(1,5).join('.');
    if (!lines.has(key)) lines.set(key, []);
    lines.get(key).push({x:+f[6], y:+f[7], r:+f[6]+ +f[8], b:+f[7]+ +f[9],
      h:+f[9], score:+f[10], text:f[11].trim()});
  }
  const words = [...lines.values()].flat();
  if (!words.length) return '';
  const sizes = words.filter(w=>w.h>3).map(w=>w.h).sort((a,b)=>a-b);
  const em = Math.max(6,sizes[sizes.length>>1]||10);
  const dense = words.length>24;
  const rtl = lang==='ar';
  const asian = lang==='ja' || lang==='zh';
  const spans = [];
  function emit(group) {
    if (!group.length) return;
    const low = dense && group.every(w=>w.score<48);
    if (low && group.length<=2 || dense && group.length===1 && group[0].text.length<=2 && group[0].score<77) return;
    if (dense && !asian && lang!=='ko' && lang!=='ru' && lang!=='ar') {
      const mean = group.reduce((s,w)=>s+w.score,0)/group.length;
      const peak = Math.max(...group.map(w=>w.score));
      if (mean<48 && peak<72) return;
    }
    let text = group.map(w=>w.text).join(' ').normalize('NFC').replace(/[\u0000-\u001f]/g,' ').trim();
    if (dense && lang==='en') text=text.replace(/^Q\s+(?=Search\b)/i,'').replace(/\s+©$/,'')
      .replace(/\bCtr[iI1](?=\+)/g,'Ctrl');
    if (asian) text=text.replace(/(?<=[\p{Script=Han}ぁ-ヿ。！？、，：；]) +(?=[\p{Script=Han}ぁ-ヿ。！？、，：；])/gu,'');
    if (!/[\p{L}\p{N}]/u.test(text)) return;
    const x=Math.min(...group.map(w=>w.x)), r=Math.max(...group.map(w=>w.r));
    const y=Math.min(...group.map(w=>w.y)), b=Math.max(...group.map(w=>w.b));
    spans.push({x,r,y,b,mid:(b+y)/2,text});
  }
  for (const group of lines.values()) {
    let chunk=[];
    for (const w of group) {
      const prev=chunk.at(-1);
      if (prev && !rtl && w.x-prev.r>Math.max(1.45*em,prev.h,w.h)) { emit(chunk);chunk=[]; }
      if (dense && w.score<10 && group.length>1 && w.text.length<=3) continue;
      chunk.push(w);
    }
    emit(chunk);
  }
  const byRow=(a,b)=>a.mid-b.mid || a.x-b.x;
  const byColumn=(a,b)=>a.x-b.x || a.y-b.y;
  // A horizontal section (heading, pair of cards, body, footer) can have its
  // own column boundaries. Never assume a page has the same gutter throughout.
  function bands(items, gap) {
    const out=[];
    let end=-Infinity;
    for (const item of items.slice().sort((a,b)=>a.y-b.y)) {
      if (item.y>end+gap) out.push([]);
      out.at(-1).push(item);
      end=Math.max(end,item.b);
    }
    return out;
  }
  function gutter(items) {
    const sorted=items.slice().sort(byColumn);
    let edge=sorted[0].r, best=0, at=0;
    for (let i=1;i<sorted.length;i++) {
      const gap=sorted[i].x-edge;
      if (gap>best && gap>1.08*em) { best=gap;at=i; }
      edge=Math.max(edge,sorted[i].r);
    }
    if (!at) return;
    const left=sorted.slice(0,at), right=sorted.slice(at);
    const tall=a=>Math.max(...a.map(l=>l.b))-Math.min(...a.map(l=>l.y));
    const prose=a=>a.filter(l=>l.r-l.x>12*em).length>=Math.min(2,a.length);
    const menu=a=>a.length>=4 && a.every(l=>l.r-l.x<13*em) && tall(a)>6*em;
    const card=a=>a.length>=3 && a.some(l=>l.r-l.x>13*em) && a.some(l=>/^\p{Ll}/u.test(l.text));
    const columns=left.length>=2 && right.length>=2 && (prose(left) && prose(right) || card(left)&&card(right));
    // Matched rows of short labels and values form a table, not a sidebar.
    const paired=left.length>=3 && Math.abs(left.length-right.length)<=1 &&
      left.filter(l=>right.some(r=>Math.abs(l.mid-r.mid)<.6*em)).length>=.8*left.length;
    const sidebar=!paired && best>3*em && (menu(left)&&prose(right) || menu(right)&&prose(left));
    const wideSplit=!paired && best>6*em && left.length>=1 && right.length>=1;
    if (columns || sidebar || wideSplit) return {left,right,sidebar:sidebar||wideSplit,menu};
  }
  function arrange(items,depth=0) {
    if (!items.length) return [];
    const cut=depth<10 && gutter(items);
    if (cut) {
      const groups=rtl?[cut.right,cut.left]:[cut.left,cut.right];
      const [first,second]=groups.map(g=>cut.sidebar && cut.menu(g)
        ? [g.sort(byRow).map(l=>l.text).join('\t')] : arrange(g,depth+1));
      // Continue a sentence across a newspaper column, never across two UI cards.
      if (!cut.sidebar && first.at(-1)?.length>40 && /\p{L}-?$/u.test(first.at(-1)) &&
          /^\p{Ll}/u.test(second[0]) && !first.at(-1).includes('\t')) {
        const tail=first.pop();
        first.push((tail.endsWith('-')?tail.slice(0,-1):tail+' ')+second.shift());
      }
      return first.concat(second);
    }
    const sections=depth<10 && bands(items,1.45*em);
    if (sections && sections.length>1) return sections.flatMap(g=>arrange(g,depth+1));
    const rows=[];
    for (const item of items.sort(byRow)) {
      let last=rows.at(-1);
      // Buttons are often vertically centred between a label and its help line.
      if (!last || item.mid-last[0].mid>1.12*em ||
          last.some(l=>item.x<l.r && item.r>l.x)) rows.push(last=[]);
      last.push(item);
    }
    const result=[];
    let prev;
    for (const row of rows) {
      row.sort(byColumn);
      if (rtl) row.reverse();
      const line=row[0], text=row.map(s=>s.text).join('\t');
      const aligned=prev && Math.abs((rtl?line.r-prev.r:line.x-prev.x))<2.3*em;
      const close=prev && line.y-prev.b<1.12*em;
      const flow=aligned && close && row.length===1 &&
        !/[.!?:。！？：؟]$/.test(prev.text) && !/^(\d+[.)、]|[•·-])\s*/.test(text) &&
        (/^\p{Ll}/u.test(text) || prev.r-prev.x>16*em || asian && prev.r-prev.x>9*em || rtl);
      if (flow) {
        const first=result.pop();
        result.push(/\p{Ll}-$/u.test(first) && /^\p{Ll}/u.test(text) ?
          first.slice(0,-1)+text : first+(asian?'':' ')+text);
      } else result.push(text);
      prev=row.length===1?line:null;
    }
    return result;
  }
  return arrange(spans).join('\n');
}
module.exports={layout};
