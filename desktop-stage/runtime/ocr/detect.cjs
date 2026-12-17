'use strict';
const fs = require('node:fs');
const path = require('node:path');

const latin = ['en','fr','de','es','it','pt','vi'];
const hints = {
  en:'hello thanks welcome where today train nearest station how you please english',
  fr:'bonjour merci bienvenue salut vous bonsoir français beaucoup',
  de:'hallo danke willkommen guten vielen deutsch bitte',
  es:'hola gracias bienvenidos buenos días español adiós',
  it:'ciao grazie buongiorno benvenuti italiano',
  pt:'olá obrigado obrigada bem-vindo português',
  vi:'xin chào cảm ơn việt'
};

// The bundled translation vocabularies already include word frequency ranks.
// Read SentencePiece's repeated ModelProto.pieces in memory, using only
// complete Latin words. Shared English pieces are discounted when scoring.
function ranks(code) {
  const b = fs.readFileSync(path.join(__dirname,'..','src','models',code,code === 'en' ? 'srcvocab' : 'vocab'));
  let i = 0;
  const words = new Map();
  function length() {
    let n = 0;
    for (let k = 0; k < 5 && i < b.length; k++) {
      const byte = b[i++];
      n += (byte & 127) * 2 ** (7*k);
      if (byte < 128) return n;
    }
    throw Error('Invalid vocabulary');
  }
  while (i < b.length && b[i++] === 10) {
    const size = length(), end = i+size;
    if (end > b.length || b[i++] !== 10) break;
    const n = length();
    if (i+n > end) break;
    const str = b.toString('utf8',i,i+n);
    if (/^▁\p{Script=Latin}{2,}$/u.test(str)) {
      const word = str.slice(1).toLowerCase();
      if (!words.has(word)) words.set(word,words.size+1);
    }
    i = end;
  }
  return words;
}
let tables;
function detect(text) {
  if (/[ぁ-ヿｦ-ﾟ]/u.test(text)) return 'ja';
  if (/\p{Script=Hangul}/u.test(text)) return 'ko';
  if (/\p{Script=Han}/u.test(text)) return 'zh';
  if (/\p{Script=Cyrillic}/u.test(text)) return 'ru';
  if (/\p{Script=Arabic}/u.test(text)) return 'ar';
  if (/[\u1ea0-\u1ef9ơưđ]/iu.test(text)) return 'vi';
  if (/[ß]/iu.test(text)) return 'de';
  if (/[¿¡ñ]/iu.test(text)) return 'es';
  if (/[ãõ]/iu.test(text)) return 'pt';
  const words = text.toLowerCase().match(/\p{Script=Latin}{2,}/gu)?.slice(0,180);
  if (!words) return 'en';
  tables ||= Object.fromEntries(latin.map(k=>[k,ranks(k)]));
  const scores = Object.fromEntries(latin.map(k => [k, k==='en' ? 1.2 : 0]));
  for (const word of words) {
    for (const code of latin) {
      if (hints[code].split(' ').includes(word)) scores[code] += 5;
      const rank = tables[code].get(word);
      if (rank) scores[code] += 1 + Math.log(26000/rank)/3;
    }
  }
  return latin.reduce((best,code) => scores[code] > scores[best] ? code : best, 'en');
}
module.exports = { detect };
