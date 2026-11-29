// Keeps one link to DeskPilot on this PC and passes messages between it and the YouTube Music tabs.
const agentUrl = 'ws://127.0.0.1:8741/youtube-music';
const retryMs = 5000;
const tabs = new Set();
// The tab DeskPilot sees and controls: the one playing, or the only one open.
let active = null;
let lastState = null;
let socket = null;

function sendToAgent(message) {
  if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify(message));
}

function connectAgent() {
  if (socket || tabs.size === 0) return;
  socket = new WebSocket(agentUrl);
  socket.onopen = () => {
    if (lastState) sendToAgent(lastState);
  };
  socket.onmessage = event => {
    try {
      active?.postMessage(JSON.parse(event.data));
    } catch {
      // A broken message, or the tab just closed: nothing to do.
    }
  };
  // DeskPilot isn't running, or it stopped: try again in a moment while YouTube Music is open.
  socket.onclose = () => {
    socket = null;
    setTimeout(connectAgent, retryMs);
  };
}

chrome.runtime.onConnect.addListener(port => {
  if (port.name !== 'youtube-music') return;
  tabs.add(port);
  port.onMessage.addListener(state => {
    if (!state.playing && active && active !== port) return;
    active = port;
    lastState = state;
    if (socket) sendToAgent(state);
    else connectAgent();
  });
  port.onDisconnect.addListener(() => {
    tabs.delete(port);
    if (active === port) {
      active = null;
      lastState = null;
      sendToAgent({ type: 'closed' });
    }
    if (tabs.size === 0) socket?.close();
  });
  connectAgent();
});
