var outputurl = "";

var complete = false;
var total_datasize = 0;
var socketConnection = null;
var MeetingId = "";
var RecordingId = "";
var ParticipantId = "";
var UserId = "";
var WebsocketEndpoint = "";
const mimeType = 'video/webm';
let nextByteStart = 0;
const CHUNK_SIZE = 4 * 1024 * 1024;
const maxRetries = 3; // Number of upload retry attempts
const lockName = 'uploadLock'; // Used by Web Locks API for sequential uploads
let activeUploads = 0; // Track number of chunks currently uploading
let isFinalizing = false;

let buffer = new Blob([], { type: mimeType });
let bufferSize = 0;
var mediarecorder = null;
var socketSessionStarted = false;
var RecordingSessionJSRef = null;

export  async function StartRecordingSession()
{
 OpenSocketConnection();
 await StartMediaRecorder();

}
export async function CompleteRecordingSession()
{
 await StopMediaRecorder();
// CompleteSocketSession();
 
}
export function PauseRecordingSession()
{
 PauseMediaRecorder();
}
export function ResumeRecordingSession()
{
 ResumeMediaRecorder();

}
export function SetupParameters({ recordingid , meetingid , userid, participantid, endpoint, recordingsession})
{
 RecordingId = recordingid;
 MeetingId = meetingid;
 ParticipantId = participantid;
 UserId = userid;
 WebsocketEndpoint = endpoint;
 RecordingSessionJSRef = recordingsession;
 console.log("Parameters: ",{ recordingid, meetingid, userid, participantid, endpoint, recordingsession });
}
 function OpenSocketConnection()
{
  socketConnection = new WebSocket(WebsocketEndpoint);

  socketConnection.addEventListener("open", async (event) => {
  await HandleSocketOpenEvent(event);
 });
 socketConnection.addEventListener("close", (event) => {
  HandleSocketCloseEvent(event);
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
async function UploadMediaData(data)
{
 if (socketConnection)
 {
  await RecordingSessionJSRef.invokeMethodAsync("OnJsBytesUploaded", data.size);
 // console.log(data);
  socketConnection.send(await data.arrayBuffer());
  //console.log("data uploaded successfully");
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
 
 
}

function InitSocketStreamSession()
{
 if (socketSessionStarted == false && isFinalizing==false)
 {
  var data = { "MeetingId": MeetingId, "Data": JSON.stringify({ "MeetingId": MeetingId, "ParticipantId": ParticipantId, "RecordingId": RecordingId, "UserId": UserId }), "Message": "StartRecordingStream" };
  socketConnection.send(JSON.stringify(data));

  socketSessionStarted = true;
 }
}
function HandleSocketMessageEvent(event)
{
 console.log("the message ",event);
}
function HandleSocketErrorEvent(event)
{

}
async function HandleSocketCloseEvent(event)
{
 console.log(socketConnection.readyState ,WebSocket.OPEN, socketConnection.readyState != WebSocket.OPEN);
 if (socketSessionStarted && socketConnection.readyState != WebSocket.OPEN)
 {
 OpenSocketConnection();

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
async function StartMediaRecorder()
{
 if (!mediarecorder) {
  mediarecorder = new MediaRecorder(outputStream);
  mediarecorder.ondataavailable = async (event) => {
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
     console.log("buffer size now is :",buffer.size);
     bufferSize += event.data.size;

     // Keep processing chunks as long as we have enough data
     // This ensures we maintain a consistent chunk size of 8MB (CHUNK_SIZE)
     // which is required by Mux's direct upload API
     
     while (bufferSize >= CHUNK_SIZE && socketConnection.readyState == WebSocket.OPEN) {
      // Extract exactly CHUNK_SIZE bytes from the start of our buffer
      console.log("buffer before cut: ",buffer.size);
      const chunk = buffer.slice(0, CHUNK_SIZE);
    
      // Keep the remainder in the buffer for the next chunk
      buffer = buffer.slice(CHUNK_SIZE);
      console.log("buffer cut to  size :  ", buffer.size);
      bufferSize -= CHUNK_SIZE;

      // Upload this chunk, passing false for isFinalChunk since we're still recording
      // nextByteStart tracks where in the overall file this chunk belongs
      await uploadChunk(chunk, nextByteStart, false);

      // Increment our position tracker by the size of the chunk we just uploaded
      nextByteStart += chunk.size;
     }
     // Any remaining data stays in the buffer until we get more from ondataavailable
    }
   }
  };

  mediarecorder.start(1500);
  mediarecorder.onstop = () => {
  };
  mediarecorder.onerror =async (event) =>
  {
   if (RecordingSessionJSRef) {
    await RecordingSessionJSRef.invokeMethodAsync("OnJsRecordingError");
   }
  }
 
  if (RecordingSessionJSRef) {
   await RecordingSessionJSRef.invokeMethodAsync("OnJsRecordingStarted");
   await ConfirmOpen();
  }
 }
}
async function StopMediaRecorder()
{
 mediarecorder.stop();
 isFinalizing = true;
 // Wait for any in-progress chunk uploads to complete
 // Check every 100ms until all uploads are done
 while (activeUploads > 0) {
  await new Promise(resolve => setTimeout(resolve, 100));
 }
 // If there's any remaining data in the buffer that hasn't been uploaded yet
 // Upload it as the final chunk (isFinalChunk = true)
 if (buffer.size > 0)
 {
  console.log("uploading final bytes of the stream");
  var success = await uploadChunk(buffer, nextByteStart, true);
  if (success)
  {

   nextByteStart += buffer.size;
   buffer = new Blob([], { type: mimeType });

   CompleteSocketSession();
  
  }
  
 }
 isFinalizing = false;
}

function PauseMediaRecorder()
{
 mediarecorder.pause();
}
function ResumeMediaRecorder()
{
 mediarecorder.resume();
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

let outputStream = null;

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
export function AddVideoTrack(track)
{
 console.log("video track to add: ",track);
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
 console.log("added video track successfully");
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
 //console.log("the track", track);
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

