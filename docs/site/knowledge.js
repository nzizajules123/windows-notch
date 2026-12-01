// Instant answers the mascot gives on the page (no AI needed). Keep in step with knowledge.txt and the README.

// The full facts the AI gets are in knowledge.txt (the Cloudflare proxy reads that file from the website).


/** Quick answers for when the AI isn't connected (or as a first guess). Each: words that point to it, and the answer. */
export const QA = [
  { k: ["what", "notch", "is it", "about", "explain"], a: "Notch is a free little island at the top of your screen with living eyes. It shows your music with lyrics, chats, to-dos and controls, and it has a voice AI you can talk to: it opens apps, finds files, explains errors on your screen, messages friends and even finds your phone. It runs on Windows, Android and Linux." },
  { k: ["install", "download", "get", "setup", "set up", "start"], a: "On Windows: download the zip from the GitHub releases page, unzip it and run WindowsNotch.exe. If Windows says it protected your PC, click More info → Run anyway (the app isn't code-signed yet). Then add a free Gemini key to talk with it. Use the Download buttons at the top of this page." },
  { k: ["free", "price", "cost", "pay", "money"], a: "Notch is completely free and open source (MIT). The voice AI uses Google's Gemini API, which has a free tier that's plenty for personal use." },
  { k: ["key", "gemini", "api", "aistudio"], a: "To talk with Notch you need a free Gemini API key: go to aistudio.google.com → Get API key, copy it, and paste it in the notch's voice setup (Control → voice). It's stored encrypted on your PC only." },
  { k: ["safe", "privacy", "private", "data", "record", "spy", "virus"], a: "Notch has no account, no ads and no tracking. Your keys are encrypted on your device, the wake word and claps are detected offline, and nothing is recorded. It asks before anything you can't undo, like sending a message. The code is open on GitHub so anyone can check it." },
  { k: ["smartscreen", "protected", "warning", "blocked", "windows protected"], a: "Windows shows \"Windows protected your PC\" because the app isn't code-signed yet (signing costs money). Click More info → Run anyway. The source code is public on GitHub if you'd like to check it first." },
  { k: ["android", "phone", "tecno", "samsung", "mobile", "apk"], a: "Notch Island is the Android version (Android 8+). It puts an island around your front camera with the eyes, media and lyrics, notifications, chats and the voice AI. It even runs on 2 GB Android Go phones like the Tecno Pop 10C. Download the APK from the releases page, then turn it on in Settings → Accessibility." },
  { k: ["linux", "ubuntu", "fedora", "arch", "gnome", "kde"], a: "Notch for Linux runs on Ubuntu, Fedora, Arch and more (GNOME, KDE, XFCE). Download NotchLinux-v*.tar.gz from the releases page, unpack it and run bash install.sh." },
  { k: ["iphone", "ios", "mac", "apple"], a: "There's an early iPhone build, but it has to be sideloaded (it isn't in the App Store). Windows, Android and Linux are the main versions. There's no Mac version." },
  { k: ["say", "commands", "talk", "voice", "ask", "can it do", "can you do"], a: "You can say things like \"open my CV\", \"what's this error?\", \"why is my PC slow?\", \"tell Mama I'll be late\", \"where's my phone?\", \"play some lofi\", \"snap Chrome left\", \"turn on dark mode\", \"remind me to call the bank at 3\" or \"write a letter and save it on my Desktop\". Start a chat with the mic, Ctrl+Alt+T, four claps or \"Hey\" plus its name." },
  { k: ["watch", "error", "code", "coding", "homework", "bug"], a: "Say \"watch my screen while I code\". Notch looks at your screen every few seconds and tells you when something is clearly wrong, like \"line 10: the bracket isn't closed\". It stays quiet otherwise, never repeats itself and stops after an hour." },
  { k: ["whatsapp", "instagram", "message", "chat", "text", "telegram", "reply"], a: "Notch collects your WhatsApp, Instagram and Telegram messages and lets you reply. Give people nicknames, then say \"tell Mama I'll be late\": it reads the message back and only sends it after you say yes." },
  { k: ["find my phone", "link", "pair", "connect", "lost"], a: "Pair your Android phone with your PC once using a 6-digit code (PC: Control → Phone). Then your phone's battery and notifications show on the PC, files and links go both ways, and \"find my phone\" makes it ring loudly even on silent. It all stays on your home Wi-Fi." },
  { k: ["music", "spotify", "youtube", "lyrics", "song", "media"], a: "Whatever plays in Spotify, YouTube, Chrome or VLC shows in the notch with its cover, a progress bar and karaoke lyrics. You can also search a song and it plays right inside the notch, or just say \"play Calm Down by Rema\"." },
  { k: ["break", "health", "eyes", "rest", "tired"], a: "Turn on healthy breaks and after 2 hours of use Notch covers the screen for 5 minutes (you can't skip it) and keeps you company. You can also ask for a break any time: \"give me a 20-minute break at 3\"." },
  { k: ["gesture", "camera", "hand", "clap"], a: "Without touching anything: a closed fist to the camera locks the PC, an open palm restarts it (with a countdown), and claps work too — two claps lock, four start a chat." },
  { k: ["update", "version", "new"], a: "Notch updates itself from GitHub: new versions download in the background, are checked against GitHub's fingerprint, and install when you're away." },
  { k: ["windows 10", "windows 11", "requirements", "system", "work on"], a: "Notch works on Windows 10 and 11 (64-bit). The Android app needs Android 8 or newer, and Linux needs Python 3 with GTK 3." },
  { k: ["who", "made", "author", "creator", "developer", "contribute", "github"], a: "Notch is made by nzizajules123 and is open source on GitHub: github.com/nzizajules123/windows-notch. Ideas, bug reports and contributions are welcome there." },
  { k: ["hello", "hi", "hey", "your name", "who are you"], a: "Hi! I'm Jango, Notch's little helper. Ask me anything about Notch: what it does, how to install it, or what you can say to it." },
];

const norm = s => s.toLowerCase().replace(/[^a-z0-9 ]+/g, " ").replace(/\s+/g, " ").trim();

/** The best built-in answer for a question, or a friendly fallback. */
export function localAnswer(question) {
  const q = " " + norm(question) + " ";
  let best = null, score = 0;
  for (const item of QA) {
    let s = 0;
    for (const k of item.k) if (q.includes(" " + norm(k) + " ") || (k.length > 4 && q.includes(norm(k)))) s += k.includes(" ") ? 3 : 2;
    if (s > score) { best = item; score = s; }
  }
  if (best && score >= 2) return best.a;
  return "Good question! I'm not sure about that one. Notch is a free island for your screen with a voice AI, media, chats, to-dos and a phone link. Try asking how to install it, what you can say to it, or whether it's safe — or open an issue on GitHub and the developer will answer.";
}
