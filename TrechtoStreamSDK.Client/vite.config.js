import { defineConfig } from 'vite';

/*export default defineConfig({
 build: {
  outDir: './Pages',
  emptyOutDir: false,
  lib: {
   entry: './Pages/JS/MeetingSession/MeetingFunctions.js',
   formats: ['es']
  },
  rollupOptions:
   {output:
  {
	  entryFileNames:'MeetingSessionComponent.razor.js'
  }
  }
 }
});*/
export default defineConfig({
 build: {
  outDir: '../TrechtoStreamSDK/wwwroot/js',
  emptyOutDir: false,
  lib: {
   entry: './Pages/JS/MeetingSession/RecordingFunction.js',
   formats: ['es']
  },
  rollupOptions:
  {
   output:
   {
    entryFileNames: 'RecordingComponent.js'
   }
  }
 }
});