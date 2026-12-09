"use strict";

const { armA, armB, routes, causes, findings, paths } = uiCompare;
const singleForm = uiCompare.forms.length === 1;
const classNames = {
  missing: "Missing",
  layout: "Position and size",
  "non-text": "Colour and art",
  input: "Pointer",
  text: "Text",
  "within-1": "Under 1 px",
  "aa-only": "Edge smoothing",
};
const scoreNames = {
  maxDeltaE: "Worst colour change (ΔE)",
  meanDeltaE: "Average colour change (ΔE)",
  area: "Area (px)",
  ssim: "Structure match (SSIM)",
  onePixelShiftSsim: "Match if shifted 1 px (SSIM)",
  inkDeltaE: "Text colour change (ΔE)",
  backgroundDeltaE: "Background change (ΔE)",
  inkBoundsDelta: "Text position off (px)",
  blurSsim: "Letter shape match (SSIM)",
  cells: "Pointer cells that disagree",
  cellsOnlyFirstTakes: `Only ${armA} takes`,
  cellsOnlySecondTakes: `Only ${armB} takes`,
};
const screenViews = [
  ["b", armB],
  ["a", armA],
  ["side", "Side by side"],
  ["swipe", "Swipe"],
  ["flicker", "Flicker"],
  ["heat", "Difference"],
  ["boxes", "Boxes"],
];
const strengthWeight = { strong: 9, visible: 3, faint: 1 };
const strengthRank = { strong: 2, visible: 1, faint: 0 };
const wallPage = 24;
const stripSegments = 80;
const storeKey = `ui-compare:${uiCompare.runId}:accepted`;
const fixingKey = `ui-compare:${uiCompare.forms.join(",")}:fixing`;

const el = (id) => document.getElementById(id);
const main = el("main");
const side = el("side");
const list = el("list");
const search = el("search");
const number = (n) => n.toLocaleString("en-US");
const plural = (n, word) => `${number(n)} ${word}${n === 1 ? "" : "s"}`;
const esc = (text) => String(text).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);
const clamp = (value, low, high) => Math.min(Math.max(value, low), high);
const percent = (value) => `${(value * 100).toFixed(3)}%`;
const lower = (text) => (text.startsWith(armA) || text.startsWith(armB) ? text : text.charAt(0).toLowerCase() + text.slice(1));

const accepted = new Map();
const dirty = new Map();
const original = new Map();
const fixing = new Set();
const justAccepted = new Set();
const keyOf = (route, className, element, aspect, arm) => `${route}\n${className}\n${element}\n${aspect}\n${arm ?? ""}`;
for (const entry of uiCompare.known) {
  const key = keyOf(entry.route, entry.class, entry.element, entry.aspect, entry.arm);
  accepted.set(key, entry);
  original.set(key, entry);
}

causes.forEach((cause, index) => {
  cause.index = index;
  cause.title = `${cause.subject}: ${lower(cause.what)}`;
  cause.findings = [];
  cause.routeSet = new Set();
});
routes.forEach((route, position) => {
  route.position = position;
  route.findings = [];
  route.label = singleForm ? route.route : route.name;
});
findings.forEach((finding, id) => {
  finding.id = id;
  finding.causeRef = causes[finding.cause];
  finding.routeRef = routes[finding.route];
  finding.key = keyOf(finding.routeRef.name, finding.causeRef.class, paths[finding.element], finding.aspect, finding.arm);
  finding.causeRef.findings.push(finding);
  finding.routeRef.findings.push(finding);
});
for (const cause of causes) {
  cause.findings.sort((x, y) => strengthRank[y.strength] - strengthRank[x.strength] || y.magnitude - x.magnitude);
  for (const finding of cause.findings) cause.routeSet.add(finding.routeRef);
  cause.search = `${cause.title} ${cause.findings[0].type} ${[...cause.routeSet].map((route) => route.label).join(" ")}`.toLowerCase();
}

const view = { tab: "causes", className: "", query: "", sortCauses: "count", sortScreens: "impact", hideAccepted: true, noise: false, screenMode: "b", full: false, lastReason: "" };
let causeShown = null;
let routeShown = null;
let causeContext = null;
let entryShown = null;
let flickering = 0;
let stripNote = "";
const boxes = new Map();

function isAccepted(finding) {
  return accepted.get(finding.key)?.fingerprint === finding.fingerprint;
}

function isReopened(finding) {
  const entry = accepted.get(finding.key);
  return entry !== undefined && entry.fingerprint !== finding.fingerprint;
}

function counts(list) {
  let open = 0;
  let reopened = false;
  let impact = 0;
  let strongest = "faint";
  for (const finding of list) {
    if (isAccepted(finding)) continue;
    open++;
    impact += strengthWeight[finding.strength];
    reopened ||= isReopened(finding);
    if (strengthRank[finding.strength] > strengthRank[strongest]) strongest = finding.strength;
  }
  return { open, total: list.length, reopened, impact, strongest };
}

const inScope = (cause) => view.noise || !cause.noise;

function causeRows() {
  const query = view.query;
  const rows = [];
  for (const cause of causes) {
    if (!inScope(cause) || (view.className && cause.class !== view.className)) continue;
    if (query && !cause.search.includes(query)) continue;
    const tally = counts(cause.findings);
    if (view.hideAccepted && tally.open === 0 && cause !== causeShown) continue;
    rows.push({ cause, tally });
  }
  const by = {
    impact: (x, y) => y.tally.impact - x.tally.impact || y.tally.total - x.tally.total,
    count: (x, y) => y.tally.open - x.tally.open || y.tally.impact - x.tally.impact,
    screens: (x, y) => y.cause.routeSet.size - x.cause.routeSet.size || y.tally.open - x.tally.open,
  }[view.sortCauses];
  return rows.sort(by);
}

function screenRows() {
  const query = view.query;
  const rows = [];
  for (const route of routes) {
    if (query && !route.label.toLowerCase().includes(query)) continue;
    const relevant = route.findings.filter((finding) => inScope(finding.causeRef) && (!view.className || finding.causeRef.class === view.className));
    if (relevant.length === 0) continue;
    const tally = counts(relevant);
    if (view.hideAccepted && tally.open === 0 && route !== routeShown) continue;
    rows.push({ route, tally });
  }
  const by = {
    impact: (x, y) => y.tally.impact - x.tally.impact,
    count: (x, y) => y.tally.open - x.tally.open,
    match: (x, y) => x.route.viewSpace - y.route.viewSpace,
    name: (x, y) => x.route.label.localeCompare(y.route.label),
  }[view.sortScreens];
  return rows.sort(by);
}

function causeRow({ cause, tally }, largest) {
  const done = tally.open === 0;
  const count = done || tally.open === tally.total ? number(tally.total) : `${number(tally.open)} of ${number(tally.total)}`;
  const screens = plural(cause.routeSet.size, "screen");
  const word = done ? "Accepted" : fixing.has(cause.id) ? `To fix · ${cap(tally.strongest)}` : cap(tally.strongest);
  const state = tally.reopened ? `<span class="tag-reopened">Reopened</span>` : `<span class="tag-${fixing.has(cause.id) ? "fixing" : tally.strongest}">${word}</span>`;
  return `<a class="row${done ? " done" : ""}${cause === causeShown ? " sel" : ""}" href="#c=${cause.id}" data-cause="${cause.index}">
    <span class="row-title">${esc(cause.title)}</span>
    <span class="row-meta"><span>${count} on ${screens}</span>${state}</span>
    <span class="bar"><i class="s-${tally.strongest}" style="width:${Math.max(1, (tally.total / largest) * 100).toFixed(1)}%"></i></span>
  </a>`;
}

function screenRow({ route, tally }, largest) {
  const done = tally.open === 0;
  const match = route.viewSpace < 0.9 ? ` · boxes match ${(route.viewSpace * 100).toFixed(0)}%` : "";
  const state = tally.reopened ? `<span class="tag-reopened">Reopened</span>` : `<span class="tag-${tally.strongest}">${cap(done ? "accepted" : tally.strongest)}</span>`;
  return `<a class="row${done ? " done" : ""}${route === routeShown && view.tab === "screens" ? " sel" : ""}" href="#s=${route.position}" data-route="${route.position}">
    <span class="row-title">${esc(route.label)}</span>
    <span class="row-meta"><span>${plural(done ? tally.total : tally.open, "difference")}${match}</span>${state}</span>
    <span class="bar"><i class="s-${tally.strongest}" style="width:${Math.max(1, (tally.total / largest) * 100).toFixed(1)}%"></i></span>
  </a>`;
}

const cap = (text) => text.charAt(0).toUpperCase() + text.slice(1);

function renderList() {
  const scroll = list.scrollTop;
  const rows = view.tab === "causes" ? causeRows() : screenRows();
  if (rows.length === 0) {
    list.innerHTML = emptyListHtml();
  } else {
    const largest = Math.max(...rows.map((row) => row.tally.total));
    list.innerHTML = rows.map((row) => (view.tab === "causes" ? causeRow(row, largest) : screenRow(row, largest))).join("");
  }
  list.scrollTop = scroll;
  el("tab-causes").textContent = number(causes.filter(inScope).filter((cause) => counts(cause.findings).open > 0).length);
  el("tab-screens").textContent = number(routes.filter((route) => route.findings.some((f) => inScope(f.causeRef) && !isAccepted(f))).length);
  return rows;
}

function emptyListHtml() {
  if (view.query) return `<div class="list-empty">Nothing matches “${esc(view.query)}”.<br><button type="button" data-clear-search>Clear search</button></div>`;
  if (view.hideAccepted) return `<div class="list-empty">Everything here is accepted.<br><button type="button" data-show-accepted>Show accepted</button></div>`;
  return `<div class="list-empty">No differences in this class.</div>`;
}

function renderChips() {
  const tally = new Map();
  for (const cause of causes) {
    if (!inScope(cause)) continue;
    tally.set(cause.class, (tally.get(cause.class) ?? 0) + counts(cause.findings).open);
  }
  const chip = (key, label, count) => `<button type="button" data-class="${key}" aria-pressed="${view.className === key}">${label} <small>${number(count)}</small></button>`;
  const all = [...tally.values()].reduce((sum, count) => sum + count, 0);
  el("classes").innerHTML = chip("", "All", all) + Object.keys(classNames).filter((key) => tally.has(key)).map((key) => chip(key, classNames[key], tally.get(key))).join("");
}

function renderSort() {
  const options = view.tab === "causes"
    ? [["count", "Clears most"], ["impact", "Worst first"], ["screens", "Most screens"]]
    : [["impact", "Worst first"], ["count", "Most differences"], ["match", "Lowest box match"], ["name", "By name"]];
  const current = view.tab === "causes" ? view.sortCauses : view.sortScreens;
  el("sort").innerHTML = options.map(([key, label]) => `<option value="${key}"${key === current ? " selected" : ""}>${label}</option>`).join("");
}

function renderTop() {
  const scoped = causes.filter(inScope);
  const everything = scoped.flatMap((cause) => cause.findings);
  const open = everything.filter((finding) => !isAccepted(finding)).length;
  el("open-count").textContent = `${number(open)} open`;
  const toFix = scoped.filter((cause) => fixing.has(cause.id) && counts(cause.findings).open > 0).length;
  el("resolved").textContent = `${number(everything.length - open)} of ${number(everything.length)} accepted${toFix ? ` · ${plural(toFix, "cause")} to fix` : ""}`;

  const sized = [...scoped].sort((x, y) => y.findings.length - x.findings.length);
  const top = sized.slice(0, stripSegments);
  const segment = (cause) => {
    const tally = counts(cause.findings);
    const done = tally.open === 0;
    const drain = done && justAccepted.has(cause) ? " drain" : "";
    return `<a href="#c=${cause.id}" tabindex="-1" class="s-${cause.strength}${done ? " done" : ""}${drain}${cause === causeShown ? " sel" : ""}" style="flex-grow:${cause.findings.length}" data-note="${esc(cause.title)}: ${plural(tally.open, "open difference")} on ${plural(cause.routeSet.size, "screen")}" aria-label="${esc(cause.title)}"></a>`;
  };
  const tail = ["strong", "visible", "faint"].map((strength) => {
    const rest = sized.slice(stripSegments).filter((cause) => cause.strength === strength);
    const count = rest.reduce((sum, cause) => sum + cause.findings.length, 0);
    return count ? `<span class="s-${strength}" style="flex-grow:${count}" data-note="${plural(rest.length, "smaller cause")} rated ${strength}, ${plural(count, "difference")}. Search or sort the list to reach them."></span>` : "";
  });
  el("strip").innerHTML = top.map(segment).join("") + tail.join("");

  const topTwenty = sized.slice(0, 20).reduce((sum, cause) => sum + cause.findings.length, 0);
  const share = everything.length ? Math.round((topTwenty / everything.length) * 100) : 0;
  stripNote = everything.length
    ? `${plural(everything.length, "difference")} come from ${plural(scoped.length, "cause")}. The 20 largest hold ${share}%. Brighter segments show more plainly.`
    : "No differences in view.";
  el("strip-note").textContent = stripNote;

  const noise = causes.filter((cause) => cause.noise);
  el("noise-option").hidden = noise.length === 0;
  el("noise-count").textContent = number(noise.reduce((sum, cause) => sum + counts(cause.findings).open, 0));
  el("noise-option").title = "Differences of under a pixel, or within what a GPU driver alone produces.";
  const unsaved = dirty.size;
  const save = el("save");
  save.disabled = unsaved === 0;
  save.textContent = unsaved ? `Save ${plural(unsaved, "change")}` : "Nothing to save";
  save.classList.toggle("primary", unsaved > 0);
  save.title = `Writes ${uiCompare.knownPath}`;
}

function pixelBox(box, offsetX, offsetY, scale) {
  return box ? { x: box[0] * scale + offsetX, y: box[1] * scale + offsetY, w: box[2] * scale, h: box[3] * scale } : null;
}

function cellBoxes(route, finding) {
  if (!finding.cells || !route.gridW) return [];
  const [unitW, unitH] = [route.viewW / route.gridW, route.viewH / route.gridH];
  const cells = [];
  for (let i = 0; i < finding.cells.length; i += 3) {
    const box = pixelBox([finding.cells[i] * unitW, finding.cells[i + 1] * unitH, unitW, unitH], route.ax, route.ay, route.scale);
    cells.push({ ...box, second: finding.cells[i + 2] === 1 });
  }
  return cells;
}

function boxesOf(route, finding) {
  if (finding.cells) {
    const cells = cellBoxes(route, finding).filter((cell) => cell.x + cell.w > 0 && cell.y + cell.h > 0 && cell.x < route.w && cell.y < route.h);
    const box = cells.length ? cells.reduce((all, cell) => union(all, cell)) : null;
    return { a: box, b: box, cells };
  }
  const a = pixelBox(finding.boxA, route.ax, route.ay, route.scale);
  const b = pixelBox(finding.boxB, route.bx, route.by, route.scale);
  return { a: a ?? b, b: b ?? a, cells: [], absentA: !a, absentB: !b && finding.causeRef.class === "missing" };
}

function union(x, y) {
  const left = Math.min(x.x, y.x);
  const top = Math.min(x.y, y.y);
  return { x: left, y: top, w: Math.max(x.x + x.w, y.x + y.w) - left, h: Math.max(x.y + x.h, y.y + y.h) - top };
}

function cropOf(route, finding) {
  const { a, b } = boxesOf(route, finding);
  const whole = { x: 0, y: 0, w: route.w, h: route.h };
  if (!a) return whole;
  const both = union(a, b);
  const left = clamp(both.x, 0, route.w);
  const right = clamp(both.x + both.w, 0, route.w);
  const top = clamp(both.y, 0, route.h);
  const bottom = clamp(both.y + both.h, 0, route.h);
  if (right - left < 1 || bottom - top < 1) return whole;
  const pad = Math.max(12, 0.12 * Math.max(right - left, bottom - top));
  let w = Math.max(right - left + 2 * pad, 72);
  let h = Math.max(bottom - top + 2 * pad, 54);
  if (w / h < 4 / 3) w = (h * 4) / 3;
  else h = (w * 3) / 4;
  const x = w >= route.w ? (route.w - w) / 2 : clamp((left + right) / 2 - w / 2, 0, route.w - w);
  const y = h >= route.h ? (route.h - h) / 2 : clamp((top + bottom) / 2 - h / 2, 0, route.h - h);
  return { x, y, w, h };
}

const imageOf = (route, kind) => `img/${route.index}.${kind}.png`;
const hasImage = (route, kind) => ({ a: route.hasA, b: route.hasB, heat: route.hasHeat })[kind];

function placed(box, crop) {
  return `left:${percent((box.x - crop.x) / crop.w)};top:${percent((box.y - crop.y) / crop.h)};width:${percent(box.w / crop.w)};height:${percent(box.h / crop.h)}`;
}

function cropImage(route, kind, crop, extra = "") {
  const style = `width:${percent(route.w / crop.w)};left:${percent(-crop.x / crop.w)};top:${percent(-crop.y / crop.h)}`;
  const fine = crop.w < 200 ? " fine" : "";
  return `<img class="${extra}${fine}" src="${imageOf(route, kind)}" style="${style}" alt="" loading="lazy" decoding="async">`;
}

function cropPanel(route, finding, kind) {
  const crop = cropOf(route, finding);
  const { a, b, cells, absentA, absentB } = boxesOf(route, finding);
  if (kind === "heat") {
    if (finding.cells) return `<div class="crop"><div class="none"><span><span class="arm-a">Blue</span>: only ${esc(armA)} takes the pointer. <span class="arm-b">Orange</span>: only ${esc(armB)}.</span></div></div>`;
    return `<div class="crop">${route.hasHeat ? cropImage(route, "heat", crop) : `<div class="none">No pixels to compare</div>`}</div>`;
  }
  if (!hasImage(route, kind)) return `<div class="crop"><div class="none">${esc(kind === "a" ? armA : armB)} did not capture this</div></div>`;

  const mark = (box, arm, absent, when) => (box ? `<i class="mark is-${arm} ${when}${absent ? " absent" : ""}" style="${placed(box, crop)}"></i>` : "");
  const cellMarks = cells.map((cell) => `<i class="cell is-${cell.second ? "b" : "a"}" style="${placed(cell, crop)}"></i>`).join("");
  if (kind === "a") return `<div class="crop">${cropImage(route, "a", crop)}${cellMarks || mark(a, "a", absentA, "")}</div>`;

  const under = route.hasA ? cropImage(route, "a", crop) : "";
  return `<div class="crop">${under}${cropImage(route, "b", crop, "over")}${cellMarks || mark(b, "b", absentB, "if-normal") + mark(a, "a", absentA, "if-flipped")}</div>`;
}

function panelsHtml(route, finding) {
  return `<div class="card-panels">
    <div><span class="panel-label arm-a">${esc(armA)}</span>${cropPanel(route, finding, "a")}</div>
    <div><span class="panel-label arm-b"><span class="when-normal">${esc(armB)}</span><span class="when-flipped arm-a">${esc(armA)}</span></span>${cropPanel(route, finding, "b")}</div>
    <div><span class="panel-label arm-d">${finding.cells ? "Key" : "Where they differ"}</span>${cropPanel(route, finding, "heat")}</div>
  </div>`;
}

function renderWall(cause, limit) {
  const perRoute = new Map();
  for (const finding of cause.findings) {
    if (!perRoute.has(finding.routeRef)) perRoute.set(finding.routeRef, []);
    perRoute.get(finding.routeRef).push(finding);
  }
  let groups = [...perRoute.entries()];
  if (view.query && !cause.title.toLowerCase().includes(view.query)) {
    const matching = groups.filter(([route]) => route.label.toLowerCase().includes(view.query));
    if (matching.length) groups = matching;
  }
  const cards = groups.slice(0, limit).map(([route, here]) => {
    const extra = here.length > 1 ? `<small>${number(here.length)} here</small>` : "";
    const detail = here[0].summary === cause.what ? "" : `<span class="card-what">${esc(here[0].summary)}</span>`;
    return `<a class="card" href="#s=${route.position}&f=${here[0].id}">${panelsHtml(route, here[0])}<span class="card-name"><span>${esc(route.label)}</span>${extra}</span>${detail}</a>`;
  });
  const more = groups.length > limit ? `<button type="button" class="more" data-more="${limit + wallPage}">Show more screens (${number(groups.length - limit)} left)</button>` : "";
  return `<div class="wall">${cards.join("")}</div>${more}`;
}

function showCause(cause, limit = wallPage) {
  stopFlicker();
  causeShown = cause;
  routeShown = null;
  causeContext = cause;
  entryShown = null;
  const tally = counts(cause.findings);
  const screens = cause.routeSet.size;
  main.innerHTML = `
    <h2>${esc(cause.title)}</h2>
    <p class="stage-sub"><b>${plural(cause.findings.length, "difference")}</b> on <b>${plural(screens, "screen")}</b> · ${esc(classNames[cause.class])} · ${cap(cause.strength)}</p>
    ${cause.why ? `<p class="stage-note">${esc(cause.why)}</p>` : ""}
    <p class="stage-note"><span class="space-hint">Hold <kbd>Space</kbd> to flip <span class="arm-b">${esc(armB)}</span> to <span class="arm-a">${esc(armA)}</span>. </span>Open any crop to see the whole screen.${cause.class === "input" ? "" : ` Any red means the pixels differ; it is brightest at a colour change of ΔE ${uiCompare.heatFull} or more.`}</p>
    ${renderWall(cause, limit)}`;
  side.innerHTML = causeSideHtml(cause, tally);
  if (limit === wallPage) main.scrollTop = 0;
}

function range(findingsList) {
  const spans = new Map();
  for (const finding of findingsList) {
    for (const [name, value] of Object.entries(finding.scores)) {
      const span = spans.get(name);
      if (span) {
        span[0] = Math.min(span[0], value);
        span[1] = Math.max(span[1], value);
      } else spans.set(name, [value, value]);
    }
  }
  return spans;
}

const format = (value) => (Number.isInteger(value) ? number(value) : (+value.toFixed(3)).toString());

function measuresHtml(findingsList) {
  const spans = range(findingsList);
  const worst = findingsList[0];
  if (spans.size === 0 && !worst.colourA) return "";
  const swatch = (arm, colour) => `<dt>${esc(arm)} colour</dt><dd><i class="swatch" style="background:${colour}"></i>${colour}</dd>`;
  const colours = worst.colourA ? swatch(armA, worst.colourA) + swatch(armB, worst.colourB) : "";
  const rows = [...spans].map(([name, [low, high]]) => `<dt>${esc(scoreNames[name] ?? name)}</dt><dd>${low === high ? format(low) : `${format(low)} to ${format(high)}`}</dd>`);
  return `<h3>Measured</h3><dl class="measures">${colours}${rows.join("")}</dl>`;
}

const pathToCopy = (finding) => paths[finding.pathB ?? finding.pathA ?? finding.element];

function whereHtml(finding) {
  const path = pathToCopy(finding);
  if (path.startsWith("(")) return "";
  const pathA = finding.pathA === undefined ? "(none)" : paths[finding.pathA];
  const pathB = finding.pathB === undefined ? "(none)" : paths[finding.pathB];
  return `<h3>Where to fix</h3>
    <code>${esc(path.split("/").slice(-5).join(" / "))}</code>
    <p class="where-actions"><button type="button" data-copy>Copy path <kbd>C</kbd></button></p>
    <details><summary>Full paths</summary><code>${esc(armA)}: ${esc(pathA)}</code><code>${esc(armB)}: ${esc(pathB)}</code></details>`;
}

function fixButton(cause) {
  return `<button type="button" data-fix>${fixing.has(cause.id) ? "Unmark" : "Mark to fix"} <kbd>F</kbd></button>`;
}

function acceptHtml(list, scopes, hint, cause) {
  const tally = counts(list);
  if (tally.open === 0) {
    const reason = accepted.get(list[0].key)?.reason ?? "";
    return `<div class="outcome"><strong>Accepted</strong>${esc(reason)}<br><button type="button" data-undo>Undo <kbd>U</kbd></button></div>`;
  }
  const reopened = tally.reopened ? `<div class="outcome reopened"><strong>Reopened</strong>Accepted as “${esc(accepted.get(list.find(isReopened).key).reason)}”, but the measure has changed.</div>` : "";
  const buttons = scopes.map(([scope, label, primary]) => `<button type="submit" name="scope" value="${scope}"${primary ? ` class="primary"` : ""}>${esc(label)}${primary ? " <kbd>A</kbd>" : ""}</button>`).join("");
  return `${reopened}<form class="accept" novalidate>
    <label for="reason">Why is this difference fine?</label>
    <input id="reason" type="text" list="reasons" autocomplete="off" value="${esc(view.lastReason)}" aria-describedby="reason-error">
    <p id="reason-error" class="reason-error" hidden>Say why first, so a later reader can trust this acceptance.</p>
    <div class="accept-buttons">${buttons}${fixButton(cause)}</div>
  </form><p class="hint">${hint}</p>`;
}

function causeSideHtml(cause, tally) {
  const count = tally.open === cause.findings.length ? plural(tally.open, "difference") : plural(tally.open, "open difference");
  const screens = plural(cause.routeSet.size, "screen");
  return `<h3>What to do</h3>
    ${acceptHtml(cause.findings, [["cause", `Accept ${count}`, true]], `A fix clears it from all ${screens} the next time you compare.`, cause)}
    ${whereHtml(cause.findings[0])}
    ${measuresHtml(cause.findings)}`;
}

function entriesOf(route) {
  const groups = new Map();
  for (const finding of route.findings) {
    if (!inScope(finding.causeRef) && finding.causeRef !== causeContext) continue;
    if (!groups.has(finding.causeRef)) groups.set(finding.causeRef, []);
    groups.get(finding.causeRef).push(finding);
  }
  return [...groups.entries()]
    .map(([cause, here]) => ({ cause, here, tally: counts(here) }))
    .sort((x, y) => (x.tally.open === 0) - (y.tally.open === 0) || y.tally.impact - x.tally.impact || y.here.length - x.here.length);
}

function showScreen(route, findingId) {
  stopFlicker();
  routeShown = route;
  const finding = findingId == null ? null : findings[findingId];
  if (finding) causeContext = finding.causeRef;
  else if (view.tab === "screens") causeContext = null;
  causeShown = view.tab === "causes" ? causeContext : null;

  const entries = entriesOf(route);
  entryShown = entries.find((entry) => (finding ? entry.cause === finding.causeRef : entry.tally.open > 0)) ?? entries[0] ?? null;

  const back = causeContext ? `<a class="back" href="#c=${causeContext.id}">Back to ${esc(causeContext.title)} <kbd>Esc</kbd></a>` : "";
  const siblings = causeContext ? [...causeContext.routeSet] : [];
  const position = siblings.indexOf(route);
  const stepper = position >= 0 && siblings.length > 1 ? `<span class="showing">Screen ${number(position + 1)} of ${number(siblings.length)} with this cause <kbd>N</kbd> <kbd>P</kbd></span>` : "";
  const noteLine = route.note ? `<p class="stage-note">${esc(route.note)}</p>` : "";
  main.innerHTML = `
    ${back}
    <div class="screen-head"><h2>${esc(route.label)}</h2>${stepper}</div>
    <p class="stage-sub"><b>${plural(route.findings.length, "difference")}</b> · boxes match ${(route.viewSpace * 100).toFixed(1)}%</p>
    ${noteLine}
    <div class="views" role="group" aria-label="How to show this screen">
      ${screenViews.map(([key, label], i) => `<button type="button" data-view="${key}" aria-pressed="${view.screenMode === key}" title="${i + 1}">${esc(label)}</button>`).join("")}
      <span class="spacer"></span>
      <button type="button" data-zoom aria-pressed="${view.full}">${view.full ? "Full size" : "Fit"} <kbd>Z</kbd></button>
    </div>
    <div id="frames" class="frames"></div>`;
  renderFrames(route);
  renderScreenSide(route, entries);
  main.scrollTop = 0;
}

function frameWidth(route) {
  return view.full ? `${route.w}px` : `min(100%, ${route.w}px, calc((100vh - 190px) * ${(route.w / route.h).toFixed(4)}))`;
}

function renderFrames(route) {
  stopFlicker();
  const holder = el("frames");
  if (!holder) return;
  const mode = view.screenMode;
  const full = view.full ? " pixel" : "";
  const single = (kind, other) => {
    const arm = kind === "a" ? armA : armB;
    const label = `<span class="frame-label arm-${kind}">${esc(arm)}${other ? ` <small>(hold Space for ${esc(kind === "a" ? armB : armA)})</small>` : ""}</span>`;
    if (!hasImage(route, kind)) return `<div class="frame-wrap" style="width:${frameWidth(route)}">${label}<div class="frame"><div class="none">${esc(arm)} did not capture this screen.</div></div></div>`;
    const under = other && hasImage(route, other) ? `<img class="under" src="${imageOf(route, other)}" alt="">` : "";
    return `<div class="frame-wrap" style="width:${frameWidth(route)}">${label}<div class="frame${full}" data-arm="${kind}">${under}<img class="over" src="${imageOf(route, kind)}" alt="${esc(route.label)} in ${esc(arm)}">${overlay(route, kind, other)}</div></div>`;
  };

  if (mode === "a" || mode === "b") holder.innerHTML = single(mode, mode === "a" ? "b" : "a");
  else if (mode === "side") holder.innerHTML = `<div class="frame-wrap" style="flex:1 1 0">${sideFrame(route, "a")}</div><div class="frame-wrap" style="flex:1 1 0">${sideFrame(route, "b")}</div>`;
  else if (mode === "heat") {
    holder.innerHTML = route.hasHeat
      ? `<div class="frame-wrap" style="width:${frameWidth(route)}"><span class="frame-label arm-d">Where they differ</span><div class="frame${full}" data-arm="a"><img src="${imageOf(route, "heat")}" alt="">${overlay(route, "a")}</div></div>`
      : `<p class="stage-note">There are no pixels to compare on this screen.</p>`;
  } else if ((mode === "swipe" || mode === "flicker") && !(route.hasA && route.hasB)) {
    holder.innerHTML = `<p class="stage-note">There are no pixels to compare on this screen.</p>`;
  } else if (mode === "swipe") {
    holder.innerHTML = `<div class="frame-wrap" style="width:${frameWidth(route)}"><span class="frame-label"><span class="arm-a">${esc(armA)}</span> left, <span class="arm-b">${esc(armB)}</span> right</span><div class="frame${full}"><img class="under" src="${imageOf(route, "a")}" alt=""><img class="over" id="swiped" src="${imageOf(route, "b")}" alt=""><input id="swiper" type="range" min="0" max="100" value="50" aria-label="Swipe between the captures"></div></div>`;
    const clip = () => (el("swiped").style.clipPath = `inset(0 0 0 ${el("swiper").value}%)`);
    el("swiper").addEventListener("input", clip);
    clip();
  } else if (mode === "flicker") {
    holder.innerHTML = `<div class="frame-wrap" style="width:${frameWidth(route)}"><span class="frame-label" id="flicker-label"></span><div class="frame${full}"><img id="flickered" src="${imageOf(route, "a")}" alt=""></div></div>`;
    let showing = "a";
    const flip = () => {
      showing = showing === "a" ? "b" : "a";
      el("flickered").src = imageOf(route, showing);
      el("flicker-label").className = `frame-label arm-${showing}`;
      el("flicker-label").textContent = showing === "a" ? armA : armB;
    };
    flip();
    flickering = setInterval(flip, 500);
  } else {
    const image = hasImage(route, "a") ? `<img src="${imageOf(route, "a")}" alt="">` : "";
    const shape = image ? "" : ` style="aspect-ratio:${route.w} / ${route.h}"`;
    holder.innerHTML = `<div class="frame-wrap" style="width:${frameWidth(route)}"><span class="frame-label">Every box: <span class="arm-a">${esc(armA)}</span> and <span class="arm-b">${esc(armB)}</span></span><div class="frame${full}" id="boxes-frame"${shape}>${image}</div></div>`;
    if (route.hasBoxes) loadBoxes(route);
  }
}

function sideFrame(route, kind) {
  const arm = kind === "a" ? armA : armB;
  const label = `<span class="frame-label arm-${kind}">${esc(arm)}</span>`;
  if (!hasImage(route, kind)) return `${label}<div class="frame"><div class="none">${esc(arm)} did not capture this screen.</div></div>`;
  return `${label}<div class="frame" data-arm="${kind}"><img src="${imageOf(route, kind)}" alt="${esc(route.label)} in ${esc(arm)}">${overlay(route, kind)}</div>`;
}

function pinSpots(route, kind, entries) {
  const across = view.screenMode === "side" ? 2 : 1;
  const shown = view.full ? route.w : Math.min(route.w, (el("frames")?.clientWidth ?? route.w) / across, (innerHeight - 190) * (route.w / route.h));
  const size = (24 * route.w) / shown;
  const half = size / 2;
  const fit = ([x, y]) => [clamp(x, half, Math.max(half, route.w - half)), clamp(y, half, Math.max(half, route.h - half))];
  const taken = [];
  const free = ([x, y]) => taken.every(([tx, ty]) => Math.hypot(tx - x, ty - y) >= size);
  const spots = new Map();
  for (const entry of [...entries].sort((x, y) => (y.cause === entryShown?.cause) - (x.cause === entryShown?.cause))) {
    const { a, b } = boxesOf(route, entry.here[0]);
    const box = kind === "a" ? a : b;
    if (!box || entry.tally.open === 0) continue;
    const corners = [
      [box.x - half, box.y - half],
      [box.x + box.w + half, box.y - half],
      [box.x - half, box.y + box.h + half],
      [box.x + box.w + half, box.y + box.h + half],
    ];
    const along = Array.from({ length: 12 }, (_, i) => [box.x - half, box.y + i * size]);
    const spot = [...corners, ...along].map(fit).find(free) ?? fit(corners[0]);
    taken.push(spot);
    const nearest = [clamp(spot[0], box.x, box.x + box.w), clamp(spot[1], box.y, box.y + box.h)];
    const detached = Math.hypot(spot[0] - nearest[0], spot[1] - nearest[1]) > size;
    spots.set(entry, { spot, leader: detached ? nearest : null });
  }
  return spots;
}

function overlay(route, kind, other) {
  const frame = { x: 0, y: 0, w: route.w, h: route.h };
  const entries = entriesOf(route);
  const spots = pinSpots(route, kind, entries);
  const pins = entries
    .map((entry, i) => {
      const placedPin = spots.get(entry);
      if (!placedPin) return "";
      const { spot } = placedPin;
      return `<a class="pin${entry.cause === entryShown?.cause ? " sel" : ""}" href="#s=${route.position}&f=${entry.here[0].id}" style="left:${percent(spot[0] / route.w)};top:${percent(spot[1] / route.h)}" data-title="${esc(entry.cause.title)}" aria-label="${esc(entry.cause.title)}">${i + 1}</a>`;
    })
    .join("");
  const lines = [...spots.values()]
    .filter(({ leader }) => leader)
    .map(({ spot, leader }) => `<line x1="${spot[0]}" y1="${spot[1]}" x2="${leader[0]}" y2="${leader[1]}"/>`)
    .join("");
  const leaders = lines ? `<svg class="leaders" viewBox="0 0 ${route.w} ${route.h}" preserveAspectRatio="none" aria-hidden="true">${lines}</svg>` : "";
  const marks = [];
  for (const finding of entryShown?.here ?? []) {
    const { a, b, cells, absentA, absentB } = boxesOf(route, finding);
    for (const cell of cells) marks.push(`<i class="cell is-${cell.second ? "b" : "a"}" style="${placed(cell, frame)}"></i>`);
    if (cells.length) continue;
    const add = (box, arm, absent, when) => box && marks.push(`<i class="mark is-${arm}${absent ? " absent" : ""}${when}" style="${placed(box, frame)}"></i>`);
    add(kind === "a" ? a : b, kind, kind === "a" ? absentA : absentB, other ? " if-normal" : "");
    if (other) add(kind === "a" ? b : a, other, kind === "a" ? absentB : absentA, " if-flipped");
  }
  return marks.join("") + leaders + pins;
}

function renderScreenSide(route, entries) {
  const rows = entries.map((entry, i) => {
    const selected = entry === entryShown;
    const others = entry.cause.routeSet.size - 1;
    const done = entry.tally.open === 0;
    const meta = `${number(entry.here.length)} here${others > 0 ? ` · ${plural(others, "other screen")}` : ""}${done ? " · accepted" : ""}`;
    const body = selected ? entryBody(route, entry, others) : "";
    return `<li class="entry${selected ? " sel" : ""}${done ? " done" : ""}">
      <a class="entry-head" href="#s=${route.position}&f=${entry.here[0].id}">
        <span class="entry-num">${i + 1}</span>
        <span><span class="entry-title">${esc(entry.cause.title)}</span><span class="entry-meta">${meta}</span></span>
      </a>${body}</li>`;
  });
  side.innerHTML = `<h3>On this screen</h3><ul class="entries">${rows.join("")}</ul>`;
}

function entryBody(route, entry, others) {
  const scopes = [["screen", entry.here.length === 1 ? "Accept here" : `Accept ${number(entry.here.length)} here`, true]];
  if (others > 0) scopes.push(["cause", `Accept on all ${number(others + 1)} screens`, false]);
  const link = others > 0 ? `<a class="link" href="#c=${entry.cause.id}">See it on every screen</a>` : "Only on this screen.";
  return `<div class="entry-body">
    ${panelsHtml(route, entry.here[0])}
    <p class="entry-what">${esc(entry.here[0].summary)}</p>
    ${acceptHtml(entry.here, scopes, link, entry.cause)}
    ${whereHtml(entry.here[0])}
    ${measuresHtml(entry.here)}
  </div>`;
}

function stopFlicker() {
  clearInterval(flickering);
  flickering = 0;
}

function loadBoxes(route) {
  const draw = () => {
    const frame = el("boxes-frame");
    const all = boxes.get(route.index);
    if (!frame || routeShown !== route || !all) return;
    const rect = (box, at, x, y, name, title) => `<rect x="${box[at] * route.scale + x}" y="${box[at + 1] * route.scale + y}" width="${box[at + 2] * route.scale}" height="${box[at + 3] * route.scale}" class="${name}"><title>${esc(title)}</title></rect>`;
    const shown = (box, x, y, arm) => (box.length > 5 ? rect(box, 5, x, y, `${arm} drawn`, `${box[4]}, whole, before its clips`) : "") + rect(box, 0, x, y, arm, box[4]);
    const a = all.a.map((box) => shown(box, route.ax, route.ay, "a")).join("");
    const b = all.b.map((box) => shown(box, route.bx, route.by, "b")).join("");
    frame.insertAdjacentHTML("beforeend", `<svg class="boxes" viewBox="0 0 ${route.w} ${route.h}" preserveAspectRatio="none">${a}${b}</svg>`);
  };
  if (boxes.has(route.index)) return draw();
  const script = document.createElement("script");
  script.src = `boxes/${route.index}.js`;
  script.onload = draw;
  document.head.append(script);
}

function uiCompareBoxes(index, a, b) {
  boxes.set(index, { a, b });
}

function setStatus(text) {
  const status = el("status");
  status.textContent = text;
  status.hidden = !text;
}

function remember() {
  try {
    localStorage.setItem(storeKey, JSON.stringify([...dirty]));
  } catch {}
}

function restore() {
  try {
    for (const [key, entry] of JSON.parse(localStorage.getItem(storeKey) ?? "[]")) {
      dirty.set(key, entry);
      if (entry) accepted.set(key, entry);
      else accepted.delete(key);
    }
  } catch {}
}

function changed(key) {
  const now = accepted.get(key);
  const was = original.get(key);
  if (now?.fingerprint === was?.fingerprint && now?.reason === was?.reason) dirty.delete(key);
  else dirty.set(key, now ?? null);
}

function loadFixing() {
  try {
    for (const id of JSON.parse(localStorage.getItem(fixingKey) ?? "[]")) fixing.add(id);
  } catch {}
}

function toggleFixing(cause) {
  if (fixing.has(cause.id)) fixing.delete(cause.id);
  else fixing.add(cause.id);
  try {
    localStorage.setItem(fixingKey, JSON.stringify([...fixing]));
  } catch {}
  if (fixing.has(cause.id) && !routeShown) {
    const next = nextOpenCauseAfter(cause);
    if (next) return navigate(`c=${next.id}`);
  }
  redraw();
}

async function copyPath() {
  const list = currentList();
  if (!list) return;
  const path = pathToCopy(list[0]);
  if (path.startsWith("(")) return;
  try {
    await navigator.clipboard.writeText(path);
    setStatus("Copied the element's path.");
    setTimeout(() => setStatus(""), 2500);
  } catch {
    setStatus(`Your browser blocked copying. The path is ${path}`);
  }
}

function navigate(hash) {
  if (location.hash === `#${hash}`) redraw();
  else location.hash = hash;
}

function accept(list, reason) {
  for (const cause of new Set(list.map((finding) => finding.causeRef))) justAccepted.add(cause);
  setTimeout(() => justAccepted.clear(), 700);
  for (const finding of list) {
    if (isAccepted(finding)) continue;
    accepted.set(finding.key, { route: finding.routeRef.name, class: finding.causeRef.class, element: paths[finding.element], aspect: finding.aspect, arm: finding.arm, fingerprint: finding.fingerprint, reason });
    changed(finding.key);
  }
  view.lastReason = reason;
  const reasons = el("reasons");
  if (![...reasons.options].some((option) => option.value === reason)) reasons.append(Object.assign(document.createElement("option"), { value: reason }));
  remember();
}

function undo(list) {
  for (const finding of list) {
    accepted.delete(finding.key);
    changed(finding.key);
  }
  remember();
}

function knownFile() {
  const entries = [...accepted.values()].sort((x, y) => keyOf(x.route, x.class, x.element, x.aspect, x.arm).localeCompare(keyOf(y.route, y.class, y.element, y.aspect, y.arm)));
  return JSON.stringify({ entries }, null, 2) + "\n";
}

function saved(message) {
  dirty.clear();
  original.clear();
  for (const [key, entry] of accepted) original.set(key, entry);
  remember();
  renderTop();
  setStatus(message);
}

async function save() {
  const text = knownFile();
  const name = uiCompare.knownPath.split(/[\\/]/).pop();
  if (window.showSaveFilePicker) {
    try {
      const handle = await showSaveFilePicker({ suggestedName: name, types: [{ description: "Known differences", accept: { "application/json": [".json"] } }] });
      const writable = await handle.createWritable();
      await writable.write(text);
      await writable.close();
      saved(`Saved ${handle.name}. It takes effect the next time you compare, if it is at ${uiCompare.knownPath}.`);
      return;
    } catch (e) {
      if (e.name === "AbortError") return;
    }
  }
  const link = Object.assign(document.createElement("a"), { href: URL.createObjectURL(new Blob([text], { type: "application/json" })), download: name });
  link.click();
  URL.revokeObjectURL(link.href);
  // A page never learns whether its download landed, so the changes stay unsaved.
  setStatus(`Downloaded ${name}. Move it to ${uiCompare.knownPath}, then compare again.`);
}

function nextOpenCauseAfter(cause) {
  const waiting = (row) => row.tally.open > 0 && !fixing.has(row.cause.id);
  const rows = causeRows().filter((row) => row.cause === cause || waiting(row));
  const at = rows.findIndex((row) => row.cause === cause);
  return rows[at + 1]?.cause ?? rows.find((row) => row.cause !== cause && waiting(row))?.cause ?? null;
}

function refreshChrome() {
  renderChips();
  renderList();
  renderTop();
}

function redraw() {
  refreshChrome();
  dispatch();
}

function acceptFromForm(scope, reason) {
  if (routeShown && entryShown) {
    const cause = entryShown.cause;
    accept(scope === "cause" ? cause.findings : entryShown.here, reason);
    const route = routeShown;
    const next = entriesOf(route).find((entry) => entry.tally.open > 0);
    return next ? navigate(`s=${route.position}&f=${next.here[0].id}`) : redraw();
  }
  const cause = causeShown;
  const next = nextOpenCauseAfter(cause);
  accept(cause.findings, reason);
  return next ? navigate(`c=${next.id}`) : redraw();
}

function emptyMain() {
  causeShown = null;
  routeShown = null;
  side.innerHTML = "";
  if (findings.length === 0) {
    main.innerHTML = `<div class="empty"><h2>No differences</h2><p>All ${plural(uiCompare.routeCount, "screen")} match between ${esc(armA)} and ${esc(armB)}.</p></div>`;
    return;
  }
  const open = causes.filter(inScope).some((cause) => counts(cause.findings).open > 0);
  main.innerHTML = open
    ? `<div class="empty"><h2>Nothing selected</h2><p>Nothing matches these filters. Clear the search or choose another class.</p></div>`
    : `<div class="empty"><h2>Everything is accepted</h2><p>${dirty.size ? "Save your changes so the next comparison counts them." : "Compare again to confirm nothing has moved."}</p></div>`;
}

function dispatch() {
  const params = new URLSearchParams(location.hash.slice(1));
  if (params.has("s")) {
    const route = routes[+params.get("s")];
    if (route) {
      showScreen(route, params.get("f"));
      refreshChrome();
      revealSelection();
      return;
    }
  }
  const wanted = causes.find((cause) => cause.id === params.get("c"));
  const cause = wanted ?? firstRowCause();
  if (cause) showCause(cause);
  else emptyMain();
  refreshChrome();
  revealSelection();
}

function firstRowCause() {
  const rows = causeRows();
  return (rows.find((row) => row.tally.open > 0 && !fixing.has(row.cause.id)) ?? rows[0])?.cause ?? null;
}

function revealSelection() {
  list.querySelector(".row.sel")?.scrollIntoView({ block: "nearest" });
}

function stepList(delta) {
  const rows = [...list.querySelectorAll("a.row")];
  if (rows.length === 0) return;
  const at = rows.findIndex((row) => row.classList.contains("sel"));
  const next = rows[clamp(at + delta, 0, rows.length - 1)];
  if (next) location.hash = next.getAttribute("href").slice(1);
}

function stepScreen(delta) {
  if (!causeContext) return;
  const siblings = [...causeContext.routeSet];
  const at = routeShown ? siblings.indexOf(routeShown) : -1;
  const route = siblings[clamp(at + delta, 0, siblings.length - 1)];
  const finding = causeContext.findings.find((f) => f.routeRef === route);
  location.hash = `s=${route.position}&f=${finding.id}`;
}

function setTab(tab) {
  view.tab = tab;
  for (const button of document.querySelectorAll("[data-tab]")) button.setAttribute("aria-pressed", button.dataset.tab === tab);
  renderSort();
  const rows = tab === "causes" ? causeRows() : screenRows();
  if (tab === "screens" && !routeShown && rows[0]) location.hash = `s=${rows[0].route.position}`;
  else if (tab === "causes" && routeShown && !causeContext && rows[0]) location.hash = `c=${rows[0].cause.id}`;
  else redraw();
}

function setScreenMode(mode) {
  view.screenMode = mode;
  if (!routeShown) return;
  for (const button of main.querySelectorAll("[data-view]")) button.setAttribute("aria-pressed", button.dataset.view === mode);
  renderFrames(routeShown);
}

function currentList() {
  if (routeShown && entryShown) return entryShown.here;
  return causeShown?.findings ?? null;
}

function typing(target) {
  return target.closest?.("input, select, textarea") && !target.matches?.("[type=checkbox], [type=range]");
}

addEventListener("hashchange", dispatch);
addEventListener("keydown", (e) => {
  if (e.ctrlKey || e.metaKey || e.altKey) return;
  if (el("keys").open) return;
  if (typing(e.target)) {
    if (e.key === "Escape") e.target.blur();
    return;
  }
  switch (e.key) {
    case " ":
      e.preventDefault();
      document.body.classList.add("flip");
      break;
    case "j":
    case "ArrowDown":
      e.preventDefault();
      stepList(1);
      break;
    case "k":
    case "ArrowUp":
      e.preventDefault();
      stepList(-1);
      break;
    case "a": {
      const reason = el("reason");
      if (reason) {
        e.preventDefault();
        reason.focus();
        reason.select();
      }
      break;
    }
    case "u":
      if (currentList() && counts(currentList()).open === 0) {
        undo(currentList());
        redraw();
      }
      break;
    case "f": {
      const cause = routeShown ? entryShown?.cause : causeShown;
      if (cause) toggleFixing(cause);
      break;
    }
    case "c":
      copyPath();
      break;
    case "h":
      document.body.classList.toggle("bare");
      break;
    case "o": {
      const finding = causeShown?.findings[0];
      if (finding && !routeShown) location.hash = `s=${finding.routeRef.position}&f=${finding.id}`;
      break;
    }
    case "n":
      stepScreen(1);
      break;
    case "p":
      stepScreen(-1);
      break;
    case "z":
      if (routeShown) {
        view.full = !view.full;
        dispatch();
      }
      break;
    case "/":
      e.preventDefault();
      search.focus();
      search.select();
      break;
    case "?":
      el("keys").showModal();
      break;
    case "Escape":
      if (routeShown && causeContext) location.hash = `c=${causeContext.id}`;
      break;
    default: {
      const choice = screenViews[+e.key - 1];
      if (choice && routeShown) setScreenMode(choice[0]);
    }
  }
});
addEventListener("keyup", (e) => {
  if (e.key === " ") document.body.classList.remove("flip");
});
addEventListener("blur", () => document.body.classList.remove("flip"));

document.addEventListener("click", (e) => {
  const target = e.target.closest("button");
  if (!target) return;
  if (target.dataset.tab) setTab(target.dataset.tab);
  else if (target.dataset.class !== undefined) {
    view.className = target.dataset.class;
    redraw();
  } else if (target.dataset.more) showCause(causeShown, +target.dataset.more);
  else if (target.dataset.view) setScreenMode(target.dataset.view);
  else if (target.hasAttribute("data-zoom")) {
    view.full = !view.full;
    dispatch();
  } else if (target.hasAttribute("data-undo")) {
    undo(currentList());
    redraw();
  } else if (target.hasAttribute("data-fix")) {
    const cause = routeShown ? entryShown?.cause : causeShown;
    if (cause) toggleFixing(cause);
  } else if (target.hasAttribute("data-copy")) {
    copyPath();
  } else if (target.hasAttribute("data-clear-search")) {
    search.value = "";
    view.query = "";
    redraw();
  } else if (target.hasAttribute("data-show-accepted")) {
    el("hide-accepted").checked = false;
    view.hideAccepted = false;
    redraw();
  }
});

side.addEventListener("submit", (e) => {
  e.preventDefault();
  const reason = el("reason").value.trim();
  if (!reason) {
    el("reason-error").hidden = false;
    el("reason").focus();
    return;
  }
  acceptFromForm(e.submitter?.value ?? (routeShown ? "screen" : "cause"), reason);
});

search.addEventListener("input", () => {
  view.query = search.value.trim().toLowerCase();
  renderChips();
  renderList();
  if (causeShown && !routeShown) showCause(causeShown);
});
search.addEventListener("keydown", (e) => {
  if (e.key === "Enter") {
    const first = list.querySelector("a.row");
    if (first) location.hash = first.getAttribute("href").slice(1);
    search.blur();
  }
});
el("sort").addEventListener("change", (e) => {
  if (view.tab === "causes") view.sortCauses = e.target.value;
  else view.sortScreens = e.target.value;
  list.scrollTop = 0;
  renderList();
});
el("hide-accepted").addEventListener("change", (e) => {
  view.hideAccepted = e.target.checked;
  renderList();
});
el("noise").addEventListener("change", (e) => {
  view.noise = e.target.checked;
  if (view.className && !causes.some((cause) => inScope(cause) && cause.class === view.className)) view.className = "";
  redraw();
});
el("strip").addEventListener("mouseover", (e) => {
  const note = e.target.closest("[data-note]")?.dataset.note;
  if (note) el("strip-note").textContent = note;
});
el("strip").addEventListener("mouseleave", () => (el("strip-note").textContent = stripNote));
el("save").addEventListener("click", save);
el("help").addEventListener("click", () => el("keys").showModal());

el("run-line").textContent = `${uiCompare.forms.join(", ")} · ${armA} against ${armB} · ${uiCompare.stamp}`;
el("run-line").title = `${plural(uiCompare.routeCount, "screen")} compared. ${(uiCompare.viewSpace * 100).toFixed(1)}% of boxes have a box of their type within ${uiCompare.layoutLimit} in the other capture.`;
for (const button of document.querySelectorAll("[data-tab]")) button.setAttribute("aria-pressed", button.dataset.tab === view.tab);
restore();
loadFixing();
renderSort();
dispatch();
