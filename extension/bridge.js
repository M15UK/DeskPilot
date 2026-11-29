// Carries messages between YouTube Music's page (page.js) and the extension's link to DeskPilot (background.js).
let port = null;

function connect() {
  try {
    port = chrome.runtime.connect({ name: 'youtube-music' });
  } catch {
    // The extension was updated or removed, so this old copy of the bridge stops.
    port = null;
    return;
  }
  port.onMessage.addListener(command => window.postMessage({ deskpilot: 'command', command }, location.origin));
  port.onDisconnect.addListener(() => {
    port = null;
    setTimeout(connect, 1000);
  });
}

window.addEventListener('message', event => {
  if (event.source !== window || event.data?.deskpilot !== 'state') return;
  try {
    port?.postMessage(event.data.state);
  } catch {
    port = null;
  }
});

connect();
