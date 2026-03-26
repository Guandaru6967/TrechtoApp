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


// (Optional TURN servers)
const turnServers = [
  { urls: "turn:relay17.expressturn.com:3478?transport=tcp", username: "...", credential: "..." },
  { urls: "turn:relay18.expressturn.com:3478?transport=tcp", username: "...", credential: "..." }
];

// All functions
export function InitializePageReference(pageref) { PageReference = pageref; }
export function RecordingUploadFunction(url) {}
export function StartRecording() {}

export async function StartUserMedia(audio = true, video = true) {
  return await navigator.mediaDevices.getUserMedia({
    video: video === false ? false : { width: 1280, height: 720, frameRate: 30 },
    audio: audio
  });
}
export async function ToggleAudio(camerastream,screenstream) {
 if (camerastream !== null) {
  for (var audioTrack of camerastream.getAudioTracks()) {
   audioTrack.enabled = !audioTrack.enabled;
  }
 }
  if (screenstream !== null) {
   for (var audioTrack of screenstream.getAudioTracks()) {
    audioTrack.enabled = !audioTrack.enabled;
   }
 }
}

export async function ToggleVideo(stream) {
 if (stream !== null) {
  for (var videoTrack of stream.getVideoTracks()) {
   videoTrack.enabled = !videoTrack.enabled;
  }
 }
}

export async function SwapVideoTracks(newTrack)
{
 var videoproducers = Producers.get("video");
 const firstEntry = videoproducers.entries().next().value;

 if (firstEntry) {
  const [producerid, producer] = firstEntry;
  console.log(producerid, producer);
  await producer.replaceTrack({ track: newTrack });
  return true;
 }

}

export async function OpenMediaStream(audioenabled,videoenabled,audioDeviceId = null, videoDeviceId = null) {
 try {
  const constraints = {
   audio: audioenabled?{
    deviceId: audioDeviceId ? { exact: audioDeviceId } : undefined,
    echoCancellation: true,
    noiseSuppression: true,
    autoGainControl: true
   }:false,
   video: videoenabled?{
    deviceId: videoDeviceId ? { exact: videoDeviceId } : undefined,
    width: { ideal: 1920 },   // try Full HD
    height: { ideal: 1080 },
    frameRate: { ideal: 30, max: 60 }
   }:false
  };

  const stream = await navigator.mediaDevices.getUserMedia(constraints);
  WaitingRoomMediaStream = stream;
  const videoElement = document.getElementById("videoElement");

  videoElement.srcObject = stream;  // stream = MediaStream
  videoElement.play();
  return "success"

 } catch (err) {
  return parseMediaError(err)

 }
}

export async function StartScreenShare() {
  return await navigator.mediaDevices.getDisplayMedia({
    video: { width: 1920, height: 720 },
    audio: true
  });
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
  if (track) track.stop();
  await PageReference?.invokeMethodAsync("NotifyServerProducerStopped", producer.id);
}

export function LoadMeetingRoom(meetingRoomInstance) { MeetingRoom = meetingRoomInstance; }
export function LoadMeetingRoomService(serviceInstance) { MeetingRoomService = serviceInstance; }

export async function CreateDevice() {
 console.log(mediasoupClient);
 Device = new mediasoupClient.Device();   // uses the global variable
 console.log("Device : ",Device);
}

export async function LoadDeviceRtpCapabilities(routerRtpCapabilities) {
 console.log("Executing Device load " ,Device);
  if (!Device) throw new Error("Device not created");
 const rtpCapabilities = JSON.parse(routerRtpCapabilities);
 console.log("loading rtp capabilities ", rtpCapabilities);
 await Device.load({ routerRtpCapabilities: rtpCapabilities });
 console.log("loaded router rtp capabilities");
}

export function GetRtpCapabilities() {
  return Device ? JSON.stringify(Device.rtpCapabilities) : null;
}

export async function CreateSendTransport(transportOptions) {
  if (!Device) throw new Error("Device not loaded");
  const params = JSON.parse(transportOptions);
  SendTransport = Device.createSendTransport(params);

  SendTransport.on("connect", async ({ dtlsParameters }, callback, errback) => {
    try {
      await MeetingRoomService.invoke("ForwardDTLSParams", false, JSON.stringify(dtlsParameters));
      callback();
    } catch (err) { errback(err); }
  });

  SendTransport.on("produce", async ({ kind, rtpParameters }, callback, errback) => {
    try {
     const producerId = await MeetingRoomService.invoke("SendClientProducerRtpParams", JSON.stringify(rtpParameters),kind);
      callback({ id: producerId });
    } catch (err) { errback(err); }
  });

  return SendTransport.id;
}

export async function CreateRecvTransport(transportOptions) {
  if (!Device) throw new Error("Device not loaded");
  const params = JSON.parse(transportOptions);
 RecvTransport = Device.createRecvTransport(params);
 console.log("Created recv transport ", RecvTransport, RecvTransport.connectionState," params : ",params);
  RecvTransport.on("connect", async ({ dtlsParameters }, callback, errback) => {
    try {
      await MeetingRoomService.invoke("ForwardDTLSParams", true, JSON.stringify(dtlsParameters));
      callback();
    } catch (err) {
      console.log("error connecting recv transport ... ", err);
      errback(err);
    }
  });
 

  return RecvTransport.id;
}

export async function ProduceAudio(stream) {
 if (!SendTransport) throw new Error("SendTransport not created");
 
 if (stream.getAudioTracks().length < 1)
 {
  return;
 }
 var track = stream.getAudioTracks()[0];
 const producer = await SendTransport.produce({ track});

 if (!Producers.has("audio")) {
  Producers.set("audio", new Map([[producer.id, producer]]));
 }
 else {
  Producers.get("audio").set(producer.id, producer);
 }
  return producer.id;
}
  
export async function ProduceVideo(stream) {
 if (!SendTransport) throw new Error("SendTransport not created");
 if (stream.getVideoTracks().length < 1) {
  return;
 }
 var track = stream.getVideoTracks()[0];
 const producer = await SendTransport.produce({
  track,
  encodings: [
   { maxBitrate: 100000 },
   { maxBitrate: 300000 },
   { maxBitrate: 900000 }
  ],
  appData: { mediaTag: "video" }
 });
 if (!Producers.has("video")) {
  Producers.set("video", new Map([[producer.id, producer]]));
 }
 else
 {
  Producers.get("videos").set(producer.id, producer);
 }
  return producer.id;
}

export function CloseProducer(producerId) {
 var producer = null;
 if (Producers.has("video")) {
  if (Producers.get("video").has(producerId)) {
   producer = Producers.get("videos").get(producerId);
  }
 }
 if (Producers.has("audio")) {
  if (Producers.get("audio").has(producerId)) {
   producer = Producers.get("audio").get(producerId);
  }
 }
 if (producer)
 {
  producer.close();
  Producers.delete(producerId);
 }
}

export async function CreateConsumer(participantid, kind,  consumerid, producerid,consumerOptions) {
  if (!RecvTransport) throw new Error("RecvTransport not created");
  const params = JSON.parse(consumerOptions);
  const consumer = await RecvTransport.consume({
    id: params.id,
    producerId: params.producerId,
    kind: params.kind,
    rtpParameters: params.rtpParameters
  });
 Consumers.set(consumer.id, consumer);
 await MeetingRoomService.invokeMethodAsync("AddMemberTrack", participantid, kind, consumerid, producerid,consumer.track);
 /* return {
    consumerId: consumer.id,
    kind: consumer.kind,
    track: consumer.track
  };*/
}

export function ResumeConsumer(consumerId) {
  return MeetingRoomService.invoke("ResumeConsumer", { consumerId });
}

export function CloseConsumer(consumerId) {
  const consumer = Consumers.get(consumerId);
  if (consumer) { consumer.close(); Consumers.delete(consumerId); }
}

export function GetSendTransportId() { return SendTransport?.id || null; }
export function GetRecvTransportId() { return RecvTransport?.id || null; }
export function GetDeviceLoaded() { return Device !== null && Device.loaded; }