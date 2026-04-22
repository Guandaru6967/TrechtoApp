export async function GetAudioDevices() {
 // Must be called after user grants permission at least once
 try {
  var stream = await navigator.mediaDevices.getUserMedia({ audio: true, video: true });
  for (var track of stream.getVideoTracks())
  {
   track.stop();
  }
  for (var track of stream.getAudioTracks()) {
   track.stop();
  }
 } catch { }
 const devices = await navigator.mediaDevices.enumerateDevices();

 const result = devices
  .filter(d => d.kind === 'audioinput' || d.kind === 'audiooutput')
  .map(d => ({
   name: d.label || "Unknown Device",
   deviceId: d.deviceId,
   isInput: d.kind === 'audioinput'
  }));

 return result;
}
export async function GetVideoDevices() {
 // Must be called after user grants permission at least once
 try {
  var stream = await navigator.mediaDevices.getUserMedia({ audio: true, video: true });
  for (var track of stream.getVideoTracks()) {
   track.stop();
  }
  for (var track of stream.getAudioTracks()) {
   track.stop();
  }
 } catch { }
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
