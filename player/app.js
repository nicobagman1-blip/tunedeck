// The player: screens, buttons, playback and the on-device library.
(function () {
  'use strict';

  const lib = globalThis.TuneLibrary;
  const $ = (id) => document.getElementById(id);
  const audio = new Audio();
  audio.preload = 'auto';

  const AREAS = ['Music', 'Audiobooks', 'Recordings'];
  const MODES = ['Normal', 'Repeat all', 'Repeat one', 'Shuffle'];
  const COLOURS = ['violet', 'amber', 'coral', 'blue'];
  const THEMES = ['auto', 'light', 'dark'];
  const SEGMENT_SECONDS = 300; // Voice recordings are decoded this much at a time.
  const CLIP_SECONDS = 15;
  const HOLD_MS = 600;

  // ---- Settings and positions -------------------------------------------------------------------------

  const saved = (() => {
    try { return JSON.parse(localStorage.getItem('tunedeck')) ?? {}; } catch { return {}; }
  })();
  const settings = { mode: 0, volume: 0.8, bass: false, colour: 'violet', theme: 'auto', positions: {}, last: null, ...saved };
  function save() {
    try { localStorage.setItem('tunedeck', JSON.stringify(settings)); } catch { /* Private window: just not remembered. */ }
  }

  // ---- Library: details and file contents in separate stores, so listing stays fast --------------------

  let database;
  let tracks = [];
  const byId = new Map();

  const done = (request) => new Promise((resolve, reject) => {
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });

  function openDatabase() {
    const request = indexedDB.open('tunedeck', 1);
    request.onupgradeneeded = () => {
      request.result.createObjectStore('tracks', { keyPath: 'id' });
      request.result.createObjectStore('files');
    };
    return done(request);
  }

  function write(change) {
    return new Promise((resolve, reject) => {
      const transaction = database.transaction(['tracks', 'files'], 'readwrite');
      transaction.oncomplete = () => resolve();
      transaction.onabort = () => reject(transaction.error);
      change(transaction.objectStore('tracks'), transaction.objectStore('files'));
    });
  }

  const compare = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' }).compare;

  async function loadLibrary() {
    tracks = await done(database.transaction('tracks').objectStore('tracks').getAll());
    byId.clear();
    for (const t of tracks) byId.set(t.id, t);
  }

  let importing = false;
  async function addFiles(files) {
    const audioFiles = files.filter((f) => lib.AUDIO.test(f.name) && !f.name.startsWith('._'));
    if (importing || !files.length) return;
    if (!audioFiles.length) return say('No songs found there.');
    importing = true;
    navigator.storage?.persist?.().catch(() => {});
    let added = 0;
    let unsupported = 0;
    let failed = 0;
    let full = false;
    for (const file of audioFiles) {
      if (!lib.PLAYABLE.test(file.name)) { unsupported++; continue; }
      say(`Adding ${added + failed + 1} of ${audioFiles.length - unsupported}. Keep this open.`, true);
      try {
        const track = await lib.describe(file, file.webkitRelativePath || file.name);
        // The bytes, not the picked file: a browser may keep only a link to that, which breaks when it moves.
        const copy = new Blob([await file.arrayBuffer()], { type: file.type });
        await write((details, contents) => { details.put(track); contents.put(copy, track.id); });
        added++;
      } catch (error) {
        if (error?.name === 'QuotaExceededError') { full = true; break; }
        failed++;
      }
    }
    importing = false;
    await loadLibrary();
    render();
    const parts = [`Added ${added} ${added === 1 ? 'file' : 'files'}.`];
    if (full) parts.push('This device ran out of space for the rest.');
    if (failed) parts.push(`${failed} could not be read.`);
    if (unsupported) parts.push(`${unsupported} WMA skipped: browsers can't play WMA.`);
    say(parts.join(' '), full || failed > 0 || unsupported > 0);
  }

  // ---- Playback ---------------------------------------------------------------------------------------

  let queue = [];
  let index = -1;
  let current = null;
  let source = null;    // The current file's contents.
  let offset = 0;       // Where the loaded segment starts, for voice recordings.
  let loading = 0;      // Goes up with every load, so a slow one can't replace a newer one.
  let zapping = false;
  let clipEnd = 0;
  let wanted = false;   // Whether the user wants sound, also while a file is loading.
  let failures = 0;
  let resumeAt = 0;

  const position = () => offset + (resumeAt || audio.currentTime || 0);
  const duration = () => current?.adpcm?.duration ?? (Number.isFinite(audio.duration) ? audio.duration : 0);
  const remembers = (track) => track.area !== 'Music';

  function setSource(blob, at) {
    if (audio.src) URL.revokeObjectURL(audio.src);
    resumeAt = at;
    audio.src = URL.createObjectURL(blob);
  }

  async function loadAt(seconds, ticket) {
    const format = current.adpcm;
    if (!format) {
      offset = 0;
      setSource(source, seconds);
      return;
    }
    const blocksPerSegment = Math.ceil(SEGMENT_SECONDS * format.rate / format.blockSamples);
    const segmentSeconds = blocksPerSegment * format.blockSamples / format.rate;
    const last = Math.max(0, Math.ceil(format.blocks / blocksPerSegment) - 1);
    const segment = Math.min(last, Math.floor(seconds / segmentSeconds));
    const from = format.dataStart + segment * blocksPerSegment * format.blockSize;
    const to = Math.min(from + blocksPerSegment * format.blockSize, format.dataStart + format.blocks * format.blockSize);
    const bytes = new Uint8Array(await source.slice(from, to).arrayBuffer());
    if (ticket !== loading) return;
    const wav = lib.pcmWav(lib.decodeAdpcm(bytes, format), format.channels, format.rate);
    offset = segment * segmentSeconds;
    setSource(wav, Math.max(0, seconds - offset));
  }

  async function open(id, seconds) {
    const track = byId.get(id);
    if (!track) return;
    rememberPosition();
    const ticket = ++loading;
    audio.pause();
    current = track;
    clipEnd = 0;
    offset = 0;
    resumeAt = seconds ?? (remembers(track) ? settings.positions[id] ?? 0 : 0);
    settings.last = { queue, index, seconds: resumeAt };
    save();
    render();
    try {
      const contents = await done(database.transaction('files').objectStore('files').get(id));
      if (ticket !== loading) return;
      if (!contents) throw new Error('missing');
      source = contents;
      await loadAt(resumeAt, ticket);
      if (ticket === loading && wanted) await start();
    } catch {
      if (ticket === loading) skipBroken();
    }
  }

  async function start() {
    wanted = true;
    if (settings.bass) connectBass();
    context?.resume();
    try {
      await audio.play();
    } catch (error) {
      if (error.name === 'NotAllowedError') { wanted = false; say('Press play to start.'); }
      // A file that can't be played also raises the error event, which moves on to the next one.
    }
  }

  function pause() {
    wanted = false;
    audio.pause();
    rememberPosition();
  }

  function skipBroken() {
    if (!current) return;
    say(`Can't play "${current.title}".`);
    if (wanted && ++failures < queue.length && index + 1 < queue.length) step(1);
    else { wanted = false; failures = 0; render(); }
  }

  function playList(ids, id) {
    if (settings.mode === 3) {
      queue = [id, ...shuffle(ids.filter((other) => other !== id))];
      index = 0;
    } else {
      queue = ids;
      index = ids.indexOf(id);
    }
    wanted = true;
    failures = 0;
    zapping = false;
    show({ type: 'now' });
    open(id);
  }

  function shuffle(items) {
    for (let i = items.length - 1; i > 0; i--) {
      const j = Math.floor(Math.random() * (i + 1));
      [items[i], items[j]] = [items[j], items[i]];
    }
    return items;
  }

  function step(by) {
    if (!queue.length) return;
    index = (index + by + queue.length) % queue.length;
    open(queue[index], by > 0 || !remembers(byId.get(queue[index]) ?? {}) ? undefined : 0);
  }

  function previous() {
    if (position() > 3 && !zapping) seek(0);
    else step(-1);
  }

  async function seek(seconds) {
    if (!current || !source) return;
    const target = Math.max(0, Math.min(seconds, Math.max(0, duration() - 0.5)));
    clipEnd = zapping ? target + CLIP_SECONDS : 0;
    if (current.adpcm && (target < offset || target >= offset + (audio.duration || 0))) {
      const ticket = ++loading;
      await loadAt(target, ticket);
      if (ticket === loading && wanted) await start();
    } else if (audio.readyState > 0) {
      audio.currentTime = target - offset;
    } else {
      resumeAt = target - offset;
    }
    renderTime();
  }

  function finished() {
    const total = duration();
    if (current?.adpcm && offset + audio.duration < total - 0.05) {
      const ticket = ++loading;
      // A little past the end, or rounding could load the segment that just ended.
      loadAt(offset + audio.duration + 0.01, ticket).then(() => { if (ticket === loading && wanted) start(); });
      return;
    }
    if (current) delete settings.positions[current.id];
    if (settings.mode === 2 && !zapping) return void open(current.id, 0);
    if (index + 1 < queue.length || settings.mode === 1 || settings.mode === 3) return step(1);
    wanted = false;
    zapping = false;
    current && open(current.id, 0);
  }

  function rememberPosition() {
    if (!current) return;
    const at = position();
    if (remembers(current)) {
      if (at > 5) settings.positions[current.id] = at;
    }
    if (settings.last) settings.last.seconds = at;
    save();
  }

  // Sony's ZAPPIN plays the catchy part of each song. This takes a clip from a quarter of the way in.
  function zap() {
    if (!current) return say('Play a song first, then ZAP plays a short clip of each one.');
    zapping = !zapping;
    if (zapping) {
      wanted = true;
      startClip();
      start();
    } else clipEnd = 0;
    render();
  }

  function startClip() {
    if (duration()) seek(Math.min(60, duration() / 4));
  }

  // Bass: the sound goes through a filter only once bass is first used, because routing it can stop
  // background playback on some phones.
  let context;
  let shelf;
  let level;
  function connectBass() {
    if (!context) {
      context = new AudioContext();
      shelf = new BiquadFilterNode(context, { type: 'lowshelf', frequency: 110 });
      level = new GainNode(context);
      context.createMediaElementSource(audio).connect(shelf).connect(level).connect(context.destination);
    }
    shelf.gain.value = settings.bass ? 8 : 0;
    level.gain.value = settings.bass ? 0.6 : 1; // Room for the boost, so loud songs don't distort.
  }

  function toggleBass() {
    settings.bass = !settings.bass;
    if (settings.bass || context) connectBass();
    context?.resume();
    save();
    say(`Bass boost ${settings.bass ? 'on' : 'off'}`);
    render();
  }

  function setVolume(value) {
    settings.volume = Math.max(0, Math.min(1, Math.round(value * 20) / 20));
    audio.volume = settings.volume;
    save();
    say(`Volume ${Math.round(settings.volume * 20)} of 20`);
  }

  audio.addEventListener('loadedmetadata', () => {
    if (resumeAt) audio.currentTime = Math.min(resumeAt, Math.max(0, audio.duration - 0.5));
    resumeAt = 0;
    if (zapping && !clipEnd) startClip();
    renderTime();
  });
  audio.addEventListener('ended', finished);
  audio.addEventListener('error', () => { if (audio.src) skipBroken(); });
  audio.addEventListener('playing', () => { failures = 0; render(); });
  audio.addEventListener('pause', () => render());
  let lastSaved = 0;
  audio.addEventListener('timeupdate', () => {
    renderTime();
    if (zapping && clipEnd && position() >= clipEnd) return finishClip();
    if (Date.now() - lastSaved > 5000) { lastSaved = Date.now(); rememberPosition(); }
  });
  function finishClip() {
    clipEnd = 0;
    if (index + 1 < queue.length) step(1);
    else { zapping = false; pause(); render(); }
  }
  addEventListener('pagehide', rememberPosition);

  // ---- Screens ----------------------------------------------------------------------------------------

  let screens = [{ type: 'home', selected: 0 }];
  const screen = () => screens[screens.length - 1];

  function show(next) {
    if (next.type === 'now') screens = screens.filter((s) => s.type !== 'now');
    screens.push({ selected: 0, ...next });
    render();
  }
  function back() {
    if (screens.length > 1) screens.pop();
    render();
  }
  function home() {
    screens = [{ type: 'home', selected: 0 }];
    render();
  }

  const inArea = (area) => tracks.filter((t) => t.area === area);
  const byTitle = (a, b) => compare(a.title, b.title);
  const byFile = (a, b) => compare(a.folder, b.folder) || compare(a.file, b.file);
  const byAlbum = (a, b) => compare(a.album, b.album) || a.track - b.track || byTitle(a, b);

  function songRows(songs, note) {
    const ids = songs.map((t) => t.id);
    return songs.map((t) => ({ label: t.title, note: note?.(t) ?? '', run: () => playList(ids, t.id) }));
  }

  function groupRows(songs, key, unknown, order) {
    const groups = new Map();
    for (const t of songs) {
      const name = t[key] || unknown;
      const id = name.toLowerCase();
      if (!groups.has(id)) groups.set(id, { name, songs: [] });
      groups.get(id).songs.push(t);
    }
    return [...groups.values()]
      .sort((a, b) => (a.name === unknown) - (b.name === unknown) || compare(a.name, b.name))
      .map((g) => ({
        label: g.name, note: String(g.songs.length),
        run: () => show({ type: 'group', key, name: g.name, unknown, area: g.songs[0].area, order }),
      }));
  }

  const addRows = () => [
    { label: 'Add a folder…', run: () => $('pickFolder').click() },
    { label: 'Add files…', run: () => $('pickFiles').click() },
  ];

  const megabytes = (bytes) => `${Math.round(bytes / 1048576)} MB`;

  const named = (word) => word[0].toUpperCase() + word.slice(1);
  const after = (list, item) => list[(list.indexOf(item) + 1) % list.length];

  const darkDevice = matchMedia('(prefers-color-scheme: dark)');
  function paint() {
    const root = document.documentElement;
    root.dataset.colour = settings.colour;
    root.dataset.theme = settings.theme === 'auto' ? (darkDevice.matches ? 'dark' : 'light') : settings.theme;
    document.querySelector('meta[name="theme-color"]').content = root.dataset.theme === 'dark' ? '#111621' : '#f1f0f7';
  }
  darkDevice.addEventListener('change', paint);

  const views = {
    home: () => ({
      heading: 'TuneDeck',
      note: tracks.length ? '' : 'Your library is empty. Add the folder you copied from your player. The songs stay on this device.',
      rows: [
        ...(tracks.length ? [] : addRows()),
        ...(current ? [{ label: 'Now playing', note: current.title, run: () => show({ type: 'now' }) }] : []),
        ...(inArea('Music').length ? [{ label: 'Music', note: String(inArea('Music').length), run: () => show({ type: 'music' }) }] : []),
        ...AREAS.slice(1).filter((a) => inArea(a).length)
          .map((area) => ({ label: area, note: String(inArea(area).length), run: () => show({ type: 'folders', area }) })),
        { label: 'Settings', run: () => show({ type: 'settings' }) },
      ],
    }),
    music: () => ({
      heading: 'Music',
      rows: [
        { label: 'All songs', run: () => show({ type: 'songs' }) },
        { label: 'Artists', run: () => show({ type: 'artists' }) },
        { label: 'Albums', run: () => show({ type: 'albums' }) },
        { label: 'Folders', run: () => show({ type: 'folders', area: 'Music' }) },
      ],
    }),
    songs: () => ({ heading: 'All songs', rows: songRows(inArea('Music').sort(byTitle), (t) => t.artist) }),
    artists: () => ({ heading: 'Artists', rows: groupRows(inArea('Music'), 'artist', 'Unknown artist', 'album') }),
    albums: () => ({ heading: 'Albums', rows: groupRows(inArea('Music'), 'album', 'Unknown album', 'album') }),
    folders: ({ area }) => ({ heading: area, rows: groupRows(inArea(area), 'folder', 'Main folder', 'file') }),
    group: ({ area, key, name, unknown, order }) => ({
      heading: name,
      rows: songRows(
        inArea(area).filter((t) => (t[key] || unknown).toLowerCase() === name.toLowerCase()).sort(order === 'file' ? byFile : byAlbum),
        (t) => (settings.positions[t.id] ? `at ${clock(settings.positions[t.id])}` : key === 'artist' ? t.album : '')),
    }),
    settings: () => ({
      heading: 'Settings',
      rows: [
        { label: 'Play mode', note: MODES[settings.mode], run: () => { settings.mode = (settings.mode + 1) % MODES.length; save(); render(); } },
        { label: 'Bass boost', note: settings.bass ? 'On' : 'Off', run: toggleBass },
        { label: 'Colour', note: named(settings.colour), run: () => { settings.colour = after(COLOURS, settings.colour); save(); paint(); render(); } },
        { label: 'Light or dark', note: settings.theme === 'auto' ? 'As the device' : named(settings.theme), run: () => { settings.theme = after(THEMES, settings.theme); save(); paint(); render(); } },
        ...addRows(),
        ...(tracks.length ? [{ label: 'Remove all songs…', note: megabytes(tracks.reduce((n, t) => n + t.size, 0)), run: () => show({ type: 'remove' }) }] : []),
      ],
    }),
    remove: () => ({
      heading: 'Remove all songs?',
      note: 'This clears the copies in this app only. The originals and your player are not touched.',
      rows: [{ label: 'Keep them', run: back }, { label: 'Remove from this app', run: removeAll }],
    }),
  };

  async function removeAll() {
    if (importing) return say('Wait until the songs are added.');
    loading++;
    wanted = false;
    audio.pause();
    current = source = null;
    queue = [];
    index = -1;
    zapping = false;
    settings.positions = {};
    settings.last = null;
    save();
    await write((details, contents) => { details.clear(); contents.clear(); });
    await loadLibrary();
    home();
    say('All songs removed from this app.');
  }

  let rows = [];
  function render() {
    const now = screen();
    const isNow = now.type === 'now';
    $('device').classList.toggle('playing', !audio.paused);
    $('playIcon').setAttribute('d', wanted && isNow ? 'M7 5h3v14H7zM14 5h3v14h-3z' : 'M8 5v14l11-7z');
    $('flags').replaceChildren(...[zapping && 'Zap', settings.bass && 'Bass', settings.mode && MODES[settings.mode]].filter(Boolean).map((flag) => {
      const pill = document.createElement('span');
      pill.className = 'pill';
      pill.textContent = flag;
      return pill;
    }));
    $('list').hidden = isNow;
    $('now').hidden = !isNow;
    if (isNow) {
      $('heading').textContent = current?.area ?? '';
      $('title').textContent = current?.title ?? '';
      $('artist').textContent = current?.artist ?? '';
      $('album').textContent = current?.album || current?.folder || '';
      $('place').textContent = queue.length ? `${index + 1} / ${queue.length}` : '';
      renderTime();
    } else {
      const view = views[now.type](now);
      rows = view.rows;
      now.selected = Math.max(0, Math.min(now.selected, rows.length - 1));
      $('heading').textContent = view.heading;
      const nodes = rows.map((row, i) => {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'row';
        button.tabIndex = i === now.selected ? 0 : -1;
        const label = document.createElement('span');
        label.className = 'label';
        label.textContent = row.label;
        const note = document.createElement('small');
        note.textContent = row.note ?? '';
        button.append(label, note);
        button.addEventListener('click', () => { now.selected = i; row.run(); });
        return button;
      });
      if (view.note) {
        const note = document.createElement('p');
        note.className = 'note';
        note.textContent = view.note;
        nodes.unshift(note);
      }
      $('list').replaceChildren(...nodes);
      mark();
    }
    renderSession();
  }

  function mark() {
    const nodes = $('list').querySelectorAll('.row');
    nodes.forEach((node, i) => {
      node.classList.toggle('selected', i === screen().selected);
      node.tabIndex = i === screen().selected ? 0 : -1;
    });
    nodes[screen().selected]?.scrollIntoView({ block: 'nearest' });
  }
  function move(by) {
    if (!rows.length) return;
    screen().selected = (screen().selected + by + rows.length) % rows.length;
    mark();
  }

  function clock(seconds) {
    const s = Math.floor(seconds || 0);
    const pad = (n) => String(n).padStart(2, '0');
    return s >= 3600 ? `${Math.floor(s / 3600)}:${pad(Math.floor(s / 60) % 60)}:${pad(s % 60)}` : `${Math.floor(s / 60)}:${pad(s % 60)}`;
  }

  let dragging = false;
  function renderTime() {
    const total = duration();
    if (!dragging) {
      $('seek').value = total ? position() / total : 0;
      $('elapsed').textContent = clock(position());
    }
    $('total').textContent = clock(total);
  }
  $('seek').addEventListener('input', () => { dragging = true; $('elapsed').textContent = clock($('seek').value * duration()); });
  $('seek').addEventListener('change', () => { dragging = false; seek($('seek').value * duration()); });

  let messageTimer;
  function say(text, stay) {
    $('message').textContent = text;
    $('message').hidden = false;
    clearTimeout(messageTimer);
    messageTimer = setTimeout(() => { $('message').hidden = true; }, stay ? 20000 : 3500);
  }

  // ---- Lock screen, headset and media keys -------------------------------------------------------------

  const session = navigator.mediaSession;
  function renderSession() {
    if (!session) return;
    session.playbackState = !current ? 'none' : audio.paused ? 'paused' : 'playing';
    if (current && session.metadata?.title !== current.title) {
      session.metadata = new MediaMetadata({
        title: current.title, artist: current.artist, album: current.album,
        ...(location.protocol === 'file:' ? {} : { artwork: [{ src: 'icon-512.png', sizes: '512x512', type: 'image/png' }] }),
      });
    }
    const total = duration();
    if (total) {
      try { session.setPositionState({ duration: total, position: Math.min(position(), total) }); } catch { /* Not supported. */ }
    }
  }
  const actions = {
    play: start, pause, previoustrack: previous, nexttrack: () => step(1), seekto: (d) => seek(d.seekTime),
    seekbackward: (d) => seek(position() - (d.seekOffset ?? 10)), seekforward: (d) => seek(position() + (d.seekOffset ?? 10)),
  };
  for (const [name, run] of Object.entries(actions)) {
    try { session?.setActionHandler(name, run); } catch { /* This browser has no such key. */ }
  }

  // ---- Buttons and keys -------------------------------------------------------------------------------

  /** A button with a short press and a hold; a repeating hold keeps running until release. */
  function key(id, press, hold, repeat) {
    const button = $(id);
    let timer;
    let held = false;
    const release = () => { clearTimeout(timer); clearInterval(timer); };
    button.addEventListener('pointerdown', () => {
      held = false;
      release();
      timer = setTimeout(() => {
        held = true;
        hold();
        if (repeat) timer = setInterval(hold, 250);
      }, HOLD_MS);
    });
    for (const name of ['pointerup', 'pointerleave', 'pointercancel']) button.addEventListener(name, release);
    button.addEventListener('contextmenu', (event) => event.preventDefault());
    button.addEventListener('click', () => { if (!held) press(); held = false; });
  }

  const onNow = () => screen().type === 'now';
  function choose() {
    if (!onNow()) return rows[screen().selected]?.run();
    if (!current) return;
    if (wanted) pause(); else start();
    render();
  }
  key('back', back, home);
  key('zap', zap, toggleBass);
  key('prev', () => (onNow() ? previous() : move(-1)), () => (onNow() ? seek(position() - 5) : move(-1)), true);
  key('next', () => (onNow() ? step(1) : move(1)), () => (onNow() ? seek(position() + 5) : move(1)), true);
  $('play').addEventListener('click', choose);
  $('volDown').addEventListener('click', () => setVolume(settings.volume - 0.05));
  $('volUp').addEventListener('click', () => setVolume(settings.volume + 0.05));

  const keys = {
    ArrowUp: () => (onNow() ? setVolume(settings.volume + 0.05) : move(-1)),
    ArrowDown: () => (onNow() ? setVolume(settings.volume - 0.05) : move(1)),
    ArrowLeft: () => (onNow() ? seek(position() - 5) : back()),
    ArrowRight: () => (onNow() ? seek(position() + 5) : choose()),
    Escape: back, Backspace: back, Home: home, n: () => step(1), p: previous, z: zap, b: toggleBass,
    '+': () => setVolume(settings.volume + 0.05), '-': () => setVolume(settings.volume - 0.05),
    ' ': () => { if (current) { if (wanted) pause(); else start(); render(); } else choose(); },
  };
  addEventListener('keydown', (event) => {
    if (event.ctrlKey || event.altKey || event.metaKey) return;
    const onButton = event.target instanceof HTMLButtonElement && !event.target.classList.contains('row');
    if (event.key === ' ' && onButton) return;
    if (event.key.startsWith('Arrow') && event.target === $('seek')) return;
    if (event.key === 'Enter' && !onButton && !event.target.classList?.contains('row')) { event.preventDefault(); return choose(); }
    const run = Object.hasOwn(keys, event.key) ? keys[event.key] : null;
    if (run) { event.preventDefault(); run(); }
  });

  for (const id of ['pickFolder', 'pickFiles']) {
    $(id).addEventListener('change', async (event) => {
      const files = [...event.target.files];
      await addFiles(files);
      event.target.value = '';
    });
  }

  // ---- Start ------------------------------------------------------------------------------------------

  async function begin() {
    audio.volume = settings.volume;
    paint();
    render();
    try {
      database = await openDatabase();
      await loadLibrary();
    } catch {
      return say("This browser won't let the player store songs. Try a normal window, not a private one.", true);
    }
    const last = settings.last;
    if (last && Array.isArray(last.queue)) {
      const id = last.queue[last.index];
      queue = last.queue.filter((t) => byId.has(t));
      index = queue.indexOf(id);
      if (index >= 0) open(id, last.seconds);
      else queue = [];
    }
    render();
    if ('serviceWorker' in navigator && location.protocol !== 'file:') navigator.serviceWorker.register('sw.js').catch(() => {});
  }
  begin();
})();
