// mediaSfu.js – ES module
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
  Device = new mediasoupClient.Device();   // uses the global variable
}

export async function LoadDeviceRtpCapabilities(routerRtpCapabilities) {
  if (!Device) throw new Error("Device not created");
  const rtpCapabilities = JSON.parse(routerRtpCapabilities);
  await Device.load({ rtpCapabilities });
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

  SendTransport.on("produce", async ({ kind, rtpParameters, appData }, callback, errback) => {
    try {
      const producerId = await MeetingRoomService.invoke("Produce", {
        transportId: SendTransport.id,
        kind,
        rtpParameters,
        appData
      });
      callback({ id: producerId });
    } catch (err) { errback(err); }
  });

  return SendTransport.id;
}

export async function CreateRecvTransport(transportOptions) {
  if (!Device) throw new Error("Device not loaded");
  const params = JSON.parse(transportOptions);
  RecvTransport = Device.createRecvTransport(params);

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

export async function ProduceAudio(track) {
  if (!SendTransport) throw new Error("SendTransport not created");
  const producer = await SendTransport.produce({ track, appData: { mediaTag: "audio" } });
  Producers.set(producer.id, producer);
  return producer.id;
}

export async function ProduceVideo(track) {
  if (!SendTransport) throw new Error("SendTransport not created");
  const producer = await SendTransport.produce({
    track,
    encodings: [
      { maxBitrate: 100000 },
      { maxBitrate: 300000 },
      { maxBitrate: 900000 }
    ],
    appData: { mediaTag: "video" }
  });
  Producers.set(producer.id, producer);
  return producer.id;
}

export function CloseProducer(producerId) {
  const producer = Producers.get(producerId);
  if (producer) { producer.close(); Producers.delete(producerId); }
}

export async function CreateConsumer(consumerOptions) {
  if (!RecvTransport) throw new Error("RecvTransport not created");
  const params = JSON.parse(consumerOptions);
  const consumer = await RecvTransport.consume({
    id: params.id,
    producerId: params.producerId,
    kind: params.kind,
    rtpParameters: params.rtpParameters
  });
  Consumers.set(consumer.id, consumer);
  return {
    consumerId: consumer.id,
    kind: consumer.kind,
    track: consumer.track
  };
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