// Runs inside YouTube Music's own page, so it can read the queue and playlists the page already has and press its
// buttons. It talks only to bridge.js, through window messages.
(() => {
  const repeatModes = { NONE: 'off', ALL: 'all', ONE: 'one' };
  const idPattern = /^[A-Za-z0-9_-]{1,80}$/;
  const maxItems = 100;
  const heartbeatMs = 20000;
  const playlistsEveryMs = 5 * 60 * 1000;
  let playlists = [];
  let sent = '';
  let sentAt = 0;

  const text = runs => (runs ?? []).map(run => run.text).join('').trim();
  // YouTube lists each picture smallest first, and a small one is enough for a list on the phone.
  const picture = thumbnails => (thumbnails ?? []).find(thumbnail => thumbnail.url?.startsWith('https://'))?.url ?? null;
  const queueItems = () => [...document.querySelectorAll('ytmusic-player-queue-item')];

  // The song's biggest cover. Windows only gets a small copy from the browser, which looks blurry on a big music
  // tile. YouTube's picture addresses carry their size, so this asks for a sharp one.
  const side = sizes => Math.max(0, ...(sizes ?? '').split(/\s+/).map(size => parseInt(size, 10) || 0));
  function cover() {
    const biggest = [...(navigator.mediaSession?.metadata?.artwork ?? [])]
      .filter(art => art.src?.startsWith('https://'))
      .sort((a, b) => side(b.sizes) - side(a.sizes))[0]?.src;
    return biggest?.replace(/=w\d+-h\d+/, '=w1200-h1200') ?? null;
  }

  function queue() {
    return queueItems()
      .filter(item => item.data?.videoId)
      .slice(0, maxItems)
      .map(item => ({
        id: item.data.videoId,
        title: text(item.data.title?.runs),
        artist: text(item.data.shortBylineText?.runs),
        art: picture(item.data.thumbnail?.thumbnails),
        current: item.hasAttribute('selected'),
      }));
  }

  // The playlists in your library, from the same request YouTube Music's Library page makes.
  async function loadPlaylists() {
    try {
      const page = await document.querySelector('ytmusic-app')?.networkManager?.fetch('/browse', {
        browseId: 'FEmusic_liked_playlists',
      });
      const found = new Map();
      findPlaylists(page, found);
      playlists = [...found.values()];
    } catch {
      // Signed out, or YouTube changed its page: the queue still works without playlists.
    }
  }

  function findPlaylists(node, found) {
    if (!node || typeof node !== 'object' || found.size >= maxItems) return;
    const item = node.musicTwoRowItemRenderer;
    const browseId = item?.navigationEndpoint?.browseEndpoint?.browseId;
    if (browseId?.startsWith('VL')) {
      const id = browseId.slice(2);
      found.set(id, {
        id,
        title: text(item.title?.runs),
        art: picture(item.thumbnailRenderer?.musicThumbnailRenderer?.thumbnail?.thumbnails),
      });
      return;
    }
    for (const value of Object.values(node)) findPlaylists(value, found);
  }

  function state() {
    const bar = document.querySelector('ytmusic-player-bar');
    const video = document.querySelector('video');
    return {
      type: 'state',
      // The media session's title is the one the browser hands Windows: it leaves out "(feat. ...)", which the
      // player bar shows, and DeskPilot matches the two to know YouTube Music is the one playing.
      title: navigator.mediaSession?.metadata?.title?.trim() || bar?.querySelector('.title')?.textContent?.trim() || '',
      playing: video ? !video.paused : false,
      repeat: repeatModes[bar?.getAttribute('repeat-mode')] ?? 'off',
      cover: cover(),
      queue: queue(),
      playlists,
    };
  }

  function send() {
    const now = state();
    const json = JSON.stringify(now);
    // Sending the same state again every 20 seconds keeps the extension's link to DeskPilot awake.
    if (json === sent && Date.now() - sentAt < heartbeatMs) return;
    sent = json;
    sentAt = Date.now();
    window.postMessage({ deskpilot: 'state', state: now }, location.origin);
  }

  const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

  async function run(command) {
    const bar = document.querySelector('ytmusic-player-bar');
    switch (command?.type) {
      case 'seek':
        if (Number.isFinite(command.to) && command.to >= 0) {
          document.querySelector('#movie_player')?.seekTo?.(command.to, true);
        }
        break;
      case 'shuffle':
        bar?.querySelector('.shuffle')?.click();
        break;
      case 'repeat':
        // The button steps off, all, one, off: press it until it shows the mode asked for.
        if (!Object.values(repeatModes).includes(command.mode)) break;
        for (let press = 0; press < 3 && repeatModes[bar?.getAttribute('repeat-mode')] !== command.mode; press++) {
          bar?.querySelector('.repeat')?.click();
          await wait(200);
        }
        break;
      case 'playSong':
        queueItems()
          .find(item => item.data?.videoId === command.id)
          ?.querySelector('ytmusic-play-button-renderer')
          ?.click();
        break;
      case 'playPlaylist':
        if (!idPattern.test(command.id ?? '')) break;
        // The page's own navigation: the playlist starts without reloading YouTube Music.
        document.querySelector('ytmusic-app')?.dispatchEvent(new CustomEvent('yt-navigate', {
          bubbles: true,
          composed: true,
          detail: { endpoint: { watchEndpoint: { playlistId: command.id } } },
        }));
        break;
    }
    send();
  }

  window.addEventListener('message', event => {
    if (event.source === window && event.data?.deskpilot === 'command') run(event.data.command);
  });
  loadPlaylists();
  setInterval(loadPlaylists, playlistsEveryMs);
  setInterval(send, 1000);
})();
