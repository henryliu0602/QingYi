"""Install the pinned local speech model, voices, runtime and notices."""
import hashlib
from pathlib import Path
import shutil
import subprocess
import tarfile
import tempfile


KOKORO = ('https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/'
          'resolve/1939ad2a8e416c0acfeecc08a694d14ef25f2231/')
ORT = 'https://raw.githubusercontent.com/microsoft/onnxruntime/v1.22.0/'
DIRECT = {
    'model.onnx': KOKORO + 'onnx/model_quantized.onnx',
    'tokenizer.json': KOKORO + 'tokenizer.json',
    'Apache-2.0.txt': 'https://www.apache.org/licenses/LICENSE-2.0.txt',
    'ort-MIT.txt': ORT + 'LICENSE',
    'ort-ThirdParty.txt': ORT + 'ThirdPartyNotices.txt',
}
ARCHIVES = (
    ('https://registry.npmjs.org/onnxruntime-web/-/onnxruntime-web-1.22.0.tgz',
     'e293551f9d36d003e293d0f2937fee7b3dfdcef76d71d1449b55e2d4157c7aea',
     'package/dist/', ('ort.wasm.bundle.min.mjs', 'ort-wasm-simd-threaded.mjs',
                       'ort-wasm-simd-threaded.wasm')),
    ('https://registry.npmjs.org/kokoro-js/-/kokoro-js-1.2.1.tgz',
     '1f0d0383ef0349af0bd9440d81dc12abbea3a5392eb645283eda876f537f5860',
     'package/voices/', ('af_heart.bin', 'bm_lewis.bin')),
)
SHA256 = {
    'model.onnx': 'fbae9257e1e05ffc727e951ef9b9c98418e6d79f1c9b6b13bd59f5c9028a1478',
    'tokenizer.json': '77a02c8e164413299b4b4c403b14f8e0e1c1b727db4d46a09d6327b861060a34',
    'Apache-2.0.txt': 'cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30',
    'ort-MIT.txt': '2f07c72751aed99790b8a4869cf2311df85a860b22ded05fa22803587a48922c',
    'ort-ThirdParty.txt': 'e9e90971a8e75a9a8ac0c6412e29c1202d079998389915aa485f46c816c3b4cc',
    'ort.wasm.bundle.min.mjs': 'e53392ea5f0e654acf1866c16564b340661ed5d238f692c3c2bd40b940f924a2',
    'ort-wasm-simd-threaded.mjs': '30dd851d9c00622940500f71ddd2ff8820c5cb65270816080175b958705385a8',
    'ort-wasm-simd-threaded.wasm': '71aef04959c5c1b6de461b6538e2058e306610034a85aad2742d0c7fd4533fe4',
    'af_heart.bin': 'd583ccff3cdca2f7fae535cb998ac07e9fcb90f09737b9a41fa2734ec44a8f0b',
    'bm_lewis.bin': 'b8f671cef828c30e66fdf0b0756a76bba58f6bb3398cbbf27058642acbcedb97',
}


def _digest(file):
    sha = hashlib.sha256()
    with file.open('rb') as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            sha.update(block)
    return sha.hexdigest()


def _fetch(url, expected):
    cache = Path(__file__).resolve().parents[1] / '.cache'
    cache.mkdir(exist_ok=True)
    target = cache / expected
    if target.is_file() and _digest(target) == expected:
        return target
    with tempfile.TemporaryDirectory(dir=cache) as tmp:
        raw = Path(tmp) / 'download'
        subprocess.run(['curl', '--disable', '-fsSL', '--proto', '=https',
                        '--proto-redir', '=https', '--retry', '4', '--connect-timeout', '20',
                        '--max-time', '900', '-o', str(raw), url], check=True)
        if _digest(raw) != expected:
            raise ValueError('Unexpected SHA-256 for ' + url)
        raw.replace(target)
    return target


def install_voice(dest, offline):
    """Use a local QingYi directory if supplied. Otherwise fetch pinned assets."""
    if offline is not None:
        for name in SHA256:
            shutil.copyfile(offline / 'voice' / name, dest / name)
    else:
        for name, url in DIRECT.items():
            shutil.copyfile(_fetch(url, SHA256[name]), dest / name)
        for url, sha, prefix, files in ARCHIVES:
            with tarfile.open(_fetch(url, sha), 'r:gz') as archive:
                for name in files:
                    item = archive.getmember(prefix + name)
                    if not item.isfile():
                        raise ValueError('Unexpected archive member ' + item.name)
                    with archive.extractfile(item) as src, (dest / name).open('wb') as out:
                        shutil.copyfileobj(src, out)
    for name, sha in SHA256.items():
        if _digest(dest / name) != sha:
            raise ValueError('Unexpected SHA-256 for voice/' + name)
    print('Verified local speech model, voices, runtime and notices', flush=True)
