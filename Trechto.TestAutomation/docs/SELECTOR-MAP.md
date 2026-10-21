# Trechto UI selector map (based on the supplied Razor files)

These selectors are mapped from the current uploaded component markup, not guessed from the missing join/login or User Page components. If the UI changes, update `src/Trechto.TestController/scenarios.json`.

| Purpose | Selector / evidence | Source-derived note |
|---|---|---|
| Room is active | `button[data-testid="meeting-microphone-toggle"]` | `RoomComponent.razor` control-bar microphone button |
| Microphone toggle | `button[data-testid="meeting-microphone-toggle"]` | Stable selector; `aria-pressed` reports the current enabled state |
| Camera toggle | `button[data-testid="meeting-camera-toggle"]` | Stable selector; `aria-pressed` reports the current enabled state |
| Screen-share toggle | `button[data-testid="meeting-screen-share-toggle"]` | Stable selector; `aria-pressed` reflects an active screen video producer |
| Chat toggle | `button[title="Chat"]` | Opens/closes `ChatComponent` |
| Chat input | `input[placeholder="Enter  message..."]` | The placeholder has two spaces between `Enter` and `message` in the supplied file |
| Send chat | `input[placeholder="Enter  message..."] + button` | Send button is the next sibling of the input within the chat input container |
| Host ends meeting | `text=End Call` | `RoomComponent.razor` calls `LeaveMeeting()` |
| Manual reconnect | `text=Reconnect` | `ConnectionStateComponent.razor` and recording/reconnect modal markup both use this text |
| Waiting room | `text=Waiting for host to join the meeting.` | `LoadingComponent.razor` shows this when `ViewModel.IsHostWaiting` is true |
| Local video | `video[data-testid="local-video"]` | Excludes local preview from remote-stream assertions |
| Remote video | `video[data-testid="remote-video"]` | Video ids are built from participant ids in the room component |
| Remote screen share | `video[data-testid="remote-video"][data-screen-sharing="true"]` | Set from the participant's current screen-sharing state |
| Audio elements | `audio[id^="audio-"]` | Audio ids are built from participant ids in the room component |
| Recording modal | `text=Recording Session` | This is the in-meeting recording session modal, not the post-meeting User Page recording list |
| Post-meeting recordings route | `/recordings/{meetingid}` | `RecordingPage.razor` currently renders mock/static video and chapter content; it does not expose a dynamic recording item or an explicit `Unavailable` result |

The microphone, camera, and screen-share controls expose stable test IDs and `aria-pressed` state. The video elements distinguish local preview from remote participants; remote screen-sharing elements additionally carry `data-screen-sharing="true"`. The scenario selectors use these attributes so local preview cannot falsely satisfy a remote-rendering assertion.

## Recording testability gap

The automation opens `/recordings/{meetingId}` for each student after the scenario ends and waits up to ten minutes for a result. The current `RecordingPage.razor` route has no dynamic result/status element, so it cannot presently distinguish Available from Unavailable. When the app exposes real recording cards, mark them with `data-testid="recording-item"` (or configure `recordingStatusSelector` in the controller) and mark failures with `data-testid="recording-unavailable"` (or configure `recordingUnavailableSelector`). The report will keep the result as UNAVAILABLE and fail the recording check if no result is surfaced before the timeout.

The login/join UI remains application-specific. Supply the correct meeting URL and authenticated browser state for each agent; the harness does not create accounts or bypass sign-in.
