// Everything about files and no screen code: where a file belongs, its tags, and voice recordings.
// Plain script (not a module) so the page also works when opened straight from a folder.
(function (root) {
  'use strict';

  const PLAYABLE = /\.(mp3|wav|m4a|aac|ogg|opus|flac)$/i;
  const AUDIO = /\.(mp3|wav|m4a|aac|ogg|opus|flac|wma)$/i;
  const MAX_TAG_BYTES = 16 * 1024 * 1024;
  const MAX_TEXT = 250;

  /** Splits a picked path into the player's area and the folders below it. */
  function place(path) {
    const parts = path.replace(/\\/g, '/').split('/').filter(Boolean);
    const file = parts.pop() ?? '';
    const areas = { music: 'Music', audiobooks: 'Audiobooks', record: 'Recordings' };
    const at = parts.findIndex((p) => Object.hasOwn(areas, p.toLowerCase()));
    return at < 0
      ? { area: 'Music', folder: parts.join('/'), file }
      : { area: areas[parts[at].toLowerCase()], folder: parts.slice(at + 1).join('/'), file };
  }

  /** Title, artist and track number guessed from a file name, for songs without tags. */
  function fromName(file) {
    let name = file.replace(/\.[^.]+$/, '').replace(/_/g, ' ');
    name = name.replace(/\s*[([][^)\]]*\b(official|lyrics?|visuali[sz]er|audio|video)\b[^)\]]*[)\]]/gi, '');
    name = name.replace(/\s+/g, ' ').trim();
    const numbered = /^(\d{1,3})(?:\s*-\s*|\.\s+)(.+)$/.exec(name);
    const track = numbered ? Number(numbered[1]) : 0;
    if (numbered) name = numbered[2];
    const dash = name.indexOf(' - ');
    return dash > 0
      ? { artist: name.slice(0, dash).trim(), title: name.slice(dash + 3).trim() || name, track }
      : { artist: '', title: name || file, track };
  }

  function clean(text) {
    return text.split('\0').filter(Boolean).join(', ').replace(/[\u0000-\u001f\u007f]/g, ' ').trim().slice(0, MAX_TEXT);
  }

  function text(bytes) {
    if (bytes.length < 2) return '';
    const body = bytes.subarray(1);
    switch (bytes[0]) {
      case 1: return clean(new TextDecoder(body[0] === 0xfe && body[1] === 0xff ? 'utf-16be' : 'utf-16le').decode(body));
      case 2: return clean(new TextDecoder('utf-16be').decode(body));
      case 3: return clean(new TextDecoder('utf-8').decode(body));
      default: return clean(new TextDecoder('windows-1252').decode(body));
    }
  }

  function resync(bytes) {
    const out = new Uint8Array(bytes.length);
    let n = 0;
    for (let i = 0; i < bytes.length; i++) {
      out[n++] = bytes[i];
      if (bytes[i] === 0xff && bytes[i + 1] === 0) i++;
    }
    return out.subarray(0, n);
  }

  const syncsafe = (b, i) => ((b[i] & 127) << 21) | ((b[i + 1] & 127) << 14) | ((b[i + 2] & 127) << 7) | (b[i + 3] & 127);
  const big = (b, i, n) => { let v = 0; for (let k = 0; k < n; k++) v = v * 256 + b[i + k]; return v; };

  /** Title, artist, album and track from ID3v2.2-2.4 bytes. Damaged tags give what was read so far. */
  function parseId3(bytes) {
    const tags = { title: '', artist: '', album: '', track: 0 };
    const names = {
      TT2: 'title', TIT2: 'title', TP1: 'artist', TPE1: 'artist', TAL: 'album', TALB: 'album', TRK: 'track', TRCK: 'track',
    };
    if (bytes.length < 10 || bytes[0] !== 0x49 || bytes[1] !== 0x44 || bytes[2] !== 0x33) return tags;
    const version = bytes[3];
    if (version < 2 || version > 4) return tags;
    let body = bytes.subarray(10, 10 + syncsafe(bytes, 6));
    if (bytes[5] & 0x80) body = resync(body);
    let at = 0;
    if (version > 2 && bytes[5] & 0x40) at = version === 4 ? syncsafe(body, 0) : big(body, 0, 4) + 4;
    const idLength = version === 2 ? 3 : 4;
    const header = version === 2 ? 6 : 10;
    while (at + header <= body.length && body[at] !== 0) {
      const id = String.fromCharCode(...body.subarray(at, at + idLength));
      const size = version === 2 ? big(body, at + 3, 3) : version === 3 ? big(body, at + 4, 4) : syncsafe(body, at + 4);
      const start = at + header;
      if (start + size > body.length) break;
      const field = Object.hasOwn(names, id) ? names[id] : null;
      if (field) {
        const value = text(body.subarray(start, start + size));
        if (field === 'track') tags.track = Number.parseInt(value, 10) || 0;
        else tags[field] ||= value;
      }
      at = start + size;
    }
    return tags;
  }

  async function bytesOf(blob, from, to) {
    return new Uint8Array(await blob.slice(from, to).arrayBuffer());
  }

  /** Reads the tags of an MP3, from ID3v2 or else ID3v1. */
  async function readTags(blob) {
    const head = await bytesOf(blob, 0, 10);
    const size = head.length === 10 && head[0] === 0x49 && head[1] === 0x44 && head[2] === 0x33 ? syncsafe(head, 6) + 10 : 0;
    const tags = parseId3(size && size <= MAX_TAG_BYTES ? await bytesOf(blob, 0, size) : head);
    if (tags.title || blob.size < 128) return tags;
    const old = await bytesOf(blob, blob.size - 128, blob.size);
    if (old[0] !== 0x54 || old[1] !== 0x41 || old[2] !== 0x47) return tags;
    const field = (a, b) => clean(new TextDecoder('windows-1252').decode(old.subarray(a, b)).split('\0')[0]);
    tags.title = field(3, 33);
    tags.artist ||= field(33, 63);
    tags.album ||= field(63, 93);
    return tags;
  }

  /**
   * The layout of a Microsoft ADPCM WAV, the format the Walkman records voice in, or null for any other file.
   * Browsers can't play it, so the player decodes it itself.
   */
  function parseAdpcm(bytes, fileSize) {
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    const tag = (i) => String.fromCharCode(...bytes.subarray(i, i + 4));
    if (bytes.length < 12 || tag(0) !== 'RIFF' || tag(8) !== 'WAVE') return null;
    let format = null;
    for (let at = 12; at + 8 <= bytes.length;) {
      const id = tag(at);
      const size = view.getUint32(at + 4, true);
      const start = at + 8;
      if (id === 'fmt ') {
        if (start + 22 > bytes.length || view.getUint16(start, true) !== 2) return null;
        const count = view.getUint16(start + 20, true);
        if (count > 256 || start + 22 + count * 4 > bytes.length) return null;
        format = {
          channels: view.getUint16(start + 2, true), rate: view.getUint32(start + 4, true),
          blockSize: view.getUint16(start + 12, true), blockSamples: view.getUint16(start + 18, true),
          coefficients: Array.from({ length: count }, (_, i) => [view.getInt16(start + 22 + i * 4, true), view.getInt16(start + 24 + i * 4, true)]),
        };
        const expected = (format.blockSize - 7 * format.channels) * 2 / format.channels + 2;
        if (![1, 2].includes(format.channels) || !format.rate || !count || expected < 2 || format.blockSamples !== expected) return null;
      } else if (id === 'data') {
        if (!format) return null;
        const length = Math.min(size || Infinity, fileSize - start);
        const blocks = Math.floor(length / format.blockSize);
        return { ...format, dataStart: start, blocks, duration: blocks * format.blockSamples / format.rate };
      }
      at = start + size + (size & 1);
    }
    return null;
  }

  const ADAPT = [230, 230, 230, 230, 307, 409, 512, 614, 768, 614, 512, 409, 307, 230, 230, 230];

  /** Decodes whole ADPCM blocks into 16-bit samples, interleaved when stereo. */
  function decodeAdpcm(bytes, format) {
    const { channels, blockSize, blockSamples, coefficients } = format;
    const blocks = Math.floor(bytes.length / blockSize);
    const out = new Int16Array(blocks * blockSamples * channels);
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    let n = 0;
    for (let b = 0; b < blocks; b++) {
      let at = b * blockSize;
      const state = [];
      for (let c = 0; c < channels; c++) {
        state.push({
          k: coefficients[Math.min(bytes[at + c], coefficients.length - 1)],
          delta: view.getInt16(at + channels + c * 2, true),
          a: view.getInt16(at + channels * 3 + c * 2, true),
          b: view.getInt16(at + channels * 5 + c * 2, true),
        });
      }
      for (const s of state) out[n++] = s.b;
      for (const s of state) out[n++] = s.a;
      at += 7 * channels;
      let c = 0;
      for (const end = (b + 1) * blockSize; at < end; at++) {
        for (const nibble of [bytes[at] >> 4, bytes[at] & 15]) {
          const s = state[c];
          const guess = Math.trunc((s.a * s.k[0] + s.b * s.k[1]) / 256);
          const value = Math.max(-32768, Math.min(32767, guess + (nibble > 7 ? nibble - 16 : nibble) * s.delta));
          s.b = s.a;
          s.a = value;
          s.delta = Math.max(16, (ADAPT[nibble] * s.delta) >> 8);
          out[n++] = value;
          c = (c + 1) % channels;
        }
      }
    }
    return out;
  }

  /** Wraps 16-bit samples in a plain WAV header, which every browser plays. */
  function pcmWav(samples, channels, rate) {
    const header = new DataView(new ArrayBuffer(44));
    const put = (at, s) => [...s].forEach((ch, i) => header.setUint8(at + i, ch.charCodeAt(0)));
    put(0, 'RIFF'); header.setUint32(4, 36 + samples.byteLength, true); put(8, 'WAVEfmt ');
    header.setUint32(16, 16, true); header.setUint16(20, 1, true); header.setUint16(22, channels, true);
    header.setUint32(24, rate, true); header.setUint32(28, rate * channels * 2, true);
    header.setUint16(32, channels * 2, true); header.setUint16(34, 16, true);
    put(36, 'data'); header.setUint32(40, samples.byteLength, true);
    return new Blob([header, samples], { type: 'audio/wav' });
  }

  /** Builds the library entry for a picked file. */
  async function describe(file, path) {
    const where = place(path);
    const guess = fromName(where.file);
    const tags = /\.mp3$/i.test(where.file) ? await readTags(file) : { title: '', artist: '', album: '', track: 0 };
    const adpcm = /\.wav$/i.test(where.file) ? parseAdpcm(await bytesOf(file, 0, 65536), file.size) : null;
    const area = adpcm ? 'Recordings' : where.area;
    return {
      id: `${area}/${where.folder}/${where.file}`.toLowerCase(),
      area, folder: where.folder, file: where.file, size: file.size, adpcm,
      title: tags.title || guess.title, artist: tags.artist || guess.artist, album: tags.album, track: tags.track || guess.track,
    };
  }

  root.TuneLibrary = {
    PLAYABLE, AUDIO, place, fromName, parseId3, readTags, parseAdpcm, decodeAdpcm, pcmWav, describe,
  };
})(globalThis);
