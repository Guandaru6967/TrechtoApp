/*
VideoStreamMerger.js
*/
function drawVideoPreserveAspect(ctx, video, x, y, targetWidth, targetHeight) {
 console.log(1);
 if (!video)return;
 if (!video.videoWidth || !video.videoHeight) return;
 console.log(2);
 const videoAspect = video.videoWidth / video.videoHeight;
 const targetAspect = targetWidth / targetHeight;
 console.log(3);
 let drawWidth, drawHeight;
 console.log(4);
 if (videoAspect > targetAspect) {
  // Video is wider → fit width, scale height
  drawWidth = targetWidth;
  drawHeight = targetWidth / videoAspect;
 } else {
  // Video is taller → fit height, scale width
  drawHeight = targetHeight;
  drawWidth = targetHeight * videoAspect;
 }
 console.log(5);
 const offsetX = x + (targetWidth - drawWidth) / 2;
 const offsetY = y + (targetHeight - drawHeight) / 2;
 console.log(6);
 ctx.drawImage(video, offsetX, offsetY, drawWidth, drawHeight);
 console.log(7);
}

export const videoMergerInterop = {
 create: () => {

  const merger = new VideoStreamMerger({ width: 1280, height: 720 });
  merger.start();
  return merger;
 },

 createWithSize: (width, height) => {
  console.log("Creating with size : ", width, "x", height);
  const merger = new VideoStreamMerger({ width: width, height: height });
  merger.start();
  return merger;
 },

 createWithOptions: (options) => {

  const merger = new VideoStreamMerger(options);
  merger.start();
  return merger;
 },

 addStream: (merger, stream) => {
  console.log(stream);
  console.log(stream.getVideoTracks());
  const videoTrack = stream.getVideoTracks()[0];
  console.log(merger.width, "x", merger.height, " of merger size ");
  for (var track of stream.getVideoTracks()) {
   const { width, height } = track.getSettings();
   console.log(width, "x", height, " of track ", track.id);
  }
  var width = merger.width;
  var height = merger.height;
  console.log(1);
  if (videoTrack !== undefined && videoTrack !== null) {
   console.log(videoTrack);
   var { width, height } = videoTrack.getSettings();
   console.log(11);
  }
  if (width === undefined || height === undefined) {
   console.log("settings merger size to merger size!");
   width = merger.width;
   height = merger.height;
  }

  merger.setOutputSize(width, height);
  console.log(2);
  merger.addStream(stream, { width: width, height: height });
  console.log(merger.width, "x", merger.height, " of merger size set");
  return merger;
  //merger.setOutputSize(merger.width, merger.height)
 },

 addStreamAR: (merger, stream) => {
  console.log("adding stream : with merger size  ", merger.width,"x", merger.height ,merger,stream);
  merger.addStream(
   stream, /*{
	  
    draw: (ctx, video, done) => {
     drawVideoPreserveAspect(ctx, video, 0, 0,1280, 720);
     done();
  }
 }*/)
},

 setOutputSize: (merger, width, height) => { console.log(merger); merger?.setOutputSize(width, height); },

 getWidth: (merger) => { return merger.width },

 getHeight: (merger) => { return merger.height },

 addStreamWithSettings: (merger, stream, settings) => merger.addStream(stream, settings),

 removeStream: (merger, stream) => {
  merger.removeStream(stream);
 // merger.setOutputSize(1280, 720);
 },

 start: (merger) => merger.start(),

 stop: (merger) => merger.stop(),

 getResult: (merger) => merger.result,

 getProperty: (obj, prop) => obj[prop],

 setProperty: (obj, prop, value) => { obj[prop] = value; }
};