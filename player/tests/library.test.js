// Run with: node --test player/tests/*.test.js
'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
require('../library.js');
const lib = globalThis.TuneLibrary;

const latin = (s) => [...s].map((c) => c.charCodeAt(0));
const size32 = (n) => [n >>> 24, (n >> 16) & 255, (n >> 8) & 255, n & 255];
const syncsafe = (n) => [(n >> 21) & 127, (n >> 14) & 127, (n >> 7) & 127, n & 127];
const frame = (id, body, size = size32) => [...latin(id), ...size(body.length), 0, 0, ...body];
const id3 = (version, frames, flags = 0) => Uint8Array.from([...latin('ID3'), version, 0, flags, ...syncsafe(frames.length), ...frames]);

test('files are placed by the player folder they came from', () => {
  assert.deepEqual(lib.place('Walkman backup/MUSIC/Artist/Song.mp3'), { area: 'Music', folder: 'Artist', file: 'Song.mp3' });
  assert.deepEqual(lib.place('AudioBooks/Tolkien/01.mp3'), { area: 'Audiobooks', folder: 'Tolkien', file: '01.mp3' });
  assert.deepEqual(lib.place('x\\Record\\Voice\\VR0001.WAV'), { area: 'Recordings', folder: 'Voice', file: 'VR0001.WAV' });
  assert.deepEqual(lib.place('Song.mp3'), { area: 'Music', folder: '', file: 'Song.mp3' });
  assert.equal(lib.place('constructor/Song.mp3').folder, 'constructor');
});

test('titles are guessed from names without video-site noise', () => {
  assert.deepEqual(lib.fromName('Some Band - A Song [Official Video].mp3'), { artist: 'Some Band', title: 'A Song', track: 0 });
  assert.deepEqual(lib.fromName('03 - A_Song.mp3'), { artist: '', title: 'A Song', track: 3 });
  assert.deepEqual(lib.fromName('Song (Live).mp3'), { artist: '', title: 'Song (Live)', track: 0 });
  assert.equal(lib.fromName('01.mp3').title, '01');
  assert.equal(lib.fromName('(Official Video).mp3').title, '(Official Video).mp3');
});

test('ID3v2.3, v2.4 and v2.2 tags are read in every text encoding', () => {
  const utf16 = [1, 0xff, 0xfe, ...Buffer.from('Äiti', 'utf16le')];
  const v3 = lib.parseId3(id3(3, [...frame('TIT2', utf16), ...frame('TPE1', [0, ...latin('Björk')]), ...frame('TRCK', [0, ...latin('4/12')])]));
  assert.deepEqual(v3, { title: 'Äiti', artist: 'Björk', album: '', track: 4 });
  const v4 = lib.parseId3(id3(4, frame('TALB', [3, ...Buffer.from('Ä'.repeat(100))], syncsafe)));
  assert.equal(v4.album, 'Ä'.repeat(100));
  assert.equal(lib.parseId3(id3(2, [...latin('TT2'), 0, 0, 4, 0, ...latin('Old')])).title, 'Old');
});

test('unsynchronised tags are restored', () => {
  const body = [1, 0xff, 0x00, 0xfe, ...Buffer.from('Hi', 'utf16le')];
  const frames = [...latin('TIT2'), ...size32(body.length - 1), 0, 0, ...body];
  assert.equal(lib.parseId3(id3(3, frames, 0x80)).title, 'Hi');
});

test('damaged tags never throw', () => {
  const good = id3(3, frame('TIT2', [0, ...latin('Title')]));
  for (let end = 0; end < good.length; end++) lib.parseId3(good.subarray(0, end));
  const huge = id3(3, [...latin('TIT2'), 255, 255, 255, 255, 0, 0, 0]);
  assert.equal(lib.parseId3(huge).title, '');
});

test('ID3v1 is used when there is no ID3v2', async () => {
  const end = new Uint8Array(128);
  end.set(latin('TAGOld title'));
  end.set(latin('Someone'), 33);
  assert.deepEqual(await lib.readTags(new Blob([new Uint8Array(300), end])), { title: 'Old title', artist: 'Someone', album: '', track: 0 });
});

const COEFFICIENTS = [[256, 0], [512, -256], [0, 0], [192, 64], [240, 0], [460, -208], [392, -232]];
function adpcmFile(blocks) {
  const data = blocks.flat();
  const out = Buffer.alloc(78 + data.length);
  out.write('RIFF', 0); out.writeUInt32LE(70 + data.length, 4); out.write('WAVEfmt ', 8); out.writeUInt32LE(50, 16);
  [2, 1].forEach((v, i) => out.writeUInt16LE(v, 20 + i * 2));
  out.writeUInt32LE(22050, 24); out.writeUInt32LE(11155, 28);
  [blocks[0].length, 4, 32, (blocks[0].length - 7) * 2 + 2, 7].forEach((v, i) => out.writeUInt16LE(v, 32 + i * 2));
  COEFFICIENTS.flat().forEach((v, i) => out.writeInt16LE(v, 42 + i * 2));
  out.write('data', 70); out.writeUInt32LE(data.length, 74); out.set(data, 78);
  return new Uint8Array(out);
}

test('voice recordings are recognised and decoded', () => {
  // Predictor 0, delta 16, samples 100 then 50, then nibbles +1 and -1.
  const file = adpcmFile([[0, 16, 0, 100, 0, 50, 0, 0x1f]]);
  const format = lib.parseAdpcm(file, file.length);
  assert.equal(format.blocks, 1);
  assert.equal(format.rate, 22050);
  assert.deepEqual([...lib.decodeAdpcm(file.subarray(format.dataStart), format)], [50, 100, 116, 100]);
});

test('ordinary and damaged WAV files are not taken for voice recordings', () => {
  const file = adpcmFile([[0, 16, 0, 100, 0, 50, 0, 0x1f]]);
  for (let end = 0; end < 78; end++) assert.equal(lib.parseAdpcm(file.subarray(0, end), end), null);
  const pcm = file.slice();
  pcm[20] = 1;
  assert.equal(lib.parseAdpcm(pcm, pcm.length), null);
});
