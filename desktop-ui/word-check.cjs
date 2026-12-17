// Run with work/desktop-stage/runtime/node.exe work/desktop-ui/word-check.cjs
// Optional first argument: path to the packaged runtime directory.
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const {spawnSync} = require('node:child_process');

if (process.env.QY_WORD_CHECK === 'child') {
  // The voice worker inherits this preload, including the network blockers.
  const block = () => { throw Error('Network access attempted during offline test'); };
  require('node:net').Socket.prototype.connect = block;
  require('node:net').Server.prototype.listen = block;
  require('node:tls').connect = block;
  require('node:dns').lookup = block;
  require('node:dgram').createSocket = block;
  globalThis.fetch = block;
} else {
  const runtime = process.argv[2] ? path.resolve(process.argv[2]) : path.resolve(__dirname, '../desktop-stage/runtime');
  const {word} = require(path.join(runtime, 'word.cjs'));
  function audio(entry) {
    assert.equal(entry.word, 'water');
    const bytes = Buffer.from(entry.wav, 'base64');
    assert.equal(bytes.toString('ascii', 0, 4), 'RIFF');
    assert.equal(bytes.readUInt32LE(4), bytes.length - 8);
    assert.equal(bytes.toString('ascii', 8, 16), 'WAVEfmt ');
    assert.equal(bytes.readUInt32LE(16), 16);
    assert.equal(bytes.readUInt16LE(20), 1);
    assert.equal(bytes.readUInt16LE(22), 1);
    assert.equal(bytes.readUInt32LE(24), 24000);
    assert.equal(bytes.readUInt32LE(28), 48000);
    assert.equal(bytes.readUInt16LE(32), 2);
    assert.equal(bytes.readUInt16LE(34), 16);
    assert.equal(bytes.toString('ascii', 36, 40), 'data');
    assert.equal(bytes.readUInt32LE(40), bytes.length - 44);
    const samples = (bytes.length - 44) / 2;
    assert(Number.isInteger(samples) && samples > 4800 && samples < 96000);
    let peak = 0;
    for (let i = 44; i < bytes.length; i += 2) peak = Math.max(peak, Math.abs(bytes.readInt16LE(i)));
    assert(peak > 12000 && peak < 32767);
    return Math.round(samples / 24);
  }

  (async () => {
    const expected = {word:'water', uk:'ˈwɔːtə', us:'ˈwɔːɾɚ'};
    assert.deepEqual(await word('water'), expected);
    for (const value of ['running', 'API', 'US', "water's", 'test-word', 'Hello']) {
      const entry = await word(value);
      assert.equal(entry.word, value);
      assert(entry.uk && entry.us && !entry.wav);
    }
    for (const value of ['', null, 12, {}, 'two words', '中文', 'zzyzqzz', 'a'.repeat(81), '../water', 'x/y', 'http://x']) {
      assert.equal(await word(value), null);
    }
    assert.equal(await word('water', 'fr'), null);
    console.log('PASS IPA, inflections, abbreviations, compounds and invalid inputs');

    const requests = [
      {text:'water', code:'auto'},
      {text:'water', accent:'uk'},
      {text:'water', accent:'us'},
      {text:'water', accent:'uk'},
      {text:'Where is the nearest train station?', code:'en'},
      {text:'hello!', code:'en'},
      {text:'zzyzqzz', accent:'us'}
    ];
    const input = requests.map((r, i) => JSON.stringify({id:i + 1, ...r}) + '\n').join('');
    const child = spawnSync(path.join(runtime, 'node.exe'), ['-r', __filename, 'service.cjs'], {
      cwd:runtime, windowsHide:true, env:{...process.env, NODE_OPTIONS:'', QY_WORD_CHECK:'child'},
      input, encoding:'utf8', timeout:75000, maxBuffer:2048*1024
    });
    assert.ifError(child.error);
    assert.equal(child.status, 0, child.stderr);
    const rows = child.stdout.trim().split(/\r?\n/).map(s => JSON.parse(s));
    assert.equal(rows.length, requests.length);
    rows.forEach((r,i) => { assert.equal(r.id, i + 1); assert(!r.error, r.error); });
    assert.deepEqual(rows[0].entry, expected);
    assert.equal(rows[0].code, 'en');
    const uk = audio(rows[1].entry), us = audio(rows[2].entry);
    assert(rows[1].entry.wav !== rows[2].entry.wav);
    assert(rows[1].entry.wav === rows[3].entry.wav);
    assert.match(rows[4].translation, /火车站/);
    assert(!rows[4].entry);
    assert.equal(rows[5].entry.uk, 'həˈləʊ');
    assert.equal(rows[6].entry, null);
    console.log('PASS offline speech WAV, UK ' + uk + ' ms, US ' + us + ' ms, cached repeat, translator after audio');
  })().catch(err => { console.error(err); process.exitCode = 1; });
}
