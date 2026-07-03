const recorders = new Map();
var RecordingDotNetRef = null;

export function createRecorder(id, stream, options, dotNetRef) {
 const recorder = new MediaRecorder(stream, options || {});
 const chunks = [];

 recorder.ondataavailable = async (e) => {
  if (e.data && e.data.size > 0) {
   chunks.push(e.data);

   // 🔥 Send chunk to C#
   if (dotNetRef) {
    const arrayBuffer = await e.data.arrayBuffer();
    const uint8 = new Uint8Array(arrayBuffer);

    // Call C# method
    await dotNetRef.invokeMethodAsync("OnDataAvailableJS", uint8);
   }
  }
 };
 recorder.onstart = async () =>
 {
  await dotNetRef.invokeMethodAsync("OnStartJS");
 };
 recorder.onpause = async () => {
  await dotNetRef.invokeMethodAsync("OnPauseJS");
 };
 recorder.onresume = async () => {
  await dotNetRef.invokeMethodAsync("OnResumeJS");
 };
 recorder.onstop = async () => {
  await dotNetRef.invokeMethodAsync("OnStopJS");
 };
 recorders.set(id, {
  recorder,
  chunks,
  dotNetRef
 });
 console.log("recorders created ", recorders);
}

export function download(filename, byteArray)
{

 // Convert incoming byte[] (from C#) to Uint8Array
 const uint8 = new Uint8Array(byteArray);

 // Create Blob
 const blob = new Blob([uint8], { type: "video/webm" });

 // Create Object URL
 const url = URL.createObjectURL(blob);

 // Create <a> element
 const a = document.createElement("a");
 a.href = url;
 a.download = filename;

 // Trigger download
 document.body.appendChild(a);
 a.click();

 // Cleanup
 document.body.removeChild(a);
 URL.revokeObjectURL(url);
}

export function start(id, timeslice) {
 const rec = recorders.get(id);
 console.log("starting recorder : ", rec);
 if (!rec) return;

 rec.chunks = [];
 timeslice = timeslice || undefined;
 
 rec.recorder.start(timeslice);
 console.log("rec timer: ",timeslice);
 
}

export function stop(id) {

  const r = recorders.get(id);
 if (!r) { return; }
  r.recorder.stop();

}

export function pause(id) {
 const r = recorders.get(id);
 if (!r) return;
 console.log("recorder", r.recorder.state);
 if (r.recorder.state === "recording") {
  console.log("pausing recorder");
  r.recorder.pause();
  console.log("recorder", r.recorder.state);
 }
}

export function resume(id) {
 const r = recorders.get(id);
 if (!r) return;

 if (r.recorder.state === "paused") {
  r.recorder.resume();
 }
}

export function getState(id) {
 const r = recorders.get(id);
 if (!r) return null;

 return r.recorder.state;
}

export function dispose(id) {
 const r = recorders.get(id);

 if (r?.dotNetRef) {
  r.dotNetRef.dispose?.();
 }

 recorders.delete(id);
}
