// RecordingSession.js is optional during meeting startup. A recording dependency
// must never prevent the meeting's own media UI from loading, so resolve SignalR
// lazily when a recording hub connection is actually requested.
let signalR = globalThis.signalR || null;

function requireSignalRClient() {
    signalR = signalR || globalThis.signalR || null;
    if (!signalR || !signalR.Subject || !signalR.HubConnectionBuilder) {
        throw new Error("[REC] SignalR client is unavailable. Check that /js/signalr.js loads before starting recording.");
    }
    return signalR;
}

//import * as VideoStreamMerger from './video-merger.bundle';
//var VideoStreamMerger = (() => { var t = { 618: function (t) { t.exports = function () { "use strict"; var t = { d: function (e, i) { for (var s in i) t.o(i, s) && !t.o(e, s) && Object.defineProperty(e, s, { enumerable: !0, get: i[s] }) }, o: function (t, e) { return Object.prototype.hasOwnProperty.call(t, e) }, r: function (t) { "undefined" != typeof Symbol && Symbol.toStringTag && Object.defineProperty(t, Symbol.toStringTag, { value: "Module" }), Object.defineProperty(t, "__esModule", { value: !0 }) } }, e = {}; t.r(e), t.d(e, { VideoStreamMerger: function () { return i } }); class i { constructor(t) { this.width = 720, this.height = 405, this.fps = 25, this._streams = [], this._frameCount = 0, this.clearRect = !0, this.started = !1, this.result = null, this.supported = null, this._canvas = null, this._ctx = null, this._videoSyncDelayNode = null, this._audioDestination = null, this._audioCtx = null; const e = window.AudioContext || window.webkitAudioContext, i = !(!window.AudioContext || !(new e).createMediaStreamDestination), s = !!document.createElement("canvas").captureStream; if (!(this.supported = i && s)) return; this.setOptions(t); const a = this._audioCtx = new e, o = this._audioDestination = null == a ? void 0 : a.createMediaStreamDestination(); this._videoSyncDelayNode = a.createDelay(5), this._videoSyncDelayNode.connect(o), this._setupConstantNode(), this.started = !1, this.result = null, this._backgroundAudioHack() } setOptions(t) { t = t || {}, this._audioCtx = t.audioContext || new AudioContext, this.width = t.width || this.width, this.height = t.height || this.width, this.fps = t.fps || this.fps, this.clearRect = void 0 === t.clearRect || t.clearRect } setOutputSize(t, e) { this.width = t, this.height = e, this._canvas && (this._canvas.setAttribute("width", this.width.toString()), this._canvas.setAttribute("height", this.height.toString())) } getAudioContext() { return this._audioCtx } getAudioDestination() { return this._audioDestination } getCanvasContext() { return this._ctx } _backgroundAudioHack() { if (this._audioCtx) { const t = this._createConstantSource(), e = this._audioCtx.createGain(); e && t && (e.gain.value = .001, t.connect(e), e.connect(this._audioCtx.destination), t.start()) } } _setupConstantNode() { if (this._audioCtx && this._videoSyncDelayNode) { const t = this._createConstantSource(); if (t) { t.start(); const e = this._audioCtx.createGain(); e.gain.value = 0, t.connect(e), e.connect(this._videoSyncDelayNode) } } } _createConstantSource() { if (this._audioCtx) { if (this._audioCtx.createConstantSource) return this._audioCtx.createConstantSource(); const t = this._audioCtx.createBufferSource(), e = this._audioCtx.createBuffer(1, 1, this._audioCtx.sampleRate); return e.getChannelData(0)[0] = 10, t.buffer = e, t.loop = !0, t } } updateIndex(t, e) { "string" == typeof t && (t = { id: t }), e = null == e ? 0 : e; for (let i = 0; i < this._streams.length; i++)t.id === this._streams[i].id && (this._streams[i].index = e); this._sortStreams() } _sortStreams() { this._streams = this._streams.sort(((t, e) => t.index - e.index)) } addMediaElement(t, e, i) { if ((i = i || {}).x = i.x || 0, i.y = i.y || 0, i.width = i.width || this.width, i.height = i.height || this.height, i.mute = i.mute || i.muted || !1, i.oldDraw = i.draw, i.oldAudioEffect = i.audioEffect, e instanceof HTMLVideoElement || e instanceof HTMLImageElement ? i.draw = (t, s, a) => { if (i.oldDraw) i.oldDraw(t, e, a); else { const s = null == i.width ? this.width : i.width, o = null == i.height ? this.height : i.height; t.drawImage(e, i.x, i.y, s, o), a() } } : i.draw = null, this._audioCtx && !i.mute) { const t = e._mediaElementSource || this._audioCtx.createMediaElementSource(e); e._mediaElementSource = t, t.connect(this._audioCtx.destination); const s = this._audioCtx.createGain(); t.connect(s), (e instanceof HTMLVideoElement || e instanceof HTMLAudioElement) && e.muted ? (e.muted = !1, e.volume = .001, s.gain.value = 1e3) : s.gain.value = 1, i.audioEffect = (t, e) => { i.oldAudioEffect ? i.oldAudioEffect(s, e) : s.connect(e) }, i.oldAudioEffect = null } this.addStream(t, i) } addStream(t, e) { if ("string" == typeof t) return this._addData(t, e); e = e || {}; const i = { isData: !1 }; i.x = e.x || 0, i.y = e.y || 0, i.width = e.width, i.height = e.height, i.draw = e.draw || null, i.mute = e.mute || e.muted || !1, i.audioEffect = e.audioEffect || null, i.index = null == e.index ? 0 : e.index, i.hasVideo = t.getVideoTracks().length > 0, i.hasAudio = t.getAudioTracks().length > 0; let s = null; for (let e = 0; e < this._streams.length; e++)this._streams[e].id === t.id && (s = this._streams[e].element); s || (s = document.createElement("video"), s.autoplay = !0, s.muted = !0, s.playsInline = !0, s.srcObject = t, s.setAttribute("style", "position:fixed; left: 0px; top:0px; pointer-events: none; opacity:0;"), document.body.appendChild(s), s.play().catch(null), i.hasAudio && this._audioCtx && !i.mute && (i.audioSource = this._audioCtx.createMediaStreamSource(t), i.audioOutput = this._audioCtx.createGain(), i.audioOutput.gain.value = 1, i.audioEffect ? i.audioEffect(i.audioSource, i.audioOutput) : i.audioSource.connect(i.audioOutput), i.audioOutput.connect(this._videoSyncDelayNode))), i.element = s, i.id = t.id || null, this._streams.push(i), this._sortStreams() } removeStream(t) { "string" == typeof t && (t = { id: t }); for (let e = 0; e < this._streams.length; e++) { const i = this._streams[e]; t.id === i.id && (i.audioSource && (i.audioSource = null), i.audioOutput && (i.audioOutput.disconnect(this._videoSyncDelayNode), i.audioOutput = null), i.element && i.element.remove(), this._streams[e] = null, this._streams.splice(e, 1), e--) } } _addData(t, e) { e = e || {}; const i = { isData: !0 }; i.draw = e.draw || null, i.audioEffect = e.audioEffect || null, i.id = t, i.element = null, i.index = null == e.index ? 0 : e.index, this._videoSyncDelayNode && this._audioCtx && i.audioEffect && (i.audioOutput = this._audioCtx.createGain(), i.audioOutput.gain.value = 1, i.audioEffect(null, i.audioOutput), i.audioOutput.connect(this._videoSyncDelayNode)), this._streams.push(i), this._sortStreams() } _requestAnimationFrame(t) { let e = !1; const i = setInterval((() => { !e && document.hidden && (e = !0, clearInterval(i), t()) }), 1e3 / this.fps); requestAnimationFrame((() => { e || (e = !0, clearInterval(i), t()) })) } start() { var t, e, i, s, a; this._canvas = document.createElement("canvas"), this._canvas.setAttribute("width", this.width.toString()), this._canvas.setAttribute("height", this.height.toString()), this._canvas.setAttribute("style", "position:fixed; left: 110%; pointer-events: none"), this._ctx = this._canvas.getContext("2d"), this.started = !0, this._requestAnimationFrame(this._draw.bind(this)), this.result = (null === (t = this._canvas) || void 0 === t ? void 0 : t.captureStream(this.fps)) || null; const o = null === (e = this.result) || void 0 === e ? void 0 : e.getAudioTracks()[0]; o && (null === (i = this.result) || void 0 === i || i.removeTrack(o)); const n = null === (s = this._audioDestination) || void 0 === s ? void 0 : s.stream.getAudioTracks(); n && n.length && (null === (a = this.result) || void 0 === a || a.addTrack(n[0])) } _updateAudioDelay(t) { this._videoSyncDelayNode && this._audioCtx && this._videoSyncDelayNode.delayTime.setValueAtTime(t / 1e3, this._audioCtx.currentTime) } _draw() { var t; if (!this.started) return; this._frameCount++; let e = 0; this._frameCount % 60 == 0 && (e = performance.now()); let i = this._streams.length; const s = () => { if (i--, i <= 0) { if (this._frameCount % 60 == 0) { const t = performance.now(); this._updateAudioDelay(t - e) } this._requestAnimationFrame(this._draw.bind(this)) } }; this.clearRect && (null === (t = this._ctx) || void 0 === t || t.clearRect(0, 0, this.width, this.height)), this._streams.forEach((t => { t.draw ? t.draw(this._ctx, t.element, s) : !t.isData && t.hasVideo ? (this._drawVideo(t.element, t), s()) : s() })), 0 === this._streams.length && s() } _drawVideo(t, e) { var i; const s = this.height, a = this.width, o = e.height || s, n = e.width || a; let d = e.x || 0, r = e.y || 0; try { null === (i = this._ctx) || void 0 === i || i.drawImage(t, d, r, n, o) } catch (t) { console.error(t) } } stop() { var t, e; this.started = !1, this._canvas = null, this._ctx = null, this._streams.forEach((t => { t.element && t.element.remove() })), this._streams = [], null === (t = this._audioCtx) || void 0 === t || t.close(), this._audioCtx = null, this._audioDestination = null, this._videoSyncDelayNode = null, null === (e = this.result) || void 0 === e || e.getTracks().forEach((t => { t.stop() })), this.result = null } destroy() { this.stop() } } return "undefined" != typeof window && (window.VideoStreamMerger = i), e }() } }, e = {}; function i(s) { var a = e[s]; if (void 0 !== a) return a.exports; var o = e[s] = { exports: {} }; return t[s].call(o.exports, o, o.exports, i), o.exports } i.n = t => { var e = t && t.__esModule ? () => t.default : () => t; return i.d(e, { a: e }), e }, i.d = (t, e) => { for (var s in e) i.o(e, s) && !i.o(t, s) && Object.defineProperty(t, s, { enumerable: !0, get: e[s] }) }, i.o = (t, e) => Object.prototype.hasOwnProperty.call(t, e), (() => { "use strict"; var t = i(618); window.VideoStreamMerger = t.VideoStreamMerger })() })();
class StreamComposer {

	constructor({
		width = 1920,
		height = 1080,
		fps = 30
	} = {}) {

		this.width = width;
		this.height = height;
		this.fps = fps;

		//----------------------------------------
		// Canvas
		//----------------------------------------

		this.canvas = document.createElement("canvas");
		this.canvas.width = width;
		this.canvas.height = height;

		this.ctx = this.canvas.getContext("2d");

		//----------------------------------------
		// Video
		//----------------------------------------

		this.videoElement = document.createElement("video");
		this.videoElement.autoplay = true;
		this.videoElement.playsInline = true;
		this.videoElement.muted = true;

		this.currentVideoTrack = null;

		//----------------------------------------
		// Audio
		//----------------------------------------

		this.audioContext = new AudioContext();

		this.destination =
			this.audioContext.createMediaStreamDestination();

		this.audioSources = new Map();

		//----------------------------------------
		// Output Stream
		//----------------------------------------

		this.outputStream =
			this.canvas.captureStream(fps);

		const audioTrack =
			this.destination.stream.getAudioTracks()[0];

		if (audioTrack)
			this.outputStream.addTrack(audioTrack);

		//----------------------------------------

		this.running = true;

		this.render();
	}

	//----------------------------------------------------------
	// Public
	//----------------------------------------------------------

	get stream() {
		return this.outputStream;
	}

	//----------------------------------------------------------
	// VIDEO
	//----------------------------------------------------------

	async addVideoTrack(track) {

		if (!(track instanceof MediaStreamTrack))
			throw new Error("track must be a MediaStreamTrack");

		if (track.kind !== "video")
			throw new Error("track must be a video track");

		this.currentVideoTrack = track;

		const stream = new MediaStream([track]);

		this.videoElement.srcObject = stream;

		try {
			await this.videoElement.play();
		}
		catch {
			// Ignore autoplay failures.
		}
	}

	removeVideoTrack() {

		this.currentVideoTrack = null;

		this.videoElement.pause();

		this.videoElement.srcObject = null;
	}

	//----------------------------------------------------------
	// AUDIO
	//----------------------------------------------------------

	addAudioTrack(track) {

		if (!(track instanceof MediaStreamTrack))
			throw new Error("track must be a MediaStreamTrack");

		if (track.kind !== "audio")
			throw new Error("track must be an audio track");

		if (this.audioSources.has(track.id))
			return;

		const stream = new MediaStream([track]);

		const source =
			this.audioContext.createMediaStreamSource(stream);

		source.connect(this.destination);

		this.audioSources.set(track.id, source);
	}

	removeAudioTrack(track) {

		const source = this.audioSources.get(track.id);

		if (!source)
			return;

		source.disconnect();

		this.audioSources.delete(track.id);
	}

	//----------------------------------------------------------
	// Rendering
	//----------------------------------------------------------

	render = () => {

		if (!this.running)
			return;

		const ctx = this.ctx;

		//----------------------------------
		// Black background
		//----------------------------------

		ctx.fillStyle = "black";
		ctx.fillRect(0, 0, this.width, this.height);

		//----------------------------------
		// Draw current video
		//----------------------------------

		if (
			this.videoElement.srcObject &&
			this.videoElement.readyState >= 2
		) {

			const vw = this.videoElement.videoWidth;
			const vh = this.videoElement.videoHeight;

			if (vw > 0 && vh > 0) {

				const scale = Math.min(
					this.width / vw,
					this.height / vh
				);

				const drawWidth = vw * scale;
				const drawHeight = vh * scale;

				const x = (this.width - drawWidth) / 2;
				const y = (this.height - drawHeight) / 2;

				ctx.drawImage(
					this.videoElement,
					x,
					y,
					drawWidth,
					drawHeight
				);
			}
		}

		requestAnimationFrame(this.render);
	}

	//----------------------------------------------------------
	// Cleanup
	//----------------------------------------------------------

	async dispose() {

		this.running = false;

		this.removeVideoTrack();

		for (const source of this.audioSources.values()) {
			source.disconnect();
		}

		this.audioSources.clear();

		this.outputStream
			.getTracks()
			.forEach(t => t.stop());

		await this.audioContext.close();
	}

}

var uploadSubject = signalR && signalR.Subject ? new signalR.Subject() : null;
var outputurl = "";
var connection = null;
var recordingConnectionStartTask = null;
var complete = false;
var total_datasize = 0;
var socketConnection = null;
var MeetingId = "";
var RecordingId = "";
var ParticipantId = "";
var UserId = "";
let RecorderEpochId = "";

function createRecorderEpochId() {
 if (globalThis.crypto && typeof globalThis.crypto.randomUUID === "function") {
  return globalThis.crypto.randomUUID();
 }
 return `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}-${Math.random().toString(36).slice(2)}`;
}
var WebsocketEndpoint = "";
const mimeType = 'video/webm';
let nextByteStart = 0;
var CHUNK_SIZE = 1 * 1024 * 128;
const MAX_RECORDING_CHUNK_SIZE = 1 * 1024 * 256;
let recordingChunkSendInProgress = false;
let pendingChunkRetryTimer = null;
let pendingChunkRetryCount = 0;
let lastUploadWarningAt = 0;
const maxRetries = 3; // Number of upload retry attempts
const lockName = 'uploadLock'; // Used by Web Locks API for sequential uploads
let activeUploads = 0; // Track number of chunks currently uploading
let isFinalizing = false;

let buffer = new Blob([], { type: mimeType });
let bufferSize = 0;
var mediarecorder = null;
var socketSessionStarted = false;
var RecordingSessionJSRef = null;
let sessionbuffer = null;
let wakeLock = null;
let uploadComplete = false;

// Best-effort full-page-exit hint. The server finalizes asynchronously after a reconnect grace
// period, so this does not block navigation or add recording work to the UI thread.
function notifyRecordingPageExit() {
 // Ask MediaRecorder to emit its current segment even if SignalR has already dropped.
 // The final segment is best-effort during a browser unload; all chunks already acknowledged
 // by the server are finalized by the server-side disconnect handler.
 try {
  if (mediarecorder && mediarecorder.state === "recording") mediarecorder.requestData();
 } catch (error) {
  console.debug("[REC] Could not request the final MediaRecorder data on page exit:", error);
 }

 if (!connection || connection.state !== signalR.HubConnectionState.Connected || !MeetingId || !UserId) return;
 try {
  const sendResult = connection.send("NotifyRecordingPageExit", UserId, MeetingId, ParticipantId);
  if (sendResult && typeof sendResult.catch === "function") {
   sendResult.catch(error => console.debug("[REC] Page-exit finalization hint was not delivered; server disconnect handling will finalize:", error));
  }
 } catch (error) {
  console.debug("[REC] Page-exit finalization hint failed; server disconnect handling will finalize:", error);
 }
}

window.addEventListener("pagehide", notifyRecordingPageExit);
window.addEventListener("pageshow", (event) => {
 // pageshow also fires on a normal load/refresh. Only a BFCache restore is the same
 // live page/session; a fresh load must not cancel finalization of the previous recording.
 if (!event.persisted) return;
 if (connection && connection.state === signalR.HubConnectionState.Connected && MeetingId && UserId) {
  connection.invoke("KeepRecordingSessionAlive", UserId, MeetingId, ParticipantId).catch(error =>
   console.debug("[REC] Could not refresh recording liveness after pageshow:", error));
 }
});

export async function RequestWakeLock() {
 try {
  if (!('wakeLock' in navigator)) {
   console.warn("Wake Lock API not supported.");
   return false;
  }
  if (document.visibilityState === "visible") {
   wakeLock = await navigator.wakeLock.request("screen");
   console.log("Screen Wake Lock acquired.");
   wakeLock.addEventListener('release', () => {
    console.log("Screen Wake Lock released.");
    wakeLock = null;
   });

   return true;
  }
  else
  {
   return false;
  }



 
 }
 catch (err) {
  console.error("Failed to acquire wake lock:", err);
  return false;
 }
}
document.addEventListener("visibilitychange", async () => {
 if (
  document.visibilityState === "visible" &&
  !wakeLock
 ) {
  //await RequestWakeLock();
 }
});

export async function ReleaseWakeLock() {
 if (wakeLock) {
  await wakeLock.release();
  wakeLock = null;
  console.log("Screen Wake Lock released.");
 }
}

export  async function StartRecordingSession()
{
 //await RequestWakeLock();
 //OpenSocketConnection();

 await StartMediaRecorder();

}
export async function CompleteRecordingSession()
{

 await StopMediaRecorder();
//CompleteSocketSession();
 //await ReleaseWakeLock();
}

export function PauseRecordingSession()
{
// PauseMediaRecorder();
}
export function ResumeRecordingSession()
{

 if (socketConnection)
 {
  if (socketConnection.readyState != WebSocket.OPEN && socketConnection.readyState != WebSocket.CONNECTING) {
   OpenSocketConnection();
  }
 }
 else
 {
  OpenSocketConnection();
 }
 //ResumeMediaRecorder();
}

export function SetupParameters({ recordingid , meetingid , userid, participantid, endpoint, recordingsession})
{
 RecordingId = recordingid;
 MeetingId = meetingid;
 ParticipantId = participantid;
 // UserId is the stable account identity. ParticipantId is the meeting-scoped
 // participant identity and is sent separately for compatibility with sessions
 // created by earlier builds that incorrectly stored ParticipantId as UserId.
 UserId = userid;
 // A new module setup means a new browser MediaRecorder generation. Keep this ID
 // stable for retries in this page; a full page refresh gets a different ID.
 RecorderEpochId = createRecorderEpochId();
 WebsocketEndpoint = endpoint;
 RecordingSessionJSRef = recordingsession;
 console.log("Parameters: ",{ recordingid, meetingid, userid, participantid, endpoint, recordingsession });
}
let socketReconnectDelayMs = 1000;
let socketReconnectScheduled = false;
export function ReOpenSocketConnection() {
 if (isFinalizing || socketReconnectScheduled) return;
 socketReconnectScheduled = true;
 socketConnection = new WebSocket(WebsocketEndpoint);

 socketConnection.addEventListener("open", async (event) => {
  socketReconnectScheduled = false;
  socketReconnectDelayMs = 1000;
  try {
   InitSocketStreamSession();
   await RecordingSessionJSRef.invokeMethodAsync("OnJsSocketReconnected");
   await ConfirmOpen();
  } catch (error) { console.error("Recorder socket reconnect callback failed:", error); }
 });
 socketConnection.addEventListener("close", (event) => {
  socketReconnectScheduled = false;
  if (!isFinalizing && socketSessionStarted) {
   setTimeout(() => ReOpenSocketConnection(), socketReconnectDelayMs);
   socketReconnectDelayMs = Math.min(socketReconnectDelayMs * 2, 15000);
  }
 });
 socketConnection.addEventListener("error", (event) => {
  HandleSocketErrorEvent(event);
 })
 // Listen for messages
 socketConnection.addEventListener("message", (event) => {
  console.log("Message from server ", event.data);
  HandleSocketMessageEvent(event.data);
  //socketConnection.
 });
}

function OpenSocketConnection()
{
  socketConnection = new WebSocket(WebsocketEndpoint);

  socketConnection.addEventListener("open", async (event) => {
  await HandleSocketOpenEvent(event);
 });
 socketConnection.addEventListener("close", async (event) => {
  await HandleSocketCloseEvent(event);
 });
 socketConnection.addEventListener("error", (event) =>
 {
  HandleSocketErrorEvent(event);
 })
 // Listen for messages
 socketConnection.addEventListener("message", (event) => {
  console.log("Message from server ", event.data);
  HandleSocketMessageEvent(event.data);
  //socketConnection.
 });

}
function CloseSocketConnection()
{
 socketConnection.close();
 socketConnection = null;
}

export async function InitiateConnectionSession(preserveExistingSession = false)
{
 const signalRApi = requireSignalRClient();

 // Meeting SignalR can reconnect independently of the recording uploader. Reuse a
 // healthy uploader instead of replacing it and leaving an orphaned connection whose
 // later disconnect could incorrectly schedule finalization for this same recording.
 if (connection && connection.state === signalRApi.HubConnectionState.Connected) {
  if (preserveExistingSession) {
   try { await connection.invoke("KeepRecordingSessionAlive", UserId, MeetingId, ParticipantId); }
   catch (error) { console.warn("[REC] Could not preserve recording on meeting reconnect:", error); }
  }
  return;
 }

 // Automatic SignalR reconnect is already in progress. Its onreconnected handler below
 // performs KeepRecordingSessionAlive and flushes queued chunks; do not create a second hub.
 if (connection && (connection.state === signalRApi.HubConnectionState.Connecting ||
                    connection.state === signalRApi.HubConnectionState.Reconnecting)) {
  if (recordingConnectionStartTask) await recordingConnectionStartTask;
  return;
 }

 // Serialize concurrent start attempts, and shut down a genuinely disconnected client
 // before replacing it. This keeps exactly one recording upload connection per browser.
 if (recordingConnectionStartTask) {
  await recordingConnectionStartTask;
  if (connection && connection.state === signalRApi.HubConnectionState.Connected) {
   if (preserveExistingSession) {
    try { await connection.invoke("KeepRecordingSessionAlive", UserId, MeetingId, ParticipantId); }
    catch (error) { console.warn("[REC] Could not preserve recording on meeting reconnect:", error); }
   }
   return;
  }
 }

 const previousConnection = connection;
 connection = null;
 if (previousConnection) {
  try { await previousConnection.stop(); }
  catch (error) { console.debug("[REC] Previous recording upload connection was already stopped:", error); }
 }

 recordingConnectionStartTask = (async () => {
  if (!uploadSubject) uploadSubject = new signalRApi.Subject();
  var hubendpoint = WebsocketEndpoint + "meeting-manager";
  console.log("session endpoint :", hubendpoint);
  const newConnection = new signalRApi.HubConnectionBuilder()
   .withUrl(hubendpoint)
   .withAutomaticReconnect()
   .build();
  connection = newConnection;

  newConnection.on("StartStream", async () => {
   console.log("sending stream function");
   newConnection.send("StreamRecording", uploadSubject);
   console.log("sent stream function");
  });
  newConnection.on("DuplicateReceived", () => {
   sessionbuffer = null;
   pendingChunkRetryCount = 0;
   if (pendingChunkRetryTimer) clearTimeout(pendingChunkRetryTimer);
   pendingChunkRetryTimer = null;
   void PumpRecordingBuffer(true);
  });
  newConnection.on("StreamSuccess", (data) => {
   if (sessionbuffer && Number(data) === sessionbuffer.size) {
    sessionbuffer = null;
    pendingChunkRetryCount = 0;
    if (pendingChunkRetryTimer) clearTimeout(pendingChunkRetryTimer);
    pendingChunkRetryTimer = null;
    // Flush even a sub-threshold tail so recent media isn't stranded in browser memory.
    void PumpRecordingBuffer(true);
   }
  });
  newConnection.on("RecordingSessionUnavailable", async () => {
   console.error("[REC] Server no longer has a recoverable recording session for this uploader.");
   if (RecordingSessionJSRef) {
    try { await RecordingSessionJSRef.invokeMethodAsync("OnJsRecordingError", "The recording upload session is no longer available. Check the existing recording before starting another one."); }
    catch { }
   }
  });
  newConnection.onreconnected(async () => {
   // A transient uploader reconnect continues the same session. Rebind the new
   // SignalR connection and retry any unacknowledged chunk without restarting MediaRecorder.
   try { await newConnection.invoke("KeepRecordingSessionAlive", UserId, MeetingId, ParticipantId); }
   catch (error) { console.warn("[REC] Could not reactivate recording after SignalR reconnect:", error); }
   if (sessionbuffer) void SendPendingRecordingChunk();
   else void PumpRecordingBuffer(true);
  });

  await newConnection.start();
  if (preserveExistingSession) {
   try { await newConnection.invoke("KeepRecordingSessionAlive", UserId, MeetingId, ParticipantId); }
   catch (error) { console.warn("[REC] Could not preserve recording on meeting reconnect:", error); }
  }
 })();

 try { await recordingConnectionStartTask; }
 finally { recordingConnectionStartTask = null; }
}

export async function InitiateSession(userJwtToken, resumeOnly = false)
{
 if (!connection || connection.state !== signalR.HubConnectionState.Connected) {
  await InitiateConnectionSession();
 }
 if (resumeOnly) {
  // A refresh can destroy the browser MediaRecorder while the server still owns
  // the acknowledged part of the recording. Resume that session only; never create
  // a new recording from this recovery probe.
  const resumed = await connection.invoke("TryResumeRecordingSession", {
   userId: UserId,
   participantId: ParticipantId,
   meetingId: MeetingId
  }, RecorderEpochId);
  if (!resumed) {
   console.log("No recoverable recording session exists for this meeting participant.");
   // Do not leave an idle upload-hub connection behind after a negative probe.
   try { await connection.stop(); } catch { }
   connection = null;
   return false;
  }
  console.log("Resumed the existing recording session after a full page reconnect.");
  return true;
 }

 console.log("Sending session start..");
 await connection.invoke("InitiateRecordingSession", {
  userId: UserId,
  participantId: ParticipantId,
  meetingId: MeetingId
 }, RecorderEpochId);
 console.log("Sent session start.");
 return true;
}
async function CompleteSession()
{
 // Never finalize while any chunk is queued or awaiting acknowledgement. Keep waiting
 // through transient disconnects; the current chunk retains its ID and byte position.
 while (sessionbuffer || buffer.size > 0) {
  if (!sessionbuffer && buffer.size > 0) await PumpRecordingBuffer(true);
  if (sessionbuffer && connection?.state === signalR.HubConnectionState.Connected &&
      !recordingChunkSendInProgress) void SendPendingRecordingChunk();
  await new Promise(resolve => setTimeout(resolve, 100));
 }

 // Finalization is retried as well: a transient server/SignalR failure must not mark
 // a recording complete before the server has accepted the completion request.
 while (true) {
  if (!connection || connection.state !== signalR.HubConnectionState.Connected) {
   await reportRecordingUploadRetry("Waiting for the recording upload connection to recover. Retrying automatically.");
   await new Promise(resolve => setTimeout(resolve, 1500));
   continue;
  }
  try {
   await connection.invoke("CompleteRecordingSession", {
    userId: UserId,
    meetingId: MeetingId,
    sessionDataSize: total_datasize
   }, ParticipantId);
   await RecordingSessionJSRef.invokeMethodAsync("OnJsUploadComplete");
   return;
  } catch (error) {
   console.warn("[REC] Recording finalization request failed; retrying:", error);
   await reportRecordingUploadRetry("Recording could not be finalized yet. Retrying automatically; please keep this meeting open.");
   await new Promise(resolve => setTimeout(resolve, 2000));
  }
 }
}


async function UploadMediaData(data)
{
 if (socketConnection)
 {
  await RecordingSessionJSRef.invokeMethodAsync("OnJsBytesUploaded", data.size);
  socketConnection.send(await data.arrayBuffer());
  return true;
 }
 return false;
}

async function CompleteSocketSession()
{
 console.log("sending recording complete...");
	socketConnection.send(JSON.stringify({ "MeetingId": MeetingId, "Data": MeetingId, "RecordingId": RecordingId, "UserId": UserId, "Message": "CompleteRecordingStream" }));
 console.log("sent recording complete");
 //Set to complete
 socketSessionStarted = false;
 await socketConnection.close();
// await RecordingSessionJSRef.invokeMethodAsync("OnJsUploadComplete");
 
 
}

function InitSocketStreamSession()
{
 if (socketSessionStarted == false && isFinalizing==false)
 {
  var data = { "MeetingId": MeetingId, "Data": JSON.stringify({ "MeetingId": MeetingId, "ParticipantId": ParticipantId, "RecordingId": RecordingId, "UserId": ParticipantId }), "UserId": UserId, "ParticipantId": ParticipantId, "Message": "StartRecordingStream" };
  socketConnection.send(JSON.stringify(data));

  socketSessionStarted = true;
 }
}

function HandleSocketMessageEvent(event)
{
 console.log("the message ", event);
 const rawData = event.data;

 // Handle Text or JSON string data
 if (typeof rawData === "string")
 {
  // Attempt to parse JSON if the server sends objects
  const parsedData = JSON.parse(rawData);
  console.log("Received structured JSON data:", parsedData);
  if ({ Message: parsedData })
  {
 
   uploadComplete = Message === "Complete";
   console.log("uploadComplete :", uploadComplete);
  }
 }


}
function HandleSocketErrorEvent(event)
{

}

async function HandleSocketCloseEvent(event)
{
 console.log("Websocket closed:",socketConnection.readyState, WebSocket.OPEN, socketConnection.readyState != WebSocket.OPEN);
 
 if (socketSessionStarted && socketConnection.readyState != WebSocket.OPEN)
 {
  ReOpenSocketConnection();

 }
 await RecordingSessionJSRef.invokeMethodAsync("OnJsSocketClosed",true);
}
async function HandleSocketOpenEvent(event)
{
 InitSocketStreamSession();
 await RecordingSessionJSRef.invokeMethodAsync("OnJsSocketOpened");
 await ConfirmOpen();
}

var confirmed = false;
async function ConfirmOpen()
{
 if (!confirmed)
 {
  if (mediarecorder.state == "recording" && socketConnection.readyState == WebSocket.OPEN)
  {
   await RecordingSessionJSRef.invokeMethodAsync("OnJSRecordingReady");
   confirmed = true;
  }
 }
}
async function HandleSocketStream(event) {
 //await ConfirmOpen();
 await RecordingSessionJSRef.invokeMethodAsync("OnJsBytesRecorded", event.data.size);
 if (socketSessionStarted) {
  total_datasize += event.data.size;
  //UploadMediaData(event.data);
  /*  if (event.data.size > 0) {
     chunks.push(event.data);
    }*/
  if (event.data.size > 0 && !isFinalizing) {
   // Combine the new data with our existing buffer
   // We use a Blob to efficiently handle large binary data
   // The type must match what we specified when creating the MediaRecorder
   console.log("adding to buffer");
   buffer = new Blob([buffer, event.data], { type: mimeType });
   console.log("buffer size now is :", buffer.size, "total data size is  : ", total_datasize);
   bufferSize += event.data.size;

   // Keep processing chunks as long as we have enough data
   // This ensures we maintain a consistent chunk size of 8MB (CHUNK_SIZE)
   // which is required by Mux's direct upload API

   while (bufferSize >= CHUNK_SIZE && !isuploading && socketConnection.readyState == WebSocket.OPEN) {
    isuploading = true;
    // Extract exactly CHUNK_SIZE bytes from the start of our buffer
    console.log("buffer before cut: ", buffer.size);
    const chunk = buffer.slice(0, CHUNK_SIZE);

    // Keep the remainder in the buffer for the next chunk
    buffer = buffer.slice(CHUNK_SIZE);
    console.log("buffer cut to  size :  ", buffer.size);
    bufferSize -= CHUNK_SIZE;

    // Upload this chunk, passing false for isFinalChunk since we're still recording
    // nextByteStart tracks where in the overall file this chunk belongs

    await uploadChunk(chunk, nextByteStart, false);
    isuploading = false;

    // Increment our position tracker by the size of the chunk we just uploaded
    nextByteStart += chunk.size;
   }
   // Any remaining data stays in the buffer until we get more from ondataavailable
  }
 }


 mediarecorder.start(900);
 mediarecorder.onstop = async () => {
  isFinalizing = true;
  // Wait for any in-progress chunk uploads to complete
  // Check every 100ms until all uploads are done
  while (activeUploads > 0) {
   await new Promise(resolve => setTimeout(resolve, 100));
  }
  // If there's any remaining data in the buffer that hasn't been uploaded yet
  // Upload it as the final chunk (isFinalChunk = true)
  if (buffer.size > 0) {
   console.log("uploading final bytes of the stream...");
   var success = await uploadChunk(buffer, nextByteStart, true);
   if (success) {
    nextByteStart += buffer.size;
    buffer = new Blob([], { type: mimeType });

    CheckSocketCompleteSession();

    await CompleteSocketSession();
   }

  }
  isFinalizing = false;
 }
}
function delay(ms) {
 return new Promise(resolve => setTimeout(resolve, ms));
}
let chunkcount = 0;
async function StartMediaRecorder()
{
 if (!mediarecorder) {
  console.log("creating a media recorder instance");
  // 720p30 output needs a practical video bitrate; 48 kHz audio is encoded at
  // a high-quality bitrate so speech and shared audio are not heavily compressed.
  try {
   mediarecorder = new MediaRecorder(outputStream, {
    mimeType,
    videoBitsPerSecond: 5_000_000,
    audioBitsPerSecond: 256_000
   });
  } catch (optionsError) {
   console.warn("[REC] Browser rejected explicit recorder settings; falling back to its default encoder settings:", optionsError);
   mediarecorder = new MediaRecorder(outputStream);
  }

  mediarecorder.ondataavailable = async (event) => {
   // await HandleSocketStream(event);
   await HandleSessionData(event.data);
  };
  mediarecorder.onerror = async (event) =>
  {
   if (RecordingSessionJSRef) {
    const message = event?.error?.message || event?.message || "MediaRecorder error";
    await RecordingSessionJSRef.invokeMethodAsync("OnJsRecordingError", message);
   }
  }

  mediarecorder.onstop = async () =>
  {
   isFinalizing = true;
   try {
    await CompleteSession();
    await RecordingSessionJSRef.invokeMethodAsync("OnJsRecordingStopped");
   } catch (error) {
    console.error("Recording finalization failed:", error);
    if (RecordingSessionJSRef) {
     try { await RecordingSessionJSRef.invokeMethodAsync("OnJsRecordingError", error?.message || String(error)); } catch { }
    }
   } finally {
    mediarecorder = null;
    isFinalizing = false;
   }
  };

  mediarecorder.start(1500);
  if (RecordingSessionJSRef) {
   // Keep the C# recording state in sync with the actual MediaRecorder lifecycle.
   await RecordingSessionJSRef.invokeMethodAsync("OnJsRecordingStarted");
  }
 }
 }
 function StopMediaRecorder()
{
 mediarecorder.stop();

}

function PauseMediaRecorder() {
 if (mediarecorder.state === "recording") { 
 mediarecorder.pause();
}
}
function ResumeMediaRecorder()
{
 if (mediarecorder.state)
 {
  mediarecorder.resume();
 }
}

async function uploadChunk(chunk, byteStart, isFinalChunk)
{
 // Calculate the end byte position for this chunk by adding chunk size to start position
 // Subtract 1 since byte ranges are inclusive (e.g. bytes 0-499 is 500 bytes)
 const byteEnd = byteStart + chunk.size - 1;

 // For the total size in the Content-Range header:
 // - If this is the final chunk, use the actual total size (byteEnd + 1)
 // - Otherwise use '*' since we don't know the final size yet
 const totalSize = isFinalChunk ? byteEnd + 1 : '*';

 // Set required headers for resumable upload:
 // - Content-Length: Size of this chunk in bytes
 // - Content-Range: Byte range being uploaded in format "bytes START-END/TOTAL"
 console.log(`bytes ${byteStart}-${byteEnd}/${totalSize}`);
 

 let attempt = 0;
 let success = false;

 // Use Web Locks API to enforce sequential uploads
 await navigator.locks.request(lockName, async () => {
  activeUploads++;
  while (attempt < maxRetries && !success) {
   try {
    console.log("uploading chunk of size :",chunk.size);
   success= await UploadMediaData(chunk);
   }
   catch (error)
   {
    //increment the attempt counter and retry after a delay (exponential backoff)
    attempt++;
    if (attempt < maxRetries) {
     await new Promise(resolve => setTimeout(resolve, attempt * 1000)); // Exponential backoff
    }
    else {
     throw error;
    }
   }
  }
  activeUploads--;
 });

 return success;
}
function bytesToBase64(bytes) {
 // Convert in bounded blocks to avoid one JS string append per byte on the UI thread.
 let binary = "";
 const blockSize = 0x8000;
 for (let offset = 0; offset < bytes.byteLength; offset += blockSize) {
  binary += String.fromCharCode(...bytes.subarray(offset, Math.min(offset + blockSize, bytes.byteLength)));
 }
 return btoa(binary);
}
let chunkidentifier = crypto.randomUUID();

async function reportRecordingUploadRetry(message) {
 const now = Date.now();
 // Avoid flooding the user with toasts during a prolonged outage.
 if (now - lastUploadWarningAt < 10000) return;
 lastUploadWarningAt = now;
 try {
  if (RecordingSessionJSRef) await RecordingSessionJSRef.invokeMethodAsync("OnJsRecordingError", message);
 } catch (error) {
  console.warn("[REC] Could not show recording retry notification:", error);
 }
}

function schedulePendingChunkRetry(chunk, chunkId) {
 if (pendingChunkRetryTimer) clearTimeout(pendingChunkRetryTimer);
 pendingChunkRetryTimer = setTimeout(async () => {
  pendingChunkRetryTimer = null;
  // Acknowledgement handlers clear sessionbuffer. Never resend an already-acknowledged chunk.
  if (sessionbuffer !== chunk || chunkidentifier !== chunkId || isFinalizing && !connection) return;
  pendingChunkRetryCount++;
  await reportRecordingUploadRetry(`Recording upload is taking longer than expected (attempt ${pendingChunkRetryCount + 1}). Retrying automatically; your recording is being kept.`);
  if (connection?.state === signalR.HubConnectionState.Connected) {
   void SendPendingRecordingChunk();
  } else {
   // Keep the chunk and retry after the connection has time to recover.
   schedulePendingChunkRetry(chunk, chunkId);
  }
 }, Math.min(5000 + Math.max(0, pendingChunkRetryCount - 1) * 1000, 15000));
}

async function SendPendingRecordingChunk() {
 if (recordingChunkSendInProgress || !sessionbuffer || !connection ||
     connection.state !== signalR.HubConnectionState.Connected) return;

 recordingChunkSendInProgress = true;
 const chunk = sessionbuffer;
 const chunkId = chunkidentifier;
 try {
  const bytes = new Uint8Array(await chunk.arrayBuffer());
  await connection.invoke("StreamRecording", {
   Data: bytesToBase64(bytes),
   MeetingId: MeetingId,
   ChunkIdentifier: chunkId
  });
 } catch (error) {
  // Keep the exact same chunk and ID; retrying with a stable ID allows server deduplication.
  console.warn("[REC] Recording chunk send failed; retaining it for retry:", error);
  await reportRecordingUploadRetry("A recording chunk could not be uploaded. Retrying automatically; your recording is being kept.");
 } finally {
  recordingChunkSendInProgress = false;
  if (sessionbuffer === chunk && chunkidentifier === chunkId) schedulePendingChunkRetry(chunk, chunkId);
  if (!sessionbuffer && buffer.size > 0) void PumpRecordingBuffer(true);
 }
}

async function PumpRecordingBuffer(allowPartial = false) {
 if (sessionbuffer || recordingChunkSendInProgress || !connection ||
     connection.state !== signalR.HubConnectionState.Connected ||
     buffer.size === 0 || (!allowPartial && buffer.size < CHUNK_SIZE)) return;

 const chunkSize = allowPartial ? Math.min(CHUNK_SIZE, buffer.size) : CHUNK_SIZE;
 sessionbuffer = buffer.slice(0, chunkSize);
 buffer = buffer.slice(chunkSize);
 chunkidentifier = crypto.randomUUID();
 await SendPendingRecordingChunk();
}

async function HandleSessionData(data) {
 if (!data || data.size <= 0) return;
 total_datasize += data.size;
 buffer = new Blob([buffer, data], { type: mimeType });
 // MediaRecorder emits about every 1.5s. Send partial chunks too, keeping the browser's
 // unacknowledged tail small when a tab is closed. Upload/encoding stays asynchronous.
 if (data.size > CHUNK_SIZE) CHUNK_SIZE = Math.min(CHUNK_SIZE * 2, MAX_RECORDING_CHUNK_SIZE);
 await PumpRecordingBuffer(true);
}

async function* StreamBuffer() {

 while (CHUNK_SIZE < buffer.size) {
  console.log("[StreamBuffer] CHUNK SIZE :", CHUNK_SIZE, "sessionbuffer:", sessionbuffer);
  if (CHUNK_SIZE >= buffer.size || sessionbuffer) {
   await delay(20);
   continue;
  }
  console.log("[StreamBuffer]  Setting session buffer");
  sessionbuffer = buffer.slice(0,
   CHUNK_SIZE
  );
  buffer = buffer.slice(CHUNK_SIZE);
  console.log("[StreamBuffer]  Streaming to server the bytes....");
  yield new Uint8Array(await sessionbuffer.arrayBuffer());

 }


}


//var composer = new StreamComposer();

let canvas = null;
let ctx = null;
let outputWidth = 0;
let outputHeight = 0;
var isuploading = false;
let audioCtx = null;
let audioDestination = null;
const audioSources = new Map(); // MediaStreamTrack -> { sourceNode }

let activeVideoEl = null;
let activeVideoTrack = null;
let waitingForHost = false;
let waitingTextLayout = null;
let waitingTextLayoutKey = "";
let outputVideoTrack = null;
let outputRenderInterval = null;

let cachedSrcW = -1;
let cachedSrcH = -1;
let cachedFit = null;

let outputStream = null;

/** Centered, scale-down-only fit rect: never upscales a smaller source. */
function computeFitRect(srcW, srcH, dstW, dstH) {
 const scale = Math.min(1, dstW / srcW, dstH / srcH);
 const w = Math.round(srcW * scale);
 const h = Math.round(srcH * scale);
 return { x: Math.round((dstW - w) / 2), y: Math.round((dstH - h) / 2), w, h };
}

function drawFrame() {
	if (!ctx) return;

	if (waitingForHost) {
		ctx.fillStyle = '#000';
		ctx.fillRect(0, 0, outputWidth, outputHeight);
		ctx.fillStyle = '#fff';
		const layoutKey = `${outputWidth}x${outputHeight}`;
		if (!waitingTextLayout || waitingTextLayoutKey !== layoutKey) {
			const fontSize = Math.max(10, Math.min(18, Math.floor(outputWidth / 64), Math.floor(outputHeight / 13)));
			ctx.font = `600 ${fontSize}px "Poppins", sans-serif`;
			const maxWidth = Math.max(80, outputWidth * 0.84);
			const words = 'Waiting for host to reconnect to the meeting'.split(/\s+/);
			const lines = [];
			let line = '';
			for (const word of words) {
				const candidate = line ? `${line} ${word}` : word;
				if (line && ctx.measureText(candidate).width > maxWidth) { lines.push(line); line = word; }
				else { line = candidate; }
			}
			if (line) lines.push(line);
			waitingTextLayout = { fontSize, lineHeight: Math.ceil(fontSize * 1.4), lines };
			waitingTextLayoutKey = layoutKey;
		}
		ctx.font = `600 ${waitingTextLayout.fontSize}px "Poppins", sans-serif`;
		ctx.textAlign = 'center';
		ctx.textBaseline = 'middle';
		const totalHeight = waitingTextLayout.lineHeight * waitingTextLayout.lines.length;
		let y = (outputHeight - totalHeight) / 2 + waitingTextLayout.lineHeight / 2;
		for (const line of waitingTextLayout.lines) {
			ctx.fillText(line, outputWidth / 2, y);
			y += waitingTextLayout.lineHeight;
		}
		outputVideoTrack?.requestFrame?.();
		return;
	}

	const v = activeVideoEl;
	let fit = null;

	if (v && v.readyState >= 2 && v.videoWidth > 0) {
		if (v.videoWidth !== cachedSrcW || v.videoHeight !== cachedSrcH) {
			cachedSrcW = v.videoWidth;
			cachedSrcH = v.videoHeight;
			cachedFit = computeFitRect(cachedSrcW, cachedSrcH, outputWidth, outputHeight);
		}
		fit = cachedFit;
	}

	const fullyCovers = fit && fit.x === 0 && fit.y === 0 && fit.w === outputWidth && fit.h === outputHeight;
	if (!fullyCovers) {
		ctx.fillStyle = '#000';
		ctx.fillRect(0, 0, outputWidth, outputHeight);
	}

	if (fit) {
		try {
			ctx.drawImage(v, fit.x, fit.y, fit.w, fit.h);
		} catch (err) {
			console.error('drawFrame: drawImage failed, dropping this frame', err);
			// Force a full re-evaluation of the source on the next frame instead of
			// trusting the cached fit rect, in case the failure was caused by a
			// stale/resized/detached video element.
			cachedSrcW = -1;
			cachedSrcH = -1;
		}
 }
	outputVideoTrack?.requestFrame?.();
}

export async function CreateWaitingForHostVideo() {
 await SetWaitingForHost(true);
}

export async function SetWaitingForHost(waiting) {
 waitingForHost = waiting;
 waitingTextLayout = null;
 waitingTextLayoutKey = "";
 if (waiting) {
  await document.fonts.load('600 18px Poppins');
 }
 if (ctx) drawFrame();
}
export function CreateColorMediaStream(hexColor = "#000000", width = 1280, height = 720, fps = 15)
{
 // --- Video ---
 const canvas = document.createElement("canvas");
 canvas.width = width;
 canvas.height = height;

 const ctx = canvas.getContext("2d");
 ctx.fillStyle = hexColor;
 ctx.fillRect(0, 0, width, height);

 const videoStream = canvas.captureStream(fps);
 const videoTrack = videoStream.getVideoTracks()[0];

 // --- Silent Audio ---
 const audioContext = new AudioContext();

 // Generate silence
 const oscillator = audioContext.createOscillator();
 const gain = audioContext.createGain();

 gain.gain.value = 0; // completely silent

 oscillator.connect(gain);

 const audioDestination = audioContext.createMediaStreamDestination();
 gain.connect(audioDestination);

 oscillator.start();

 const audioTrack = audioDestination.stream.getAudioTracks()[0];

 // --- Combined MediaStream ---
/* return new MediaStream([
  videoTrack,
	 audioTrack
 ]);*/
 AddVideoTrack(videoTrack);
 AddAudioTrack(audioTrack);
 console.log("[RECJS] Set surrogate stream. ");
}
// ------------------------------------------------------------------
// Public API
// ------------------------------------------------------------------

/** Call once before anything else. Returns the stable output MediaStream. */
export async function InitMixer({ width = 1280, height = 720, frameRate = 30 } = {}) {
 waitingForHost = false;
 if (outputRenderInterval != null) clearInterval(outputRenderInterval);
 outputRenderInterval = null;
 outputWidth = width;
 outputHeight = height;

 canvas = document.createElement('canvas');
 canvas.width = width;
 canvas.height = height;
 ctx = canvas.getContext('2d', { alpha: false });

 const AudioContextConstructor = window.AudioContext || window.webkitAudioContext;
 try {
  // 48 kHz is the standard high-quality WebM/Opus recording rate. All mixed
  // microphone and remote tracks pass through this single audio clock.
  audioCtx = new AudioContextConstructor({ sampleRate: 48000, latencyHint: 'interactive' });
 } catch {
  // Older browsers may reject an explicit sample rate; keep recording with the
  // browser's native rate rather than failing the meeting's recording session.
  audioCtx = new AudioContextConstructor({ latencyHint: 'interactive' });
 }
 if (audioCtx.state === 'suspended') {
  try { await audioCtx.resume(); }
  catch (error) { console.warn('[REC] AudioContext resume was blocked; audio capture may remain silent.', error); }
 }
 if (audioCtx.state !== 'running') {
  console.warn(`[REC] AudioContext state is ${audioCtx.state} while initializing the recorder mixer.`);
 }
 audioDestination = audioCtx.createMediaStreamDestination();

 const manualCapture = canvas.captureStream(0);
 outputVideoTrack = manualCapture.getVideoTracks()[0];
 if (!outputVideoTrack || typeof outputVideoTrack.requestFrame !== 'function') {
  manualCapture.getTracks().forEach((track) => track.stop());
  outputStream = canvas.captureStream(frameRate);
  outputVideoTrack = outputStream.getVideoTracks()[0];
 } else {
  outputStream = manualCapture;
 }
 const audioOut = audioDestination.stream.getAudioTracks()[0];
 outputStream.addTrack(audioOut);

 drawFrame(); // paint an initial black frame so the output isn't blank
 outputRenderInterval = setInterval(drawFrame, 1000 / frameRate);
 return outputStream;
}

/** Returns the output MediaStream (same instance for the mixer's lifetime). */
export function GetOutputStream() {
 return outputStream;
}

/** Swap which video track is drawn into the output. Output resolution stays fixed at InitMixer's size. */
export function AddVideoTrack(track)
{
 console.log("video track to add: ",track);
 if (!track || track.kind !== 'video') { console.warn('AddVideoTrack: expected a video track'); return; }
 // C# only calls AddVideoTrack after source-priority checks; this is a valid stream again.
 waitingForHost = false;

 const prevEl = activeVideoEl;

 const el = document.createElement('video');
 el.muted = true;
 el.playsInline = true;
 el.srcObject = new MediaStream([track]);
 el.play().catch(() => { });

 activeVideoEl = el;
 activeVideoTrack = track;
 cachedSrcW = -1; // force fit-rect recompute for the new source's dimensions
 cachedSrcH = -1;

 track.addEventListener('ended', () => {
  if (activeVideoTrack === track) RemoveVideoTrack();
 }, { once: true });

 // Tear down the previous element only after the new one is wired up,
 // so there's no dropped/black frame in between.
 if (prevEl) { prevEl.pause(); prevEl.srcObject = null; }

 drawFrame();
 console.log("added video track successfully");
}

/** Stop drawing any video (output shows black) without affecting audio. */
export function RemoveVideoTrack() {
 console.log("Removing video track from Track Merger");

 if (activeVideoEl) { activeVideoEl.pause(); activeVideoEl.srcObject = null; }
 activeVideoEl = null;
 activeVideoTrack = null;
 cachedFit = null;

 drawFrame();
}

/** Mix an additional audio track into the output. Safe to call with any number of tracks. */
export async function AddAudioTrack(track) {
 if (!track || track.kind !== 'audio') { console.warn('AddAudioTrack: expected an audio track'); return; }
 if (!audioCtx || !audioDestination) {
  console.warn('[REC] Audio track arrived before the recording mixer was initialized.');
  return;
 }

 // ROJ can initialize AudioContext before a user gesture, leaving it suspended.
 // Re-attempt resume when a participant unmutes/adds a track; adding an already
 // mixed track remains safe and still provides this resume opportunity.
 if (audioCtx.state === 'suspended') {
  try { await audioCtx.resume(); }
  catch (error) { console.warn('[REC] AudioContext resume failed while adding a track.', error); }
 }
 if (audioSources.has(track)) return; // already mixed in
 if (track.readyState === 'ended') return;

 const sourceNode = audioCtx.createMediaStreamSource(new MediaStream([track]));
 sourceNode.connect(audioDestination);
 audioSources.set(track, { sourceNode });

 track.addEventListener('ended', () => RemoveAudioTrack(track), { once: true });
}

/** Remove one specific audio track from the mix. Other mixed-in tracks are unaffected. */
export function RemoveAudioTrack(track) {
 const entry = audioSources.get(track);
 if (!entry) return;
 entry.sourceNode.disconnect();
 audioSources.delete(track);
}

/** Tears down the draw loop, audio graph, and the output stream's own tracks. */
export async function DisposeMixer() {
 if (outputRenderInterval != null) clearInterval(outputRenderInterval);
 outputRenderInterval = null;
 waitingForHost = false;

 if (activeVideoEl) { activeVideoEl.pause(); activeVideoEl.srcObject = null; }
 activeVideoEl = null;
 activeVideoTrack = null;
 cachedSrcW = -1;
 cachedSrcH = -1;
 cachedFit = null;

 for (const { sourceNode } of audioSources.values()) sourceNode.disconnect();
 audioSources.clear();

 const previousAudioContext = audioCtx;
 audioCtx = null;
 audioDestination = null;
 if (previousAudioContext && previousAudioContext.state !== 'closed') {
  try { await previousAudioContext.close(); }
  catch (error) { console.warn('[REC] AudioContext close failed during mixer cleanup.', error); }
 }
 outputStream?.getTracks().forEach((t) => t.stop());
 outputStream = null;
 outputVideoTrack = null;
 canvas = null;
 ctx = null;
}
