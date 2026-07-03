
var outputStream = new MediaStream();
var chunks = [];
var mediarecorder = null;
//console.log(mainstream.getVideoTracks());
var filename = "Recording";


var cameratrack = null;
var mictrack = null;
var screenaudiotrack = null;
var screentrack = null;


export  async function AddCamera()
{
 var stream = await navigator.mediaDevices.getUserMedia({ video: true, audio: false });
 console.log("stream",stream.getVideoTracks());
 for (var track of stream.getVideoTracks()) {
  // console.log(mainstream)
  if (outputStream)
  {
   cameratrack = track;
   AddVideoTrack(track);
  }
 }
}
export function RemoveCamera()
{
 if (!cameratrack || !outputStream) {
  return;
 }
RemoveVideoTrack(cameratrack);
}

export async function AddScreen()
{
 var stream =await navigator.mediaDevices.getDisplayMedia({ video: true, audio: true });
 for (var track of stream.getVideoTracks()) {
  if (cameratrack)
  {
   RemoveVideoTrack();
  }
  if (outputStream)
  {
   screentrack = track;
   AddVideoTrack(track);
  }
 }
 for (var track of stream.getAudioTracks())
 {
  if (outputStream) {
   screenaudiotrack = track;
   AddAudioTrack(track);
  }
 }
}
export function RemoveScreen() {
 if (!screentrack || !outputStream)
 {
  return;
 }
 RemoveVideoTrack();
}

export async function AddMic() {
 var stream = await navigator.mediaDevices.getUserMedia({ video: false, audio: true });
 for (var track of stream.getAudioTracks()) {
  if (outputStream) {
   mictrack = track;
   AddAudioTrack(track);
  }
 }
}
export function RemoveMic() {
 if (!mictrack || !outputStream) {
  return;
 }
 RemoveAudioTrack(mictrack);
}

export async function StartRecorder()
{
 InitMixer();
 await AddCamera();
 mediarecorder = new MediaRecorder(outputStream, {
  mimeType: "video/webm;codecs=vp8,opus"
 });
 mediarecorder.ondataavailable = (event) => {
  if (event.data.size > 0) {
   chunks.push(event.data);
  }
 };
 mediarecorder.onstop = () => {
  const BlobData = new Blob(chunks, {
   type: "video/webm"
  });

  const Url = URL.createObjectURL(BlobData);

  const Anchor = document.createElement("a");
  Anchor.href = Url;
  Anchor.download = filename + ".webm";
  Anchor.click();

  URL.revokeObjectURL(Url);
 };

 mediarecorder.start(1000);
}

export function StopRecorder(file_name)
{
 filename = file_name;
 console.log(chunks);
 mediarecorder.stop();
}

export async function LoadVideo()
{
 var player = document.getElementById("video-player");

 player.srcObject = outputStream;
 try {
  await player.play();
 }
 catch { }
}


// mediaStreamMixer.js
//
// Combines a swappable video source and any number of audio sources into
// a single, stable output MediaStream. The output stream's tracks never
// change identity, so it's safe to feed into MediaRecorder, an
// RTCPeerConnection, or a <video> preview element even while you keep
// swapping/adding/removing the underlying sources.
//
// VIDEO: a fixed-size <canvas> is the single source of truth for output
// resolution. Whatever track is set via AddVideoTrack() is drawn onto it,
// scaled down (never up) to fit, and centered if smaller than the canvas.
// canvas.captureStream(fps) samples the canvas at a steady rate
// independent of how often we redraw, so the output stays smooth even
// while idle.
//
// AUDIO: a single Web Audio MediaStreamAudioDestinationNode is the output
// audio track. Each track added via AddAudioTrack() becomes its own
// MediaStreamAudioSourceNode connected into that destination - mixing is
// done natively by the browser's audio graph (off the main thread), so
// adding/removing sources is cheap regardless of how many are mixed in.
//
// Ownership: this module never calls track.stop() on tracks you pass in
// via AddVideoTrack/AddAudioTrack - you still own those tracks. It only
// stops the tracks it created itself (the merged output) on
// DisposeMixer(). This lets you swap back to a previously-used track
// without re-requesting it (e.g. camera -> screen share -> camera again).

let canvas = null;
let ctx = null;
let outputWidth = 0;
let outputHeight = 0;

let audioCtx = null;
let audioDestination = null;
const audioSources = new Map(); // MediaStreamTrack -> { sourceNode }

let activeVideoEl = null;
let activeVideoTrack = null;
let drawGeneration = 0;
let rvfcHandle = null;
let rafHandle = null;

let cachedSrcW = -1;
let cachedSrcH = -1;
let cachedFit = null;

//let outputStream = null;

/** Centered, scale-down-only fit rect: never upscales a smaller source. */
function computeFitRect(srcW, srcH, dstW, dstH) {
 const scale = Math.min(1, dstW / srcW, dstH / srcH);
 const w = Math.round(srcW * scale);
 const h = Math.round(srcH * scale);
 return { x: Math.round((dstW - w) / 2), y: Math.round((dstH - h) / 2), w, h };
}

function drawFrame() {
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
 if (fit) ctx.drawImage(v, fit.x, fit.y, fit.w, fit.h);
}

function cancelScheduledDraw() {
 if (rvfcHandle != null && activeVideoEl?.cancelVideoFrameCallback) {
  activeVideoEl.cancelVideoFrameCallback(rvfcHandle);
 }
 rvfcHandle = null;
 if (rafHandle != null) cancelAnimationFrame(rafHandle);
 rafHandle = null;
}

/**
 * Draws exactly once per real decoded video frame via
 * requestVideoFrameCallback when available (falls back to
 * requestAnimationFrame on browsers without it). When there's no active
 * video, paints a single black frame and goes fully idle - zero ongoing
 * per-frame cost until AddVideoTrack() is called again.
 */
function scheduleDraw() {
 const myGen = drawGeneration;
 const v = activeVideoEl;

 if (!v) {
  drawFrame();
  return;
 }

 if (typeof v.requestVideoFrameCallback === 'function') {
  rvfcHandle = v.requestVideoFrameCallback(() => {
   if (myGen !== drawGeneration) return; // a swap happened mid-flight
   drawFrame();
   scheduleDraw();
  });
 } else {
  rafHandle = requestAnimationFrame(() => {
   if (myGen !== drawGeneration) return;
   drawFrame();
   scheduleDraw();
  });
 }
}

// ------------------------------------------------------------------
// Public API
// ------------------------------------------------------------------

/** Call once before anything else. Returns the stable output MediaStream. */
export function InitMixer({ width = 1920, height = 1080, frameRate = 30 } = {}) {
 outputWidth = width;
 outputHeight = height;

 canvas = document.createElement('canvas');
 canvas.width = width;
 canvas.height = height;
 ctx = canvas.getContext('2d', { alpha: false });

 audioCtx = new (window.AudioContext || window.webkitAudioContext)();
 if (audioCtx.state === 'suspended') audioCtx.resume().catch(() => { });
 audioDestination = audioCtx.createMediaStreamDestination();

 const videoOut = canvas.captureStream(frameRate).getVideoTracks()[0];
 const audioOut = audioDestination.stream.getAudioTracks()[0];
 outputStream = new MediaStream([videoOut, audioOut]);

 drawFrame(); // paint an initial black frame so the output isn't blank
 return outputStream;
}

/** Returns the output MediaStream (same instance for the mixer's lifetime). */
export function GetOutputStream() {
 return outputStream;
}

/** Swap which video track is drawn into the output. Output resolution stays fixed at InitMixer's size. */
export function AddVideoTrack(track) {
 if (!track || track.kind !== 'video') { console.warn('AddVideoTrack: expected a video track'); return; }

 drawGeneration++;
 cancelScheduledDraw();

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

 scheduleDraw();
}

/** Stop drawing any video (output shows black) without affecting audio. */
export function RemoveVideoTrack() {
 drawGeneration++;
 cancelScheduledDraw();

 if (activeVideoEl) { activeVideoEl.pause(); activeVideoEl.srcObject = null; }
 activeVideoEl = null;
 activeVideoTrack = null;
 cachedFit = null;

 scheduleDraw(); // paints one black frame, then stays idle
}

/** Mix an additional audio track into the output. Safe to call with any number of tracks. */
export function AddAudioTrack(track) {
 if (!track || track.kind !== 'audio') { console.warn('AddAudioTrack: expected an audio track'); return; }
 if (audioSources.has(track)) return; // already mixed in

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
export function DisposeMixer() {
 drawGeneration++;
 cancelScheduledDraw();

 if (activeVideoEl) { activeVideoEl.pause(); activeVideoEl.srcObject = null; }
 activeVideoEl = null;
 activeVideoTrack = null;

 for (const { sourceNode } of audioSources.values()) sourceNode.disconnect();
 audioSources.clear();

 audioCtx?.close();
 outputStream?.getTracks().forEach((t) => t.stop());
 outputStream = null;
 canvas = null;
 ctx = null;
}