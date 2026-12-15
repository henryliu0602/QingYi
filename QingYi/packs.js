// The only persistent content here is verified translation model data.
globalThis.QYPacks = (() => {
  let opening;
  function store(lang, mode, data) {
    if (!opening) opening = new Promise((resolve, reject) => {
      const r = indexedDB.open('qingyi-language-files', 1);
      r.onupgradeneeded = () => r.result.createObjectStore('packs');
      r.onsuccess = () => resolve(r.result);
      r.onerror = () => reject(r.error);
    });
    return opening.then(db => new Promise((resolve, reject) => {
      const tx = db.transaction('packs', mode === 'get' ? 'readonly' : 'readwrite');
      const s = tx.objectStore('packs');
      const req = mode === 'put' ? s.put(data, lang) : s[mode](lang);
      tx.oncomplete = () => resolve(req.result);
      tx.onabort = () => reject(tx.error);
    }));
  }
  async function check(data, file) {
    if (data?.byteLength !== file.size) throw Error('文件大小不符');
    const hash = new Uint8Array(await crypto.subtle.digest('SHA-256', data));
    if (Array.from(hash, v => v.toString(16).padStart(2,'0')).join('') !== file.hash) {
      throw Error('文件校验失败');
    }
    return data;
  }
  return {store,check};
})();
