(() => {
  const tokenInput = document.querySelector("#token");
  const notice = document.querySelector("#notice");
  const agentList = document.querySelector("#agents");
  const scenarioList = document.querySelector("#run-rows");
  const reportList = document.querySelector("#runs");
  const launchButton = document.querySelector("#launch");
  const stateLabel = document.querySelector("#launch-state");
  const scenarios = [];
  let agents = [];

  tokenInput.value = sessionStorage.getItem("trechto-admin-token") || "";

  async function api(path, options = {}) {
    const response = await fetch(path, {
      ...options,
      headers: { "Content-Type": "application/json", "X-Admin-Token": tokenInput.value.trim(), ...(options.headers || {}) }
    });
    if (!response.ok) {
      const body = await response.json().catch(() => ({}));
      throw new Error(body.detail || body.error || `Request failed (${response.status})`);
    }
    return response.status === 204 ? null : response.json();
  }

  function showNotice(message, isError = false) {
    notice.textContent = message;
    notice.className = `notice ${isError ? "error" : "success"}`;
  }

  async function connect() {
    sessionStorage.setItem("trechto-admin-token", tokenInput.value.trim());
    await Promise.all([loadAgents(), loadScenarios(), loadRuns()]);
    launchButton.disabled = scenarios.length === 0 || agents.length === 0;
    showNotice("Connected. Agent and scenario lists are current.");
  }

  async function loadAgents() {
    agents = await api("/api/agents");
    agentList.className = "agents";
    agentList.replaceChildren();
    if (agents.length === 0) {
      agentList.className = "empty";
      agentList.textContent = "No agents registered yet. Start the agent on each test device.";
    }
    agents.forEach(agent => {
      const card = document.createElement("div");
      card.className = `agent ${agent.connected ? "" : "offline"}`;
      const name = document.createElement("strong");
      name.textContent = `${agent.displayName} (${agent.deviceId})`;
      const details = document.createElement("div");
      details.textContent = `${agent.hostName} · ${agent.operatingSystem || "OS unknown"} · ${agent.instanceMode} · user ID ${agent.participantId || "not set"} · default meeting ${agent.defaultMeetingId || "not set"}`;
      const status = document.createElement("div");
      status.className = "status";
      status.textContent = agent.connected ? "Connected" : "Offline";
      card.append(name, details, status);
      agentList.append(card);
    });
    document.querySelectorAll(".run-card").forEach(renderAssignments);
  }

  async function loadScenarios() {
    const rows = await api("/api/scenarios");
    scenarios.splice(0, scenarios.length, ...rows);
    document.querySelectorAll(".run-card").forEach(fillScenarioOptions);
  }

  async function loadRuns() {
    const runs = await api("/api/runs");
    reportList.replaceChildren();
    if (runs.length === 0) {
      reportList.className = "empty";
      reportList.textContent = "No scenario runs yet.";
      return;
    }
    reportList.className = "runs";
    const table = document.createElement("table");
    const head = document.createElement("thead");
    head.innerHTML = "<tr><th>Scenario / run</th><th>Meeting ID</th><th>Status</th><th>Started (UTC)</th><th>Reports</th></tr>";
    table.append(head);
    const body = document.createElement("tbody");
    runs.forEach(run => {
      const row = document.createElement("tr");
      const title = document.createElement("td");
      title.textContent = `${run.scenarioName || run.scenarioId} · ${run.runId}`;
      const meeting = document.createElement("td");
      meeting.textContent = run.meetingId || "";
      const status = document.createElement("td");
      status.className = `status-badge status-${String(run.status).toLowerCase()}`;
      status.textContent = run.status;
      const started = document.createElement("td");
      started.textContent = run.startedAtUtc ? new Date(run.startedAtUtc).toLocaleString() : "";
      const links = document.createElement("td");
      links.append(
        link(`/api/runs/${encodeURIComponent(run.runId)}/report.txt`, "report.txt"),
        link(`/api/runs/${encodeURIComponent(run.runId)}/html`, "HTML"),
        link(`/api/runs/${encodeURIComponent(run.runId)}/download`, "JSON"),
        previewButton(run.runId)
      );
      row.append(title, meeting, status, started, links);
      body.append(row);
    });
    table.append(body);
    reportList.append(table);
  }

  function link(path, text) {
    const anchor = document.createElement("a");
    anchor.href = path;
    anchor.textContent = text;
    anchor.target = "_blank";
    anchor.rel = "noopener";
    anchor.addEventListener("click", event => {
      event.preventDefault();
      fetch(path, { headers: { "X-Admin-Token": tokenInput.value.trim() } })
        .then(response => {
          if (!response.ok) throw new Error(`Download failed (${response.status})`);
          return response.blob();
        })
        .then(blob => {
          const url = URL.createObjectURL(blob);
          const temporary = document.createElement("a");
          temporary.href = url;
          temporary.download = text === "report.txt" ? "report.txt" : "";
          temporary.click();
          URL.revokeObjectURL(url);
        })
        .catch(error => showNotice(error.message, true));
    });
    return anchor;
  }

  function previewButton(runId) {
    const button = document.createElement("button");
    button.className = "secondary";
    button.textContent = "Details";
    button.addEventListener("click", async () => {
      try {
        const report = await api(`/api/runs/${encodeURIComponent(runId)}`);
        let preview = document.querySelector(`#preview-${CSS.escape(runId)}`);
        if (!preview) {
          preview = document.createElement("pre");
          preview.id = `preview-${runId}`;
          preview.className = "report-preview";
          reportList.append(preview);
        }
        preview.textContent = JSON.stringify(report, null, 2);
      } catch (error) { showNotice(error.message, true); }
    });
    return button;
  }

  function fillScenarioOptions(card) {
    const select = card.querySelector(".scenario");
    const previous = select.value;
    select.replaceChildren();
    scenarios.forEach(scenario => {
      const option = document.createElement("option");
      option.value = scenario.id;
      option.textContent = `${scenario.id} — ${scenario.name}`;
      select.append(option);
    });
    if (scenarios.some(scenario => scenario.id === previous)) select.value = previous;
  }

  function renderAssignments(card) {
    const container = card.querySelector(".assignments");
    container.replaceChildren();
    const connected = agents.filter(agent => agent.connected);
    if (connected.length === 0) {
      container.className = "assignments empty";
      container.textContent = "No connected agents available.";
      return;
    }
    container.className = "assignments";
    let studentNumber = 0;
    connected.forEach(agent => {
      const item = document.createElement("label");
      item.className = "assignment";
      const checkbox = document.createElement("input");
      checkbox.type = "checkbox";
      const defaultRole = String(agent.defaultRole || "").toLowerCase();
      const role = agent.instanceMode === "Host" || defaultRole === "host" || defaultRole === "trainer"
        ? "trainer" : `student-${++studentNumber}`;
      const agentName = document.createElement("span");
      agentName.className = "agent-name";
      agentName.textContent = `${agent.displayName} (${agent.deviceId})`;
      const roleInput = document.createElement("input");
      roleInput.className = "role";
      roleInput.value = role;
      roleInput.title = "Scenario role, e.g. trainer or student-1";
      item.append(checkbox, agentName, roleInput);
      item.dataset.deviceId = agent.deviceId;
      item.dataset.name = agent.displayName;
      item.dataset.participantId = agent.participantId || "";
      item.dataset.meetingId = agent.defaultMeetingId || "";
      item.dataset.meetingUrl = agent.defaultMeetingUrl || "";
      checkbox.addEventListener("change", () => {
        if (!checkbox.checked) return;
        const meetingId = card.querySelector(".meeting-id");
        const meetingUrl = card.querySelector(".meeting-url");
        if (!meetingId.value && item.dataset.meetingId) meetingId.value = item.dataset.meetingId;
        if (!meetingUrl.value && item.dataset.meetingUrl) meetingUrl.value = item.dataset.meetingUrl;
      });
      container.append(item);
    });
  }

  function addRun() {
    const card = document.querySelector("#run-template").content.firstElementChild.cloneNode(true);
    fillScenarioOptions(card);
    renderAssignments(card);
    card.querySelector(".remove").addEventListener("click", () => card.remove());
    scenarioList.append(card);
  }

  async function launchRuns() {
    const cards = [...document.querySelectorAll(".run-card")];
    const selected = cards.map((card, index) => {
      const assignments = [...card.querySelectorAll(".assignment")].filter(item => item.querySelector("input[type=checkbox]").checked);
      return {
        card, index,
        request: {
          scenarioId: card.querySelector(".scenario").value,
          meetingId: card.querySelector(".meeting-id").value.trim(),
          meetingUrl: card.querySelector(".meeting-url").value.trim(),
          recordingUrl: card.querySelector(".recording-url").value.trim(),
          variables: {
            recordingStatusSelector: card.querySelector(".recording-selector").value.trim(),
            recordingUnavailableSelector: card.querySelector(".unavailable-selector").value.trim()
          },
          assignments: assignments.map(item => ({
            deviceId: item.dataset.deviceId,
            participantName: item.dataset.name,
            participantId: item.dataset.participantId,
            role: item.querySelector(".role").value.trim()
          }))
        }
      };
    });
    const invalid = selected.find(item => !item.request.meetingId || !item.request.meetingUrl || !item.request.assignments.length || item.request.assignments.some(a => !a.role));
    if (invalid) {
      showNotice("Each run needs a meeting ID, meeting URL, at least one connected device, and a role per device.", true);
      return;
    }
    launchButton.disabled = true;
    stateLabel.textContent = `Starting ${selected.length} run(s)…`;
    const results = await Promise.allSettled(selected.map(async item => {
      const response = await api("/api/scenarios/run", { method: "POST", body: JSON.stringify(item.request) });
      item.card.querySelector(".run-result").textContent = `Started ${item.request.scenarioId} · run ${response.runId}`;
      return response;
    }));
    const failures = results.filter(result => result.status === "rejected");
    results.forEach((result, index) => {
      if (result.status !== "rejected") return;
      const item = selected[index];
      item.card.querySelector(".run-result").className = "run-result error";
      item.card.querySelector(".run-result").textContent = result.reason.message;
    });
    stateLabel.textContent = `Started ${results.length - failures.length}; failed to start ${failures.length}.`;
    launchButton.disabled = false;
    await loadRuns();
  }

  document.querySelector("#connect").addEventListener("click", () => connect().catch(error => showNotice(error.message, true)));
  document.querySelector("#refresh").addEventListener("click", () => loadAgents().catch(error => showNotice(error.message, true)));
  document.querySelector("#refresh-runs").addEventListener("click", () => loadRuns().catch(error => showNotice(error.message, true)));
  document.querySelector("#add-run").addEventListener("click", addRun);
  launchButton.addEventListener("click", () => launchRuns().catch(error => showNotice(error.message, true)));
  fetch("/api/health").then(response => response.json()).then(() => {
    document.querySelector("#health-dot").classList.add("ok");
    document.querySelector("#health-label").textContent = "Controller online";
  }).catch(() => {
    document.querySelector("#health-dot").classList.add("bad");
    document.querySelector("#health-label").textContent = "Controller unavailable";
  });
  addRun();
  if (tokenInput.value) connect().catch(error => showNotice(error.message, true));
  window.setInterval(() => {
    if (tokenInput.value.trim()) Promise.all([loadAgents(), loadRuns()]).catch(() => {});
  }, 7000);
})();
