# Trechto multi-device meeting test automation

This standalone .NET 10 project tests the Blazor meeting app in `TrechtoStreamSDK/TrechtoStreamSDK.csproj` and `TrechtoStreamSDK.Client/TrechtoStreamSDK.Client.csproj`. One controller coordinates visible Playwright browser agents over SignalR; the controller has a browser-based dashboard and creates a separate HTML, JSON, and `report.txt` report for every meeting run.

## What is included

- **Test agent CLI** for Windows and macOS. At startup, choose Host/Trainer or Member/Student. Hosts enter their Trechto user ID; members get a generated participant ID. The agent has a separate stable device ID so the controller can address the physical device.
- **SignalR controller** with token-protected agent registration and HTTP test/report APIs.
- **Web dashboard** for connected device inventory, scenario selection, meeting ID/URL entry, role assignment, parallel runs, and report download.
- **Eleven editable scenarios** covering 1.1–1.5, 2.1–2.4, single-device locking, and recording verification.
- **Evidence and health reporting** with screenshots, console/request errors, DOM state, video/audio element state, sender outbound RTP, receiver inbound RTP, and step-by-step expected/actual results.
- **Parallel run safety**: the controller can run separate meetings at once, but rejects an agent already reserved by another active run.
- **Timed Wi-Fi fault injection** for Windows and macOS, including a local restoration watchdog, internet/controller reachability checks, and a five-second settle period.

The harness does not create Trechto accounts or bypass authentication. Each device must open a URL/session authenticated as its intended test user. Store any Playwright storage-state files outside source control.

## Requirements and current product coverage

- .NET 10 SDK for building; .NET 10 self-contained agents can run without a separate .NET install.
- Microsoft Edge on each agent by default (`Browser:Channel`); set it to an empty string to use Playwright Chromium instead.
- A camera/microphone on agents used for media tests. Real media is the default; fake devices are disabled.
- Network access from every agent to the controller and Trechto. Use HTTPS for remote/cross-network use.
- Windows Wi-Fi tests require an elevated agent and the correct adapter name.
- macOS Wi-Fi tests require passwordless `sudo -n` authorization for `networksetup`; configure this through your device-management policy, not in this project. Use dedicated test devices only.

The project includes the real `RoomComponent`, chat, connection, and recording route selectors. Join/login selectors are application-specific and must be provided through the meeting URL and authenticated browser session.

**Recording limitation to fix in the app:** `/recordings/{meetingid}` currently renders mock/static video/chapter content and does not expose a dynamic recording item/status or explicit `Unavailable` state. After End Call, the harness navigates each student to that route and waits up to ten minutes. Configure `recordingStatusSelector` / `recordingUnavailableSelector` in a run to match real status controls when the app exposes them. Until then, the report records `UNAVAILABLE` when no recording result appears and the recording check fails rather than claiming success. The app's current recording page should be updated to render actual recording results and an explicit unavailable state.

## Build the solution

From this directory:

```powershell
dotnet --version
dotnet restore .\Trechto.TestAutomation.sln
dotnet build .\Trechto.TestAutomation.sln -c Release
```

The controller API and dashboard are hosted together. Set strong local values for `TestAutomation:AdminToken` and `TestAutomation:AgentToken` using the `TestAutomation__AdminToken` and `TestAutomation__AgentToken` environment variables. Use the same agent token on every agent via `TRECHTO_TEST_AGENT_TOKEN`; do not commit or share real tokens.

Run the controller locally:

```powershell
dotnet run --project .\src\Trechto.TestController
```

Open `http://127.0.0.1:5088`, enter the admin token, then use the dashboard to view agents and launch runs. To accept private-LAN connections:

```powershell
dotnet run --project .\src\Trechto.TestController -- --urls http://0.0.0.0:5088
```

Restrict the firewall to the test network. Plain HTTP is not encrypted; for remote use, host behind a TLS-terminating reverse proxy and configure both agent/controller URLs as `https://...`. The agent connects to `/agentHub` using SignalR on the same HTTPS origin.

## Publish and sign a Windows `.exe`

Publish a self-contained Windows x64 agent (the complete output folder is required):

```powershell
.\src\Trechto.TestAgent\Publish-Agent.ps1 -Runtime win-x64 -Configuration Release
```

The result is under `src\Trechto.TestAgent\publish\win-x64`. macOS builds:

```powershell
.\src\Trechto.TestAgent\Publish-Agent.ps1 -Runtime osx-arm64 -Configuration Release
.\src\Trechto.TestAgent\Publish-Agent.ps1 -Runtime osx-x64 -Configuration Release
```

On a Mac without PowerShell installed, use the .NET CLI directly:

```bash
dotnet publish src/Trechto.TestAgent/Trechto.TestAgent.csproj -c Release -r osx-arm64 --self-contained true -o publish/agent-osx-arm64
# Or for an Intel Mac:
dotnet publish src/Trechto.TestAgent/Trechto.TestAgent.csproj -c Release -r osx-x64 --self-contained true -o publish/agent-osx-x64
```

Run the resulting `Trechto.TestAgent` executable from its publish folder after setting `TRECHTO_TEST_AGENT_TOKEN` and `TRECHTO_TEST_CONTROLLER_URL`, or pass the corresponding command-line options. macOS screen capture and camera/microphone permissions must be granted to the browser.

The dev certificate subject is `CN=Trechto Test Agent Development`. Create it in the current Windows user's code-signing certificate store, export the public `.cer` to `src\Trechto.TestAgent\Properties`, and trust it for that user:

```powershell
.\src\Trechto.TestAgent\Properties\New-DevCertificate.ps1 -TrustForCurrentUser
```

Sign the published agent in one command (also creates/trusts the certificate if needed):

```powershell
.\src\Trechto.TestAgent\Publish-Agent.ps1 -Runtime win-x64 -Configuration Release -Sign
```

Or sign an existing executable:

```powershell
.\src\Trechto.TestAgent\Properties\Sign-AgentExe.ps1 -ExePath .\src\Trechto.TestAgent\publish\win-x64\Trechto.TestAgent.exe -TrustForCurrentUser
```

The private key stays in the local Windows certificate store; only the public development certificate is placed under `Properties`. This is a development identity, not a trusted commercial publisher. Windows SmartScreen may still warn. For MSIX distribution, package the published folder with Windows SDK `MakeAppx.exe` and sign the resulting package with the same certificate via `SignTool.exe`.

## Start agents and choose identity

Start one agent per physical device, using its device ID and controller address:

```powershell
$env:TRECHTO_TEST_AGENT_TOKEN = "<same local agent token configured for the controller>"
.\src\Trechto.TestAgent\publish\win-x64\Trechto.TestAgent.exe --controller https://test-controller.example --device-id trainer-pc --name "Trainer PC"
```

At the prompt select **H** for host or **M** for member. Host mode asks for the trainer's application user ID. Member mode generates a random participant ID. The CLI also asks for a default Meeting ID and meeting URL; those values are shown in the controller and prefill a new run when you select that agent. The test itself starts when the controller dispatches a scenario. You can provide `--role host` or `--role member` to skip the role prompt and `--participant-id <id>`, `--meeting-id <id>`, or `--meeting-url <url>` to set values explicitly. The device ID identifies the agent hardware; the participant ID is included in assignment templates and reports.

Keep each agent running. It opens a visible browser when it receives a test. Check its state in the dashboard. Configure each device's `Browser:AllowWifiInterruption` to `true` only for dedicated fault-injection machines. You can also set `TRECHTO_TEST_ALLOW_WIFI_CYCLE=true`.

For an authenticated test user, provide a Playwright storage-state JSON file outside source control. Set `Browser:StorageStatePath` in that device's `appsettings.json`, pass `--storage-state <path>`, or set `TRECHTO_TEST_STORAGE_STATE_PATH`. Each agent should use a state file for its own host/member test account.

Create one state file per test account by launching the visible sign-in browser:

```powershell
dotnet run --project .\src\Trechto.TestAgent -- --capture-storage-state --storage-state C:\TrechtoTestData\host-state.json --meeting-url https://your-trechto-host/your/meeting/url
```

Sign in as that account in the opened browser and press Enter in the terminal. Repeat with a separate path and the member account. These files contain authentication cookies/tokens; keep them private and outside the repository.

## Configure and launch runs

Each dashboard row represents one independent meeting run. Choose a scenario, enter its existing Meeting ID and real meeting URL, and check connected agents. Give each selected agent the scenario role it should act as (`trainer`, `student-1`, etc.). Add more rows for different meetings/scenarios, then launch them together. Do not select the same device in multiple rows; the server rejects overlapping use.

The API supports the same workflow. Example request file shape:

```json
{
  "scenarioId": "1.1-trainer-first",
  "meetingId": "REAL-MEETING-ID",
  "meetingUrl": "https://your-trechto-host/real/join/path",
  "assignments": [
    { "deviceId": "trainer-pc", "role": "trainer", "participantName": "Trainer" },
    { "deviceId": "student-pc-1", "role": "student-1", "participantName": "Student 1" },
    { "deviceId": "student-pc-2", "role": "student-2", "participantName": "Student 2" },
    { "deviceId": "student-pc-3", "role": "student-3", "participantName": "Student 3" },
    { "deviceId": "student-pc-4", "role": "student-4", "participantName": "Student 4" }
  ],
  "variables": {
    "recordingStatusSelector": "[data-testid='recording-item']",
    "recordingUnavailableSelector": "[data-testid='recording-unavailable']"
  }
}
```

`recordingUrl` may be set when the recording route differs; otherwise it defaults to `https://host/recordings/{meetingId}` using the meeting URL's origin. The optional selector variables let tests detect the app's real recording result UI. The web dashboard submits multiple run requests in parallel. The PowerShell examples in `scripts/` are available for API-driven runs.

## Timing and scenario behavior

- Scenarios 1.1–1.5 and 2.1–2.4 include a meeting period of at least three minutes, host End Call, and a host redirect check.
- Automatic reconnect tests (2.1 trainer and 2.3 student) disable Wi-Fi for **15 seconds**, restore it locally, wait for controller/internet connectivity, then wait **5 additional seconds** before the next assertion.
- Manual reconnect (2.2) disables Wi-Fi for **45 seconds**, restores it locally, waits **5 seconds**, then clicks the application's `Reconnect` control. Scenario 2.4 uses the same 45-second outage and five-second wait before refreshing the browser.
- The recovery action verifies that the outage actually removed internet access; Ethernet, VPN, or another active route causes a clear failure rather than a false reconnect pass.
- Recording verification occurs on each assigned student browser after the scenario ends and waits up to **10 minutes**. An explicit Unavailable result or a missing recording status is preserved in the report.
- Stream health distinguishes sender outbound RTP from receiver inbound RTP. These browser statistics do not prove physical audibility or uniquely identify a screen-share stream unless the app exposes separate selectors.

Scenario details and browser steps are editable in `src/Trechto.TestController/scenarios.json`. A run that has declared limitations is marked `PARTIAL` even if the configured browser checks pass; a failed check or preflight issue is `FAIL`.

## Reports

The controller stores reports under `reports/<runId>/` by default. Each run produces:

- `report.txt` — readable full checklist, Meeting ID, user/device identities, expected/actual results, errors/reproduction clues, recording state, media diagnostics, and limitations.
- `<runId>-report.html` — formatted report with screenshots and diagnostics.
- `<runId>-report.json` — machine-readable report.
- `artifacts/` — step screenshots.

The dashboard downloads the text report directly. API routes `/api/runs`, `/api/runs/{runId}`, `/api/runs/{runId}/html`, `/api/runs/{runId}/download`, and `/api/runs/{runId}/report.txt` require `X-Admin-Token`; `/api/health` is public.

## Useful selectors and extension ideas

See `docs/SELECTOR-MAP.md` for the supplied component selectors. The most valuable product-side improvement is adding stable `data-testid` and accessible state attributes to the room controls, remote camera/screen-share elements, reconnection states, and recording status. That allows the harness to report separate sender/receiver/screen-share health and removes reliance on SVG shape and page text.

Also recommended: run the controller behind HTTPS; provision separate reusable test accounts per agent; isolate Wi-Fi fault-injection devices from production networks; and configure a real app recording-status selector before treating recording results as conclusive.
