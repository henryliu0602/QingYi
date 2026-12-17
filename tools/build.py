"""Build a portable QingYi zip from pinned resources or an offline extension folder."""
import argparse
import concurrent.futures
import hashlib
import json
from pathlib import Path
import re
import shutil
import string
import subprocess
import sys
import tempfile
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED
from voice import install_voice

ROOT = Path(__file__).resolve().parents[1]
EXT = ROOT / 'QingYi'
BASE = 'https://firefox-settings-attachments.cdn.mozilla.net/'
WASM = json.loads((ROOT / 'tools/wasm.json').read_text('utf-8'))['data'][0]
CATALOG = json.loads((EXT / 'catalog.json').read_text('utf-8'))
VERSION = json.loads((EXT / 'manifest.json').read_text('utf-8'))['version']
SOURCES = """
    background.js catalog.json content.js engine.js languages.js manifest.json
    offscreen.html offscreen.js options.css options.html options.js pack-helper.cjs
    packs.js page.js popup.css popup.html popup.js shortcuts.js
    audio-host.js lookup.js pronunciation.js voice.mjs
    words/forms.js words/MISAKI-APACHE-2.0.txt words/MISAKI-NOTICE.txt
    icons/16.png icons/32.png icons/48.png icons/128.png
    vendor/bergamot-translator.js vendor/NOTICE.txt vendor/MPL-2.0.txt vendor/DEPENDENCIES.txt
""".split()
EXTRAS = ['轻译-安装与使用.html', '备用语言包下载助手.cmd', 'PRIVACY.md']


def digest(file):
    h = hashlib.sha256()
    with file.open('rb') as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            h.update(block)
    return h.hexdigest()


def check(file, size, sha):
    if file.stat().st_size != size or digest(file) != sha:
        raise ValueError(f'Unexpected size or SHA-256 for {file.name}')


def assets():
    yield 'vendor/bergamot.wasm', WASM['attachment']
    code = (EXT / 'languages.js').read_text('utf-8')
    bundled = json.loads(re.search(r'QYBundled\s*=\s*Object.freeze\((\[.*?\])\)', code)[1])
    for lang in bundled:
        if not re.fullmatch('[a-z]{2}', lang):
            raise ValueError(lang)
        for name, spec in CATALOG[lang]['files'].items():
            if name not in ('model', 'vocab', 'srcvocab', 'trgvocab', 'lex'):
                raise ValueError(name)
            yield f'models/{lang}/{name}', spec


def download(spec):
    if not re.fullmatch(r'main-workspace/translations-(models|wasm-v2)/[A-Za-z0-9_.-]+', spec['location']):
        raise ValueError('Unexpected Mozilla asset path')
    cache = ROOT / '.cache'
    cache.mkdir(exist_ok=True)
    if not re.fullmatch(r'[a-f0-9]{64}', spec['hash']):
        raise ValueError('Invalid checksum')
    dest = cache / spec['hash']
    if dest.is_file() and digest(dest) == spec['hash']:
        return dest
    with tempfile.TemporaryDirectory(dir=cache) as td:
        temp = Path(td) / 'download'
        subprocess.run(['curl', '--disable', '-fsS', '--proto', '=https', '--retry', '4',
                        '--connect-timeout', '20', '--max-time', '300', '-o', str(temp),
                        BASE + spec['location']], check=True)
        check(temp, spec['size'], spec['hash'])
        temp.replace(dest)
    return dest


def install_asset(item, folder, offline):
    name, spec = item
    dest = folder / name
    dest.parent.mkdir(parents=True, exist_ok=True)
    wasm = name.endswith('.wasm')
    if offline:
        shutil.copyfile(offline / name, dest)
    else:
        raw = download(spec)
        if wasm:
            try:
                from compression import zstd
            except ImportError:
                subprocess.run(['zstd', '-d', '-q', str(raw), '-o', str(dest)], check=True)
            else:
                dest.write_bytes(zstd.decompress(raw.read_bytes()))
        else:
            shutil.copyfile(raw, dest)
    if wasm:
        check(dest, WASM['decompressedSize'], WASM['decompressedHash'])
    else:
        check(dest, spec['size'], spec['hash'])
    print('Verified', name, flush=True)


def pronunciations(folder, offline):
    words, voice = folder / 'words', folder / 'voice'
    expected = json.loads((ROOT / 'tools/words.json').read_text('utf-8'))
    if sorted(expected) != [letter + '.json' for letter in string.ascii_lowercase]:
        raise ValueError('Unexpected dictionary manifest')
    if offline:
        for name in expected:
            shutil.copyfile(offline / 'words' / name, words / name)
    else:
        subprocess.run([sys.executable, str(ROOT / 'tools/ipa/generate.py'), str(words)], check=True)
    for name, sha in expected.items():
        if digest(words / name) != sha:
            raise ValueError('Unexpected pronunciation data in ' + name)
    voice.mkdir()
    install_voice(voice, offline)
    return ['QingYi/words/' + n for n in expected] + [
        'QingYi/voice/' + name for name in (
            'model.onnx', 'tokenizer.json', 'af_heart.bin', 'bm_lewis.bin', 'Apache-2.0.txt',
            'ort-MIT.txt', 'ort-ThirdParty.txt', 'ort.wasm.bundle.min.mjs',
            'ort-wasm-simd-threaded.mjs', 'ort-wasm-simd-threaded.wasm')]


def pack(folder, files, output):
    checks = ''.join(f'{digest(folder / name)}  {name}\n' for name in files)
    (folder / 'CHECKSUMS.txt').write_bytes(checks.encode())
    with ZipFile(output, 'w') as archive:
        for name in files + ['CHECKSUMS.txt']:
            info = ZipInfo(name, date_time=(2026, 12, 16, 0, 0, 0))
            info.create_system = 3
            info.external_attr = 0o100644 << 16
            archive.writestr(info, (folder / name).read_bytes(), compress_type=ZIP_DEFLATED, compresslevel=6)
    with ZipFile(output) as archive:
        failed = archive.testzip()
        if failed:
            raise ValueError('ZIP integrity check failed at ' + failed)


def preserve_release_endings(folder):
    # Git checks out text with LF. Match the existing v1.2.1 ZIP byte for byte.
    catalog = folder / 'catalog.json'
    catalog.write_bytes(catalog.read_text('utf-8').replace('\n', '\r\n').encode())
    for name in ('background.js', 'content.js', 'manifest.json', 'offscreen.html',
                 'offscreen.js', 'pack-helper.cjs'):
        file = folder / name
        file.write_bytes(file.read_text('utf-8').removesuffix('\n').encode() + b'\r\n')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--from-dir', type=Path, help='read all models and WASM from this QingYi folder without networking')
    args = parser.parse_args()
    if not re.fullmatch(r'\d+\.\d+\.\d+', VERSION) or VERSION != (ROOT / 'release/VERSION').read_text().strip():
        raise ValueError('Manifest and release versions must match')
    if digest(EXT / 'vendor/bergamot-translator.js') != 'faff1ef6285b0d26f01787776fd49299dfb756ecb9688aa990c250e66797b47d':
        raise ValueError('Unexpected Bergamot JS hash')
    dist = ROOT / 'dist'
    dist.mkdir(exist_ok=True)
    filename = f'QingYi-{VERSION}-offline.zip'
    with tempfile.TemporaryDirectory(dir=dist) as temp:
        temp = Path(temp)
        folder = temp / 'QingYi'
        names = EXTRAS + [f'QingYi/{name}' for name in SOURCES]
        for name in names:
            (temp / name).parent.mkdir(exist_ok=True, parents=True)
            shutil.copyfile(ROOT / name, temp / name)
        if VERSION == '1.2.1':
            preserve_release_endings(folder)
        names.extend(pronunciations(folder, args.from_dir))
        jobs = list(assets())
        with concurrent.futures.ThreadPoolExecutor(4) as pool:
            list(pool.map(lambda item: install_asset(item, folder, args.from_dir), jobs))
        subprocess.run(['node', '--check', str(folder / 'voice.mjs')], check=True)
        subprocess.run(['node', str(ROOT / 'tests/smoke.cjs'), str(folder)], check=True)
        pack(temp, sorted(names + ['QingYi/' + name for name, _ in jobs]), temp / filename)
        (temp / filename).replace(dist / filename)
    result = f'{digest(dist / filename)}  {filename}\n'
    (dist / 'SHA256SUMS.txt').write_bytes(result.encode())
    print(result, end='')


if __name__ == '__main__':
    main()
