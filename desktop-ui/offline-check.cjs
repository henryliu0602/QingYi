const fs = require('node:fs');
const path = require('node:path');
const {spawn} = require('node:child_process');
const {createInterface} = require('node:readline');
const assert = require('node:assert/strict');
if (process.env.QY_CHECK === 'child') {
  const block=()=>{console.error('Unexpected network request');process.exit(71)};
  require('node:net').Socket.prototype.connect=block;
  require('node:net').Server.prototype.listen=block;
  require('node:tls').connect=block;
  for (const name of ['http','https']) {
    require('node:'+name).request=block;
    require('node:'+name).get=block;
  }
  require('node:dns').lookup=block;
  require('node:dgram').createSocket=block;
  globalThis.fetch=block;
} else {
  const runtime=process.argv[2]?path.resolve(process.argv[2]):path.resolve(__dirname,'../../outputs/轻译桌面版/runtime');
  const take=path.resolve(__dirname,'../desktop-runtime/test');
  const child=spawn(path.join(runtime,'node.exe'),['-r',__filename,'service.cjs'],{
    cwd:runtime,windowsHide:true,stdio:['pipe','pipe','inherit'],env:{...process.env,QY_CHECK:'child',NODE_OPTIONS:''}});
  const rows=createInterface({input:child.stdout,crlfDelay:Infinity})[Symbol.asyncIterator]();
  const cases={en:/火车站/,ja:/天气/,ko:/天气/,ru:/谢/,de:/谢/,fr:/你好/,it:/你好|嗨/,es:/房|预订/,pt:/谢/,vi:/你好/,ar:/好|今天|嗨|嘿/,zh:/识别/,en13:/门/,en17:/世界/};
  (async()=>{
    let id=0;
    for(const [name,match] of Object.entries(cases)) {
      const image=fs.readFileSync(path.join(take,name+'.pgm')).toString('base64');
      for(const code of ['auto',name.slice(0,2)]) {
        child.stdin.write(JSON.stringify({id:++id,image,code})+'\n');
        const row=await rows.next();
        assert(!row.done);
        const r=JSON.parse(row.value);
        console.log(name,code,r.code,r.translation||r.error);
        assert.equal(r.id,id);assert.match(r.translation,match);assert.equal(r.code,name.slice(0,2));
      }
    }
    console.log('PASS',id,'OCR and translation samples without networking');
  })().catch(e=>{process.exitCode=1;console.error(e.message)}).finally(()=>child.stdin.end());
}
