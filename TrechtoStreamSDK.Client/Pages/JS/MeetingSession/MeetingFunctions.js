// mediaSfu.js – ES module
import * as mediasoupClient from "mediasoup-client";

let PageReference = null;
let Device = null;
let SendTransport = null;
let RecvTransport = null;
let Producers = new Map();
let Consumers = new Map();
let MeetingRoom = null;
let MeetingRoomService = null;
let sendTransportParams = null;
RequestNotificationPermission();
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

//const codec = mediasoupClient.getSupportedRtpCapabilities().codecs.find(c => c.mimeType.ToLowerCase() === "vide0/vp8");
//console.log(codec, mediasoupClient.getSupportedRtpCapabilities().codecs);
console.log(mediasoupClient);

export function NotifyDisconnected() {
 let notif_permission = Notification.permission;
 if (notif_permission === "default" || notif_permission === "granted") {

  var notif = new Notification("Internet disconected!", {
   body: "You have been disconnected from the internet."
  });

 }
}

export function NotifyReconnected() {
 let notif_permission = Notification.permission;
 if (notif_permission === "default" || notif_permission === "granted") {

  var notif = new Notification("Connected to the Internet !", {
   body: "You have been reconnected from the internet."
  });

 }
}
export const RegisterNetworkEvents = () => {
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

export function RequestNotificationPermission() {
 Notification.requestPermission().then().catch(error => console.error(" error requesting notification permission: ", error));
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
     width: { ideal: 1920 },   // try Full HD
     height: { ideal: 1080 },
     frameRate: { ideal: 30, max: 60 }
    },
   audio: audio
  });
  for (var track of stream.getAudioTracks()) {
   track.onended += async () => {
    await MeetingRoomService.invokeMethodAsync("OnScreenAudioTrackEnded");
   };
  }
  for (var track of stream.getVideoTracks()) {
   track.onended += async () => {
    await MeetingRoomService.invokeMethodAsync("OnScreenVideoTrackEnded");
   };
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
   track.onended += async () => {
    await MeetingRoomService.invokeMethodAsync("OnScreenAudioTrackEnded");
   };
   await MeetingRoomService.invokeMethodAsync("LoadScreenAudioTrack", DotNet.createJSObjectReference(track));
  }
  for (var track of stream.getVideoTracks()) {

   track.onended += async () => {
    await MeetingRoomService.invokeMethodAsync("OnScreenVideoTrackEnded");

    await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "video", track.id);

   };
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

export async function CloseVideoProducers() {
 if (Producers.has("video")) {
  var videoproducers = Producers.get("video");
  for (const [id, producer] of videoproducers.entries()) {
   producer.close();
   videoproducers.delete(id);
  }
 }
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
  await MeetingRoomService.invokeMethodAsync("SetAudioState", true);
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
    width: { ideal: 1920 },   // try Full HD
    height: { ideal: 1080 },
    frameRate: { ideal: 30, max: 60 }
   } : false,
   audio: false
  }
  const videostream = await navigator.mediaDevices.getUserMedia(video_constraints);
  for (var track of videostream.getVideoTracks()) {
   await MeetingRoomService.invokeMethodAsync("LoadCameraVideoTrack", DotNet.createJSObjectReference(track));
   stream.addTrack(track);
   track.onended = async () => {
    await MeetingRoomService.invokeMethodAsync("OnCloseCameraJS");
    await MeetingRoomService.invokeMethodAsync("OnUserTrackDisposed", "video", track.id);
   }
   videostream.removeTrack(track);
  }
  await GetUserStreamResolution(stream);
  await MeetingRoomService.invokeMethodAsync("SetVideoState", true);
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
    width: { ideal: 1920 },   // try Full HD
    height: { ideal: 1080 },
    frameRate: { ideal: 30, max: 60 }
   } : false,
   audio: false
  }
  const videostream = await navigator.mediaDevices.getUserMedia(video_constraints);
  for (var track of videostream.getVideoTracks()) {
   await MeetingRoomService.invokeMethodAsync("LoadCameraVideoTrack", DotNet.createJSObjectReference(track));
   stream.addTrack(track);
   track.onended = async () => {
    await MeetingRoomService.invokeMethodAsync("OnCloseCameraJS");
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

export function AttachUserStream(stream, participantid) {
 var videoelement = document.getElementById(`video-${participantid}`);
 if (videoelement) {
  videoelement.srcObject = stream;
  videoelement.muted = true;
  videoelement.autoplay = true;
 }
}

export function AttachMemberVideoTrack(track, participantid) {
 var videoelement = document.getElementById(`video-${participantid}`);
 //console.log(videoelement);
 if (videoelement) {
  var stream = new MediaStream([track])
  videoelement.onloadedmetadata = async () => {
   console.log('Width:', videoelement.videoWidth);
   console.log('Height:', videoelement.videoHeight);
   await MeetingRoomService.invokeMethodAsync("SetMemberResolution", participantid, videoelement.videoWidth, videoelement.videoHeight);
  };
  videoelement.srcObject = stream;
  videoelement.autoplay = true;

 }
}

export function AttachMemberAudioTrack(track, participantid) {

 var elementname = `audio-${participantid}`;
 var audioelement = document.getElementById(elementname);
 //console.log(audioelement);
 if (!audioelement) {
  audioelement = document.createElement("audio");
  audioelement.id = elementname;
  // important for mobile

  document.body.appendChild(audioelement);
 }

 var stream = new MediaStream([track])
 audioelement.srcObject = stream;
 audioelement.playsInline = true;
 audioelement.muted = false;
 audioelement.autoplay = true;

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
 await MeetingRoomService?.invokeMethodAsync("NotifyServerProducerStopped", producer.id, track.kind);
}
export function CloseConsumerOfProducerId(producerid) {
 const consumer = [...Consumers.values()].find(c => c.producerId === producerid);
 if (consumer) {
  console.log("closing consumer for producer id: ", producerid);
  consumer.close();
  Consumers.delete(producerid);
 }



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
 if (!Device) {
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
async function ReCreateSendTransport() {
 if (sendTransportParams) {
  SendTransport = Device.createSendTransport(sendTransportParams);
  SendTransport.on("connectionstatechange", async (state) => {
   console.log("Send transport state : ", state);
   switch (state) {
    case "disconnected":
     await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
     break;
    case "connecting":
     break;
    case "connected":
     console.log("getting send transport stats");
     var stats = await SendTransport.getStats();
     //console.warn("send transport stats after connection:" ,stats);
     break;
    case "failed":
     SendTransport.close();
     await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
     await MeetingRoomService.invokeMethodAsync("SetSendTransportState", false);
     break;
    case "closed":
     await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
     await MeetingRoomService.invokeMethodAsync("SetSendTransportState", false);
     console.log("send trasnport closed for user");
     break
   }
  });
  SendTransport.on("connect", async ({ dtlsParameters }, callback, errback) => {
   console.log("send transport on connect event invoked");
   try {
    await MeetingRoomService.invokeMethodAsync("ForwardDTLSParams", false, JSON.stringify(dtlsParameters));
    callback();
   } catch (err) {
    console.log("error: ", err);
    errback(err);
   }
  });
  SendTransport.on("produce", async ({ kind, rtpParameters }, callback, errback) => {
   try {
    console.log("SendTransport on 'produce'  event triggered ", kind, rtpParameters);
    const producerId = await MeetingRoomService.invokeMethodAsync("SendClientProducerRtpParams", JSON.stringify(rtpParameters), kind);
    callback({ id: producerId });
   } catch (err) { errback(err); }
  });



  await MeetingRoomService.invokeMethodAsync("SetSenderTransportAvailability", true);
 }
}

export async function CreateSendTransport(transportOptions) {

 if (!Device) throw new Error("Device not loaded");
 const params = JSON.parse(transportOptions);
 params.iceServers = turnServers;
 console.log(params, Device.loaded);
 sendTransportParams = params;
 SendTransport = Device.createSendTransport(params);

 console.log("created send transport")
 SendTransport.on("connectionstatechange", async (state) => {
  console.log("Send transport state : ", state);
  switch (state) {
   case "disconnected":
    await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
    break;
   case "connecting":
    break;
   case "connected":
    break;
   case "failed":
    console.log("failed closing send transport");
    SendTransport.close();
    await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
    break;
   case "closed":
    await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
    break
  }
 });
 SendTransport.on("connect", async ({ dtlsParameters }, callback, errback) => {
  console.log("send transport on connect event invoked");
  try {
   await MeetingRoomService.invokeMethodAsync("ForwardDTLSParams", false, JSON.stringify(dtlsParameters));
   callback();
  } catch (err) {
   console.log("error: ", err);
   errback(err);
  }
 });
 SendTransport.on("produce", async ({ kind, rtpParameters }, callback, errback) => {
  try {
   console.log("SendTransport on 'produce'  event triggered ", kind, rtpParameters);
   const producerId = await MeetingRoomService.invokeMethodAsync("SendClientProducerRtpParams", JSON.stringify(rtpParameters), kind);
   callback({ id: producerId });
  } catch (err) { errback(err); }
 });


 await MeetingRoomService.invokeMethodAsync("SetSenderTransportAvailability", true);

 return SendTransport.id;

}

export async function CreateRecvTransport(transportOptions) {
 if (!Device) throw new Error("Device not loaded");
 console.log("Creating Recv Transport");
 const params = JSON.parse(transportOptions);
/* RecvTransport.on("connectionstatechange", async (state) => {
  var stats = await RecvTransport.getStats();
  console.log("recv transport stats :", stats);
  if (state === "connected") {
   await MeetingRoomService.invokeMethodAsync("SetReceiverTransportAvailability", true);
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
   await MeetingRoomService.invokeMethodAsync("ForwardDTLSParams", true, JSON.stringify(dtlsParameters));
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
 var stream = await navigator.mediaDevices.getUserMedia({ audio: false, video: { width: { ideal: 1920 }, height: { ideal: 1080 }, frameRate: { ideal: 30, max: 60 } } });
 for (var track of stream.getVideoTracks()) {
  await MeetingRoomService.invokeMethodAsync("LoadCameraVideoTrack", DotNet.createJSObjectReference(track));
  track.onended += async () => {
   await MeetingRoomService.invokeMethodAsync("OnCloseCameraJS");
  }
 }
}

export async function LoadMic() {
 try {
  var stream = navigator.mediaDevices.getUserMedia({
   audio: {
    echoCancellation: true,
    noiseSuppression: true,
    autoGainControl: true
   }, video: false
  });
 }
 catch { }
 for (var track of (await stream).getAudioTracks()) {
  console.log(DotNet);
  await MeetingRoomService.invokeMethodAsync("LoadMicAudioTrack", DotNet.createJSObjectReference(track));
 }
 return stream;
}

export async function OpenScreen() {
 var stream = await navigator.mediaDevices.getDisplayMedia();
 await GetUserStreamResolution(stream);
 return stream;
}

export async function ProduceAudio(stream) {
 if (!SendTransport) throw new Error("SendTransport not created");
 console.log("aa", stream.getAudioTracks());
 if (stream.getAudioTracks().length < 1) {
  return;
 }
 var track = stream.getAudioTracks()[0];
 if (SendTransport.closed) {
  ReCreateSendTransport();
 }
 const producer = await SendTransport.produce({ track });
 console.log("producing audio.....");
 if (!Producers.has("audio")) {
  Producers.set("audio", new Map([[producer.id, producer]]));
 }
 else {
  Producers.get("audio").set(producer.id, producer);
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

export function RedirectToUrl(url) {
 window.location.assign(url);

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
 console.log(11);
 var encodings = [
  { rid: "r1", maxBitrate: 500_000, scaleResolutionDownBy: 8, maxFramerate: 60 }, // ~540p
  { rid: "r2", maxBitrate: 1_500_000, scaleResolutionDownBy: 4, maxFramerate: 60 }, // 1080p,
  { rid: "r3", maxBitrate: 6_000_000, scaleResolutionDownBy: 1, maxFramerate: 60 } // 1080p
 ]
 console.log("closed ?", SendTransport.closed)
 if (SendTransport.closed) { ReCreateSendTransport(); }
 const producer = await SendTransport.produce({
  track,
  encodings: [
   //{ rid: "r0", maxBitrate: 150_000, scaleResolutionDownBy: 4 }, // ~270p
   { rid: "r1", maxBitrate: 1_500_000, scaleResolutionDownBy: 10, maxFramerate: 60 }, // ~540p
   { rid: "r2", maxBitrate: 2_500_000, scaleResolutionDownBy: 2, maxFramerate: 60 }, // 1080p,
   { rid: "r3", maxBitrate: 5_000_000, scaleResolutionDownBy: 1, maxFramerate: 60 } // 1080p
  ]
  , codecOptions: {
   videoGoogleStartBitrate: 3000,
   videoGoogleMinBitrate: 1600,
   videoGoogleMaxBitrate: 2500
  }
/*  encodings: [
   { maxBitrate: 100000 },
   { maxBitrate: 300000 },
   { maxBitrate: 900000 }
  ],*/,
  appData: { mediaTag: "video" }
 });
 console.log(22);
 console.log("producer ,", producer);
 producer.on("close", async () => {
  Producers.delete("video")
  await MeetingRoomService.invokeMethodAsync("NotifyServerProducerStopped", producer.id, "video");

 });
 if (!Producers.has("video")) {
  Producers.set("video", new Map([[producer.id, producer]]));
 }
 else {
  Producers.get("video").set(producer.id, producer);
 }
 await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", true);
 console.log("returning video producer id");

}

export async function ProduceVideoTrack(track) {
 // if (!SendTransport) return await MeetingRoomService.invokeMethodAsync("");
 console.log(track);

 console.log(11);
 var encodings = [
  { maxBitrate: 100_000, scaleResolutionDownBy: 4 }, // 180p
  { maxBitrate: 300_000, scaleResolutionDownBy: 2 }, // 360p
  { maxBitrate: 900_000, scaleResolutionDownBy: 1 }  // 720p
  ,
 ]
 if (SendTransport.closed) {
  ReCreateSendTransport();
 }
 const producer = await SendTransport.produce({
  track,
  encodings: [
   //{ rid: "r0", maxBitrate: 150_000, scaleResolutionDownBy: 4 }, // ~270p
   { rid: "r1", maxBitrate: 500_000, scaleResolutionDownBy: 2, maxFramerate: 60 }, // ~540p
   { rid: "r2", maxBitrate: 3_000_000, scaleResolutionDownBy: 1, maxFramerate: 60 } // 1080p
  ],
  codecOptions: {
   videoGoogleStartBitrate: 3000,
   videoGoogleMinBitrate: 1600,
   videoGoogleMaxBitrate: 2500
  }
/*  encodings: [
   { maxBitrate: 100000 },
   { maxBitrate: 300000 },
   { maxBitrate: 900000 }
  ],*/,
  appData: { mediaTag: "video" }
 });
 console.log(22);
 console.log("producer ,", producer);
 producer.on("close", async () => {
  console.log("a producer has been closed");
  Producers.delete("video");
  await MeetingRoomService.invokeMethodAsync("NotifyServerProducerStopped", producer.id, "video");
 });
 if (!Producers.has("video")) {
  Producers.set("video", new Map([[producer.id, producer]]));
 }
 else {

  Producers.get("video").set(producer.id, producer);
 }
 await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", true);
 console.log("returning video producer id");

}

export async function ProduceAudioTrack(track) {
 if (!SendTransport) throw new Error("SendTransport not created");
 console.log(track);

 console.log(11);
 if (track.readyState !== "live") {
  return;
 }
 const producer = await SendTransport.produce({
  track
  /*  encodings: [
     { maxBitrate: 100000 },
     { maxBitrate: 300000 },
     { maxBitrate: 900000 }
    ],*/
 });
 console.log(22);
 console.log("producer ,", producer);
 producer.on("close", () => { Producers.delete("audio") });
 if (!Producers.has("audio")) {
  Producers.set("audio", new Map([[producer.id, producer]]));
 }
 else {

  Producers.get("audio").set(producer.id, producer);
  for (var [id, pr] of Producers.get("audio").entries()) {
   console.log("audio producer :", pr, "track to be swapped:", track);
   pr.replaceTrack(track);

  }
 }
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
 if (!Producers) return;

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
  Producers.delete(producerId);
 }
 await MeetingRoomService.invokeMethodAsync("SetVideoProducerAvailability", false);
}

export function ToggleAudioProducer(action) {
 if (Producers.has("audio")) {
  var audio_producers = Producers.get("audio");
  if (audio_producers.size > 0) {
   var [producerid, producer] = audio_producers.entries().next().value;
   if (action) {
    producer.resume();

   }
   else {
    producer.pause();
   }

  }
 }

}

export function ToggleVideoProducer(action) {
 if (Producers.has("video")) {
  var audio_producers = Producers.get("video");
  if (audio_producers.size > 0) {
   var [producerid, producer] = audio_producers.entries().next().value;
   if (action) {
    producer.resume();

   }
   else {
    producer.pause();
   }

  }
 }
}

export async function CreateConsumer(participantid, kind, consumerid, producerid, consumerOptions) {
 console.log("creating client consumer");
 if (!RecvTransport)
  throw new Error("RecvTransport not created");
 console.log("creating consumer..");
 const params = JSON.parse(consumerOptions);
 console.log(121, params);
 const consumer = await RecvTransport.consume({
  //id: params.id ,
  id: consumerid,
  producerId: producerid,
  kind: kind,
  rtpParameters: params,
  preferredLayers: {
   spatialLayer: 0,
   temporalLayer: 0
  }
 });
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
 /*await consumer.setPreferredLayers({
  spatialLayer: 1, // start medium (safe default)
  temporalLayer: 2
 });*/
 Consumers.set(consumer.id, consumer);
 console.log(123, consumer.track);
 consumer.track.onended = async () => {
  track.onended = async () => {
   await MeetingRoomService.invokeMethodAsync("OnTrackDisposed", participantid, "audio", consumer.track.id);
  }
 };
 await MeetingRoomService.invokeMethodAsync("AddMemberTrack", participantid, kind, consumerid, producerid, DotNet.createJSObjectReference(consumer.track));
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
   consumer.close();
  } catch (err) {
   console.warn("Error closing consumer", id, err);
  }
 }
 Consumers.clear();
}

export async function LeaveMeetingCleanup() {
 await CloseAllProducers();
 CloseAllConsumers();
 await CloseTransports();
}

export async function ResumeConsumer(consumerId) {
 await MeetingRoomService.invokeMethodAsync("ResumeConsumer", { consumerId });
}

export function CloseConsumer(consumerId) {
 const consumer = Consumers.get(consumerId);
 if (consumer) {
  consumer.close();
  Consumers.delete(consumerId);
 }
}

export function GetSendTransportId() { return SendTransport?.id || null; }

export function GetRecvTransportId() { return RecvTransport?.id || null; }

export function GetDeviceLoaded() { return Device !== null && Device.loaded; }

