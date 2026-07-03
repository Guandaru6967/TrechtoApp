let notif_permission = Notification.permission;
Notification.requestPermission().then(answer => { answer = notif_permission; }).catch(error => console.log(" error requesting notification permission: ",error));

window.PlayConnectedVoiceNatural = async () => {
 const msg = new SpeechSynthesisUtterance(
  "You have been connected to the internet."
 );

 // Try selecting a natural female voice
 let voices = speechSynthesis.getVoices();
 speechSynthesis.getVoices().forEach(v => console.log(v.name));

 let preferredVoice = voices.find(v =>
  v.name.toLowerCase().includes("aria") ||
  v.name.toLowerCase().includes("priy") ||
  v.name.toLowerCase().includes("zira")
  // v.name.toLowerCase().includes("female") ||
  // v.name.toLowerCase().includes("woman") ||
  // v.name.toLowerCase().includes("google") ||
  // v.name.toLowerCase().includes("samantha") ||   
  // v.name.toLowerCase().includes("english (uk)")   

 );

 if (preferredVoice) {
  msg.voice = preferredVoice;
 }

 msg.rate = 0.97;  // natural speaking speed
 msg.pitch = 1.05; // slightly warm tone
 msg.volume = 1.0;

 speechSynthesis.speak(msg);
}
window.playDisconnectVoiceNatural=()=> {
 const msg = new SpeechSynthesisUtterance(
  "You have been disconnected from the internet."
 );

 // Try selecting a natural female voice
 let voices = speechSynthesis.getVoices();
 speechSynthesis.getVoices().forEach(v => console.log(v.name));

 let preferredVoice = voices.find(v =>
  v.name.toLowerCase().includes("aria") ||
  v.name.toLowerCase().includes("priy") ||
  v.name.toLowerCase().includes("zira")
  // v.name.toLowerCase().includes("female") ||
  // v.name.toLowerCase().includes("woman") ||
  // v.name.toLowerCase().includes("google") ||
  // v.name.toLowerCase().includes("samantha") ||     iOS/Safari
  // v.name.toLowerCase().includes("english (uk)")    Smooth tone
 );

 if (preferredVoice) {
  msg.voice = preferredVoice;
 }

 msg.rate = 0.98;  // natural speaking speed
 msg.pitch = 1.05; // slightly warm tone
 msg.volume = 1.0;

 speechSynthesis.speak(msg);
 console.log("notficiation permission:", notif_permission);
 if (notif_permission === "default" || notif_permission === "granted")
 {
	 
 var notif= new Notification("Internet disconected!", {
   body: "You have been disconnected from the internet."
 });
 
 }
 //alert("You have been disconnected from the internet.");


}

// IMPORTANT: Load voices on first page load
speechSynthesis.onvoiceschanged = () => {
 speechSynthesis.getVoices();
};
console.log("LOADED NETSERVICE");