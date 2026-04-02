let userstream = null;
let screenstream = null;
let participantStreams = new Map();

export function LoadUserStream(stream)
{
   userstream = stream;

}
export function SetUserStream(stream)
{
}

export function SetParticipantTrack(participantid, track) {

 if (track.kind === "video") {

  const stream = new MediaStream();
  stream.addTrack(track);

  var videoElement = document.getElementById($`video-${participantid}`);
  videoElement.srcObject = stream;
  videoElement.play().catch(err => {
   console.error("Playing video  failed for participant :", participantid, err);
  });
 }
 else if (track.kind === "audio")
 {
  const stream = new MediaStream();
  stream.addTrack(track);
  var audioElement = document.getElementById($`audio-${participantid}`);
  audioElement.srcObject = stream;
  audioElement.play().catch(err => {
   console.error("Playing audio failed:", participantid, err);
  });
}
 if (stream.getVideoTracks().length == 0) {
   console.error(participantid, " has no video tracks to set to element");
  }

 
}
export function AddPartcipantTrack(participantid,track)
{
 if (!participantStreams.has(participantid))
 {
  participantStreams.set(participantid,new MediaStream());
 }
 var stream = participantStreams.get(participantStreams);
 stream.addTrack(track);
 
}

export function RemoveParticipantStream(participantid)
{
 if (participantStreams.has(participantid)) {
  participantStreams.delete(participantid);
 }
}

export function LoadScreenStream(stream)
{
 screenstream = stream;
}
export function ToggleVideo()
{
 if (screenstream)
 {
  for (var track in screenstream.getVideoTracks())
  {
   track.enabled = !track.enabled;
  }
 }
 if (userstream)
 {
  for (var track in userstream.getVideoTracks()) {
   track.enabled = !track.enabled;
  }
 }
}
export function ToggleAudio()
{
 if (screenstream) {
  for (var track in screenstream.getVideoTracks()) {
   track.enabled = !track.enabled;
  }
 }
 if (userstream) {
  for (var track in userstream.getVideoTracks())
  {
   track.enabled = !track.enabled;
  }
 }
}

export function SetGridMode() {
 const gridView = document.getElementById('grid-view');
 const spotlightView = document.getElementById('spotlight-view');
 const btnGrid = document.getElementById('btn-grid');
 const btnSpotlight = document.getElementById('btn-spotlight');
 gridView.classList.remove('hidden');
 spotlightView.classList.add('hidden');

 // Update Button Styles
/* btnGrid.classList.add('bg-white', 'shadow-sm', 'text-primary-600');
 btnGrid.classList.remove('text-neutral-500', 'hover:bg-white');

 btnSpotlight.classList.remove('bg-white', 'shadow-sm', 'text-neutral-900');
 btnSpotlight.classList.add('text-neutral-500', 'hover:bg-white');*/
}

export function SetSpotlightMode()
{
 const gridView = document.getElementById('grid-view');
 const spotlightView = document.getElementById('spotlight-view');
 const btnGrid = document.getElementById('btn-grid');
 const btnSpotlight = document.getElementById('btn-spotlight');
 gridView.classList.add('hidden');
 spotlightView.classList.remove('hidden');
 spotlightView.classList.add('flex'); // Ensure flex is applied

 // Update Button Styles
/* btnSpotlight.classList.add('bg-white', 'shadow-sm', 'text-primary-600');
 btnSpotlight.classList.remove('text-neutral-500', 'hover:bg-white');

 btnGrid.classList.remove('bg-white', 'shadow-sm', 'text-primary-600');
 btnGrid.classList.add('text-neutral-500', 'hover:bg-white');*/
}

// Chat Toggle Logic

let isChatOpen = true;

export function toggleChat (){
 const chatPanel = document.getElementById('chat-panel');
 const chatToggleBtn = document.getElementById('chat-toggle-btn');
 isChatOpen = !isChatOpen;
 if (isChatOpen) {
  chatPanel.classList.remove('chat-hidden');
  chatPanel.classList.add('chat-visible');
  chatToggleBtn.classList.add('bg-primary-50', 'text-primary-600');
  chatToggleBtn.classList.remove('text-neutral-500');
 } else {
  chatPanel.classList.remove('chat-visible');
  chatPanel.classList.add('chat-hidden');
  chatToggleBtn.classList.remove('bg-primary-50', 'text-primary-600');
  chatToggleBtn.classList.add('text-neutral-500');
 }
}

// Info Modal Logic

export function ToggleInfoModal()
{
 const infoModal = document.getElementById('info-modal');
 infoModal.classList.toggle('hidden');
}