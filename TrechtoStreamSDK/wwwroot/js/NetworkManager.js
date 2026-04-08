window.networkStatusInterop = (function () {
 let dotNetHelper = null;
 let activePopups = {}; // id -> window reference

 function generateId() {
  return 'popup_' + Date.now() + '_' + Math.random().toString(36).substr(2, 8);
 }

 function handleOnline() {
  if (dotNetHelper) {
   dotNetHelper.invokeMethodAsync('OnOnline');
  }
 }

 function handleOffline() {
  if (dotNetHelper) {
   dotNetHelper.invokeMethodAsync('OnOffline');
  }
 }

 return {
  initialize: function (helper) {
   dotNetHelper = helper;
   window.addEventListener('online', handleOnline);
   window.addEventListener('offline', handleOffline);
  },

  isOnline: function () {
   return navigator.onLine;
  },

  playDisconnectVoice: function () {
   // Replace with your actual sound file or Web Speech API
   const audio = new Audio('/sounds/disconnected.mp3');
   audio.play().catch(e => console.warn('Audio play failed:', e));
  },

  playConnectedVoice: function () {
   const audio = new Audio('/sounds/connected.mp3');
   audio.play().catch(e => console.warn('Audio play failed:', e));
  },

  createPopup: function (htmlContent) {
   const id = generateId();
   const features = 'width=400,height=300,toolbar=no,location=no,directories=no,status=no,menubar=no,scrollbars=yes,resizable=yes';
   const popup = window.open('', id, features);
   if (!popup) {
    console.warn('Popup blocked. Please allow popups for this site.');
    return null;
   }
   popup.document.write(`
                <!DOCTYPE html>
                <html>
                <head><title>No Internet</title></head>
                <body>${htmlContent}</body>
                </html>
            `);
   popup.document.close();
   activePopups[id] = popup;
   return id;
  },

  closePopup: function (id) {
   if (activePopups[id]) {
    activePopups[id].close();
    delete activePopups[id];
   }
  },

  dispose: function () {
   window.removeEventListener('online', handleOnline);
   window.removeEventListener('offline', handleOffline);
   for (let id in activePopups) {
    activePopups[id].close();
   }
   activePopups = {};
   dotNetHelper = null;
  }
 };
})();