const fs=require('node:fs'),path=require('node:path');
const root=path.resolve(__dirname,'../desktop-stage/runtime/ocr');
const file=path.join(root,'recognize.cjs');
const code=fs.readFileSync(file,'utf8').replace('api.Recognize(null);', 'api.Recognize(null);if(process.env.DUMP) console.log(api.GetTSVText(0));');
new Function('require','__dirname','module',code+'\n module.exports={prepare,moduleForOCR,readOnce,recognize}')(require('node:module').createRequire(file),root,module);
(async()=>{
 const encoded=fs.readFileSync(0,'ascii').trim(),{prepare,moduleForOCR,readOnce,recognize}=module.exports;
 await moduleForOCR();
 for(let m of process.argv.slice(2)) {
   const data=isNaN(+m)?await recognize(encoded,m):readOnce(prepare(encoded),'en',+m);
   if(!process.env.DUMP)console.log(m,data.confidence,data.code,data.source);
 }
})()
