// Offline pronunciation for regular English inflections. Never reuse the
// other accent's phones. Direct dictionary readings always take precedence.
(() => {
  'use strict';
  const irregularPast = new Set(('arise awake be bear beat become begin bend bet bite bleed blow break bring build buy catch choose come cost cut deal dig do draw drink drive eat fall feed feel fight find fly forget forgive freeze get give go grow have hear hide hit hold hurt keep know lay lead leave lend let lose make mean meet pay put read ride ring rise run say see sell send set shake shine shoot show shut sing sit sleep speak spend stand steal swim take teach tell think throw understand wake wear win write').split(' '));
  const sibilant = /[szʃʒʧʤ]$/u;
  const voiceless = /[pkftθsʃʧ]$/u;
  const plurals = new Set(['men', 'women', 'children', 'feet', 'teeth', 'mice', 'geese','child','foot','tooth','mouse','goose','woman']);
  function read(dict, key) {
    if (!Object.hasOwn(dict, key)) return null;
    const r = dict[key];
    return Array.isArray(r) && r.length === 4 ? r : null;
  }
  function stems(word) {
    if (word.endsWith("'s")) return ['possessive', [word.slice(0,-2)]];
    if (word.endsWith('ing') || word.endsWith('ed')) {
      const kind = word.endsWith('ing') ? 'ing' : 'ed';
      const base = word.slice(0,-kind.length);
      if (!/[aeiouy]/.test(base)) return [kind, []];
      if (kind==='ed' && (base.length < 3 && !/^(?:[dtlv]i|us|ow|ag|ax|ic|ey|dy)$/.test(base) || /^(went|ate|gave|knew|drew|wrote)$/.test(base))) return [kind, []];
      if (kind==='ing' && /^(?:sing|bring|ring|swing|wing|cling|fling|wring|string|spring|sting|hang|bang)$/.test(base)) return [kind, [base]];
      if (kind === 'ing' && /^(?:d|l|t|v|unt|overl)y$/.test(base)) return [kind, [base.slice(0,-1)+'ie']];
      if (kind === 'ed' && /[^aeiou]i$/.test(base)) {
        const y = base.slice(0,-1)+'y';
        return [kind, base.length>2 ? [y,base+'e'] : [base+'e',y]];
      }
      if (kind==='ed' && /[^aeiou]y$/.test(base)) return [kind, []];
      if (kind==='ing' && /[^eoy]e$/.test(base) && !/^(?:be|age|dye|singe|queue|shoe)$/.test(base)) return [kind, []];
      if (/([aeiou])([bdgmnprt])\2$/.test(base) || /(?:travell|cancell|mod[ae]ll|labell|diall|signall|quarrell|counsell|marvell)$/.test(base)) {
        return [kind,[base.slice(0,-1),base]];
      }
      if (/ck$/.test(base)) return [kind,[base,base.slice(0,-1)]];
      const silentE = /(?:[aeiouy][bcdfgklmnprstvz]|[nrl]g|[cszvx]h?|[aeiou]th|[aeiou][aeiou])$/.test(base);
      return [kind, silentE ? [base+'e',base] : [base,base+'e']];
    }
    if (word.endsWith('s') && !word.endsWith('ss')) {
      const direct=word.slice(0,-1);
      if (word.endsWith('ies') && word.length>4 && /[^aeiou]ies$/.test(word))
        return ['s',[word.slice(0,-3)+'y',direct]];
      if (/(?:s|x|z|sh|ch|o)es$/.test(word))
        return ['s',[word.slice(0,-2),direct]];
      if (/[^aeiou]ys$/.test(word)) return ['s',[]];
      return ['s',[direct]];
    }
    return ['',[]];
  }
  function addEnding(base, kind, ipa, phones, us) {
    const verbal = kind==='ing' || kind==='ed';
    // Verb readings that differ from the default noun or adjective.
    if (verbal && base==='live') [ipa, phones] = ['lɪv','lˈɪv'];
    if (verbal && /^(?:close|use|abuse|house|excuse)$/.test(base)) {
      ipa = ipa.replace(/s$/, 'z');
      phones = phones.replace(/s$/, 'z');
    }
    const weak = us ? 'ᵻ' : 'ɪ';
    let orth, raw;
    if (kind==='ing') { orth=raw='ɪŋ'; }
    else if (kind==='ed') {
      if (/[td]$/.test(phones)) { orth='ɪd'; raw=weak+'d'; }
      else orth=raw=voiceless.test(phones)?'t':'d';
    } else if (sibilant.test(phones)) { orth='ɪz'; raw=weak+'z'; }
    else orth=raw=voiceless.test(phones)?'s':'z';
    if (orth.startsWith('ɪ')) {
      if (!us && /r$/.test(base) && /[əː]$/.test(phones)) { ipa+='r'; phones+='ɹ'; }
      if (us && ipa.endsWith('ɚ')) ipa=ipa.slice(0,-1)+'ər';
      if (!/[ˈˌ]/.test(ipa)) ipa='ˈ'+ipa;
    }
    return [ipa+orth,phones+raw];
  }
  globalThis.QYForms = (word, dict) => {
    if (typeof word!=='string'||!dict||word.length>80||!/^[a-z]+(?:[-'][a-z]+)*$/.test(word)) return null;
    const original = read(dict,word);
    if (original && original.every(Boolean)) return original;
    const result = original ? original.slice() : ['','','',''];
    if (word.length<4) return original;
    const [kind,candidates] = stems(word);
    for (const base of candidates) {
      if (base.length<3 && !(base==='go' || base==='do' || base==='be')) continue;
      if (kind==='ed' && irregularPast.has(base) || kind==='s' && plurals.has(base)) break;
      if (kind==='s' && /[ptk]s$/.test(base) && word===base+'es') continue;
      const entry = read(dict,base);
      if (!entry) continue;
      for (let i=0;i<2;i++) {
        if (result[i] || !entry[i] || !entry[i+2]) continue;
        [result[i],result[i+2]] = addEnding(base,kind,entry[i],entry[i+2],i===1);
      }
      break;
    }
    return result.some(Boolean) ? result : null;
  };
})();
