// Node.js 20+   node tests/smoke.cjs [path/to/QingYi]
// Runs the packaged worker and all bundled models locally. No browser or npm dependencies.
'use strict';

const assert = require('node:assert/strict');
const { createHash } = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const root = path.resolve(process.argv[2] || path.join(__dirname, '../QingYi'));
const samples = {
  en: ['Hello, how are you today?', /今天/],
  ja: ['今日はとてもいい天気です。', /天气/],
  ko: ['오늘 날씨가 정말 좋습니다.', /天气/],
  fr: ['Bonjour, comment allez-vous aujourd’hui ?', /今天/],
  de: ['Vielen Dank für Ihre Hilfe.', /谢/],
  es: ['Me gustaría reservar una habitación para dos personas.', /房/],
  ru: ['Спасибо за вашу помощь.', /谢/],
  it: ['Buongiorno, come stai oggi?', /今天/],
  pt: ['Muito obrigado pela sua ajuda.', /谢/],
  ar: ['شكرا جزيلا على مساعدتك.', /谢/],
  vi: ['Chào buổi sáng, hôm nay bạn thế nào?', /今天/]
};

function asset(name) {
  assert.match(name, /^[\w./-]+$/, 'Only local resources are supported');
  assert(!path.isAbsolute(name) && !name.split('/').includes('..'), 'Invalid resource path');
  const file = path.join(root, name);
  const stat = fs.statSync(file, { throwIfNoEntry: false });
  assert(stat?.isFile() && stat.size > 0, 'Missing or empty resource: ' + name);
  return file;
}

const read = name => fs.readFileSync(asset(name));
const source = name => read(name).toString('utf8');
const json = name => JSON.parse(source(name));
const sha256 = bytes => createHash('sha256').update(bytes).digest('hex');

function checkExtension() {
  const m = json('manifest.json');
  assert.equal(m.manifest_version, 3);
  assert(m.permissions.includes('offscreen'));
  assert(m.content_scripts.some(s => s.js.includes('page.js') && s.js.includes('content.js')));
  assert(m.commands['translate-page'] && m.commands.selection);
  const files = new Set([
    m.background.service_worker, ...Object.values(m.icons), ...Object.values(m.action.default_icon),
    ...m.content_scripts.flatMap(s => [...s.js, ...(s.css || [])]),
    'engine.js', 'vendor/bergamot-translator.js', 'vendor/NOTICE.txt', 'vendor/MPL-2.0.txt',
    'lookup.js', 'words/forms.js', 'voice.mjs', 'audio-host.js', 'pronunciation.js',
    'voice/ort.wasm.bundle.min.mjs', 'voice/ort-wasm-simd-threaded.wasm',
    'voice/ort-wasm-simd-threaded.mjs', 'voice/tokenizer.json'
  ]);
  for (const html of [m.action.default_popup, m.options_ui.page, 'offscreen.html']) {
    for (const [, link] of source(html).matchAll(/\b(?:src|href)=["']([^"']+)["']/gi)) {
      files.add(path.posix.join(path.posix.dirname(html), link));
    }
  }
  for (const file of files) {
    if (file.endsWith('.js')) new vm.Script(source(file), { filename: file });
    else asset(file);
  }
  // Mozilla Remote Settings v4.0, decompressed hash from vendor/NOTICE.txt.
  assert.equal(sha256(read('vendor/bergamot.wasm')),
    'f38ef807636a7c994afedaab7ff8ffe0d590d21897f05139f747b80fd7bbe926', 'WASM SHA-256');
  console.log('PASS  Manifest v' + m.version + ', referenced resources, JS syntax and WASM SHA-256');
  for (const [file, expected] of Object.entries(require('../tools/words.json'))) {
    assert.equal(sha256(read('words/'+file)), expected, file);
  }
  for (const [file, expected] of Object.entries({
    'voice/bm_lewis.bin':'b8f671cef828c30e66fdf0b0756a76bba58f6bb3398cbbf27058642acbcedb97',
    'voice/af_heart.bin':'d583ccff3cdca2f7fae535cb998ac07e9fcb90f09737b9a41fa2734ec44a8f0b',
    'voice/model.onnx':'fbae9257e1e05ffc727e951ef9b9c98418e6d79f1c9b6b13bd59f5c9028a1478'
  })) assert.equal(sha256(read(file)), expected, file);
  const water = json('words/w.json').water;
  assert.equal(water.length,4);
  assert(water.every(Boolean) && water[0] !== water[1] && water[2] !== water[3]);
  console.log('PASS  English pronunciation data, UK/US voices and Kokoro model');
}

function checkModels() {
  const catalog = json('catalog.json');
  assert.deepEqual([...QYBundled].sort(), Object.keys(samples).sort(), 'Bundled languages');
  assert.deepEqual(Object.keys(catalog).sort(), Object.keys(QYLanguages).sort(), 'Catalog languages');
  let count = 0;
  for (const code of QYBundled) {
    const { files } = catalog[code];
    assert(files.model && files.lex && (files.vocab || (files.srcvocab && files.trgvocab)), code);
    for (const [key, spec] of Object.entries(files)) {
      const name = 'models/' + code + '/' + key;
      const bytes = read(name);
      assert.equal(bytes.length, spec.size, name + ' size');
      assert.equal(sha256(bytes), spec.hash, name + ' SHA-256');
      count++;
    }
  }
  console.log('PASS  ' + count + ' model files verified against catalog.json (size and SHA-256)');
}

async function main() {
  assert(Number(process.versions.node.split('.')[0]) >= 20, 'Node.js 20+ required');
  checkExtension();
  // Mirror the worker globals used by engine.js. All fetches read files from the extension.
  globalThis.self = globalThis;
  self.location = { href: 'https://extension.invalid/engine.js' };
  globalThis.fetch = async name => new Response(read(name));
  globalThis.importScripts = (...names) => {
    for (const filename of names) vm.runInThisContext(source(filename), { filename });
  };
  importScripts('engine.js');
  checkModels();

  for (const code of QYBundled) {
    const [input, expected] = samples[code];
    const output = await run(code, [input, input]);
    assert.equal(output.length, 2, code + ' batch size');
    assert.equal(output[0], output[1], code + ' inconsistent duplicate inputs');
    assert.notEqual(output[0], input, code + ' unchanged input');
    assert.match(output[0], expected, code + ' unexpected translation: ' + output[0]);
    console.log('PASS  ' + code + ' → zh-Hans  ' + output[0]);
  }
  console.log('PASS  Offline translation for all ' + QYBundled.length + ' bundled languages');
}

main().catch(error => {
  console.error('FAIL  ' + error.message);
  process.exitCode = 1;
});
