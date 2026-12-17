from pathlib import Path
import hashlib, shutil, json, zipfile, re
here=Path(__file__).resolve().parent
work=here.parent
outputs=work.parent/'outputs'
stage=work/'desktop-stage'
target=outputs/'轻译桌面版'
runtime=stage/'runtime'
sha=lambda b:hashlib.sha256(b).hexdigest()
with (runtime/'tessdata.json').open(encoding='utf-8') as f:
    data=json.load(f)
for n,r in data['files'].items():
    model=runtime/'tessdata'/n if n!='LICENSE' else runtime/'TESSDATA-LICENSE.txt'
    assert sha(model.read_bytes())==r['sha256']
catalog=json.loads((runtime/'src/catalog.json').read_bytes())
files=[stage/'轻译.exe']
for code in (runtime/'src/models').iterdir():
    for name,spec in catalog[code.name]['files'].items():
        f=code/name
        assert f.stat().st_size==spec['size'] and sha(f.read_bytes())==spec['hash']
        files.append(f)
assert len(files)==35
files+=[p for p in (runtime/'tessdata').glob('*.traineddata')]
assert len(files)==47
for directory,names in [
    ('','node.exe NODE-LICENSE.txt service.cjs word.cjs TESSDATA-LICENSE.txt tessdata.json'),
    ('src','catalog.json languages.js packs.js engine.js'),
    ('src','audio-host.js background.js content.js lookup.js manifest.json offscreen.html offscreen.js options.css options.html options.js pack-helper.cjs page.js popup.css popup.html popup.js pronunciation.js shortcuts.js voice.mjs'),
    ('src/icons','16.png 32.png 48.png 128.png'),
    ('src/words','forms.js MISAKI-APACHE-2.0.txt MISAKI-NOTICE.txt '+' '.join(chr(n)+'.json' for n in range(97,123))),
    ('src/voice','af_heart.bin Apache-2.0.txt bm_lewis.bin model.onnx ort-MIT.txt ort-ThirdParty.txt ort-wasm-simd-threaded.mjs ort-wasm-simd-threaded.wasm ort.wasm.bundle.min.mjs tokenizer.json'),
    ('src/vendor','bergamot-translator.js bergamot.wasm DEPENDENCIES.txt MPL-2.0.txt NOTICE.txt'),
    ('ocr','LICENSE NOTICE.txt detect.cjs layout.cjs paper.cjs recognize.cjs tesseract-core-lstm.js tesseract-core-lstm.wasm tesseract-core-simd-lstm.js tesseract-core-simd-lstm.wasm')]:
    files.extend(runtime/directory/n for n in names.split())
live=runtime/'live'
caption_files=json.loads((here/'caption-files.json').read_text('utf-8'))
for name,expected in caption_files.items():
    f=live/name
    assert f.resolve().is_relative_to(live.resolve()) and sha(f.read_bytes())==expected, f
    files.append(f)
files.extend(live/name for name in ['listen.cjs','package.json','package-lock.json','NOTICE.txt',
    'sherpa-onnx-LICENSE.txt','X-ASR-LICENSE.txt','onnxruntime-LICENSE.txt','onnxruntime-ThirdPartyNotices.txt'])
# npm may also install examples and unrelated bindings. Package only the audited ASR files.
assert {f for f in files[1:] if live not in f.parents}=={f for f in runtime.rglob('*') if f.is_file() and live not in f.parents}
assert sha((runtime/'node.exe').read_bytes())=='3602f2bb1a10f2cbab4c36886218a33c1ab3db87290e73b033c46c77147d0237'
assert sha((runtime/'src/voice/model.onnx').read_bytes())=='fbae9257e1e05ffc727e951ef9b9c98418e6d79f1c9b6b13bd59f5c9028a1478'
manifest=json.loads((runtime/'src/manifest.json').read_bytes())
assert manifest['version']=='1.4.0' and manifest['permissions']==['storage','contextMenus','offscreen']
assert all((runtime/'src'/name).is_file() for name in manifest['content_scripts'][0]['js'])
assert (stage/'轻译.exe').read_bytes()[:2]==b'MZ'
(stage/'使用说明.txt').write_bytes((here/'Guide.txt').read_text('utf-8').replace('\n','\r\n').encode('utf-8-sig'))
files.append(stage/'使用说明.txt')
for f in files:
    if f.suffix.lower() in ['.js','.cjs','.mjs','.json','.txt','.css','.html']:
        assert not re.search(rb'(?i)(?:[cd]:[/\\](?:Users|codex)|github_pat_|ghp_[a-zA-Z0-9]{30})', f.read_bytes()),f
hashes={f.relative_to(stage).as_posix():sha(f.read_bytes()) for f in sorted(files)}
(stage/'CHECKSUMS.txt').write_bytes(''.join(h+'  '+name+'\n' for name,h in hashes.items()).encode())
files.append(stage/'CHECKSUMS.txt')
zname='QingYi-1.5.0-Windows-x64.zip'
outputs.mkdir(parents=True,exist_ok=True)
temp=outputs/(zname+'.partial')
with zipfile.ZipFile(temp,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=6) as z:
    for f in sorted(files):
        z.write(f,(Path(target.name)/f.relative_to(stage)).as_posix())
with zipfile.ZipFile(temp) as z:
    assert len(z.infolist())==len(files)
    # Read back every decompressed member without duplicating the model files on disk.
    for path,expected in hashes.items():
        assert sha(z.read(target.name+'/'+path))==expected,path
    assert z.read(target.name+'/CHECKSUMS.txt')==(stage/'CHECKSUMS.txt').read_bytes()
temp.replace(outputs/zname)
for f in files:
    output=target/f.relative_to(stage)
    if not output.exists() or sha(output.read_bytes())!=sha(f.read_bytes()):
        output.parent.mkdir(exist_ok=True,parents=True)
        shutil.copyfile(f,output)
for path,expected in hashes.items():
    assert sha((target/path).read_bytes())==expected,path
digest_hash=hashlib.sha256()
with (outputs/zname).open('rb') as f:
    for chunk in iter(lambda:f.read(2**20),b''):digest_hash.update(chunk)
digest=digest_hash.hexdigest()
(outputs/(zname+'.sha256')).write_bytes((digest+'  '+zname+'\n').encode())
print('All files verified:',len(files),'ZIP', (outputs/zname).stat().st_size,digest)
