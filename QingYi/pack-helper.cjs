// Optional CLI download helper. No elevated privileges or npm packages needed.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const read = require('node:readline/promises');
const crypto = require('node:crypto');
const {spawn} = require('node:child_process');
const os = require('node:os');
require('./languages.js');
const catalog = require('./catalog.json');

// Persist completed byte ranges for this run. Only retry a missing range.
async function fetchFile(file, temp) {
  const url='https://firefox-settings-attachments.cdn.mozilla.net/'+file.location;
  const exe=process.platform==='win32' ? path.join(process.env.SystemRoot,'System32','curl.exe') : 'curl';
  const block=2*1024*1024, ranges=Math.ceil(file.size/block);
  const output=Buffer.alloc(file.size);
  let next=0, done=0, failed=false;
  async function worker(slot) {
    const dest=path.join(temp,'part-'+slot);
    try {
      while(!failed && next<ranges) {
        const index=next++, start=index*block, end=Math.min(file.size,start+block)-1;
        for (let attempt=0;attempt<4;attempt++) {
          const status=await new Promise((resolve,reject)=>{
            const p=spawn(exe,['--disable','--fail','--silent','--show-error','--proto','=https',
              '--connect-timeout','20','--speed-limit','1000','--speed-time','35','--max-time','300',
              '--range',start+'-'+end,'--output',dest,url],{windowsHide:true,stdio:['ignore','ignore','inherit']});
            p.on('error',reject);
            p.on('close',resolve);
          });
          if(status===0 && fs.statSync(dest).size===end-start+1) {
            fs.readFileSync(dest).copy(output,start);
            done+=end-start+1;
            process.stdout.write('   '+Math.floor(done*100/file.size)+'%  ');
            break;
          }
          if(attempt===3) throw Error('未能下载完整文件，请检查网络或换一个网络再运行。');
          console.log('   正在重试…');
          await new Promise(r=>setTimeout(r,1500*(1+attempt)));
        }
      }
    } catch(e) {failed=true;throw e;}
    finally {if(fs.existsSync(dest)) fs.unlinkSync(dest);}
  }
  const results=await Promise.allSettled(Array.from({length:Math.min(4,ranges)},(_,i)=>worker(i)));
  if (failed) throw results.find(x=>x.status==='rejected').reason;
  return output;
}

async function main() {
  const codes = Object.keys(catalog).filter(k=>!QYBundled.includes(k));
  console.log('\n   轻译   /   备用语言包下载助手\n');
  console.log('   只下载你指定的语言包，不会修改浏览器设置。');
  console.log('   下载完成后，在轻译的「离线语言包」页点击「导入语言包」。\n');
  for (let i=0;i<codes.length;i+=3) {
    console.log('   '+codes.slice(i,i+3).map(c=>c+'  '+QYLanguages[c]+' '.repeat(Math.max(1,22-2*QYLanguages[c].length))).join(''));
  }
  const rl = read.createInterface({input:process.stdin,output:process.stdout});
  let code;
  try {
    const answer = (process.argv[2] || await rl.question('\n   请输入两位语言代码（如 th）或中文语言名称，再按回车  ')).toLowerCase().trim();
    code=codes.find(c=>c===answer || QYLanguages[c]===answer);
  } finally {rl.close();}
  if (!code) throw Error('请输入列表中的语言代码。');
  const output=path.resolve(__dirname,'..','QingYi-'+code+'.qypack');
  const parts=[Buffer.from('QY01'+code,'ascii')];
  const specs=catalog[code].files;
  const keys=Object.keys(specs).sort();
  const tmp=fs.mkdtempSync(path.join(os.tmpdir(),'QingYi-'));
  try {
    for (const [i,k] of keys.entries()) {
      const file=specs[k];
      if (!/^main-workspace\/translations-models\/[a-zA-Z0-9_.-]+$/.test(file.location)) throw Error('文件地址无效。');
      console.log('\n   '+QYLanguages[code]+'   '+(i+1)+' / '+keys.length+'   '+(file.size/1e6).toFixed(1)+' MB');
      const data=await fetchFile(file,tmp);
      if(crypto.createHash('sha256').update(data).digest('hex')!==file.hash) throw Error('语言包校验不通过，请重试。');
      parts.push(data);
    }
    const full=Buffer.concat(parts);
    if(fs.existsSync(output)){
      if (!full.equals(fs.readFileSync(output))) throw Error('已有同名的不同文件，请先移走它再下载。');
    } else fs.writeFileSync(output,full,{flag:'wx'});
    console.log('\n   文件校验通过，已保存到\n   '+output+'\n\n   请在插件「离线语言包」页面点击「导入语言包」，选择上面的文件。\n');
  } finally {
    fs.rmdirSync(tmp);
  }
}
main().catch(err=>{console.error('\n   '+err.message+'\n');process.exitCode=1;});
