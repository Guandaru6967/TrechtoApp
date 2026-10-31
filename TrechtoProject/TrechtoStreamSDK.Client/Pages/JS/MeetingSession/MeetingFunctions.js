// mediaSfu.js – ES module
import * as mediasoupClient from "mediasoup-client";

let PageReference = null;
let Device = null;
let SendTransport = null;
let RecvTransport = null;
let Producers = new Map();
let Consumers = new Map();
const MemberVideoTracks = new Map();
let suppressProducerCloseNotifications = false;
let ScreenVideoTrackId = null;
let ScreenAudioTrackIds = new Set();
let MeetingRoom = null;
let MeetingRoomService = null;
let sendTransportParams = null;
let producerRequestSequence = 0;
const pendingProducerRequests = new Map();
let pendingSendTransportPromise = null;
let sendTransportReadyWaiter = null;
let hostWaitingPlaybackPaused = false;

function ResolveSendTransportWaiter(transport) {
 if (!sendTransportReadyWaiter) return;
 const waiter = sendTransportReadyWaiter;
 sendTransportReadyWaiter = null;
 clearTimeout(waiter.timeout);
 waiter.resolve(transport);
}

function RejectSendTransportWaiter(error) {
 if (!sendTransportReadyWaiter) return;
 const waiter = sendTransportReadyWaiter;
 sendTransportReadyWaiter = null;
 clearTimeout(waiter.timeout);
 waiter.reject(error);
}
// (Optional TURN servers)
const turnServers = [
 {
  "urls": "stun:relay1.expressturn.com:3478"
 },
 { urls: "turn:relay17.expressturn.com:3478?transport=tcp", username: "000000002100953023", credential: "wyl/NC8MHDy6TBmZfvfSVRdUswM=" },
 {
  "urls": "turn:relay1.expressturn.com:3478?transport=tcp",
  "username": "000000002100953023",
  "credential": "wyl/NC8MHDy6TBmZfvfSVRdUswM="
 },
 { urls: "turn:relay2.expressturn.com:3478?transport=tcp", username: "000000002100953023", credential: "wyl/NC8MHDy6TBmZfvfSVRdUswM=" }
];

function HasScreenVideoProducer() {
 const videoProducers = Producers.get("video");
 if (!ScreenVideoTrackId || !videoProducers) return false;

 for (const producer of videoProducers.values()) {
  if (producer.track && producer.track.id === ScreenVideoTrackId) {
   return true;
  }
 }
 return false;
}

function RemoveVideoProducer(producer) {
 const videoProducers = Producers.get("video");
 if (!videoProducers) return;

 videoProducers.delete(producer.id);
 if (videoProducers.size === 0) {
  Producers.delete("video");
 }
}

function RemoveAudioProducer(producer) {
 const audioProducers = Producers.get("audio");
 if (!audioProducers) return;

 audioProducers.delete(producer.id);
 if (audioProducers.size === 0) {
  Producers.delete("audio");
 }
}

function RegisterAudioProducer(producer) {
 if (!Producers.has("audio")) {
  Producers.set("audio", new Map());
 }
 Producers.get("audio").set(producer.id, producer);
 producer.on("close", async () => {
  RemoveAudioProducer(producer);
  if (!suppressProducerCloseNotifications) {
   await MeetingRoomService.invokeMethodAsync("NotifyServerProducerStopped", producer.id, "audio");
  }
 });
}

function FindProducerForTrack(kind, trackId) {
 const producers = Producers.get(kind);
 if (!producers) return null;

 for (const producer of producers.values()) {
  if (producer.track && producer.track.id === trackId) {
   return producer;
  }
 }
 return null;
}

async function UpdateScreenVideoProducerAvailability() {
 await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", HasScreenVideoProducer());
}

export function ResolveProducerRequest(requestId, producerId, errorMessage = null) {
 const pending = pendingProducerRequests.get(requestId);
 if (!pending) return;

 clearTimeout(pending.timeout);
 pendingProducerRequests.delete(requestId);
 if (errorMessage) {
  pending.reject(new Error(errorMessage));
 } else {
  pending.resolve(producerId);
 }
}

//const codec = mediasoupClient.getSupportedRtpCapabilities().codecs.find(c => c.mimeType.ToLowerCase() === "vide0/vp8");
//console.log(codec, mediasoupClient.getSupportedRtpCapabilities().codecs);
console.log(mediasoupClient);

export function NotifyDisconnected() {
 if (typeof Notification === "undefined" || Notification.permission !== "granted") {
  return;
 }
 new Notification("Internet disconnected!", {
  body: "You have been disconnected from the internet."
 });
}

export function NotifyReconnected() {
 if (typeof Notification === "undefined" || Notification.permission !== "granted") return;
 try { new Notification("Connected to the Internet!", { body: "You have been reconnected to the internet." }); }
 catch (error) { console.debug("Could not show the reconnection notification:", error); }
}

export function NotifySignalRReconnecting() {
 const title = "Reconnecting to meeting";
 const body = "Your meeting connection was interrupted. Trying to reconnect…";
 // This event supports a visible in-app notice even when browser notification permission is denied.
 try { window.dispatchEvent(new CustomEvent("trechto:signalr-reconnecting", { detail: { title, body } })); } catch { }
 if (typeof Notification !== "undefined" && Notification.permission === "granted") {
  try { new Notification(title, { body, tag: "trechto-signalr-reconnecting", renotify: false }); }
  catch (error) { console.debug("Could not show the reconnecting notification:", error); }
 }
}
export const RegisterNetworkEvents = () => {
 if (typeof Notification !== "undefined" && Notification.permission === "default") {
  // Best effort. Browsers requiring a user gesture may defer permission; in-app notice still works.
  RequestNotificationPermission().catch(() => {});
 }
 window.addEventListener("offline", async () => {
  if (MeetingRoomService) {
   await MeetingRoomService.invokeMethodAsync("OnOffline");
  }
 });
 window.addEventListener("online", async () => {
  if (MeetingRoomService) {
   await MeetingRoomService.invokeMethodAsync("OnOnline");
   NotifyReconnected();
  }
 });

}

export async function RequestNotificationPermission() {
 if (typeof Notification === "undefined" || typeof Notification.requestPermission !== "function") {
  return;
 }

 try {
  return await Notification.requestPermission();
 } catch (error) {
  console.error("Error requesting notification permission:", error);
 }
}
// All functions
export function InitializePageReference(pageref) { PageReference = pageref; }

export function RecordingUploadFunction(url) { }

export function StartRecording() { }

function parseMediaError(error) {
 // If error is a string, return it directly
 if (typeof error === 'string') {
  return error;
 }

 // Extract error name and message
 const name = error.name;
 const message = error.message || '';

 // Handle specific error names
 switch (name) {
  case 'NotAllowedError':
  case 'PermissionDeniedError': // Older Firefox
   return 'Access was denied. Please allow access in your browser settings.';
  case 'NotFoundError':
  case 'DevicesNotFoundError': // Older Chrome
   return 'No device found. Please ensure a device is connected and accessible.';
  case 'NotReadableError':
  case 'TrackStartError':
   return 'Already in use by another application.';
  case 'OverconstrainedError':
   return 'The requested video constraints could not be met. Try selecting a lower resolution.';
  case 'AbortError':
   return 'The media request was aborted. Please try again.';
  case 'TypeError':
   return 'Invalid media constraints. Check your configuration.';
  case 'SecurityError':
   return 'Media access is blocked due to security restrictions (e.g., insecure context).';
  default:
   // Fallback: return the original error message if available
   return message || `Media error: ${name || 'unknown'}`;
 }
}

export function ShowWaitingRoomStream(stream) {
 const videoElement = document.getElementById("videoElement");
 if (videoElement != null) {
  videoElement.srcObject = stream;  // stream = MediaStream
  videoElement.play();
 }
}

window.addEventListener("beforeunload", async function (e) {

 const shouldBlock = await MeetingRoomService.invokeMethodAsync("OnBeforePageUnload");

 if (shouldBlock) {
  e.preventDefault();
  e.returnValue = '';
 }
});

export async function StartUserMedia(audio = true, video = true) {
 try {
  var stream = await navigator.mediaDevices.getUserMedia({
   video: video === false ? false :
    {
     width: { ideal: 1280 },
     height: { ideal: 720 },
     frameRate: { ideal: 30, max: 30 }
    },
   audio: audio
  });
  for (var track of stream.getAudioTracks()) {
   track.addEventListener("ended", async () => {
    await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "audio", track.id);
   });
  }
  for (var track of stream.getVideoTracks()) {
   track.addEventListener("ended", async () => {
    await MeetingRoomService.invokeMethodAsync("OnCloseCameraJS", track.id);
    await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "video", track.id);
   });
  }
  await GetUserStreamResolution(stream);
  await MeetingRoomService.invokeMethodAsync("LoadUserStream", stream);
 }
 catch (err) {
  await MeetingRoomService.invokeMethodAsync("OnDeviceError", parseMediaError(err), "camera | mic");
 }
}

export async function StartScreenShare() {
 try {
  var stream = await navigator.mediaDevices.getDisplayMedia({
   video: {
    width: { ideal: 3840 }, height: { ideal: 2160 }
   },
   audio: true
  });
  for (var track of stream.getAudioTracks()) {
   ScreenAudioTrackIds.add(track.id);
   track.addEventListener("ended", async () => {
    await CloseAudioProducerForTrack(track.id);
   });
   await MeetingRoomService.invokeMethodAsync("LoadScreenAudioTrack", DotNet.createJSObjectReference(track));
  }
  for (var track of stream.getVideoTracks()) {
   ScreenVideoTrackId = track.id;
   await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", false);

   track.addEventListener("ended", async () => {
    await MeetingRoomService.invokeMethodAsync("OnScreenVideoTrackEnded");

    await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "video", track.id);

   });
   await MeetingRoomService.invokeMethodAsync("LoadScreenVideoTrack", DotNet.createJSObjectReference(track));
  }
  await GetUserStreamResolution(stream);
  await MeetingRoomService.invokeMethodAsync("LoadScreenStream", DotNet.createJSObjectReference(stream));

 }
 catch (err) {
  await MeetingRoomService.invokeMethodAsync("OnDeviceError", parseMediaError(err), "screen");
  await MeetingRoomService.invokeMethodAsync("SetFailedScreenShareState");
 }

}

export function SwapVideoProducerTrack(track) {

}

export function HasVideoProducer() {
 return Producers.has("video");
}
export function HasAudioProducer() {
 return Producers.has("audio");
}
export function HasMemberVideoElement(participantid) {
 var element = document.getElementById(`video-${participantid}`);
 if (element) {
  return true;
 }
 else { return false; }
}

export function ToggleAudioTracks(stream, action) {
 if (stream) {
  for (var audioTrack of stream.getAudioTracks()) {
   audioTrack.enabled = action;
  }
 }
 console.log("send transport :", SendTransport);
 console.log("recv transport :", RecvTransport);
}

export function ToggleStreamAudio(stream) {
 if (stream) {
  for (var track of stream.getAudioTracks()) {
   track.enabled = !track.enabled;
  }
 }

}

export function ToggleStreamVideo(stream) {
 if (stream) {
  for (var track of stream.getVideoTracks()) {
   track.enabled = !track.enabled;
  }
 }

}

export async function ToggleVideoTracks(stream, action) {
 if (stream) {
  for (var videoTrack of stream.getVideoTracks()) {
   videoTrack.enabled = action;
  }
 }
}

export async function SetTrackEnabled(track, enabled) {
 if (track && track.readyState === "live") {
  track.enabled = enabled;
 }
}

// MediaStreamTrack objects can remain non-null in .NET after the browser has
// ended them. Always validate readyState before attempting to produce one.
export function IsTrackLive(track) {
 try {
  return !!track && track.readyState === "live";
 } catch {
  return false;
 }
}

export function GetTrackId(track) {
 try {
  return track?.id ?? null;
 } catch {
  return null;
 }
}

// Keep the local preview/recording stream in sync when a stale capture track
// has to be reacquired after reconnect or a device interruption. Removing a
// track from a MediaStream does not stop it; callers invoke this only while
// replacing a missing/ended capture track.
export function ReplaceStreamTrack(stream, newTrack, kind) {
 if (!(stream instanceof MediaStream) || !newTrack || newTrack.readyState !== "live") {
  return false;
 }
 const trackKind = kind || newTrack.kind;
 for (const oldTrack of stream.getTracks()) {
  if (oldTrack.kind === trackKind) stream.removeTrack(oldTrack);
 }
 stream.addTrack(newTrack);
 return true;
}

export function CreateStreamWithTrack(track) {
 if (!track || track.readyState !== "live") return null;
 // Return a JS object reference because the C# caller stores this as IJSObjectReference.
 return DotNet.createJSObjectReference(new MediaStream([track]));
}

export async function CloseVideoProducers() {
 if (Producers.has("video")) {
  var videoproducers = Producers.get("video");
  for (const [id, producer] of videoproducers.entries()) {
   producer.close();
   videoproducers.delete(id);
  }
  Producers.delete("video");
 }
 await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
 await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", false);
}

export async function StopScreenShare() {
 const tracksToClose = new Set([ScreenVideoTrackId, ...ScreenAudioTrackIds].filter(Boolean));
 const closedProducers = [];
 const previousSuppressNotifications = suppressProducerCloseNotifications;
 suppressProducerCloseNotifications = true;
 try {
  for (const kind of ["video", "audio"]) {
   const producers = Producers.get(kind);
   if (!producers) continue;

   for (const producer of [...producers.values()]) {
    if (producer.track && tracksToClose.has(producer.track.id)) {
     closedProducers.push({ id: producer.id, kind });
     producer.close();
     if (kind === "video") {
      RemoveVideoProducer(producer);
     } else {
      RemoveAudioProducer(producer);
     }
    }
   }
  }
 } finally {
  suppressProducerCloseNotifications = previousSuppressNotifications;
 }

 ScreenVideoTrackId = null;
 ScreenAudioTrackIds.clear();
 await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", false);

 for (const producer of closedProducers) {
  await MeetingRoomService.invokeMethodAsync("NotifyServerProducerStopped", producer.id, producer.kind);
 }
}

async function CloseAudioProducerForTrack(trackId) {
 const producer = FindProducerForTrack("audio", trackId);
 if (!producer) return;

 producer.close();
 RemoveAudioProducer(producer);
}

export async function CloseAudioProducers() {
 if (Producers.has("audio")) {
  var audioproducers = Producers.get("audio");
  for (const [id, producer] of audioproducers.entries()) {
   producer.close();
   audioproducers.delete(id);
  }
 }
}


export async function SwapVideoTracks(newTrack) {
 console.log("new track to be swaped ", newTrack);
 if (!newTrack || newTrack.readyState === "ended") {
  console.warn("Track is ended or invalid");
  return;
 }

 var videoproducers = Producers.get("video");
 const firstEntry = videoproducers.entries().next().value;
 if (firstEntry) {
  const [producerid, producer] = firstEntry;
  console.log(producerid, producer);
  if (producer.closed) {
   console.warn("Producer is already closed.");
   await ProduceVideoTrack(newTrack);
   return;
  }
  await producer.replaceTrack({ track: newTrack });
   await UpdateScreenVideoProducerAvailability();
   return true;
 }
}

export async function OpenMediaStream(audioenabled, videoenabled, audioDeviceId = null, videoDeviceId = null) {
 console.log(videoDeviceId, audioDeviceId, audioenabled, videoenabled);
 var stream = new MediaStream();
 try {
  var audio_constraints = { audio: true, video: false };
  if (audioDeviceId && audioDeviceId != "") {
   audio_constraints = {
    audio: audioenabled ? {
     deviceId: { exact: audioDeviceId },
     echoCancellation: true,
     noiseSuppression: true,
     autoGainControl: true

    } : false, video: false
   };
  }
  else {
   audio_constraints = {
    audio: audioenabled, video: false
   };
  }
  console.log(audio_constraints);
  const audiostream = await navigator.mediaDevices.getUserMedia(audio_constraints);
  for (var track of audiostream.getAudioTracks()) {
   stream.addTrack(track);
   await MeetingRoomService.invokeMethodAsync("LoadMicAudioTrack", DotNet.createJSObjectReference(track));
   track.onended = async () => {
    await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "audio", track.id);
   }
   audiostream.removeTrack(track);
  }
  await MeetingRoomService.invokeMethodAsync("SetAudioState", audioenabled && stream.getAudioTracks().length > 0);
 }
 catch (err) {
  console.log(err, parseMediaError(err));
  await MeetingRoomService.invokeMethodAsync("OnDeviceError", parseMediaError(err), "microphone");
  await MeetingRoomService.invokeMethodAsync("SetAudioState", false);
 }
 try {
  var video_constraints =
  {
   video: videoenabled ? {
    deviceId: videoDeviceId && videoDeviceId != "" ? { exact: videoDeviceId } : undefined,
    width: { ideal: 1280 },
    height: { ideal: 720 },
    frameRate: { ideal: 30, max: 30 }
   } : false,
   audio: false
  }
  const videostream = await navigator.mediaDevices.getUserMedia(video_constraints);
  for (var track of videostream.getVideoTracks()) {
   await MeetingRoomService.invokeMethodAsync("LoadCameraVideoTrack", DotNet.createJSObjectReference(track));
   stream.addTrack(track);
   track.onended = async () => {
    await MeetingRoomService.invokeMethodAsync("OnCloseCameraJS", track.id);
    await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "video", track.id);
   }
   videostream.removeTrack(track);
  }
  await GetUserStreamResolution(stream);
  await MeetingRoomService.invokeMethodAsync("SetVideoState", videoenabled && stream.getVideoTracks().length > 0);
 }
 catch (err) {
  await MeetingRoomService.invokeMethodAsync("OnDeviceError", parseMediaError(err), "camera");
  await MeetingRoomService.invokeMethodAsync("SetVideoState", false);
 }
 if (stream.getVideoTracks().length > 0 || stream.getAudioTracks().length > 0) {
  console.log(stream);
  console.log(MeetingRoomService);
  //eturn stream;// MeetingRoomService.invokeMethodAsync("LoadUserStream", stream);
 }
 return stream;
}

export async function OpenMediaStreamWithoutOffset(audioenabled, videoenabled, audioDeviceId = null, videoDeviceId = null) {
 console.log(videoDeviceId, audioDeviceId, audioenabled, videoenabled);
 var stream = new MediaStream();
 try {
  var audio_constraints = { audio: true, video: false };
  if (audioDeviceId && audioDeviceId != "") {
   audio_constraints = {
    audio: audioenabled ? {
     deviceId: { exact: audioDeviceId },
     echoCancellation: true,
     noiseSuppression: true,
     autoGainControl: true

    } : false, video: false
   };
  }
  else {
   audio_constraints = {
    audio: audioenabled, video: false
   };
  }
  console.log(audio_constraints);
  const audiostream = await navigator.mediaDevices.getUserMedia(audio_constraints);
  for (var track of audiostream.getAudioTracks()) {
   stream.addTrack(track);
   await MeetingRoomService.invokeMethodAsync("LoadMicAudioTrack", DotNet.createJSObjectReference(track));
   track.onended = async () => {
    await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "audio", track.id);
   }
   audiostream.removeTrack(track);
  }
  //await MeetingRoomService.invokeMethodAsync("SetAudioState", true);
 }
 catch (err) {
  console.log(err, parseMediaError(err));
  await MeetingRoomService.invokeMethodAsync("OnDeviceError", parseMediaError(err), "microphone");
  //	await MeetingRoomService.invokeMethodAsync("SetAudioState", false);
 }
 try {
  var video_constraints =
  {
   video: videoenabled ? {
    deviceId: videoDeviceId && videoDeviceId != "" ? { exact: videoDeviceId } : undefined,
    width: { ideal: 1280 },
    height: { ideal: 720 },
    frameRate: { ideal: 30, max: 30 }
   } : false,
   audio: false
  }
  const videostream = await navigator.mediaDevices.getUserMedia(video_constraints);
  for (var track of videostream.getVideoTracks()) {
   await MeetingRoomService.invokeMethodAsync("LoadCameraVideoTrack", DotNet.createJSObjectReference(track));
   stream.addTrack(track);
   track.onended = async () => {
    await MeetingRoomService.invokeMethodAsync("OnCloseCameraJS", track.id);
    await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "video", track.id);
   }
   videostream.removeTrack(track);
  }
  await GetUserStreamResolution(stream);
  //await MeetingRoomService.invokeMethodAsync("SetVideoState", true);
 }
 catch (err) {
  await MeetingRoomService.invokeMethodAsync("OnDeviceError", parseMediaError(err), "camera");
  //await MeetingRoomService.invokeMethodAsync("SetVideoState", false);
 }
 if (stream.getVideoTracks().length > 0 || stream.getAudioTracks().length > 0) {
  console.log(stream);
  console.log(MeetingRoomService);
  //eturn stream;// MeetingRoomService.invokeMethodAsync("LoadUserStream", stream);
 }
 return stream;
}

export async function CombineStreams(firststream, secondstream) { return null; }

export function AttachVideoTrack(track, videoElement) {
 const stream = new MediaStream([track]);
 videoElement.srcObject = stream;
 videoElement.autoplay = true;
}

export function AttachAudioTrack(track) {
 const audio = document.createElement("audio");
 audio.srcObject = new MediaStream([track]);
 audio.autoplay = true;
 document.body.appendChild(audio);
}

export function CloseTrack(track) {
 if (track) {
  track.stop();
 }
}

export function CloseStream(stream) {
 if (!stream) return;

 stream.getTracks().forEach(track => {
  track.stop();
 });
}

export async function AttachUserStream(streamOrTrack, participantid) {
 const videoelement = document.getElementById(`video-${participantid}`);
 if (!videoelement || !streamOrTrack) return;

 const nextTracks = streamOrTrack instanceof MediaStreamTrack
  ? [streamOrTrack]
  : (streamOrTrack instanceof MediaStream ? streamOrTrack.getTracks() : []);
 if (nextTracks.length === 0 || nextTracks.some(track => track.readyState !== "live")) return;

 const currentTracks = videoelement.srcObject instanceof MediaStream
  ? videoelement.srcObject.getTracks()
  : [];
 const alreadyAttached = currentTracks.length === nextTracks.length &&
  nextTracks.every(track => currentTracks.some(current => current.id === track.id && current.readyState === "live"));
 if (!alreadyAttached) {
  videoelement.srcObject = streamOrTrack instanceof MediaStreamTrack
   ? new MediaStream([streamOrTrack])
   : streamOrTrack;
 }
 videoelement.muted = true;
 videoelement.autoplay = true;
 videoelement.playsInline = true;
 try {
  if (videoelement.paused) await videoelement.play();
 } catch (error) {
  console.warn(`Could not start local video playback for participant ${participantid}:`, error);
 }
}

export function AttachMemberVideoTrack(track, participantid) {
 if (!track || track.kind !== "video" || track.readyState !== "live") return;

 // Retain the track even if this layout's element has not been rendered yet. The
 // Blazor component retries attachment after the next render.
 let participantTracks = MemberVideoTracks.get(participantid);
 if (!participantTracks) {
  participantTracks = new Map();
  MemberVideoTracks.set(participantid, participantTracks);
 }
 participantTracks.set(track.id, track);

 const videoelement = document.getElementById(`video-${participantid}`);
 if (!videoelement) return;

 const reportResolution = () => {
  const width = videoelement.videoWidth;
  const height = videoelement.videoHeight;
  if (!width || !height) return;
  if (videoelement.dataset.trechtoReportedWidth === String(width) &&
      videoelement.dataset.trechtoReportedHeight === String(height)) return;

  videoelement.dataset.trechtoReportedWidth = String(width);
  videoelement.dataset.trechtoReportedHeight = String(height);
  MeetingRoomService.invokeMethodAsync("SetMemberResolution", participantid, width, height)
   .catch(error => console.debug(`Could not report resolution for ${participantid}:`, error));
 };
 videoelement.onloadedmetadata = reportResolution;
 videoelement.onresize = reportResolution;

 const currentTracks = videoelement.srcObject instanceof MediaStream
  ? videoelement.srcObject.getVideoTracks()
  : [];
 const alreadyAttached = currentTracks.length === 1 && currentTracks[0].id === track.id && currentTracks[0].readyState === "live";
 if (!alreadyAttached) {
  // A newly consumed track can have the same dimensions as the last one.
  // Clear the prior track's telemetry cache so this stream reports its own size.
  delete videoelement.dataset.trechtoReportedWidth;
  delete videoelement.dataset.trechtoReportedHeight;
  videoelement.srcObject = new MediaStream([track]);
 }
 videoelement.autoplay = true;
 videoelement.muted = true;
 videoelement.playsInline = true;
 if (videoelement.readyState >= HTMLMediaElement.HAVE_METADATA) reportResolution();
 // Avoid calling play() on every Blazor render: doing so can interrupt an in-flight
 // play request and cause flicker/rejected AbortErrors.
 if (hostWaitingPlaybackPaused) {
  videoelement.pause();
 } else if (!alreadyAttached || videoelement.paused) {
  videoelement.play().catch(error => console.warn(`Could not play remote video for participant ${participantid}:`, error));
 }
}

function RemoveMemberVideoTrack(participantid, trackId) {
 const participantTracks = MemberVideoTracks.get(participantid);
 if (!participantTracks) return;
 participantTracks.delete(trackId);
 if (participantTracks.size === 0) MemberVideoTracks.delete(participantid);

 const videoelement = document.getElementById(`video-${participantid}`);
 if (!videoelement) return;
 const displayedTracks = videoelement.srcObject instanceof MediaStream
  ? videoelement.srcObject.getVideoTracks()
  : [];
 const displayedTrackEnded = displayedTracks.length === 0 || displayedTracks.some(track => track.id === trackId || track.readyState !== "live");
 if (!displayedTrackEnded) return;

 const fallbackTrack = [...(participantTracks?.values() ?? [])].reverse().find(track => track.readyState === "live");
 videoelement.srcObject = fallbackTrack ? new MediaStream([fallbackTrack]) : null;
 if (fallbackTrack) {
  videoelement.play().catch(error => console.warn(`Could not resume fallback video for participant ${participantid}:`, error));
 }
}

export async function AttachMemberAudioTrack(track, participantid) {
 if (!track || track.kind !== "audio" || track.readyState !== "live") return;

 const audioelement = document.getElementById(`audio-${participantid}`);
 // Do not create a duplicate <audio> element under body when Blazor is between
 // renders. The view model retains the track and retries after the sink exists.
 if (!audioelement) return;

 const currentTracks = audioelement.srcObject instanceof MediaStream
  ? audioelement.srcObject.getAudioTracks()
  : [];
 const alreadyAttached = currentTracks.length === 1 && currentTracks[0].id === track.id && currentTracks[0].readyState === "live";
 if (!alreadyAttached) audioelement.srcObject = new MediaStream([track]);
 audioelement.playsInline = true;
 audioelement.autoplay = true;
 if (hostWaitingPlaybackPaused) {
  if (!Object.prototype.hasOwnProperty.call(audioelement.dataset, "trechtoHostPreviousMuted")) {
   audioelement.dataset.trechtoHostPreviousMuted = String(audioelement.muted);
  }
  audioelement.muted = true;
  audioelement.pause();
  return;
 }
 audioelement.muted = false;
 try {
  if (audioelement.paused) await audioelement.play();
 } catch (error) {
  console.warn(`Could not play remote audio for participant ${participantid}:`, error);
 }
}

export async function SetHostWaitingPlayback(paused) {
 hostWaitingPlaybackPaused = Boolean(paused);
 const elements = [...document.querySelectorAll('audio[id^="audio-"], video[id^="video-"]')];
 for (const element of elements) {
  if (hostWaitingPlaybackPaused) {
   if (!Object.prototype.hasOwnProperty.call(element.dataset, "trechtoHostPreviousMuted")) {
    element.dataset.trechtoHostPreviousMuted = String(element.muted);
   }
   element.pause();
   if (element.tagName === "AUDIO") element.muted = true;
   continue;
  }

  if (Object.prototype.hasOwnProperty.call(element.dataset, "trechtoHostPreviousMuted")) {
   element.muted = element.dataset.trechtoHostPreviousMuted === "true";
   delete element.dataset.trechtoHostPreviousMuted;
  }
  const stream = element.srcObject;
  if (stream instanceof MediaStream && stream.getTracks().some(track => track.readyState === "live")) {
   try { await element.play(); }
   catch (error) { console.debug("Could not resume media sink after host returned:", element.id, error); }
  }
 }
}

export function StopConsumerObject(consumer, videoElement, audioElement) {
 if (!consumer) return;
 if (videoElement) videoElement.srcObject = null;
 if (audioElement) audioElement.srcObject = null;
 consumer.close();
}

export async function StopProducerObject(producer) {
 if (!producer) return;
 const track = producer.track;

 producer.close();
 //if (track) track.stop();
 console.log(track.kind);
}
export function CloseConsumerOfProducerId(producerid) {
 const entry = [...Consumers.entries()].find(([, consumer]) => consumer.producerId === producerid);
 if (!entry) return;
 const [consumerId, consumer] = entry;
 console.log("closing consumer for producer id: ", producerid);
 const participantid = consumer.appData?.participantId;
 const track = consumer.track;
 try { consumer.close(); } catch (error) { console.warn("Error closing consumer", consumerId, error); }
 Consumers.delete(consumerId);
 if (participantid && track?.kind === "video") RemoveMemberVideoTrack(participantid, track.id);
 if (track && track.readyState !== "ended") track.stop();
}
export function LoadMeetingRoom(meetingRoomInstance) { MeetingRoom = meetingRoomInstance; }

export function LoadMeetingRoomService(serviceInstance) { MeetingRoomService = serviceInstance; }

export async function CreateDevice() {
 console.log(mediasoupClient);

 Device = new mediasoupClient.Device();   // uses the global variable
 console.log("Device : ", Device);
}


export function CloseAllTransports() {
 if (RecvTransport) {
  RecvTransport.close();
  RecvTransport = null;
 }
 if (SendTransport) {
  SendTransport.close();
  SendTransport = null;
 }
}

export async function LoadDeviceRtpCapabilities(routerRtpCapabilities) {
 console.log("Executing Device load ", Device);
 if (!Device)
 {
  console.log("device is null");
  await CreateDevice();
 }

 //console.log(1111222);
 //console.log(routerRtpCapabilities);
 const rtpCapabilities = JSON.parse(routerRtpCapabilities);

 console.log("loading rtp capabilities ", rtpCapabilities);
 await Device.load({ routerRtpCapabilities: rtpCapabilities });
 console.log("loaded router rtp capabilities");
}

export function GetRtpCapabilities() {
 return Device ? JSON.stringify(Device.rtpCapabilities) : null;
}

async function LogSendTransportFailureDiagnostics(transport, state) {
 const selectedStats = [];
 try {
  const report = await transport.getStats();
  const rows = report && typeof report.values === "function" ? [...report.values()] : [];
  for (const stat of rows) {
   if (["transport", "candidate-pair", "local-candidate", "remote-candidate"].includes(stat.type)) {
    const row = { type: stat.type };
    for (const key of ["id", "state", "nominated", "selected", "bytesSent", "bytesReceived", "localCandidateId", "remoteCandidateId", "currentRoundTripTime", "requestsSent", "responsesReceived", "address", "port", "protocol", "candidateType", "url", "iceRole", "dtlsState", "iceState", "selectedCandidatePairId"]) {
     if (stat[key] !== undefined) row[key] = stat[key];
    }
    selectedStats.push(row);
   }
  }
 } catch (error) {
  console.warn(`[WEBRTC] Could not read stats for failed send transport ${transport.id}:`, error);
 }
 console.error("[WEBRTC] Send transport failure diagnostics", {
  transportId: transport.id,
  state,
  isCurrentTransport: SendTransport === transport,
  closed: transport.closed,
  stats: selectedStats
 });
}

async function ReCreateSendTransport() {
 if (!sendTransportParams) return;
 const transport = Device.createSendTransport(sendTransportParams);
 SendTransport = transport;
 transport.on("connectionstatechange", async (state) => {
  const isCurrent = SendTransport === transport;
  console.log(`[WEBRTC] Send transport state=${state}; id=${transport.id}; current=${isCurrent}; closed=${transport.closed}`);
  if (!isCurrent) {
   console.warn(`[WEBRTC] Ignoring state '${state}' from stale send transport ${transport.id}; current=${SendTransport?.id ?? "none"}`);
   return;
  }
  switch (state) {
   case "disconnected":
    await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
    await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", false);
    await MeetingRoomService.invokeMethodAsync("SendTransportDisconnected");
    break;
   case "connecting":
    break;
   case "connected":
    try { await transport.getStats(); }
    catch (error) { console.debug("Could not read connected send-transport stats:", error); }
    break;
   case "failed":
    await LogSendTransportFailureDiagnostics(transport, state);
    if (SendTransport !== transport) return;
    console.error(`[WEBRTC] Current send transport ${transport.id} failed; closing only that instance.`);
    try { transport.close(); } catch (error) { console.warn("Could not close failed send transport:", error); }
    await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
    await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", false);
    await MeetingRoomService.invokeMethodAsync("SetSendTransportState", false);
    break;
   case "closed":
    if (SendTransport !== transport) return;
    await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
    await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", false);
    await MeetingRoomService.invokeMethodAsync("SetSendTransportState", false);
    console.log("send transport closed for user", transport.id);
    break;
  }
 });
 transport.on("connect", async ({ dtlsParameters }, callback, errback) => {
  try {
   const forwarded = await MeetingRoomService.invokeMethodAsync("ForwardDTLSParams", false, JSON.stringify(dtlsParameters));
   if (forwarded !== true) throw new Error("Meeting signaling connection dropped during WebRTC setup. Retry after reconnection.");
   callback();
  } catch (err) {
   console.error("Could not connect send transport", transport.id, err);
   errback(err);
  }
 });
 transport.on("produce", async ({ kind, rtpParameters, appData }, callback, errback) => {
  const requestId = `${Date.now()}-${++producerRequestSequence}`;
  const isScreen = appData?.isScreen === true;
  let resolveProducer;
  let rejectProducer;
  const producerIdPromise = new Promise((resolve, reject) => { resolveProducer = resolve; rejectProducer = reject; });
  const timeout = setTimeout(() => {
   pendingProducerRequests.delete(requestId);
   rejectProducer(new Error(`Timed out waiting for SFU producer registration (${requestId})`));
  }, 15000);
  pendingProducerRequests.set(requestId, { resolve: resolveProducer, reject: rejectProducer, timeout });
  try {
   const registeredProducerId = await MeetingRoomService.invokeMethodAsync("SendClientProducerRtpParams", JSON.stringify(rtpParameters), kind, requestId, isScreen);
   if (typeof registeredProducerId === "string" && registeredProducerId.length > 0) ResolveProducerRequest(requestId, registeredProducerId);
   const producerId = await producerIdPromise;
   if (!producerId) throw new Error(`SFU returned an empty producer ID for ${kind}`);
   callback({ id: producerId });
  } catch (err) {
   const pending = pendingProducerRequests.get(requestId);
   if (pending) { clearTimeout(pending.timeout); pendingProducerRequests.delete(requestId); }
   errback(err);
  }
 });
 await MeetingRoomService.invokeMethodAsync("SetSenderTransportAvailability", true);
}

export async function CreateSendTransport(transportOptions) {
 if (!Device) throw new Error("Device not loaded");
 const params = JSON.parse(transportOptions);
 params.iceServers = turnServers;

 if (SendTransport && !SendTransport.closed && SendTransport.id === params.id) {
  console.warn("Ignoring duplicate send-transport parameters for", params.id);
  return SendTransport.id;
 }

 const previousTransport = SendTransport;
 const transport = Device.createSendTransport(params);
 sendTransportParams = params;
 // Publish the new instance before closing the previous one. Any asynchronous
 // close/failure callback from the previous instance will therefore be stale.
 SendTransport = transport;
 console.log("created send transport", transport.id);

 transport.on("connectionstatechange", async (state) => {
  const isCurrent = SendTransport === transport;
  console.log(`[WEBRTC] Send transport state=${state}; id=${transport.id}; current=${isCurrent}; closed=${transport.closed}`);
  if (!isCurrent) {
   console.warn(`[WEBRTC] Ignoring state '${state}' from stale send transport ${transport.id}; current=${SendTransport?.id ?? "none"}`);
   return;
  }
  switch (state) {
   case "disconnected":
    await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
    await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", false);
    break;
   case "connecting":
    break;
   case "connected":
    break;
   case "failed":
    await LogSendTransportFailureDiagnostics(transport, state);
    // A replacement may have arrived while getStats() was awaited. Never close
    // that replacement from this older connection-state callback.
    if (SendTransport !== transport) return;
    console.error(`[WEBRTC] Current send transport ${transport.id} failed; closing only that instance.`);
    try { transport.close(); } catch (error) { console.warn("Could not close failed send transport:", error); }
    await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
    await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", false);
    break;
   case "closed":
    if (SendTransport !== transport) return;
    await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
    await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", false);
    break;
  }
 });
 transport.on("connect", async ({ dtlsParameters }, callback, errback) => {
  console.log("send transport on connect event invoked", transport.id);
  try {
   const forwarded = await MeetingRoomService.invokeMethodAsync("ForwardDTLSParams", false, JSON.stringify(dtlsParameters));
   if (forwarded !== true) throw new Error("Meeting signaling connection dropped during WebRTC setup. Retry after reconnection.");
   callback();
  } catch (err) {
   console.error("Could not forward send-transport DTLS parameters", transport.id, err);
   errback(err);
  }
 });
 transport.on("produce", async ({ kind, rtpParameters, appData }, callback, errback) => {
  const requestId = `${Date.now()}-${++producerRequestSequence}`;
  const isScreen = appData?.isScreen === true;
  let resolveProducer;
  let rejectProducer;
  const producerIdPromise = new Promise((resolve, reject) => { resolveProducer = resolve; rejectProducer = reject; });
  const timeout = setTimeout(() => {
   pendingProducerRequests.delete(requestId);
   rejectProducer(new Error(`Timed out waiting for SFU producer registration (${requestId})`));
  }, 15000);
  pendingProducerRequests.set(requestId, { resolve: resolveProducer, reject: rejectProducer, timeout });
  try {
   console.log("SendTransport on 'produce' event triggered", kind, rtpParameters, "transport", transport.id);
   const registeredProducerId = await MeetingRoomService.invokeMethodAsync("SendClientProducerRtpParams", JSON.stringify(rtpParameters), kind, requestId, isScreen);
   if (typeof registeredProducerId === "string" && registeredProducerId.length > 0) ResolveProducerRequest(requestId, registeredProducerId);
   const producerId = await producerIdPromise;
   if (!producerId) throw new Error(`SFU returned an empty producer ID for ${kind}`);
   callback({ id: producerId });
  } catch (err) {
   const pending = pendingProducerRequests.get(requestId);
   if (pending) { clearTimeout(pending.timeout); pendingProducerRequests.delete(requestId); }
   errback(err);
  }
 });

 // Safe now: this instance is already the current transport, so callbacks from
 // previousTransport cannot alter the new transport's state.
 if (previousTransport && !previousTransport.closed) {
  try { previousTransport.close(); }
  catch (error) { console.warn("Could not close previous send transport:", previousTransport.id, error); }
 }

 await MeetingRoomService.invokeMethodAsync("SetSenderTransportAvailability", true);
 ResolveSendTransportWaiter(transport);
 return transport.id;
}

export async function CreateRecvTransport(transportOptions) {
 if (!Device) throw new Error("Device not loaded");
 const params = JSON.parse(transportOptions);

 // Make repeated transport notifications harmless. The consumer snapshot is
 // requested by ProcessTransportParamsAsync after this function returns.
 if (RecvTransport && !RecvTransport.closed && RecvTransport.id === params.id) {
  console.warn("Ignoring duplicate receive-transport parameters for", params.id);
  return RecvTransport.id;
 }
 if (RecvTransport && !RecvTransport.closed) {
  // Close local consumers before swapping the receive transport. Their IDs and
  // tracks belong to the old SFU transport and must be rediscovered on the new one.
  try { CloseAllConsumers(); }
  catch (error) { console.warn("Could not clear consumers before replacing the receive transport:", error); }
  try { RecvTransport.close(); }
  catch (error) { console.warn("Could not close the previous receive transport:", error); }
 }

 console.log("Creating Recv Transport");
/* RecvTransport.on("connectionstatechange", async (state) => {
  var stats = await RecvTransport.getStats();
  console.log("recv transport stats :", stats);
  if (state === "connected") 
  {
  // await MeetingRoomService.invokeMethodAsync("SetReceiverTransportAvailability", true);
  }
  if (state === "failed") {
   console.log("Recv transport failed ");
  }
  console.log("Recv transport state changed to :", state);
 });*/
 RecvTransport = Device.createRecvTransport(params);
 console.log("Created recv transport ", RecvTransport, RecvTransport.connectionState, " params : ", params);
 RecvTransport.on("connect", async ({ dtlsParameters }, callback, errback) => {
  console.log("recv transport is now active...");
  try {
   const forwarded = await MeetingRoomService.invokeMethodAsync("ForwardDTLSParams", true, JSON.stringify(dtlsParameters));
   if (forwarded !== true) throw new Error("Meeting signaling connection dropped during WebRTC setup. Retry after reconnection.");
   callback();
  } catch (err) {
   console.log("error connecting recv transport ... ", err);
   errback(err);
  }
 });
 await MeetingRoomService.invokeMethodAsync("SetReceiverTransportAvailability", true);

 return RecvTransport.id;
}

export async function LoadCamera() {
 try {
  const stream = await navigator.mediaDevices.getUserMedia({
   audio: false,
   video: { width: { ideal: 1280 }, height: { ideal: 720 }, frameRate: { ideal: 30, max: 30 } }
  });
  const tracks = stream.getVideoTracks();
  if (!tracks.length) throw new Error("The camera did not return a video track.");

  for (const track of tracks) {
   await MeetingRoomService.invokeMethodAsync("LoadCameraVideoTrack", DotNet.createJSObjectReference(track));
   track.addEventListener("ended", async () => {
    try {
     await MeetingRoomService.invokeMethodAsync("OnCloseCameraJS", track.id);
     await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "video", track.id);
    } catch (error) {
     console.warn("Could not report ended camera track:", error);
    }
   }, { once: true });
  }
 } catch (error) {
  console.error("Failed to acquire camera track:", error);
  await MeetingRoomService.invokeMethodAsync("OnDeviceError", parseMediaError(error), "camera");
 }
}

export async function LoadMic() {
 try {
  const stream = await navigator.mediaDevices.getUserMedia({
   audio: {
    echoCancellation: true,
    noiseSuppression: true,
    autoGainControl: true
   }, video: false
  });
  const tracks = stream.getAudioTracks();
  if (!tracks.length) throw new Error("The microphone did not return an audio track.");

  for (const track of tracks) {
   await MeetingRoomService.invokeMethodAsync("LoadMicAudioTrack", DotNet.createJSObjectReference(track));
   track.addEventListener("ended", async () => {
    try {
     await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "audio", track.id);
    } catch (error) {
     console.warn("Could not report ended microphone track:", error);
    }
   }, { once: true });
  }
  return stream;
 } catch (error) {
  console.error("Failed to acquire microphone track:", error);
  await MeetingRoomService.invokeMethodAsync("OnDeviceError", parseMediaError(error), "microphone");
  return null;
 }
}

export async function OpenScreen() {
 var stream = await navigator.mediaDevices.getDisplayMedia();
 await GetUserStreamResolution(stream);
 return stream;
}

export async function ProduceAudio(stream) {
 if (!SendTransport) throw new Error("SendTransport not created");
 for (const track of stream.getAudioTracks()) {
  await ProduceAudioTrack(track);
 }
}

export async function GetUserStreamResolution(stream) {
 var videoTrack = stream.getVideoTracks()[0];
 if (!videoTrack) {
  return;
 }
 // Get actual video resolution being captured
 const settings = videoTrack.getSettings();
 console.log(settings)
 await MeetingRoomService.invokeMethodAsync("SetUserResolution", settings.width, settings.height);

}

export function HasLiveVideoTrack(stream) {
 return stream instanceof MediaStream &&
  stream.getVideoTracks().some(track => track.readyState === "live");
}

export function RedirectToUrl(url) {
 window.location.assign(url);

}

async function ConfigureVideoTrackForSend(track, isScreen) {
 if (!track || track.kind !== "video" || track.readyState !== "live") return;

 // Bias both webcam and display content toward preserving detail. Browser and
 // network congestion may still reduce quality, but the 1x encoding below no
 // longer advertises a lower simulcast resolution layer to remote consumers.
 try { track.contentHint = "detail"; } catch { }
 if (!isScreen) {
  try {
   await track.applyConstraints({
    width: { ideal: 1280, max: 1920 },
    height: { ideal: 720, max: 1080 },
    frameRate: { ideal: 30, max: 30 }
   });
  } catch (error) {
   // If a device cannot satisfy 720p, keep its existing live track rather than
   // failing to publish audio/video during join.
   console.debug("Camera cannot satisfy the preferred 720p/30 profile; retaining device settings.", error);
  }
 }

 try {
  const settings = track.getSettings();
  if (settings.width > 0 && settings.height > 0) {
   await MeetingRoomService.invokeMethodAsync("SetUserResolution", settings.width, settings.height);
  }
 } catch (error) {
  console.debug("Could not refresh local capture resolution", error);
 }
}

async function PreferStableVideoResolution(producer, isScreen) {
 try {
  const sender = producer?.rtpSender;
  if (!sender?.getParameters || !sender?.setParameters) return;
  const parameters = sender.getParameters();
  if (!parameters.encodings?.length) return;
  // maintain-resolution asks WebRTC to reduce frame rate before shrinking image
  // dimensions when bandwidth is constrained. This is best-effort by design.
  parameters.degradationPreference = "maintain-resolution";
  parameters.encodings[0].maxBitrate = isScreen ? 6_000_000 : 4_000_000;
  parameters.encodings[0].maxFramerate = 30;
  if (parameters.encodings[0].scaleResolutionDownBy !== undefined) {
   parameters.encodings[0].scaleResolutionDownBy = 1;
  }
  await sender.setParameters(parameters);
 } catch (error) {
  console.debug("Could not apply maintain-resolution encoder preference; using producer defaults.", error);
 }
}

export async function ProduceVideo(stream) {
 if (!SendTransport || SendTransport.closed) {
  await MeetingRoomService.invokeMethodAsync("RequestNewSendTransport");
  return;
 }
 console.log(stream, stream.getVideoTracks().length);
 if (stream.getVideoTracks().length < 1) {
  console.log("return null in ProduceVideo");
  return;
 }

 var track = stream.getVideoTracks()[0];
 if (!track || track.readyState !== "live") return;
 console.log(11);
 console.log("closed ?", SendTransport.closed);

 if (SendTransport.closed) { ReCreateSendTransport(); }
 const isScreen = track.id === ScreenVideoTrackId;
 await ConfigureVideoTrackForSend(track, isScreen);
 const producer = await SendTransport.produce({
  track,
  stopTracks: false,
  // A single full-size encoding removes the 360p simulcast rung that the
  // receiver could select even when a 720p camera stream was available.
  encodings: [{ maxBitrate: isScreen ? 6_000_000 : 4_000_000, scaleResolutionDownBy: 1, maxFramerate: 30 }],
  codecOptions: {
   videoGoogleStartBitrate: isScreen ? 4000 : 2500,
   videoGoogleMinBitrate: 1500,
   videoGoogleMaxBitrate: isScreen ? 6000 : 4000
  },
  appData: { mediaTag: "video", isScreen }
 });
 await PreferStableVideoResolution(producer, isScreen);
 console.log(22);
 console.log("producer ,", producer);
 producer.on("close", async () => {
  RemoveVideoProducer(producer);
  await UpdateScreenVideoProducerAvailability();
  if (!suppressProducerCloseNotifications) {
   await MeetingRoomService.invokeMethodAsync("NotifyServerProducerStopped", producer.id, "video");
  }

 });
 if (!Producers.has("video")) {
  Producers.set("video", new Map([[producer.id, producer]]));
 }
 else {
  Producers.get("video").set(producer.id, producer);
 }
 await UpdateScreenVideoProducerAvailability();
 await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", true);
 console.log("returning video producer id");

}

export async function ProduceVideoTrack(track) {
 // A stale .NET IJSObjectReference can still point at a MediaStreamTrack whose
 // capture source has ended. Fail before mediasoup-client throws a less useful
 // InvalidStateError from Transport.produce().
 if (!track || track.readyState !== "live") {
  throw new DOMException("The camera/screen track has ended. Reacquire media before producing.", "InvalidStateError");
 }
 console.log(track);

 console.log(11);
 const existingProducer = FindProducerForTrack("video", track.id);
 if (existingProducer) {
  return;
 }
 if (await CheckAndOpenSendTransport()) {
  return;
 }
 const isScreen = track.id === ScreenVideoTrackId;
 await ConfigureVideoTrackForSend(track, isScreen);
 const producer = await SendTransport.produce({
  track,
  stopTracks: false,
  encodings: [{ maxBitrate: isScreen ? 6_000_000 : 4_000_000, scaleResolutionDownBy: 1, maxFramerate: 30 }],
  codecOptions: {
   videoGoogleStartBitrate: isScreen ? 4000 : 2500,
   videoGoogleMinBitrate: 1500,
   videoGoogleMaxBitrate: isScreen ? 6000 : 4000
  },
  appData: { mediaTag: "video", isScreen }
 });
 await PreferStableVideoResolution(producer, isScreen);
 console.log(22);
 console.log("producer ,", producer);
 producer.on("close", async () => {
  console.log("a producer has been closed");
  RemoveVideoProducer(producer);
  await UpdateScreenVideoProducerAvailability();
  if (!suppressProducerCloseNotifications) {
   await MeetingRoomService.invokeMethodAsync("NotifyServerProducerStopped", producer.id, "video");
  }
 });
 if (!Producers.has("video")) {
  Producers.set("video", new Map([[producer.id, producer]]));
 }
 else {

  Producers.get("video").set(producer.id, producer);
 }
 await UpdateScreenVideoProducerAvailability();
 await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", true);
 console.log("returning video producer id");

}

export async function CheckAndOpenSendTransport()
{
 if (SendTransport && !SendTransport.closed) return false;

 // Wait until the server's replacement transport parameters have been processed.
 // Returning immediately here loses the first mic/camera/share operation and forces
 // the user to click again after reconnect.
 if (!pendingSendTransportPromise) {
  pendingSendTransportPromise = new Promise((resolve, reject) => {
   const timeout = setTimeout(() => {
    if (sendTransportReadyWaiter && sendTransportReadyWaiter.resolve === resolve) {
     sendTransportReadyWaiter = null;
    }
    reject(new Error("Timed out waiting for the replacement send transport."));
   }, 15000);
   sendTransportReadyWaiter = { resolve, reject, timeout };
   MeetingRoomService.invokeMethodAsync("RequestNewSendTransport").catch(error => {
    RejectSendTransportWaiter(error);
   });
  }).finally(() => {
   pendingSendTransportPromise = null;
  });
 }

 await pendingSendTransportPromise;
 if (!SendTransport || SendTransport.closed) {
  throw new Error("The replacement send transport was returned but is not usable.");
 }
 return false;
}
export async function ProduceAudioTrack(track) {
 if (!track || track.readyState !== "live") {
  throw new DOMException("The microphone track has ended. Reacquire media before producing.", "InvalidStateError");
 }
 console.log(track);

 console.log(11);

 if (FindProducerForTrack("audio", track.id)) {
  return;
 }

 // A reconnect can leave the old transport reference closed. Request a fresh
 // transport rather than throwing before the existing recovery path runs.
 if (await CheckAndOpenSendTransport()) {
  return;
 }

 const producer = await SendTransport.produce({
  track,
  stopTracks: false,
  appData: { isScreen: ScreenAudioTrackIds.has(track.id) }
  /*  encodings: [
     { maxBitrate: 100000 },
     { maxBitrate: 300000 },
     { maxBitrate: 900000 }
    ],*/
 });
 console.log(22);
 console.log("producer ,", producer);
 RegisterAudioProducer(producer);
 console.log("returning audio producer id");

}

export function PauseVideoProducer() {
 if (Producers.has("video")) {
  var videoproducer = Producers.get("video");

  for (const [id, producer] of videoproducer.entries()) {
   console.log(" pausing video producers...");
   producer.pause();
  }
 }
}

export function ResumeVideoProducer() {
 if (Producers.has("video")) {
  var videoproducer = Producers.get("video");

  for (const [id, producer] of videoproducer.entries()) {
   console.log(" resuming video producers...");
   producer.resume();
  }
 }
}

export function ResumeAudioProducer() {
 if (Producers.has("audio")) {
  var audioproducer = Producers.get("audio");

  for (const [id, producer] of audioproducer.entries()) {
   console.log(" resuming audio producers...");
   producer.resume();
  }
 }
}

export function PauseAudioProducer() {

 if (Producers.has("audio")) {
  var audioproducer = Producers.get("audio");

  for (const [id, producer] of audioproducer.entries()) {
   console.log(" pausing audio producers...");
   producer.pause();
  }
 }
}

export async function CloseAllProducers() {
 return CloseAllProducersWithNotification(true);
}

export async function CloseAllProducersForReconnect() {
 return CloseAllProducersWithNotification(false);
}

async function CloseAllProducersWithNotification(notifyServer) {
 if (!Producers) return;

 const previousSuppressNotifications = suppressProducerCloseNotifications;
 suppressProducerCloseNotifications = !notifyServer;
 try {
  for (const [kind, producerMap] of Producers.entries()) {
   for (const [id, producer] of producerMap.entries()) {
    try {
     await StopProducerObject(producer);
    } catch (err) {
     console.warn("Error closing producer", id, err);
    }
   }
  }
  Producers.clear();
  await MeetingRoomService.invokeMethodAsync("SetScreenVideoProducerAvailability", false);
 } finally {
  suppressProducerCloseNotifications = previousSuppressNotifications;
 }
 await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
}

export async function CloseProducer(producerId) {
 var producer = null;
 if (Producers.has("video")) {
  if (Producers.get("video").has(producerId)) {
   producer = Producers.get("video").get(producerId);
  }
 }
 if (Producers.has("audio")) {
  if (Producers.get("audio").has(producerId)) {
   producer = Producers.get("audio").get(producerId);
  }
 }
 if (producer) {
  producer.close();
  RemoveVideoProducer(producer);
  RemoveAudioProducer(producer);
 }
 await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
 await UpdateScreenVideoProducerAvailability();
}

export function ToggleAudioProducer(action) {
 if (Producers.has("audio")) {
  for (const producer of Producers.get("audio").values()) {
   if (action) producer.resume();
   else producer.pause();
  }
 }

}

export function ToggleVideoProducer(action) {
 if (Producers.has("video")) {
  for (const producer of Producers.get("video").values()) {
   if (action) producer.resume();
   else producer.pause();
  }
 }
}

function ConsumerChecker(participantid,consumer,track)
{
 let lastBytes = 0;
 let lastFrame = 0;
 let failures = 0;
 let interval = null;
 interval = setInterval(async () => {
const stats = await consumer.getStats(track);

  for (const r of stats.values()) {

   if (r.type !== "inbound-rtp")
    continue;

   if (
    r.bytesReceived === lastBytes &&
    r.framesDecoded === lastFrame
   ) {

    failures++;

   } else {

    failures = 0;
   }

   lastBytes = r.bytesReceived;
   lastFrame = r.framesDecoded;

   if (failures >= 3)
   {

    console.log("No incoming media");
    //await MeetingRoomService.invokeMethodAsync("ReConsumeParticipant", participantid, track.kind);
    
    console.log("requested keyframe");
    clearInterval(interval);
   
   }
  }

 }, 1000);
}

export async function CreateConsumer(participantid, kind, consumerid, producerid, consumerOptions) {
 console.log("creating client consumer");
 if (!RecvTransport)
  throw new Error("RecvTransport not created");
 console.log("creating consumer..");
 const params = JSON.parse(consumerOptions);
 console.log(121, params);
 const consumer = await RecvTransport.consume({
  id: consumerid,
  producerId: producerid,
  kind: kind,
  rtpParameters: params,
  appData: { participantId: participantid }
 });
 console.log("consuming from ", producerid, "for user id ", participantid);
 console.log(122);
 consumer.on("error", () => { });
 consumer.on("producerpause", async () => {
  console.log(" producer paused ", kind);
  await MeetingRoomService.invokeMethodAsync("OnProducerPause", participantid, kind);
 });
 consumer.on("producerresume", async () => {
  await MeetingRoomService.invokeMethodAsync("OnProducerResume", participantid, kind);
 });
 console.log(consumer);
	Consumers.set(consumer.id, consumer);
	console.log(123, consumer.track);
 //ConsumerChecker(participantid, consumer, consumer.track);
 consumer.track.addEventListener("ended", async () => {
  if (kind === "video") RemoveMemberVideoTrack(participantid, consumer.track.id);
  await MeetingRoomService.invokeMethodAsync("OnTrackDisposed", participantid, kind, consumer.track.id);
 });
 await MeetingRoomService.invokeMethodAsync("AddMemberTrack", participantid, kind, consumerid, producerid, consumer.track.id, DotNet.createJSObjectReference(consumer.track));
 // Start RTP only after the browser consumer and the app's track record exist.
 await MeetingRoomService.invokeMethodAsync("ResumeConsumer", consumer.id);
 console.log(124);
 /* return {
    consumerId: consumer.id,
    kind: consumer.kind,
    track: consumer.track
  };*/
}

export function ReloadPage() {
 location.reload();
}

export async function CloseTransports() {
 try {
  if (SendTransport) {
   await SendTransport.close();
   SendTransport = null;

  }
  if (RecvTransport) {
   await RecvTransport.close();
   RecvTransport = null;
  }
 } catch (err) {
  console.warn("Error closing transports", err);
 }
}

export function CloseAllConsumers() {
 if (!Consumers) return;

 for (const [id, consumer] of Consumers.entries()) {
  try {
   if (consumer.track && consumer.track.readyState !== "ended") consumer.track.stop();
   consumer.close();
  } catch (err) {
   console.warn("Error closing consumer", id, err);
  }
 }
 Consumers.clear();
 MemberVideoTracks.clear();
}

export async function LeaveMeetingCleanup() {
 await CloseAllProducers();
 CloseAllConsumers();
 await CloseTransports();
}

export async function ResumeConsumer(consumerId) {
 await MeetingRoomService.invokeMethodAsync("ResumeConsumer", consumerId);
}

export function CloseConsumer(consumerId) {
 const consumer = Consumers.get(consumerId);
 if (!consumer) return;
 const participantid = consumer.appData?.participantId;
 const track = consumer.track;
 try { consumer.close(); } catch (error) { console.warn("Error closing consumer", consumerId, error); }
 Consumers.delete(consumerId);
 if (participantid && track?.kind === "video") RemoveMemberVideoTrack(participantid, track.id);
 if (track && track.readyState !== "ended") track.stop();
}

export function GetSendTransportId() { return SendTransport?.id || null; }

export function GetRecvTransportId() { return RecvTransport?.id || null; }

export function GetDeviceLoaded() { return Device !== null && Device.loaded; }
