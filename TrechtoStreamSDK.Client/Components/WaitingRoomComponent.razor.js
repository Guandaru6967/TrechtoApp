export async function GetAudioDevices() {
 // Must be called after user grants permission at least once
 await navigator.mediaDevices.getUserMedia({ audio: true, video: true });

 const devices = await navigator.mediaDevices.enumerateDevices();

 const result = devices
  .filter(d => d.kind === 'audioinput' )
  .map(d => ({
   name: d.label || "Unknown Device",
   deviceId: d.deviceId,
  }));

 return result;
}
export async function GetVideoDevices() {
 // Must be called after user grants permission at least once
 await navigator.mediaDevices.getUserMedia({ audio: true, video: true });

 const devices = await navigator.mediaDevices.enumerateDevices();

 const result = devices
  .filter(d => d.kind === 'videoinput')
  .map(d => ({
   name: d.label || "Unknown Device",
   deviceId: d.deviceId,
  }));

 return result;
}
let WaitingRoomMediaStream = null;

export async function ToggleAudio()
{
 if (WaitingRoomMediaStream !== null)
 {
  for (var audioTrack of WaitingRoomMediaStream.getAudioTracks())
  {
   audioTrack.enabled = !audioTrack.enabled;
  }
  }
}

export async function ToggleVideo()
{
 if (WaitingRoomMediaStream !== null) {
  for (var videoTrack of WaitingRoomMediaStream.getVideoTracks())
  {
   videoTrack.enabled = !videoTrack.enabled;
  }
 }
}

export async function OpenMediaStream(audioDeviceId = null, videoDeviceId = null) {
 try {
  const constraints = {
   audio: {
    deviceId: audioDeviceId ? { exact: audioDeviceId } : undefined,
    echoCancellation: true,
    noiseSuppression: true,
    autoGainControl: true
   },
   video: {
    deviceId: videoDeviceId ? { exact: videoDeviceId } : undefined,
    width: { ideal: 1920 },   // try Full HD
    height: { ideal: 1080 },
    frameRate: { ideal: 30, max: 60 }
   }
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
