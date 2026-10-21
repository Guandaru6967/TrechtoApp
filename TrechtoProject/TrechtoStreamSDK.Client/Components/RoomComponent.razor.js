let userstream = null;
let screenstream = null;
let participantStreams = new Map();

export function LoadUserStream(stream)
{
   userstream = stream;

}
export function SetUserStream(stream)
{
}

export function SetParticipantTrack(participantid, track) {

 if (track.kind === "video") {

  const stream = new MediaStream();
  stream.addTrack(track);

  var videoElement = document.getElementById($`video-${participantid}`);
  videoElement.srcObject = stream;
  videoElement.play().catch(err => {
   console.error("Playing video  failed for participant :", participantid, err);
  });
 }
 else if (track.kind === "audio")
 {
  const stream = new MediaStream();
  stream.addTrack(track);
  var audioElement = document.getElementById($`audio-${participantid}`);
  audioElement.srcObject = stream;
  audioElement.play().catch(err => {
   console.error("Playing audio failed:", participantid, err);
  });
}
 if (stream.getVideoTracks().length == 0) {
   console.error(participantid, " has no video tracks to set to element");
  }

 
}
export function AddPartcipantTrack(participantid,track)
{
 if (!participantStreams.has(participantid))
 {
  participantStreams.set(participantid,new MediaStream());
 }
 var stream = participantStreams.get(participantStreams);
 stream.addTrack(track);
 
}

export function RemoveParticipantStream(participantid)
{
 if (participantStreams.has(participantid)) {
  participantStreams.delete(participantid);
 }
}

export function LoadScreenStream(stream)
{
 screenstream = stream;
}
export function ToggleVideo()
{
 if (screenstream)
 {
  for (var track in screenstream.getVideoTracks())
  {
   track.enabled = !track.enabled;
  }
 }
 if (userstream)
 {
  for (var track in userstream.getVideoTracks()) {
   track.enabled = !track.enabled;
  }
 }
}
export function ToggleAudio()
{
 if (screenstream) {
  for (var track in screenstream.getVideoTracks()) {
   track.enabled = !track.enabled;
  }
 }
 if (userstream) {
  for (var track in userstream.getVideoTracks())
  {
   track.enabled = !track.enabled;
  }
 }
}

export function SetGridMode() {
 const gridView = document.getElementById('grid-view');
 const spotlightView = document.getElementById('spotlight-view');
 const btnGrid = document.getElementById('btn-grid');
 const btnSpotlight = document.getElementById('btn-spotlight');
 gridView.classList.remove('hidden');
 spotlightView.classList.add('hidden');

 // Update Button Styles
/* btnGrid.classList.add('bg-white', 'shadow-sm', 'text-primary-600');
 btnGrid.classList.remove('text-neutral-500', 'hover:bg-white');

 btnSpotlight.classList.remove('bg-white', 'shadow-sm', 'text-neutral-900');
 btnSpotlight.classList.add('text-neutral-500', 'hover:bg-white');*/
}

export function SetSpotlightMode()
{
 const gridView = document.getElementById('grid-view');
 const spotlightView = document.getElementById('spotlight-view');
 const btnGrid = document.getElementById('btn-grid');
 const btnSpotlight = document.getElementById('btn-spotlight');
 gridView.classList.add('hidden');
 spotlightView.classList.remove('hidden');
 spotlightView.classList.add('flex'); // Ensure flex is applied

 // Update Button Styles
/* btnSpotlight.classList.add('bg-white', 'shadow-sm', 'text-primary-600');
 btnSpotlight.classList.remove('text-neutral-500', 'hover:bg-white');

 btnGrid.classList.remove('bg-white', 'shadow-sm', 'text-primary-600');
 btnGrid.classList.add('text-neutral-500', 'hover:bg-white');*/
}

// Chat Toggle Logic

let isChatOpen = true;

export function toggleChat (){
 const chatPanel = document.getElementById('chat-panel');
 const chatToggleBtn = document.getElementById('chat-toggle-btn');
 isChatOpen = !isChatOpen;
 if (isChatOpen) {
  chatPanel.classList.remove('chat-hidden');
  chatPanel.classList.add('chat-visible');
  chatToggleBtn.classList.add('bg-primary-50', 'text-primary-600');
  chatToggleBtn.classList.remove('text-neutral-500');
 } else {
  chatPanel.classList.remove('chat-visible');
  chatPanel.classList.add('chat-hidden');
  chatToggleBtn.classList.remove('bg-primary-50', 'text-primary-600');
  chatToggleBtn.classList.add('text-neutral-500');
 }
}

// Info Modal Logic

export function ToggleInfoModal()
{
 const infoModal = document.getElementById('info-modal');
 infoModal.classList.toggle('hidden');
}

/**
 * RecordingServiceJS.js
 *
 * Owns 100% of the recording pipeline:
 *   MediaStreamMerger  →  MediaRecorder  →  chunk buffer  →  WebSocket  →  server
 *
 * C# never touches a byte[]. It only sends commands (start/stop/pause/resume)
 * and receives scalar status callbacks via DotNetObjectReference.
 *
 * ═══════════════════════════════════════════════════════════════════════════
 *  API called from C# (BlazorJS.InvokeVoidAsync / InvokeAsync)
 * ═══════════════════════════════════════════════════════════════════════════
 *
 *  Merger
 *    createMerger(width, height)  → JS object ref (stored as _jsMergerRef in C#)
 *    mergerAddStream(merger, stream)
 *    mergerRemoveStream(merger, stream)
 *    mergerSetOutputSize(merger, w, h)
 *    mergerGetResult(merger)      → MediaStream
 *
 *  Stream helpers
 *    createMediaStream(audioTrack, videoTrack)  → MediaStream
 *    replaceAudioTrack(stream, newTrack)        → stream
 *    replaceVideoTrack(stream, newTrack)        → stream
 *
 *  Recorder
 *    initMediaRecorder(dotNetRef, merger, timesliceMs)
 *        Creates the MediaRecorder on the merger output. ondataavailable
 *        accumulates chunks in the internal buffer and calls OnJsBytesRecorded.
 *    stopMediaRecorder()
 *
 *  Upload worker
 *    startUploadWorker(dotNetRef, wsUrl, recordingId, meetingId, participantId, byteOffset)
 *    sendControlMessage(json)        – queues a text frame (StartRecordingStream etc.)
 *    completeAndClose(completeJson)  – flush + send complete frame + close
 *    finalizeUpload()                – flush + close (no complete frame)
 *    pauseRecordingAndUpload()       – pause MediaRecorder + stop drain loop
 *    resumeRecordingAndUpload()      – resume MediaRecorder + reconnect socket
 *    destroyWorker()                 – hard stop everything
 *
 * ═══════════════════════════════════════════════════════════════════════════
 *  Callbacks into C# (dotNet.invokeMethodAsync)
 * ═══════════════════════════════════════════════════════════════════════════
 *
 *  MediaRecorder
 *    OnJsRecordingStarted()
 *    OnJsRecordingStopped()
 *    OnJsRecordingError(message)
 *    OnJsBytesRecorded(n)         – bytes produced by ondataavailable
 *
 *  WebSocket
 *    OnJsSocketOpened()
 *    OnJsServerAck()              – server sent "RecordingStarted"
 *    OnJsSocketClosed(wasClean)
 *    OnJsSocketReconnecting(n)
 *    OnJsSocketReconnected()
 *
 *  Upload progress
 *    OnJsBytesUploaded(n)
 *    OnJsPendingBytes(n)          – bytes still in the internal buffer
 *    OnJsTimerTick()              – every 2 s
 *    OnJsUploadFailed(reason)
 *    OnJsUploadComplete()
 */

'use strict';

// ─────────────────────────────────────────────────────────────────────────────
//  Module state
// ─────────────────────────────────────────────────────────────────────────────

let _dotNet = null;
let _mediaRecorder = null;
let _socket = null;

// Internal chunk buffer: array of ArrayBuffer
const _chunkBuffer = [];

// Control message queue: { type:'text'|'binary', payload }
const _ctrlQueue = [];

let _destroyed = false;
let _paused = false;
let _finalizing = false;
let _completePayload = null;

let _drainRunning = false;
let _chunkReady = false;
let _reconnectCount = 0;
const MAX_RECONNECT = 20;

let _tickInterval = null;
const TICK_MS = 2000;
const POLL_MS = 100;

let _bytesSent = 0;

// ─────────────────────────────────────────────────────────────────────────────
//  MediaStreamMerger  (canvas-based, equivalent to the C# MediaStreamMerger)
// ─────────────────────────────────────────────────────────────────────────────

class MediaStreamMerger {
 constructor(width, height) {
  this.width = width || 1280;
  this.height = height || 720;
  this._streams = [];           // { stream, audioGain, hasVideo }
  this._canvas = document.createElement('canvas');
  this._canvas.width = this.width;
  this._canvas.height = this.height;
  this._ctx = this._canvas.getContext('2d');
  this._audioCtx = new AudioContext();
  this._dest = this._audioCtx.createMediaStreamDestination();
  this._rafId = null;
  this._result = null;
  this._start();
 }

 _start() {
  const canvasStream = this._canvas.captureStream(30);
  const audioTracks = this._dest.stream.getAudioTracks();
  this._result = new MediaStream([...canvasStream.getVideoTracks(), ...audioTracks]);
  this._drawLoop();
 }

 _drawLoop() {
  if (this._destroyed) return;
  this._ctx.clearRect(0, 0, this.width, this.height);

  // Find the video stream to draw (last added video wins)
  for (let i = this._streams.length - 1; i >= 0; i--) {
   const entry = this._streams[i];
   if (!entry.hasVideo) continue;
   const vt = entry.stream.getVideoTracks()[0];
   if (!vt || vt.readyState !== 'live') continue;

   if (!entry._video) {
    entry._video = document.createElement('video');
    entry._video.srcObject = new MediaStream([vt]);
    entry._video.autoplay = true;
    entry._video.muted = true;
    entry._video.play().catch(() => { });
   }
   if (entry._video.readyState >= 2) {
    this._ctx.drawImage(entry._video, 0, 0, this.width, this.height);
   }
   break;
  }

  this._rafId = requestAnimationFrame(() => this._drawLoop());
 }

 addStream(stream) {
  if (!stream) return;
  const audioTracks = stream.getAudioTracks();
  const videoTracks = stream.getVideoTracks();
  const entry = { stream, hasVideo: videoTracks.length > 0, _video: null };

  if (audioTracks.length > 0) {
   const src = this._audioCtx.createMediaStreamSource(stream);
   const gain = this._audioCtx.createGain();
   src.connect(gain);
   gain.connect(this._dest);
   entry.audioGain = gain;
   entry.audioSrc = src;
  }
  this._streams.push(entry);
 }

 removeStream(stream) {
  const idx = this._streams.findIndex(e => e.stream === stream);
  if (idx === -1) return;
  const entry = this._streams.splice(idx, 1)[0];
  if (entry.audioSrc) { try { entry.audioSrc.disconnect(); } catch { } }
  if (entry.audioGain) { try { entry.audioGain.disconnect(); } catch { } }
  if (entry._video) { entry._video.srcObject = null; }
 }

 setOutputSize(w, h) {
  this.width = w;
  this.height = h;
  this._canvas.width = w;
  this._canvas.height = h;
 }

 getResult() {
  return this._result;
 }

 destroy() {
  this._destroyed = true;
  if (this._rafId) cancelAnimationFrame(this._rafId);
  this._streams.forEach(e => this.removeStream(e.stream));
  try { this._audioCtx.close(); } catch { }
 }
}

// Map of merger refs (WeakRef not reliable for interop; use simple id map)
const _mergers = new Map();
let _mergerId = 0;

// ─────────────────────────────────────────────────────────────────────────────
//  Exported: Merger API
// ─────────────────────────────────────────────────────────────────────────────

export function createMerger(width, height) {
 const merger = new MediaStreamMerger(width, height);
 const id = ++_mergerId;
 _mergers.set(id, merger);
 // Return a plain object the Blazor JS interop will hand back as an
 // IJSObjectReference-compatible handle.
 return { __mergerId: id };
}

export function mergerAddStream(mergerHandle, stream) {
 _getMerger(mergerHandle)?.addStream(stream);
}

export function mergerRemoveStream(mergerHandle, stream) {
 _getMerger(mergerHandle)?.removeStream(stream);
}

export function mergerSetOutputSize(mergerHandle, w, h) {
 _getMerger(mergerHandle)?.setOutputSize(w, h);
}

export function mergerGetResult(mergerHandle) {
 return _getMerger(mergerHandle)?.getResult() ?? null;
}

function _getMerger(handle) {
 const id = handle?.__mergerId;
 return id != null ? _mergers.get(id) : null;
}

// ─────────────────────────────────────────────────────────────────────────────
//  Exported: Stream helpers  (called by Streams partial via BlazorJS)
// ─────────────────────────────────────────────────────────────────────────────

export function createMediaStream(audioTrack, videoTrack) {
 const tracks = [];
 if (audioTrack) tracks.push(audioTrack);
 if (videoTrack) tracks.push(videoTrack);
 return new MediaStream(tracks);
}

export function replaceAudioTrack(stream, newTrack) {
 stream.getAudioTracks().forEach(t => { stream.removeTrack(t); t.stop(); });
 if (newTrack) stream.addTrack(newTrack);
 return stream;
}

export function replaceVideoTrack(stream, newTrack) {
 stream.getVideoTracks().forEach(t => { stream.removeTrack(t); t.stop(); });
 if (newTrack) stream.addTrack(newTrack);
 return stream;
}

// ─────────────────────────────────────────────────────────────────────────────
//  Exported: MediaRecorder lifecycle
// ─────────────────────────────────────────────────────────────────────────────

/**
 * Create and start the MediaRecorder on the merger's output stream.
 * @param {DotNetObjectReference} dotNetRef
 * @param {{ __mergerId: number }}  mergerHandle
 * @param {number}                  timesliceMs   ondataavailable interval
 */
export async function initMediaRecorder(dotNetRef, mergerHandle, timesliceMs) {
 _dotNet = dotNetRef;

 const merger = _getMerger(mergerHandle);
 if (!merger) throw new Error('[REC-JS] Merger not found for handle: ' + JSON.stringify(mergerHandle));

 const stream = merger.getResult();
 const mimeType = _pickMimeType();

 _mediaRecorder = new MediaRecorder(stream, mimeType ? { mimeType } : {});

 _mediaRecorder.ondataavailable = async (e) => {
  if (!e.data || e.data.size === 0) return;

  const buf = await e.data.arrayBuffer();
  _chunkBuffer.push(buf);
  _chunkReady = true;

  // Report bytes recorded to C# (no data crosses the boundary)
  await _cb('OnJsBytesRecorded', buf.byteLength);

  // Report pending bytes so C#'s IsSaving stays accurate
  await _cb('OnJsPendingBytes', _pendingBytes());
 };

 _mediaRecorder.onstop = async () => {
  await _cb('OnJsRecordingStopped');
 };

 _mediaRecorder.onerror = async (e) => {
  const msg = e.error?.message ?? e.toString();
  await _cb('OnJsRecordingError', msg);
 };

 _mediaRecorder.onstart = async () => {
  await _cb('OnJsRecordingStarted');
 };

 _mediaRecorder.start(timesliceMs || 2500);
}

export function stopMediaRecorder() {
 if (_mediaRecorder && _mediaRecorder.state !== 'inactive') {
  // Request a final chunk before stopping
  _mediaRecorder.requestData();
  _mediaRecorder.stop();
 }
}

function _pauseMediaRecorder() {
 if (_mediaRecorder && _mediaRecorder.state === 'recording')
  _mediaRecorder.pause();
}

function _resumeMediaRecorder() {
 if (_mediaRecorder && _mediaRecorder.state === 'paused')
  _mediaRecorder.resume();
}

function _pickMimeType() {
 const candidates = [
  'video/webm;codecs=vp9,opus',
  'video/webm;codecs=vp8,opus',
  'video/webm',
 ];
 return candidates.find(t => MediaRecorder.isTypeSupported(t)) ?? '';
}

// ─────────────────────────────────────────────────────────────────────────────
//  Exported: Upload worker
// ─────────────────────────────────────────────────────────────────────────────

/**
 * Start the upload worker. Connects the WebSocket and begins draining.
 */
export async function startUploadWorker(
 dotNetRef, wsUrl, recordingId, meetingId, participantId, byteOffset = 0
) {
 if (_destroyed) { console.warn('[REC-JS] startUploadWorker after destroy'); return; }

 _dotNet = dotNetRef;
 _paused = false;
 _finalizing = false;
 _reconnectCount = 0;
 _bytesSent = byteOffset;

 _startTickTimer();
 await _connectSocket(wsUrl, recordingId, meetingId, participantId);
 _startDrainLoop();
}

/** Queue a JSON text control frame (StartRecordingStream, etc.) */
export function sendControlMessage(json) {
 _ctrlQueue.push({ type: 'text', payload: json });
 _chunkReady = true;
}

/** Flush buffer + send complete frame + close */
export async function completeAndClose(completeJson) {
 _completePayload = completeJson ?? null;
 _finalizing = true;
 _chunkReady = true;
}

/** Flush buffer + close (no complete frame) */
export async function finalizeUpload() {
 _finalizing = true;
 _chunkReady = true;
}

/** Pause both MediaRecorder and the upload drain loop */
export function pauseRecordingAndUpload() {
 _paused = true;
 _pauseMediaRecorder();
}

/** Resume MediaRecorder + reconnect socket + resume drain loop */
export async function resumeRecordingAndUpload() {
 _paused = false;
 _resumeMediaRecorder();
 if (!_socketOpen()) {
  _reconnectCount = 0;
  // wsUrl is stored on the socket closure; we reconnect with same params
  if (_lastConnectArgs) {
   await _connectSocket(..._lastConnectArgs);
  }
 }
}

/** Hard destroy — called from C# DisposeAsync */
export function destroyWorker() {
 _destroyed = true;
 _paused = true;
 _stopTickTimer();
 stopMediaRecorder();
 _closeSocket(false);

 _mergers.forEach(m => m.destroy());
 _mergers.clear();

 _dotNet = null;
}

// ─────────────────────────────────────────────────────────────────────────────
//  WebSocket
// ─────────────────────────────────────────────────────────────────────────────

let _lastConnectArgs = null;  // saved for reconnect after pause

async function _connectSocket(wsUrl, recordingId, meetingId, participantId) {
 if (_destroyed) return;
 if (_socketOpen() || (_socket && _socket.readyState === WebSocket.CONNECTING)) return;

 _lastConnectArgs = [wsUrl, recordingId, meetingId, participantId];

 console.log(`[REC-JS] Connecting: ${wsUrl}`);
 _socket = new WebSocket(wsUrl);
 _socket.binaryType = 'arraybuffer';

 _socket.onopen = async () => {
  console.log('[REC-JS] Socket opened.');
  _reconnectCount = 0;
  await _cb('OnJsSocketOpened');
  _chunkReady = true; // flush any queued control messages
 };

 _socket.onmessage = async (event) => {
  try {
   const data = typeof event.data === 'string' ? event.data : null;
   if (!data) return;
   const msg = JSON.parse(data);
   if (msg.message === 'RecordingStarted' || msg.Message === 'RecordingStarted') {
    await _cb('OnJsServerAck');
   }
  } catch { /* non-JSON or binary ack — ignore */ }
 };

 _socket.onclose = async (event) => {
  console.warn(`[REC-JS] Socket closed code=${event.code} clean=${event.wasClean}`);
  await _cb('OnJsSocketClosed', event.wasClean);

  if (!_destroyed && !_finalizing && _reconnectCount < MAX_RECONNECT) {
   _reconnectCount++;
   const delay = Math.min(1000 * _reconnectCount, 10_000);
   await _cb('OnJsSocketReconnecting', _reconnectCount);
   console.log(`[REC-JS] Reconnecting in ${delay}ms (attempt ${_reconnectCount})`);
   await _sleep(delay);
   if (!_paused && !_destroyed && _lastConnectArgs) {
    await _connectSocket(..._lastConnectArgs);
    await _cb('OnJsSocketReconnected');
   }
  }
 };

 _socket.onerror = async (err) => {
  const msg = err?.message ?? 'WebSocket error';
  console.error('[REC-JS] Socket error:', msg);
  await _cb('OnJsUploadFailed', msg);
 };
}

function _closeSocket(clean) {
 if (!_socket) return;
 try {
  if (_socket.readyState === WebSocket.OPEN ||
   _socket.readyState === WebSocket.CONNECTING) {
   _socket.close(clean ? 1000 : 1001);
  }
 } catch { /* ignore */ }
 _socket = null;
}

function _socketOpen() {
 return _socket?.readyState === WebSocket.OPEN;
}

// ─────────────────────────────────────────────────────────────────────────────
//  Drain loop  (runs as an async JS loop — never blocks Blazor render thread)
// ─────────────────────────────────────────────────────────────────────────────

async function _startDrainLoop() {
 if (_drainRunning) return;
 _drainRunning = true;
 console.log('[REC-JS] Drain loop started.');

 while (!_destroyed) {
  if (!_chunkReady && !_finalizing) {
   await _sleep(POLL_MS);
   continue;
  }
  _chunkReady = false;

  if (_paused && !_finalizing) {
   await _sleep(POLL_MS);
   continue;
  }

  if (!_socketOpen()) {
   await _sleep(POLL_MS);
   continue;
  }

  // ── Flush control message queue (text frames) ──────────────────────
  while (_ctrlQueue.length > 0 && _socketOpen()) {
   const item = _ctrlQueue.shift();
   try {
    _socket.send(item.payload);
    console.log('[REC-JS] Sent control frame.');
   } catch (ex) {
    console.error('[REC-JS] Control frame send error:', ex);
    _ctrlQueue.unshift(item); // retry
    break;
   }
  }

  // ── Drain binary chunk buffer ───────────────────────────────────────
  let totalSent = 0;
  while (_chunkBuffer.length > 0 && _socketOpen()) {
   const buf = _chunkBuffer.shift();
   try {
    _socket.send(buf);
    totalSent += buf.byteLength;
    _bytesSent += buf.byteLength;
   } catch (ex) {
    console.error('[REC-JS] Binary send error:', ex);
    _chunkBuffer.unshift(buf); // put it back
    await _cb('OnJsUploadFailed', ex.toString());
    break;
   }
  }

  if (totalSent > 0) {
   await _cb('OnJsBytesUploaded', totalSent);
   await _cb('OnJsPendingBytes', _pendingBytes());
  }

  // ── Finalize: all data sent, send complete frame, close ────────────
  if (_finalizing && _chunkBuffer.length === 0 && _ctrlQueue.length === 0) {
   if (_completePayload && _socketOpen()) {
    console.log('[REC-JS] Sending CompleteRecordingStream frame.');
    try { _socket.send(_completePayload); } catch { /* best effort */ }
    _completePayload = null;
    await _sleep(300); // let server receive it
   }

   console.log('[REC-JS] Drain complete — closing socket.');
   _stopTickTimer();
   _closeSocket(true);
   await _cb('OnJsUploadComplete');
   _drainRunning = false;
   return;
  }

  await _sleep(POLL_MS);
 }

 _drainRunning = false;
 console.log('[REC-JS] Drain loop exited.');
}

// ─────────────────────────────────────────────────────────────────────────────
//  Tick timer
// ─────────────────────────────────────────────────────────────────────────────

function _startTickTimer() {
 _stopTickTimer();
 _tickInterval = setInterval(async () => {
  if (!_destroyed) await _cb('OnJsTimerTick');
 }, TICK_MS);
}

function _stopTickTimer() {
 if (_tickInterval !== null) { clearInterval(_tickInterval); _tickInterval = null; }
}

// ─────────────────────────────────────────────────────────────────────────────
//  Helpers
// ─────────────────────────────────────────────────────────────────────────────

async function _cb(method, ...args) {
 if (!_dotNet) return null;
 try {
  return await _dotNet.invokeMethodAsync(method, ...args);
 } catch (ex) {
  if (!_destroyed) console.warn(`[REC-JS] Callback "${method}" failed:`, ex);
  return null;
 }
}

function _pendingBytes() {
 return _chunkBuffer.reduce((sum, b) => sum + b.byteLength, 0);
}

function _sleep(ms) {
 return new Promise(r => setTimeout(r, ms));
}

// Keep fullscreen requests directly inside the trusted click event. Calling
// requestFullscreen through an async Blazor/.NET round trip can lose the
// browser's transient user activation and be rejected by the browser.
let trechtoFullscreenHandlerInstalled = false;
export function InitializeFullScreenButtons() {
    if (trechtoFullscreenHandlerInstalled) return;
    trechtoFullscreenHandlerInstalled = true;

    document.addEventListener("click", (event) => {
        const button = event.target?.closest?.("[data-fullscreen-target]");
        if (!button) return;

        event.preventDefault();
        event.stopPropagation();

        const targetId = button.getAttribute("data-fullscreen-target");
        const target = targetId ? document.getElementById(targetId) : null;
        if (!target) {
            console.warn("Trechto fullscreen target not found:", targetId);
            return;
        }

        const currentFullscreen = document.fullscreenElement || document.webkitFullscreenElement;
        if (currentFullscreen === target) {
            const exit = document.exitFullscreen || document.webkitExitFullscreen;
            if (exit) {
                const result = exit.call(document);
                result?.catch?.(error => console.warn("Could not exit fullscreen:", error));
            }
            return;
        }

        // Invoke the request synchronously in the trusted click handler.
        const requestFullscreen = target.requestFullscreen || target.webkitRequestFullscreen || target.msRequestFullscreen;
        if (requestFullscreen) {
            try {
                const result = requestFullscreen.call(target);
                result?.catch?.(error => console.warn("Could not enter fullscreen:", error));
            } catch (error) {
                console.warn("Could not enter fullscreen:", error);
            }
        } else if (target.tagName === "VIDEO" && typeof target.webkitEnterFullscreen === "function") {
            target.webkitEnterFullscreen();
        }
    }, true);

    const updateFullscreenClass = () => {
        document.querySelectorAll(".trechto-room__fullscreen-active").forEach(element => {
            element.classList.remove("trechto-room__fullscreen-active");
        });
        const active = document.fullscreenElement || document.webkitFullscreenElement;
        if (active) active.classList.add("trechto-room__fullscreen-active");
    };
    document.addEventListener("fullscreenchange", updateFullscreenClass);
    document.addEventListener("webkitfullscreenchange", updateFullscreenClass);
}
