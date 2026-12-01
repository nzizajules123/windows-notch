// The website's moving parts: the demo notch (it really works), scroll effects, and Jango the guide.
import { AI_URL } from "./config.js";
import { localAnswer } from "./knowledge.js";

const $ = s => document.querySelector(s);
const $$ = s => [...document.querySelectorAll(s)];
const reduce = matchMedia("(prefers-reduced-motion: reduce)").matches;
const pad = n => String(n).padStart(2, "0");
const mmss = s => `${Math.floor(s / 60)}:${pad(Math.floor(s % 60))}`;

// =====================================================================================================
//  The demo notch
// =====================================================================================================
const island = $("#island");
const songs = [
  { title: "Midnight Drive", artist: "Demo Artist · Spotify", len: 204, tint: "#d9366f", art: "linear-gradient(135deg,#f7a541,#d9366f 58%,#5b2a86)",
    lyrics: [[0, "♪"], [6, "City lights are passing by"], [12, "Windows down, we're flying high"], [18, "Every song is ours tonight"], [24, "Turn it up and hold on tight"], [31, "Midnight drive, midnight drive"], [37, "Never felt this much alive"]] },
  { title: "Ocean Eyes (Lo-fi)", artist: "Chill Beats · YouTube", len: 168, tint: "#3aa0ff", art: "linear-gradient(135deg,#7be0ff,#3a7bff 55%,#1b2a6b)",
    lyrics: [[0, "♪"], [5, "Waves are slow and so am I"], [11, "Coffee warm and clear blue sky"], [17, "Close the tabs and breathe it in"], [23, "Let the quiet work begin"]] },
  { title: "Sunrise Run", artist: "Morning Crew · VLC", len: 190, tint: "#30d158", art: "linear-gradient(135deg,#d7ff7a,#30d158 55%,#0b5f3a)",
    lyrics: [[0, "♪"], [6, "Laces tied before the sun"], [12, "One more mile, then one more run"], [18, "Heartbeat drumming, feeling strong"], [24, "This is where my feet belong"]] },
];
let song = 0, pos = 0, playing = true, open = false, tab = "media", lastTick = performance.now();

function setSong(i) {
  song = (i + songs.length) % songs.length;
  pos = 0;
  const s = songs[song];
  island.style.setProperty("--tint", s.tint);
  for (const el of [$("#miniArt"), $("#cover")]) el.style.setProperty("--art", s.art);
  $("#songTitle").textContent = s.title;
  $("#songArtist").textContent = s.artist;
  $("#len").textContent = mmss(s.len);
}
function lyricAt(t) {
  const L = songs[song].lyrics; let i = 0;
  for (let k = 0; k < L.length; k++) if (L[k][0] <= t % 42) i = k;
  return { prev: L[i - 1]?.[1] || "", cur: L[i][1], next: L[i + 1]?.[1] || "" };
}
function setPlaying(on) {
  playing = on;
  island.classList.toggle("paused", !on);
  $("#playIcon").innerHTML = on ? '<path d="M7 5h4v14H7zM13 5h4v14h-4z"/>' : '<path d="M8 5v14l11-7z"/>';
  $("#play").setAttribute("aria-label", on ? "Pause" : "Play");
}
let ticker = null;   // {text, until, kind}
function say(text, ms = 3500, kind = "") { ticker = { text, until: performance.now() + ms, kind }; }

function tick(now) {
  const dt = (now - lastTick) / 1000; lastTick = now;
  if (playing) pos = Math.min(songs[song].len, pos + dt);
  if (pos >= songs[song].len) setSong(song + 1);
  const d = new Date();
  $("#clock").textContent = `${pad(d.getHours())}:${pad(d.getMinutes())}`;
  $("#now").innerHTML = `${d.toLocaleDateString(undefined, { weekday: "short", day: "numeric", month: "short" })}<b>${pad(d.getHours())}:${pad(d.getMinutes())}</b>`;
  $("#pos").textContent = mmss(pos);
  $("#trackBar").style.width = (pos / songs[song].len * 100) + "%";
  const ly = lyricAt(pos);
  $("#lyPrev").textContent = ly.prev; $("#lyCur").textContent = ly.cur; $("#lyNext").textContent = ly.next;
  // the line under the pill: a message, else the lyric
  const t = $("#ticker");
  let line = "", kind = "";
  if (ticker && now < ticker.until) { line = ticker.text; kind = ticker.kind; }
  else if (playing && ly.cur !== "♪") { line = ly.cur; kind = "lyric"; }
  t.textContent = line; t.className = "ticker" + (kind ? " " + kind : "");
  island.classList.toggle("withline", !!line);
  requestAnimationFrame(tick);
}

// open / close like the real one
let closeTimer;
function setOpen(on) {
  open = on;
  island.classList.toggle("open", on);
  island.classList.toggle("tall", on && tab === "chats");
  if (on) { $("#toast").classList.remove("show"); }
}
island.addEventListener("mouseenter", () => { clearTimeout(closeTimer); setOpen(true); });
island.addEventListener("mouseleave", () => { closeTimer = setTimeout(() => setOpen(false), 1200); });
island.addEventListener("click", e => { if (!open && !e.target.closest("#eyes")) setOpen(true); });
island.addEventListener("keydown", e => { if (e.key === "Enter" && e.target === island) setOpen(!open); if (e.key === "Escape") setOpen(false); });
document.addEventListener("click", e => { if (open && !island.contains(e.target) && !e.target.closest(".toast")) setOpen(false); });

// tabs
for (const b of $$(".tab")) b.addEventListener("click", () => {
  tab = b.dataset.tab;
  for (const x of $$(".tab")) x.setAttribute("aria-selected", String(x === b));
  for (const p of $$(".page")) p.hidden = p.dataset.page !== tab;
  island.classList.toggle("tall", tab === "chats");
  if (tab === "chats") renderChats();
});
$("#play").addEventListener("click", () => setPlaying(!playing));
$("#next").addEventListener("click", () => setSong(song + 1));
$("#prev").addEventListener("click", () => pos > 4 ? (pos = 0) : setSong(song - 1));

// eyes: follow the mouse, blink, poke
const eyes = $("#eyes");
document.addEventListener("pointermove", e => {
  const r = eyes.getBoundingClientRect();
  const dx = (e.clientX - (r.left + r.width / 2)) / innerWidth, dy = (e.clientY - (r.top + r.height / 2)) / innerHeight;
  for (const i of $$(".eye i")) { i.style.setProperty("--ex", (dx * 6).toFixed(1) + "px"); i.style.setProperty("--ey", (dy * 5).toFixed(1) + "px"); }
});
function blink() { eyes.classList.add("blink"); setTimeout(() => eyes.classList.remove("blink"), 130); setTimeout(blink, 2400 + Math.random() * 3800); }
if (!reduce) setTimeout(blink, 2000);
let pokes = 0, pokeAt = 0;
eyes.addEventListener("click", e => {
  e.stopPropagation();
  const t = performance.now(); pokes = t - pokeAt < 2200 ? pokes + 1 : 1; pokeAt = t;
  eyes.classList.add("happy"); setTimeout(() => eyes.classList.remove("happy"), 900);
  say(pokes >= 4 ? "Stop it! 😤" : ["Ouch! 😆", "Boop! 👉", "That tickles 😄"][pokes % 3], 1800);
});

// chats
const chats = [
  { name: "Mama", app: "WhatsApp", last: "Are you coming home for dinner?", unread: 2, msgs: ["Are you coming home for dinner?", "I made your favourite 🍲"] },
  { name: "Ana", app: "WhatsApp", last: "We're at the usual place 🍕", unread: 3, msgs: ["Hey, are you coming tonight?", "We're at the usual place 🍕"] },
  { name: "travel.with.mia", app: "Instagram", last: "sent you a reel 🎬", unread: 1, msgs: ["sent you a reel 🎬"] },
];
let openChat = null;
function renderChats() {
  const box = $("#chatList");
  if (openChat == null) {
    box.innerHTML = chats.map((c, i) => `<button class="chat-row" data-i="${i}"><span class="av">${c.name[0].toUpperCase()}</span><span><b>${c.name}</b><span>${c.last}</span></span><em>${c.app}${c.unread ? `<br><u>${c.unread}</u>` : ""}</em></button>`).join("");
    for (const r of box.querySelectorAll(".chat-row")) r.onclick = e => { e.stopPropagation(); openChat = +r.dataset.i; chats[openChat].unread = 0; renderChats(); };
  } else {
    const c = chats[openChat];
    box.innerHTML = `<button class="back">‹ All chats</button><div class="thread">${c.msgs.map(m => typeof m === "string" ? `<div class="msg">${m}</div>` : `<div class="msg me">${m.me}</div>`).join("")}</div>
      <form class="reply"><input placeholder="Reply to ${c.name}…" aria-label="Reply"><button>Send</button></form>`;
    box.querySelector(".back").onclick = e => { e.stopPropagation(); openChat = null; renderChats(); };
    box.querySelector("form").onsubmit = e => {
      e.preventDefault();
      const inp = e.target.querySelector("input"); const v = inp.value.trim(); if (!v) return;
      c.msgs.push({ me: v }); c.last = "You: " + v; renderChats();
      say(`✓ Sent to ${c.name} on ${c.app}`, 3000);
    };
  }
}

// to-do
const todos = [{ t: "Call the bank", due: "15:00", done: false }, { t: "Stretch", due: "in 20 min", done: false }, { t: "Push the release", due: "", done: true }];
function renderTodos() {
  $("#todoList").innerHTML = todos.map((x, i) => `<label class="todo${x.done ? " done" : ""}"><input type="checkbox" data-i="${i}" ${x.done ? "checked" : ""}><span>${x.t}</span><small>${x.due && !x.done ? "⏰ " + x.due : ""}</small></label>`).join("");
  for (const c of $$("#todoList input")) c.onchange = () => { todos[+c.dataset.i].done = c.checked; renderTodos(); if (c.checked) { eyes.classList.add("happy"); setTimeout(() => eyes.classList.remove("happy"), 900); } };
}
$("#todoForm").addEventListener("submit", e => {
  e.preventDefault();
  const v = $("#todoInput").value.trim(); if (!v) return;
  const m = v.match(/\b(at \d{1,2}(:\d{2})?\s*(am|pm)?|in \d+ ?(min|minutes|h|hours))\b/i);
  todos.unshift({ t: m ? v.replace(m[0], "").trim() : v, due: m ? m[0].replace(/^at /i, "") : "", done: false });
  $("#todoInput").value = ""; renderTodos(); say("⏰ Added" + (m ? " with a reminder" : ""), 2200);
});

// control: power tiles with the countdown you can cancel
let cd = null;
for (const b of $$(".tile")) b.addEventListener("click", () => {
  const a = b.dataset.act;
  if (a === "Lock" || a === "Sleep") { say(`🔒 (Demo) ${a === "Lock" ? "Your PC would lock now" : "Your PC would go to sleep"}`, 2600); return; }
  $("#controlMain").hidden = true; $("#countdown").hidden = false;
  const verb = a === "Restart" ? "Restarting" : "Shutting down";
  $("#cdNow").textContent = a + " now";
  let n = 5;
  const step = () => {
    if (n <= 0) { endCd(); say(`😄 (Demo) Relax — this is a website, nothing ${a === "Restart" ? "restarts" : "shuts down"}`, 3500); return; }
    $("#cdNum").textContent = n; $("#cdTitle").textContent = `${verb} in ${n} s`; $("#ring").style.setProperty("--p", (n / 5 * 100) + "%"); n--;
  };
  step(); cd = setInterval(step, 1000);
});
function endCd() { clearInterval(cd); cd = null; $("#controlMain").hidden = false; $("#countdown").hidden = true; }
$("#cdCancel").addEventListener("click", () => { endCd(); say("Cancelled 👍", 2000); });
$("#cdNow").addEventListener("click", () => { endCd(); say("😄 (Demo) Nothing really happens here", 2600); });

// talk: little scenes of what happens when you say it
const scenes = [
  ["Open my CV", "Found “CV 2026.docx” in Documents — opening it."],
  ["What's this error?", "Line 10 is missing a closing bracket after sum(numbers."],
  ["Why is my PC slow?", "Chrome is using 2.4 GB of your 8 GB — close a few tabs?"],
  ["Tell Mama I'll be late", "To Mama on WhatsApp: “I'll be home late tonight.” Send it?"],
  ["Where's my phone?", "Ringing your phone now — even on silent. 📱"],
  ["Dark mode, please", "Done — Windows is in dark mode. 🌙"],
];
$("#sayChips").innerHTML = scenes.map((s, i) => `<button data-i="${i}">“${s[0]}”</button>`).join("");
for (const b of $$("#sayChips button")) b.addEventListener("click", async e => {
  e.stopPropagation();
  const [you, ai] = scenes[+b.dataset.i];
  const cap = $("#caption");
  cap.innerHTML = `<span class="you">🗣 ${you}</span><span class="ai">✨ </span>`;
  say("🗣  " + you, 1600);
  const out = cap.querySelector(".ai");
  await new Promise(r => setTimeout(r, 700));
  eyes.classList.add("happy");
  for (const ch of ai) { out.textContent += ch; await new Promise(r => setTimeout(r, reduce ? 0 : 18)); }
  setTimeout(() => eyes.classList.remove("happy"), 600);
  say("✨  " + ai, 4200);
});

// a message drops from the island now and then
function toast() {
  if (!open && document.visibilityState === "visible" && scrollY < innerHeight * 0.6) {
    $("#toast").classList.add("show");
    eyes.classList.add("blink"); setTimeout(() => eyes.classList.remove("blink"), 150);
    setTimeout(() => $("#toast").classList.remove("show"), 5200);
  }
  setTimeout(toast, 22000);
}
setTimeout(toast, 5000);
$("#toastReply").addEventListener("click", e => {
  e.stopPropagation(); $("#toast").classList.remove("show");
  setOpen(true); $$(".tab").find(t => t.dataset.tab === "chats").click(); openChat = 0; chats[0].unread = 0; renderChats();
});

setSong(0); setPlaying(true); renderTodos(); renderChats();
setTimeout(() => say("Hi! 👋 Hover me", 3500), 1200);
requestAnimationFrame(tick);

// =====================================================================================================
//  Scroll: progress bar, reveals, the screenshot tour
// =====================================================================================================
const io = new IntersectionObserver(es => {
  for (const e of es) if (e.isIntersecting) {
    e.target.classList.add("in"); io.unobserve(e.target);
    // safety net: whatever happens to the animation, it ends fully visible
    setTimeout(() => { e.target.style.opacity = 1; e.target.style.transform = "none"; }, 1300);
  }
}, { threshold: 0.15, rootMargin: "0px 0px -8% 0px" });
// and if the observer never fires (old browsers, page previews), show everything after a few seconds
setTimeout(() => $$(".reveal:not(.in)").forEach(el => { if (el.getBoundingClientRect().top < innerHeight) el.classList.add("in"); }), 2500);
for (const el of $$(".reveal, .editor")) io.observe(el);

const steps = $$(".tour .step"), shots = $$("#frame img"), caps = ["Control", "Chats", "Notifications", "Reminders", "Lyrics"];
const tourIO = new IntersectionObserver(es => {
  for (const e of es) if (e.isIntersecting) {
    const i = +e.target.dataset.shot;
    steps.forEach(s => s.classList.toggle("active", s === e.target));
    shots.forEach((im, k) => im.classList.toggle("on", k === i));
    $("#frameCap").textContent = caps[i];
  }
}, { rootMargin: "-45% 0px -45% 0px" });
steps.forEach(s => tourIO.observe(s));

// =====================================================================================================
//  Jango, the guide: travels down the page beside each chapter, turns and talks; click to ask anything
// =====================================================================================================
const guide = $("#guide"), bubble = $("#bubble"), chat = $("#chat"), hintEl = $("#askme");
let hintOn = false;
let jango = null;
const jangoReady = (async () => {
  try {
    if (!window.WebGLRenderingContext) throw new Error("no WebGL");
    const { createMascot } = await import("./mascot.js");
    jango = createMascot($("#jangoCanvas"));
  } catch (e) { console.warn("Jango falls back to 2D:", e); guide.classList.add("nogl"); }
})();

const chapters = $$("[data-guide]");
let gx = innerWidth - 220, gy = innerHeight * 0.5, tx = gx, ty = gy, lastY = scrollY, scrollV = 0, current = null, chatOpen = false;
function size() { return guide.getBoundingClientRect().width || 190; }

function pickChapter() {
  const mid = innerHeight * 0.45;
  let best = chapters[0];
  for (const c of chapters) { const r = c.getBoundingClientRect(); if (r.top <= mid && r.bottom > mid) best = c; }
  return best;
}
// Where Jango stands: in the empty margin beside the content when the screen is wide enough, otherwise down in a bottom
// corner (switching sides with the chapters), so Jango never sits on the text being read.
const CONTENT = 1140;
function gutter() { return (innerWidth - CONTENT) / 2; }
function targetFor(ch) {
  const w = size();
  const right = ch.dataset.guide !== "left" || innerWidth < 820;
  if (gutter() >= w + 24) {
    const g = gutter();
    return [right ? innerWidth - g + (g - w) / 2 : (g - w) / 2, Math.max(80, innerHeight * 0.4)];
  }
  return [right ? innerWidth - w - 16 : 16, innerHeight - w - 14];
}
let bubbleTimer, typing = null;
function speak(text, ms = 6500) {
  clearTimeout(bubbleTimer);
  if (typing) typing.cancel = true;
  const job = { cancel: false }; typing = job;
  bubble.innerHTML = ""; bubble.classList.add("show");
  const span = document.createElement("span"); bubble.append(span);
  const tip = document.createElement("small"); tip.textContent = "Click me to ask anything ✨";
  jango?.talk(true); jango?.mood("happy", 900);
  (async () => {
    for (const ch of text) { if (job.cancel) return; span.textContent += ch; await new Promise(r => setTimeout(r, reduce ? 0 : 16)); }
    jango?.talk(false); bubble.append(tip);
    bubbleTimer = setTimeout(() => bubble.classList.remove("show"), ms);
  })();
}
function placeBubble() {
  const w = size(), bw = bubble.offsetWidth || 260, bh = bubble.offsetHeight || 80;
  const onRight = gx > innerWidth / 2;
  let bx, by;
  if (gutter() >= w + 24 && !chatOpen) { bx = onRight ? gx - bw + 30 : gx + w - 30; by = gy - bh + 20; }   // beside, in the margin
  else { bx = onRight ? gx + w - bw : gx; by = gy - bh - 4; }                                               // above, in the corner
  bubble.style.left = Math.max(12, Math.min(innerWidth - bw - 12, bx)) + "px";
  bubble.style.top = Math.max(12, by) + "px";
}

let placed = false;
function loop() {
  const ch = pickChapter();
  if (!placed) { [gx, gy] = targetFor(ch); placed = true; }   // start in place, not mid-screen
  if (ch !== current) {
    current = ch;
    if (!chatOpen) speak(ch.dataset.say);
  }
  if (!chatOpen) [tx, ty] = targetFor(ch);
  else { tx = innerWidth - size() - 24; ty = Math.max(20, innerHeight - (chat.offsetHeight || 520) - size() - 10); if (innerWidth < 820) ty = 12; }
  // a little hop while travelling, a nod while scrolling
  const vx = (tx - gx);
  gx += vx * (reduce ? 1 : 0.06); gy += (ty - gy) * (reduce ? 1 : 0.06);
  scrollV += ((scrollY - lastY) - scrollV) * 0.2; lastY = scrollY;
  const hop = reduce ? 0 : -Math.abs(Math.sin(performance.now() / 160)) * Math.min(18, Math.abs(vx) * 0.06);
  guide.style.transform = `translate(${gx.toFixed(1)}px, ${(gy + hop).toFixed(1)}px)`;
  jango?.travel(vx / 300);
  jango?.scroll(scrollV / 40);
  placeBubble();
  if (hintOn) { const w = size(); hintEl.style.left = (gx + w / 2 - 62) + "px"; hintEl.style.top = Math.min(innerHeight - 30, gy + w - 6) + "px"; }
  $("#progress").style.transform = `scaleX(${Math.min(1, scrollY / Math.max(1, document.documentElement.scrollHeight - innerHeight))})`;
  requestAnimationFrame(loop);
}
requestAnimationFrame(loop);

document.addEventListener("pointermove", e => {
  const w = size();
  jango?.look((e.clientX - (gx + w / 2)) / (innerWidth / 2), (e.clientY - (gy + w / 2)) / (innerHeight / 2));
});

// ---- asking Jango
const history = [];
const log = $("#log");
function add(text, who) { const d = document.createElement("div"); d.className = "m " + who; d.textContent = text; log.append(d); log.scrollTop = log.scrollHeight; return d; }
$("#aiMode").textContent = AI_URL ? "Notch's helper · AI answers" : "Notch's helper";
const chipsQ = ["What is Notch?", "How do I install it?", "Is it free?", "Is it safe?", "Does it work on my Android phone?", "What can I say to it?"];
$("#chips").innerHTML = chipsQ.map(q => `<button type="button">${q}</button>`).join("");
for (const b of $$("#chips button")) b.onclick = () => ask(b.textContent);

function openChatPanel() {
  if (chatOpen) return;
  chatOpen = true; chat.classList.add("open"); bubble.classList.remove("show");
  jango?.mood("surprised", 700);
  if (!log.children.length) add("Hi! I'm Jango 👋 Ask me anything about Notch — what it does, how to install it, what you can say to it…", "bot");
  setTimeout(() => $("#q").focus(), 250);
}
function closeChatPanel() { chatOpen = false; chat.classList.remove("open"); }
for (const el of [$("#jangoCanvas"), guide.querySelector(".fallback")]) {
  el.addEventListener("click", () => chatOpen ? closeChatPanel() : openChatPanel());
  el.addEventListener("keydown", e => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); openChatPanel(); } });
}
$("#chatClose").addEventListener("click", closeChatPanel);
$("#ask").addEventListener("submit", e => { e.preventDefault(); ask($("#q").value); });

async function ask(question) {
  question = question.trim(); if (!question) return;
  $("#q").value = "";
  add(question, "me");
  const wait = add("", "bot typing");
  jango?.think(true);
  let answer = null;
  if (AI_URL) {
    try {
      const r = await fetch(AI_URL, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ question, history: history.slice(-6) }) });
      const j = await r.json();
      answer = j.answer || j.error || null;
    } catch { answer = null; }
  }
  if (!answer) { await new Promise(r => setTimeout(r, 500)); answer = localAnswer(question); }
  history.push({ role: "user", text: question }, { role: "model", text: answer });
  jango?.think(false);
  wait.classList.remove("typing");
  jango?.talk(true);
  for (const ch of answer) { wait.textContent += ch; log.scrollTop = log.scrollHeight; await new Promise(r => setTimeout(r, reduce ? 0 : 12)); }
  jango?.talk(false); jango?.mood("happy", 1000);
}

// a hint the first time
await jangoReady;
setTimeout(() => { if (!chatOpen) { hintOn = true; hintEl.style.opacity = 1; setTimeout(() => { hintEl.style.opacity = 0; setTimeout(() => hintOn = false, 400); }, 4000); } }, 9000);
