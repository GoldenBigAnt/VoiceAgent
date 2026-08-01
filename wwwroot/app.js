/*
 * Browser side of the voice agent.
 *
 * Flow for one turn:
 *   hold mic -> WebRTC getUserMedia + MediaRecorder capture
 *   release  -> POST /stt   (audio bytes -> transcript)
 *            -> POST /agent (transcript -> assistant reply, with server-side memory)
 *            -> POST /tts   (reply -> audio bytes) -> play
 */

const micBtn = document.getElementById('micBtn');
const resetBtn = document.getElementById('resetBtn');
const statusEl = document.getElementById('status');
const transcriptEl = document.getElementById('transcript');
const player = document.getElementById('player');

// One conversation id per browser tab; the server keys its history off this.
let sessionId = sessionStorage.getItem('sessionId');
if (!sessionId) {
  sessionId = (crypto.randomUUID?.() ?? String(Date.now() + Math.random())).replace(/-/g, '');
  sessionStorage.setItem('sessionId', sessionId);
}

let mediaStream = null;
let recorder = null;
let chunks = [];
let recording = false;
let busy = false;

// How replies get spoken. Overwritten by GET /config on page load.
let speechConfig = { ttsProvider: 'elevenlabs', browserTtsFallback: true };

fetch('/config')
  .then(r => r.json())
  .then(cfg => { speechConfig = cfg; })
  .catch(() => { /* keep the defaults */ });

// ------------------------------------------------------------------ UI helpers

function setStatus(text) {
  statusEl.textContent = text;
}

function addMessage(role, text) {
  const wrap = document.createElement('div');
  wrap.className = `msg ${role}`;

  const who = document.createElement('span');
  who.className = 'who';
  who.textContent = role === 'user' ? 'You' : role === 'agent' ? 'Agent' : 'Error';

  const p = document.createElement('p');
  p.textContent = text;

  wrap.append(who, p);
  transcriptEl.append(wrap);
  transcriptEl.scrollTop = transcriptEl.scrollHeight;
  return wrap;
}

function setBusy(value) {
  busy = value;
  micBtn.disabled = value;
}

// ------------------------------------------------------------------ recording

async function getStream() {
  if (mediaStream && mediaStream.active) return mediaStream;
  mediaStream = await navigator.mediaDevices.getUserMedia({
    audio: { echoCancellation: true, noiseSuppression: true, autoGainControl: true }
  });
  return mediaStream;
}

function pickMimeType() {
  const candidates = [
    'audio/webm;codecs=opus',
    'audio/webm',
    'audio/ogg;codecs=opus',
    'audio/mp4'
  ];
  return candidates.find(t => MediaRecorder.isTypeSupported?.(t)) ?? '';
}

async function startRecording() {
  if (recording || busy) return;

  try {
    const stream = await getStream();
    const mimeType = pickMimeType();
    recorder = new MediaRecorder(stream, mimeType ? { mimeType } : undefined);
    chunks = [];

    recorder.ondataavailable = e => {
      if (e.data && e.data.size > 0) chunks.push(e.data);
    };
    recorder.onstop = () => {
      const blob = new Blob(chunks, { type: recorder.mimeType || 'audio/webm' });
      chunks = [];
      if (blob.size > 1000) {
        handleTurn(blob);
      } else {
        setStatus('That clip was too short. Hold the button while you speak.');
      }
    };

    recorder.start();
    recording = true;
    micBtn.classList.add('recording');
    setStatus('Listening...');
  } catch (err) {
    console.error(err);
    addMessage('error', 'Microphone access failed: ' + err.message);
    setStatus('Ready');
  }
}

function stopRecording() {
  if (!recording) return;
  recording = false;
  micBtn.classList.remove('recording');
  setStatus('Processing...');
  try {
    recorder.stop();
  } catch (err) {
    console.error(err);
  }
}

// ------------------------------------------------------------------ turn pipeline

async function handleTurn(blob) {
  setBusy(true);
  try {
    // 1. Speech to text
    setStatus('Transcribing...');
    const form = new FormData();
    const ext = blob.type.includes('ogg') ? 'ogg' : blob.type.includes('mp4') ? 'mp4' : 'webm';
    form.append('audio', blob, `recording.${ext}`);

    const sttRes = await fetch('/stt', { method: 'POST', body: form });
    if (!sttRes.ok) throw new Error(await describe(sttRes, 'Speech recognition failed'));
    const { text } = await sttRes.json();

    if (!text || !text.trim()) {
      setStatus('I did not catch that. Try again.');
      return;
    }
    addMessage('user', text);

    // 2. Agent reply
    setStatus('Thinking...');
    const agentRes = await fetch('/agent', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ text, sessionId })
    });
    if (!agentRes.ok) throw new Error(await describe(agentRes, 'Agent request failed'));
    const { reply, sessionId: returnedId } = await agentRes.json();
    if (returnedId) {
      sessionId = returnedId;
      sessionStorage.setItem('sessionId', sessionId);
    }
    addMessage('agent', reply);

    // 3. Speak the reply
    setStatus('Speaking...');
    await speak(reply);
    setStatus('Ready');
  } catch (err) {
    console.error(err);
    addMessage('error', err.message);
    setStatus('Ready');
  } finally {
    setBusy(false);
  }
}

async function describe(res, fallback) {
  try {
    const data = await res.json();
    return data.error ? `${fallback}: ${data.error}` : `${fallback} (${res.status})`;
  } catch {
    return `${fallback} (${res.status})`;
  }
}

// ------------------------------------------------------------------ speech output

/**
 * Speaks a reply. Uses whichever provider the server is configured for, and falls back to
 * the browser's built-in voice if ElevenLabs fails (out of credits, rate limited,
 * restricted voice) so the conversation is never left silent.
 */
async function speak(text) {
  if (speechConfig.ttsProvider === 'browser') {
    await speakInBrowser(text);
    return;
  }

  try {
    const res = await fetch('/tts', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ text })
    });
    if (!res.ok) throw new Error(await describe(res, 'Speech synthesis failed'));
    await play(await res.blob());
  } catch (err) {
    if (!speechConfig.browserTtsFallback) throw err;
    console.warn('Falling back to browser speech:', err.message);
    setStatus('Speaking (browser voice)...');
    await speakInBrowser(text);
  }
}

/** Picks the best-sounding installed voice; neural/online voices come first. */
function pickVoice() {
  const voices = speechSynthesis.getVoices().filter(v => v.lang.startsWith('en'));
  if (voices.length === 0) return null;

  const preferred = [/natural/i, /online/i, /google/i, /neural/i];
  for (const pattern of preferred) {
    const match = voices.find(v => pattern.test(v.name));
    if (match) return match;
  }
  return voices[0];
}

// getVoices() is empty until the list loads in some browsers.
if ('speechSynthesis' in window) {
  speechSynthesis.getVoices();
  speechSynthesis.onvoiceschanged = () => speechSynthesis.getVoices();
}

function speakInBrowser(text) {
  return new Promise(resolve => {
    if (!('speechSynthesis' in window)) {
      console.warn('This browser has no speech synthesis support.');
      resolve();
      return;
    }

    speechSynthesis.cancel();

    const utterance = new SpeechSynthesisUtterance(text);
    const voice = pickVoice();
    if (voice) utterance.voice = voice;
    utterance.rate = 1.0;
    utterance.pitch = 1.0;

    let settled = false;
    const done = () => {
      if (settled) return;
      settled = true;
      clearInterval(keepAlive);
      resolve();
    };

    utterance.onend = done;
    utterance.onerror = done;

    // Chrome stops long utterances after ~15s unless the queue is nudged.
    const keepAlive = setInterval(() => {
      if (!speechSynthesis.speaking) return done();
      speechSynthesis.pause();
      speechSynthesis.resume();
    }, 10000);

    speechSynthesis.speak(utterance);
  });
}

function play(blob) {
  return new Promise(resolve => {
    const url = URL.createObjectURL(blob);
    player.src = url;
    const done = () => {
      URL.revokeObjectURL(url);
      resolve();
    };
    player.onended = done;
    player.onerror = done;
    player.play().catch(err => {
      console.warn('Autoplay blocked or playback failed:', err);
      done();
    });
  });
}

// ------------------------------------------------------------------ wiring

// Hold to talk (mouse, touch and pen all arrive as pointer events).
micBtn.addEventListener('pointerdown', e => {
  e.preventDefault();
  micBtn.setPointerCapture?.(e.pointerId);
  startRecording();
});
micBtn.addEventListener('pointerup', stopRecording);
micBtn.addEventListener('pointercancel', stopRecording);
micBtn.addEventListener('contextmenu', e => e.preventDefault());

// Space bar works as a push-to-talk key too.
document.addEventListener('keydown', e => {
  if (e.code === 'Space' && !e.repeat && document.activeElement !== resetBtn) {
    e.preventDefault();
    startRecording();
  }
});
document.addEventListener('keyup', e => {
  if (e.code === 'Space') {
    e.preventDefault();
    stopRecording();
  }
});

resetBtn.addEventListener('click', async () => {
  await fetch('/reset', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ text: '', sessionId })
  }).catch(() => {});

  sessionId = (crypto.randomUUID?.() ?? String(Date.now() + Math.random())).replace(/-/g, '');
  sessionStorage.setItem('sessionId', sessionId);

  transcriptEl.innerHTML = '';
  addMessage('agent', 'Hi, thanks for calling NovaTech. How can I help you with your order or one of our products today?');
  setStatus('Ready');
});
