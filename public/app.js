"use strict";

const $ = (id) => document.getElementById(id);

const state = {
  meta: null,
  last: null,
  previewTimer: 0,
  previewSeq: 0,
  busy: false,
  designerAa: null,
  live: false,
  liveAA: false,
  liveTitle: "",
};

const els = {
  mode: $("mode"),
  readBtn: $("readBtn"),
  liveStatus: $("liveStatus"),
  liveStatusText: $("liveStatusText"),
  designerMeta: $("designerMeta"),
  speedField: $("speedField"),
  gunCalibreFields: $("gunCalibreFields"),
  gunCountFields: $("gunCountFields"),
  armorGrid: $("armorGrid"),
  aaRows: $("aaRows"),
  addAa: $("addAa"),
  preserveAa: $("preserveAa"),
  preserveAaLabel: $("preserveAaLabel"),
  aaSummary: $("aaSummary"),
  className: $("className"),
  reflectBtn: $("reflectBtn"),
  jsonBtn: $("jsonBtn"),
  messages: $("messages"),
  resolved: $("resolved"),
  jsonPreview: $("jsonPreview"),
  aboutBtn: $("aboutBtn"),
  aboutDialog: $("aboutDialog"),
  aboutVersion: $("aboutVersion"),
  aboutClose: $("aboutClose"),
  updateBtn: $("updateBtn"),
  updateDialog: $("updateDialog"),
  updateTitle: $("updateTitle"),
  updateMessage: $("updateMessage"),
  updateDetail: $("updateDetail"),
  updateNotesBox: $("updateNotesBox"),
  updateNotes: $("updateNotes"),
  updateTechBox: $("updateTechBox"),
  updateTech: $("updateTech"),
  updateActions: $("updateActions"),
};

// ---------- dynamic form fields ----------------------------------------

function makeField(id, label, sub, min, max, step, outId) {
  const wrap = document.createElement("label"); wrap.className = "field";
  const span = document.createElement("span");
  span.textContent = label + " ";
  const small = document.createElement("small"); small.textContent = sub || ""; span.append(small);

  const input = document.createElement("input");
  input.type = "number"; input.id = id; input.step = String(step);
  if (min !== null && min !== undefined) input.min = String(min);
  if (max !== null && max !== undefined) input.max = String(max);
  input.addEventListener("input", () => schedulePreview());

  const out = document.createElement("output"); out.className = "out"; out.id = outId;
  wrap.append(span, input, out);
  return wrap;
}

function buildFields() {
  const m = state.meta;
  els.speedField.replaceChildren();
  els.speedField.append(makeField("speed", "Speed", `kn · ${m.speed.min}–${m.speed.max} · ${m.speed.decimals} decimal max`, m.speed.min, m.speed.max, 0.1, "out-speed"));

  els.gunCalibreFields.replaceChildren();
  for (const def of m.gunCalibres) {
    els.gunCalibreFields.append(makeField("gun-" + def.key, def.label, `in · ${def.min}–${def.max} · ${def.decimals} decimal max`, def.min, def.max, 0.1, "out-gun-" + def.key));
  }

  els.gunCountFields.replaceChildren();
  for (const [key, def] of Object.entries(m.gunCounts)) {
    els.gunCountFields.append(makeField("guncount-" + key, def.label, `whole guns · ${def.min}–${def.max}`, def.min, def.max, 1, "out-guncount-" + key));
  }

  els.armorGrid.replaceChildren();
  for (const slot of m.armourSlots) {
    els.armorGrid.append(makeField("armor-" + slot.key, slot.label, `in · 0–${slot.max} · 2 decimals max`, 0, slot.max, 0.01, "out-armor-" + slot.key));
  }
}

function defaultValues() {
  const armour = {};
  for (const slot of state.meta.armourSlots) armour[slot.key] = 0;
  return {
    className: "",
    speed: 18,
    armour,
    guns: { main: 12, secondary: 6, tertiary: 4, secondaryCount: 0, tertiaryCount: 0 },
    aa: { light: 0, medium: 0 },
  };
}

function applyValues(v) {
  $("speed").value = v && v.speed !== null && v.speed !== undefined ? String(v.speed) : "";
  for (const slot of state.meta.armourSlots) {
    const val = v && v.armour && v.armour[slot.key] !== null && v.armour[slot.key] !== undefined ? v.armour[slot.key] : "";
    $("armor-" + slot.key).value = String(val);
  }
  for (const def of state.meta.gunCalibres) {
    const val = v && v.guns && v.guns[def.key] !== null && v.guns[def.key] !== undefined ? v.guns[def.key] : "";
    $("gun-" + def.key).value = String(val);
  }
  $("guncount-secondary").value = v && v.guns && v.guns.secondaryCount !== null && v.guns.secondaryCount !== undefined ? String(v.guns.secondaryCount) : "0";
  $("guncount-tertiary").value = v && v.guns && v.guns.tertiaryCount !== null && v.guns.tertiaryCount !== undefined ? String(v.guns.tertiaryCount) : "0";
  els.className.value = v && v.className ? String(v.className) : "";
  state.aa = [];
  state.designerAa = v && v.aa && v.aa.light !== null && v.aa.light !== undefined && v.aa.medium !== null && v.aa.medium !== undefined
    ? { light: Number(v.aa.light), medium: Number(v.aa.medium) } : null;
  updatePreserveUi();
  renderAa();
  clearOutputs();
  schedulePreview(0);
}

function updatePreserveUi() {
  if (state.designerAa) {
    const wasDisabled = els.preserveAa.disabled;
    els.preserveAa.disabled = false;
    if (wasDisabled) els.preserveAa.checked = true;
    els.preserveAaLabel.textContent = `Keep the designer's current AA (LAA ${state.designerAa.light} · MAA ${state.designerAa.medium}) when no calibres are declared`;
  } else {
    els.preserveAa.disabled = true;
    els.preserveAa.checked = false;
    els.preserveAaLabel.textContent = "Keep the designer's current AA when no calibres are declared";
  }
}

// ---------- live designer -------------------------------------------------

function shortTitle(t) {
  return String(t || "").replace(/^Rule the Waves III - Version [^-]+ - /, "") || "Ship designer";
}

function setLiveStatus(kind, text) {
  els.liveStatus.className = "live-status " + kind;
  els.liveStatusText.textContent = text;
}

function renderDesignerMeta(values, title, aaAvailable) {
  els.designerMeta.replaceChildren();
  if (!values) {
    const p = document.createElement("p"); p.className = "tiny-note";
    p.textContent = "RTW3 not detected. Start the game, open Ship design (Guns tab visible), then press Read from designer.";
    els.designerMeta.append(p);
    return;
  }
  const chips = [
    ["Window", shortTitle(title)],
    ["Name in game", values.className ? values.className : "(blank)"],
    ["Speed", `${values.speed} kn`],
    ["Calibres", `${values.guns.main}" / ${values.guns.secondary}" / ${values.guns.tertiary}"`],
    ["Battery counts", `${values.guns.secondaryCount} / ${values.guns.tertiaryCount}`],
    ["AA controls", aaAvailable ? "available" : "not in this game year"],
  ];
  const grid = document.createElement("div"); grid.className = "meta-grid";
  for (const [k, v] of chips) {
    const d = document.createElement("div");
    const s = document.createElement("span"); s.textContent = k;
    const b = document.createElement("strong"); b.textContent = String(v);
    d.append(s, b); grid.append(d);
  }
  els.designerMeta.append(grid);
}

async function readLive(fill) {
  setLiveStatus("checking", "Reading designer…");
  let res;
  try {
    res = await fetch("/api/live/read").then((r) => r.json());
  } catch (err) {
    res = { ok: false, error: "Local server unreachable: " + String(err) };
  }
  if (res && res.ok && res.connected) {
    state.live = true;
    state.liveAA = !!res.aaAvailable;
    state.liveTitle = res.windowTitle || "";
    setLiveStatus("ok", "Connected — " + shortTitle(state.liveTitle));
    if (fill) {
      state.designerAa = res.values && res.values.aa && res.values.aa.light !== null && res.values.aa.light !== undefined
        ? { light: Number(res.values.aa.light), medium: Number(res.values.aa.medium) } : null;
      applyValues(res.values);
    }
    renderDesignerMeta(res.values, res.windowTitle || "", !!res.aaAvailable);
    updatePreserveUi();
    if (state.aa.length === 0) renderAa();
    schedulePreview(0);
    return true;
  }
  state.live = false;
  state.liveAA = false;
  setLiveStatus("offline", (res && res.error) ? res.error : "RTW3 not detected");
  if (fill) applyValues(defaultValues());
  renderDesignerMeta(null, "", false);
  updatePreserveUi();
  schedulePreview(0);
  return false;
}

// ---------- AA battery editor ------------------------------------------

function renderAa() {
  els.aaRows.replaceChildren();
  if (state.aa.length === 0) {
    const p = document.createElement("p"); p.className = "empty";
    p.textContent = "No AA calibres declared. With the checkbox below ticked the designer keeps its current LAA/MAA; otherwise they become 0.";
    els.aaRows.append(p);
    updateAaHints();
    return;
  }
  state.aa.forEach((row, idx) => els.aaRows.append(buildAaRow(row, idx)));
  updateAaHints();
}

function buildAaRow(row, idx) {
  const wrap = document.createElement("div");
  wrap.className = "aa-row";
  wrap.dataset.idx = String(idx);

  const head = document.createElement("div"); head.className = "aa-head";
  const calLabel = document.createElement("label"); calLabel.className = "aa-cal";
  calLabel.append(document.createTextNode("Calibre "));
  const mm = document.createElement("input");
  mm.type = "number"; mm.className = "aa-mm"; mm.min = "12"; mm.max = "40"; mm.step = "1"; mm.value = row.mm;
  mm.setAttribute("aria-label", "AA calibre in millimetres");
  mm.addEventListener("input", () => { row.mm = mm.value; updateAaHints(); schedulePreview(); });
  calLabel.append(mm, document.createTextNode(" mm"));
  const pill = document.createElement("span"); pill.className = "pill";
  const total = document.createElement("span"); total.className = "aa-total";
  const rm = document.createElement("button"); rm.type = "button"; rm.className = "btn tiny danger"; rm.textContent = "remove";
  rm.addEventListener("click", () => { state.aa.splice(idx, 1); renderAa(); schedulePreview(); });
  head.append(calLabel, pill, total, rm);
  wrap.append(head);

  const groupsWrap = document.createElement("div"); groupsWrap.className = "aa-groups";
  row.groups.forEach((g, gi) => {
    const gEl = document.createElement("div"); gEl.className = "aa-group";
    const mounts = document.createElement("input");
    mounts.type = "number"; mounts.className = "aa-mounts"; mounts.min = "0"; mounts.step = "1"; mounts.value = g.mounts;
    mounts.setAttribute("aria-label", "mounts");
    const barrels = document.createElement("input");
    barrels.type = "number"; barrels.className = "aa-barrels"; barrels.min = "1"; barrels.step = "1"; barrels.value = g.barrels;
    barrels.setAttribute("aria-label", "barrels per mount");
    mounts.addEventListener("input", () => { g.mounts = mounts.value; updateAaHints(); schedulePreview(); });
    barrels.addEventListener("input", () => { g.barrels = barrels.value; updateAaHints(); schedulePreview(); });
    const x = document.createElement("span"); x.className = "times"; x.textContent = "×";
    const lab = document.createElement("span"); lab.className = "tiny-note"; lab.textContent = "barrels / mount";
    const rmG = document.createElement("button");
    rmG.type = "button"; rmG.className = "btn tiny"; rmG.textContent = "×"; rmG.title = "remove mount type";
    rmG.addEventListener("click", () => {
      if (row.groups.length <= 1) row.groups = [{ mounts: "", barrels: "1" }]; else row.groups.splice(gi, 1);
      renderAa(); schedulePreview();
    });
    gEl.append(mounts, x, barrels, lab, rmG);
    groupsWrap.append(gEl);
  });
  wrap.append(groupsWrap);

  const addGroup = document.createElement("button");
  addGroup.type = "button"; addGroup.className = "btn tiny"; addGroup.textContent = "+ mount type";
  addGroup.addEventListener("click", () => {
    row.groups.push({ mounts: "", barrels: "1" });
    renderAa(); schedulePreview();
  });
  wrap.append(addGroup);
  return wrap;
}

function updateAaHints() {
  const m = state.meta.aa;
  const rows = els.aaRows.querySelectorAll(".aa-row");
  let light = 0, medium = 0;
  const seen = new Set();
  const dupes = new Set();
  for (const row of state.aa) {
    if (row.mm === "" || row.mm === null || row.mm === undefined) continue;
    const mm = Number(row.mm);
    if (!Number.isInteger(mm) || mm < m.minMm || mm > m.maxMm) continue;
    if (seen.has(mm)) dupes.add(mm); else seen.add(mm);
  }
  rows.forEach((wrap) => {
    const idx = Number(wrap.dataset.idx);
    const row = state.aa[idx];
    if (!row) return;
    const mm = row.mm === "" || row.mm === null || row.mm === undefined ? NaN : Number(row.mm);
    const intOk = Number.isInteger(mm);
    const pill = wrap.querySelector(".pill");
    const totalEl = wrap.querySelector(".aa-total");
    let band = null, pillText = "—", pillClass = "pill neutral";
    if (!intOk) { pillText = "integer mm"; pillClass = "pill bad"; }
    else if (mm < m.minMm) { pillText = "below 12 mm"; pillClass = "pill bad"; }
    else if (mm > m.maxMm) { pillText = "over 40 mm → Sec/Ter"; pillClass = "pill bad"; }
    else if (dupes.has(mm)) { pillText = "duplicate"; pillClass = "pill bad"; }
    else if (mm <= m.lightMaxMm) { band = "light"; pillText = "Light · LAA"; pillClass = "pill light"; }
    else { band = "medium"; pillText = "Medium · MAA"; pillClass = "pill medium"; }
    pill.textContent = pillText; pill.className = pillClass;

    let total = 0, valid = true;
    for (const g of row.groups) {
      const mn = g.mounts === "" || g.mounts === null || g.mounts === undefined ? NaN : Number(g.mounts);
      const br = g.barrels === "" || g.barrels === null || g.barrels === undefined ? NaN : Number(g.barrels);
      if (Number.isInteger(mn) && mn >= 0 && Number.isInteger(br) && br >= m.minBarrelsPerMount && br <= m.maxBarrelsPerMount) total += mn * br;
      else valid = false;
    }
    totalEl.textContent = valid ? `${total} barrels` : "check mounts × barrels";
    totalEl.classList.toggle("bad-text", !valid);
    if (band === "light") light += total;
    else if (band === "medium") medium += total;
  });

  const keep = state.aa.length === 0 && els.preserveAa.checked && !!state.designerAa;
  const shownLight = keep ? state.designerAa.light : light;
  const shownMedium = keep ? state.designerAa.medium : medium;
  // Built with textContent only: server-provided values never become markup.
  const totals = document.createElement("div"); totals.className = "aa-totals";
  const lightTag = document.createElement("span"); lightTag.className = "tag light"; lightTag.textContent = `LAA ${shownLight}`;
  const mediumTag = document.createElement("span"); mediumTag.className = "tag medium"; mediumTag.textContent = `MAA ${shownMedium}`;
  totals.append(lightTag, mediumTag);
  if (keep) { const hint = document.createElement("span"); hint.className = "hint"; hint.textContent = "kept from the designer"; totals.append(hint); }
  els.aaSummary.replaceChildren(totals);
  const addSummaryError = (text) => { const d = document.createElement("div"); d.className = "msg error"; d.textContent = text; els.aaSummary.append(d); };
  if (light > m.maxBarrels || medium > m.maxBarrels) addSummaryError(`A band exceeds the ${m.maxBarrels}-barrel spinner limit.`);
  if (dupes.size) addSummaryError(`Duplicate calibre: ${[...dupes].join(", ")} mm — keep one row per calibre.`);
}

// ---------- compile / reflect -------------------------------------------

function numOrNull(v) {
  if (v === null || v === undefined) return null;
  const s = String(v).trim();
  if (s === "") return null;
  const n = Number(s);
  return Number.isFinite(n) ? n : null;
}

function collect() {
  const armour = {};
  for (const slot of state.meta.armourSlots) armour[slot.key] = numOrNull($("armor-" + slot.key).value);
  const guns = {
    main: numOrNull($("gun-main").value),
    secondary: numOrNull($("gun-secondary").value),
    tertiary: numOrNull($("gun-tertiary").value),
    secondaryCount: numOrNull($("guncount-secondary").value),
    tertiaryCount: numOrNull($("guncount-tertiary").value),
  };
  let aaOverride = null;
  if (state.aa.length === 0 && els.preserveAa.checked && state.designerAa) {
    aaOverride = { light: state.designerAa.light, medium: state.designerAa.medium };
  }
  return {
    mode: els.mode.value,
    className: els.className.value.trim(),
    speed: numOrNull($("speed").value),
    armour,
    guns,
    aa: state.aa.map((r) => ({
      mm: numOrNull(r.mm),
      groups: r.groups.map((g) => ({ mounts: numOrNull(g.mounts), barrels: numOrNull(g.barrels) })),
    })),
    aaOverride,
  };
}

function schedulePreview(delay = 350) {
  clearTimeout(state.previewTimer);
  state.previewTimer = setTimeout(previewNow, delay);
}

async function previewNow() {
  clearTimeout(state.previewTimer);
  if (!state.meta) return;
  const seq = ++state.previewSeq;
  let res;
  try {
    res = await fetch("/api/resolve", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify(collect()),
    }).then((r) => r.json());
  } catch (err) {
    if (seq !== state.previewSeq) return;
    showMessages(["Preview request failed: " + String(err)], [], []);
    return;
  }
  if (seq !== state.previewSeq) return;
  state.last = res;
  renderResult(res);
}

async function reflectNow() {
  if (!state.meta || state.busy) return;
  state.busy = true;
  els.reflectBtn.disabled = true;
  const oldText = els.reflectBtn.textContent;
  els.reflectBtn.textContent = "Reflecting…";
  let res;
  try {
    res = await fetch("/api/reflect", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify(collect()),
    }).then((r) => r.json());
  } catch (err) {
    res = { ok: false, errors: ["Reflect request failed: " + String(err)], warnings: [], logs: [], json: null, values: null, aa: null };
  }
  state.busy = false;
  els.reflectBtn.textContent = oldText;
  state.last = res;
  renderResult(res);
  if (res && res.readback) {
    state.live = true;
    state.liveAA = res.aaAvailable !== false;
    if (state.liveAA && res.readback.aa && res.readback.aa.light !== null && res.readback.aa.light !== undefined) {
      state.designerAa = { light: Number(res.readback.aa.light), medium: Number(res.readback.aa.medium) };
    }
    updatePreserveUi();
    renderDesignerMeta(res.readback, state.liveTitle || "Ship design", state.liveAA);
    setLiveStatus("ok", "Connected — " + shortTitle(state.liveTitle || "Ship design"));
    updateAaHints();
  }
}

function clearOutputs() {
  document.querySelectorAll("output.out").forEach((o) => { o.textContent = ""; o.className = "out"; });
}

function outIdFor(key) {
  if (key === "Speed") return "out-speed";
  if (key === "main" || key === "secondary" || key === "tertiary") return "out-gun-" + key;
  if (key === "secondaryCount" || key === "tertiaryCount") return "out-guncount-" + (key === "secondaryCount" ? "secondary" : "tertiary");
  if (state.meta.armourSlots.some((s) => s.key === key)) return "out-armor-" + key;
  return null;
}

function fmtValue(n) { return String(Math.round(n * 100) / 100); }
function fmtDelta(d) { const r = Math.round(d * 100) / 100; return (r > 0 ? "+" : "") + r; }

function showMessages(errors, warnings, notices) {
  els.messages.replaceChildren();
  for (const e of errors || []) {
    const d = document.createElement("div"); d.className = "msg error"; d.textContent = e; els.messages.append(d);
  }
  for (const w of warnings || []) {
    const d = document.createElement("div"); d.className = "msg warn"; d.textContent = w; els.messages.append(d);
  }
  for (const n of notices || []) {
    const d = document.createElement("div"); d.className = "msg ok"; d.textContent = n; els.messages.append(d);
  }
}

function renderResolved(logs) {
  els.resolved.replaceChildren();
  if (!logs || logs.length === 0) return;
  const table = document.createElement("table"); table.className = "resolved-table";
  const head = document.createElement("tr");
  for (const h of ["Field", "Requested", "Stored", "Δ"]) {
    const th = document.createElement("th"); th.textContent = h; head.append(th);
  }
  const thead = document.createElement("thead"); thead.append(head); table.append(thead);
  const tbody = document.createElement("tbody");
  for (const log of logs) {
    const tr = document.createElement("tr");
    if (log.clamped) tr.className = "clamped"; else if (log.delta !== 0) tr.className = "changed";
    const cells = [
      log.label,
      `${fmtValue(log.requested)} ${log.unit}`,
      `${fmtValue(log.realised)} ${log.unit}`,
      log.clamped ? "clamped" : (log.delta === 0 ? "—" : fmtDelta(log.delta)),
    ];
    for (const c of cells) { const td = document.createElement("td"); td.textContent = c; tr.append(td); }
    tbody.append(tr);
  }
  table.append(tbody);
  els.resolved.append(table);
}

function renderVerification(verification) {
  if (!verification || verification.length === 0) return;
  const okCount = verification.filter((v) => v.ok).length;
  const details = document.createElement("details");
  details.className = "verify-box";
  if (okCount < verification.length) details.open = true;
  const summary = document.createElement("summary");
  summary.textContent = `Readback check: ${okCount}/${verification.length} fields match`;
  details.append(summary);
  const table = document.createElement("table"); table.className = "resolved-table verify-table";
  const head = document.createElement("tr");
  for (const h of ["Field", "Expected", "In designer", "✓"]) {
    const th = document.createElement("th"); th.textContent = h; head.append(th);
  }
  const thead = document.createElement("thead"); thead.append(head); table.append(thead);
  const tbody = document.createElement("tbody");
  for (const v of verification) {
    const tr = document.createElement("tr");
    if (!v.ok) tr.className = "mismatch";
    const cells = [v.field, String(v.expected), String(v.actual === null || v.actual === undefined ? "—" : v.actual), v.ok ? "✓" : "✗"];
    for (const c of cells) { const td = document.createElement("td"); td.textContent = c; tr.append(td); }
    tbody.append(tr);
  }
  table.append(tbody);
  details.append(table);
  els.resolved.append(details);
}

function renderResult(res) {
  const errors = res.errors || [];
  const warnings = res.warnings || [];
  const logs = res.logs || [];
  clearOutputs();
  for (const log of logs) {
    const id = outIdFor(log.key);
    if (!id) continue;
    const out = $(id);
    if (!out) continue;
    if (log.clamped) { out.textContent = `→ ${fmtValue(log.realised)} ${log.unit} (clamped)`; out.className = "out warn"; }
    else if (log.delta === 0) { out.textContent = `= ${fmtValue(log.realised)} ${log.unit}`; out.className = "out ok"; }
    else { out.textContent = `→ ${fmtValue(log.realised)} ${log.unit} (${fmtDelta(log.delta)})`; out.className = "out changed"; }
  }
  const notices = [];
  if (res.verification && res.verification.length > 0) {
    const okCount = res.verification.filter((v) => v.ok).length;
    if (okCount === res.verification.length) notices.push(`Reflected into the designer — ${okCount}/${res.verification.length} fields read back identically.`);
  }
  showMessages(errors, warnings, notices);
  renderResolved(logs);
  renderVerification(res.verification);
  els.jsonPreview.textContent = res.json || "(fix the inputs to see the JSON export)";
  const resolvedOk = !!(res.values);
  els.reflectBtn.disabled = state.busy || !resolvedOk;
  els.jsonBtn.disabled = !res.json;
}

function downloadJson() {
  const res = state.last;
  if (!res || !res.json) return;
  const blob = new Blob([res.json], { type: "application/json" });
  const a = document.createElement("a");
  const base = (els.className.value.trim() || "rtw3-design").replace(/[^A-Za-z0-9 _.-]+/g, "_");
  a.href = URL.createObjectURL(blob);
  a.download = base + ".json";
  document.body.append(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(a.href), 1500);
}

// ---------- check for updates ---------------------------------------------
// Flow and messages adapted from DeepSeek Harness (MIT License, Copyright (c) 2026 DeepSeek):
// check the release feed, compare versions, confirm, download, then hand off to the installer.

const updateState = { seq: 0, dismissed: false };

function setUpdateView(view) {
  els.updateTitle.textContent = view.title || "Check for Updates";
  els.updateMessage.textContent = view.message || "";
  els.updateDetail.textContent = view.detail || "";
  els.updateDetail.hidden = !view.detail;
  els.updateNotes.textContent = view.notes || "";
  els.updateNotesBox.hidden = !view.notes;
  els.updateNotesBox.open = false;
  els.updateTech.textContent = view.technical || "";
  els.updateTechBox.hidden = !view.technical;
  els.updateTechBox.open = false;
  els.updateActions.replaceChildren();
  for (const action of view.actions || []) {
    const button = document.createElement("button");
    button.type = "button";
    button.className = "btn" + (action.primary ? " primary" : "");
    button.textContent = action.label;
    button.disabled = !!action.disabled;
    button.addEventListener("click", () => action.onClick());
    els.updateActions.append(button);
  }
}

function showUpdateView(view) {
  updateState.dismissed = false;
  setUpdateView(view);
  if (!els.updateDialog.open) els.updateDialog.showModal();
}

function closeUpdateDialog() {
  updateState.dismissed = true;
  if (els.updateDialog.open) els.updateDialog.close();
}

function showUpdateError(title, res, retry) {
  setUpdateView({
    title,
    message: (res && res.error) || "Could not check for updates. Please try again later.",
    detail: res && res.currentVersion ? `Current version: ${res.currentVersion}` : "",
    technical: res && res.detail ? String(res.detail) : "",
    actions: [
      { label: "Retry update", primary: true, onClick: retry },
      { label: "Close", onClick: closeUpdateDialog },
    ],
  });
}

function showAbout() {
  const version = state.meta && state.meta.version ? state.meta.version : "unknown";
  els.aboutVersion.textContent = "Version " + version;
  if (!els.aboutDialog.open) els.aboutDialog.showModal();
}

async function checkForUpdates() {
  const seq = ++updateState.seq;
  showUpdateView({
    title: "Check for Updates",
    message: "Checking for updates…",
    actions: [{ label: "Later", onClick: closeUpdateDialog }],
  });
  let res;
  try {
    res = await fetch("/api/update/check", { cache: "no-store" }).then((r) => r.json());
  } catch (err) {
    res = { ok: false, error: "Could not check for updates. Check your connection and try again.", detail: String(err) };
  }
  if (seq !== updateState.seq || updateState.dismissed) return;
  if (!res || !res.ok) { showUpdateError("Update Check Failed", res, checkForUpdates); return; }
  if (!res.updateAvailable) {
    setUpdateView({
      title: "Check for Updates",
      message: "You're up to date!",
      detail: `Current version: ${res.currentVersion}`,
      actions: [{ label: "OK", primary: true, onClick: closeUpdateDialog }],
    });
    return;
  }
  setUpdateView({
    title: "Check for Updates",
    message: `New version available: ${res.latestVersion}`,
    detail: `Current version: ${res.currentVersion}. Once the download is complete, you can install the update and restart the app.`,
    notes: res.releaseNotes || "",
    actions: [
      { label: "Download update", primary: true, onClick: () => downloadUpdate() },
      { label: "Later", onClick: closeUpdateDialog },
    ],
  });
}

async function downloadUpdate() {
  const seq = ++updateState.seq;
  setUpdateView({
    title: "Check for Updates",
    message: "Downloading update…",
    detail: "The update is downloading in the background. You can continue using the app.",
  });
  let result = null;
  try {
    const response = await fetch("/api/update/download", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: "{}",
    });
    if (!response.ok || !response.body) throw new Error(`The server answered HTTP ${response.status}.`);
    const reader = response.body.getReader();
    const decoder = new TextDecoder();
    let buffer = "";
    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;
      buffer += decoder.decode(value, { stream: true });
      let newline;
      while ((newline = buffer.indexOf("\n")) >= 0) {
        const line = buffer.slice(0, newline).trim();
        buffer = buffer.slice(newline + 1);
        if (!line) continue;
        const msg = JSON.parse(line);
        if (typeof msg.ok === "boolean") { result = msg; continue; }
        if (seq !== updateState.seq || updateState.dismissed) continue;
        if (msg.phase === "downloading" && msg.total > 0) {
          const percent = Math.min(100, Math.floor((msg.received / msg.total) * 100));
          els.updateMessage.textContent = `Downloading ${percent}%…`;
        } else if (msg.phase === "verifying") {
          els.updateMessage.textContent = "Verifying update files…";
        }
      }
    }
  } catch (err) {
    result = { ok: false, error: "Could not download the update. Check your connection and try again.", detail: String(err) };
  }
  if (seq !== updateState.seq || updateState.dismissed) return;
  if (!result) result = { ok: false, error: "Could not download the update. Please try again.", detail: "The server closed the download stream without a result." };
  if (!result.ok) { showUpdateError("Update Failed", result, downloadUpdate); return; }
  setUpdateView({
    title: "Check for Updates",
    message: `Version ${result.version} is ready to install`,
    detail: "The installer will open. Follow its prompts; close RTW3 Shipyard when the installer asks so the new version can replace it.",
    technical: `Installer: ${result.savedTo}\nSHA-256: ${result.sha256}`,
    actions: [
      { label: "Run installer", primary: true, onClick: () => runInstaller(result) },
      { label: "Later", onClick: closeUpdateDialog },
    ],
  });
}

async function runInstaller(download) {
  const seq = ++updateState.seq;
  setUpdateView({
    title: "Check for Updates",
    message: "Preparing to start the installer…",
    detail: "The installer may ask you to close RTW3 Shipyard.",
  });
  let res;
  try {
    res = await fetch("/api/update/install", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ version: download.version }),
    }).then((r) => r.json());
  } catch (err) {
    res = { ok: false, error: "Could not start the installer.", detail: String(err) };
  }
  if (seq !== updateState.seq || updateState.dismissed) return;
  if (!res || !res.ok) { showUpdateError("Update Failed", res, () => runInstaller(download)); return; }
  setUpdateView({
    title: "Check for Updates",
    message: "The installer has been opened.",
    detail: "Follow the installer's prompts. RTW3 Shipyard may close while the update is applied.",
    actions: [{ label: "OK", primary: true, onClick: closeUpdateDialog }],
  });
}

// ---------- wiring ------------------------------------------------------

function wire() {
  els.readBtn.addEventListener("click", () => readLive(true));
  els.aboutBtn.addEventListener("click", showAbout);
  els.aboutClose.addEventListener("click", () => els.aboutDialog.close());
  els.updateBtn.addEventListener("click", checkForUpdates);
  els.updateDialog.addEventListener("cancel", () => { updateState.dismissed = true; });
  els.mode.addEventListener("change", () => previewNow());
  els.className.addEventListener("input", () => schedulePreview());
  els.preserveAa.addEventListener("change", () => { updateAaHints(); schedulePreview(); });
  els.reflectBtn.addEventListener("click", reflectNow);
  els.jsonBtn.addEventListener("click", downloadJson);
  els.addAa.addEventListener("click", () => {
    state.aa.push({ mm: "", groups: [{ mounts: "", barrels: "1" }] });
    renderAa();
    schedulePreview();
    const inputs = els.aaRows.querySelectorAll(".aa-mm");
    if (inputs.length) inputs[inputs.length - 1].focus();
  });
}

async function init() {
  try {
    state.meta = await fetch("/api/meta").then((r) => r.json());
    if (state.meta.version) els.updateBtn.title = `Current version: ${state.meta.version} — check GitHub for a newer release`;
    buildFields();
    wire();
    applyValues(defaultValues());
    await readLive(true);
  } catch (err) {
    showMessages(["Could not reach the local server: " + String(err)], [], []);
  }
}

init();

