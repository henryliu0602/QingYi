// Load only the initials needed for recent single-word lookups. These
// dictionaries and the phonemes used for speech stay in the extension.
(() => {
  'use strict';
  const cache=new Map();
  function table(letter) {
    if (!cache.has(letter)) {
      if (cache.size>=4) cache.delete(cache.keys().next().value);
      const result=fetch(chrome.runtime.getURL('words/'+letter+'.json'))
        .then(r=>{if (!r.ok) throw Error('Missing dictionary');return r.json();})
        .catch(err=>{cache.delete(letter);throw err;});
      cache.set(letter,result);
    }
    return cache.get(letter);
  }

  async function read(word) {
    if (/^(?:AI|US|UK|USA|EU|IT|ID|PDF|UI|USB|CPU|GPU|API|PC|BBC|CEO|TV|VIP|CV|MBA|FBI|GPS|IP|DNA|RNA|GPT|URL|HTML|CSS)$/u.test(word)) {
      const letters=Array.from(word);
      const spoken=letters.map(c=>({
        A:'A',B:'bi',C:'si',D:'di',E:'i',F:'ɛf',G:'ʤi',H:'Aʧ',I:'I',K:'kA',L:'ɛl',
        M:'ɛm',N:'ɛn',O:'O',P:'pi',R:'ɑɹ',S:'ɛs',T:'ti',U:'ju',V:'vi'
      })[c]);
      const ipa=letters.map(c=>({
        A:'eɪ',B:'biː',C:'siː',D:'diː',E:'iː',F:'ef',G:'dʒiː',H:'eɪtʃ',I:'aɪ',K:'keɪ',L:'el',
        M:'em',N:'en',O:'oʊ',P:'piː',R:'ɑːr',S:'es',T:'tiː',U:'juː',V:'viː'
      })[c]);
      if (spoken.every(Boolean)) {
        const us=ipa.join(' '),raw=spoken.join(' ');
        return [us.replaceAll('oʊ','əʊ').replaceAll('ɑːr','ɑː'),us,
          raw.replaceAll('O','Q').replaceAll('ɑɹ','ɑː').replaceAll('i','iː').replaceAll('u','uː'),raw];
      }
    }
    const key=word.toLowerCase();
    const entry=QYForms(key,await table(key[0]));
    if (entry?.every(Boolean)) return entry;
    // Keep accents separate when combining familiar hyphenated words.
    const parts=key.split('-');
    if (parts.length<2 || parts.length>4) return entry;
    const pieces=await Promise.all(parts.map(read));
    if (pieces.some(p=>!p)) return entry;
    return [0,1,2,3].map(i=>entry?.[i] ||
      (pieces.every(p=>p[i]) ? pieces.map(p=>p[i]).join(' ') : ''));
  }

  globalThis.QYLookup=async ({cmd,word,accent,source,lang})=>{
    if (typeof word!=='string' || word.length>80 || !/^[A-Za-z]+(?:[-'][A-Za-z]+)*$/.test(word)) return null;
    if (cmd==='word-info') {
      if (source!=='auto' && source!=='en') return null;
      if (source==='auto') {
        const hint=normalize(typeof lang==='string'?lang:'');
        const match=common.find(([pattern])=>pattern.test(word));
        if (match && match[1]!=='en') return null;
        if (!match && ['fr','it','de','es','pt','vi','nl','pl','tr','id','ms','sv','da','fi','nb','ro','cs','sk','ca','tl','hu','hr'].includes(hint)) return null;
      }
      const row=await read(word);
      if (row) return {ipa:row.slice(0,2)};
      if (source==='en' || normalize(lang)==='en') return {ipa:['','']};
      return null;
    }
    if (cmd==='word-audio' && ['gb','us'].includes(accent)) {
      const row=await read(word);
      const phones=row?.[accent==='gb'?2:3];
      if (!phones) return {missing:true};
      await openEngine();
      return chrome.runtime.sendMessage({cmd:'synthesize',phones,accent});
    }
    return null;
  };
})();
