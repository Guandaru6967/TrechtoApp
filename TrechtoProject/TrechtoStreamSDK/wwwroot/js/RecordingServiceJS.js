// recordingInterop.js

let dotNetHelper = null;
let mediaRecorder = null;
window.peerStreams = new Map(); // peerId -> IJSObjectReference (MediaStream)
let activePresenter = null;

export function replaceAudioTrack(stream, audioTrack) {
 // Remove old audio tracks
 stream.getAudioTracks().forEach(track => {
  stream.removeTrack(track);
 });

 // Add new one
 stream.addTrack(audioTrack);
 return stream;
}

export function replaceVideoTrack(stream, videoTrack) {

 const hasTrack = stream.getTracks().some(track => track.id === videoTrack.id);
 console.log(videoTrack, stream, hasTrack);
 if (hasTrack)
 {
  return;
 }
 stream.getVideoTracks().forEach(track => {
  stream.removeTrack(track);
 });

 // Add new one
 stream.addTrack(videoTrack);
 return stream;
}

export function initialize(helper) {
 dotNetHelper = helper;
}

export function createMediaStream(audiotrack, videotrack) {
 var stream = new MediaStream();
 console.log(videotrack,audiotrack);
 if (videotrack) {
  console.log("adding video track");
  stream.addTrack(videotrack);
 }
 if (audiotrack) {
  console.log("adding audio track");
  stream.addTrack(audiotrack);
 }
 return stream;
}

export function registerPeerStream(peerId, streamRef) {
 window.peerStreams.set(peerId, streamRef);
}

export function getPeerStream(peerId) {
 return window.peerStreams.get(peerId) || null;
}

export function unregisterPeerStream(peerId) {
 window.peerStreams.delete(peerId);
}

export function setActivePresenter(peerId) {
 activePresenter = peerId;

 // In a full implementation, you would call a method on the merger to change layout
 // Here we assume the merger handles it via its own API; this is just a placeholder.
}

export async function startMediaRecorder(mergedStream, timesliceMs) {
 if (!mergedStream) throw new Error("No merged stream");
 mediaRecorder = new MediaRecorder(mergedStream, { mimeType: 'video/webm' });
 mediaRecorder.ondataavailable = async (event) => {
  if (event.data && event.data.size > 0) {
   const buffer = await event.data.arrayBuffer();
   const bytes = new Uint8Array(buffer);
   await dotNetHelper.invokeMethodAsync('OnDataAvailable', bytes);
  }
 };
 mediaRecorder.onerror = async (e) => await dotNetHelper.invokeMethodAsync('OnRecordingErrorJS', e.error.name);
 mediaRecorder.onstop = async () => await dotNetHelper.invokeMethodAsync('OnRecordingStopped');
 mediaRecorder.start(timesliceMs);
}

export function stopMediaRecorder() {
 if (mediaRecorder && mediaRecorder.state !== 'inactive') {
  mediaRecorder.stop();
  mediaRecorder = null;
 }
}

export async function getStoredSession() {
 const data = localStorage.getItem('recordingSession');
 return data ? JSON.parse(data) : null;
}

export function storeSession(session) {
 localStorage.setItem('recordingSession', JSON.stringify(session));
}

export function clearSession() {   // Fixed: added parentheses
 localStorage.removeItem('recordingSession');
}

export function dispose() {
 if (mediaRecorder) stopMediaRecorder();  // Fixed: call stopMediaRecorder directly
 window.peerStreams.clear();
}

export function getMediaRecorderState() {  // Fixed: added parentheses
 return mediaRecorder ? mediaRecorder.state : 'inactive';
}

export function pauseMediaRecorder() {
 if (mediaRecorder && mediaRecorder.state === 'recording') {
  mediaRecorder.pause();
 }
}

export function resumeMediaRecorder() {   // Fixed: added parentheses
 if (mediaRecorder && mediaRecorder.state === 'paused') {
  mediaRecorder.resume();
 }
}

export function playDisconnectVoice() {
 const audio = new Audio('/sounds/disconnected.mp3');
 audio.play().catch(e => console.warn('Audio play failed:', e));
}

export function playConnectedVoice() {
 const audio = new Audio('/sounds/connected.mp3');
 audio.play().catch(e => console.warn('Audio play failed:', e));
}

export function getAllPeerIds() {
 return Array.from(window.peerStreams.keys());
}