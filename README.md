<p align="center"><img src="docs/logo.png" width="128" alt="Windows Notch logo"></p>

# Windows Notch

A Dynamic-Island-style notch for Windows 10 / 11 (plus Android and Linux): a small pill with living eyes at the
top-center of the screen that expands on hover into a control center — and a voice AI you can talk to that opens apps,
finds files, explains errors on your screen, messages friends and finds your phone.

**🌐 Website: https://nzizajules123.github.io/windows-notch** · **⬇ [Download](../../releases/latest)** · Free and open
source ([MIT license](LICENSE)).

## What it does

| State | Shows |
|---|---|
| **Idle (collapsed)** | Time · **living eyes** in the middle · battery (colour by level, green shimmer + bolt when charging) · green dot when the gesture camera is watching |
| **Media playing (collapsed)** | Artwork thumbnail · time · eyes bobbing to the music · animated equalizer bars tinted with the artwork colour · battery |
| **Volume / brightness** | The pill widens: icon + label, eyes in the middle, a glowing level bar + value |
| **Internet** | Wi-Fi / Ethernet name with happy eyes when connected; sad eyes and "No internet" when it drops |
| **Notification** | The eyes jump in surprise, then the pill opens with the app, title and message |
| **Lyrics / captions on** | A live line under the pill with the current lyric or caption |
| **Hover** | Expands after a short hover (the eyes hide); closes **3 s** after the mouse leaves |

### Chats and music search

- **Chats tab**: WhatsApp, Instagram, Telegram, Messenger… messages that arrive as notifications are collected per
  conversation. Hover a message pop-up to open it straight in the reply view. **Reply** types into the notification's
  own reply box, so it's sent by the app itself. If that notification is gone, the notch looks for it in Notification
  Center; otherwise it copies your reply and opens the app so you only paste it. (Only messages that arrive while the
  notch is running are shown; it can't read your chat history.)
- **Search tab, music inside the notch**: type a song or artist and YouTube results (thumbnail, title, channel, length)
  appear as you type. Click one, or press Enter for the first, and it **plays right in the notch**, with no browser. It uses
  YouTube's official embedded player in a hidden window and shows in the Media tab with artwork, progress, controls and
  karaoke lyrics, and the other results become "up next". Videos whose owners don't allow playback outside YouTube are
  skipped automatically. Click the source chip ("YouTube · notch") in the Media tab to stop it. Results come from
  YouTube's public search page (no API key), so a YouTube page change can break them until the notch is updated.
- **Activity tab**: Claude Code sessions (project, working / done, a summary of the latest reply, read from Claude Code's
  local session files on this PC), the Claude and ChatGPT desktop apps (responding… / reply finished) and VS Code (project
  · file, busy while building). While one works, the pill says "✦ Claude Code is working on …"; when it finishes, a
  pop-up shows the summary. Click a card to switch to that app.
- **Android**: same Chats view with **reply sent through WhatsApp / Instagram's own reply action**, and a Search view whose
  results **play inside the island** in the same way.

### The eyes

Little 3D eyes: shaded eyeballs, a coloured iris (it takes the artwork colour) that slides and foreshortens as they look
around, a fixed light reflection and real eyelids. They blink, glance around, follow your mouse near the top of the
screen and bob to the music. Play with them:

- **Hover** them and they stare back with bigger pupils and a blush; hovering the eyes doesn't open the notch.
- **Click** pokes them: they squeeze shut and wiggle. Poke four times quickly and they get **angry**.
- **Double-click** makes them **wink** with heart eyes.

Faces: happy (connected, max volume, device plugged in), surprised (notification, unplugged), hearts (charger plugged in),
sleepy (muted, very dim screen, battery ≤ 15 %) and sad (internet lost, device removed).

![](docs/screenshots/eyes-zoom.png)

### The eyes talk

The eyes have expressive **eyebrows** (raised when surprised, tilted when sad or angry) and a sparkle that twinkles now and
then. They talk in little **speech bubbles** under the pill:

- **Hover** → "Hi! 👋", "Hello there!"…; **poke** → "Ouch!", "Boop! 👉", "That tickles 😆"; four quick pokes → "Stop it! 😤";
  **double-click** → "Hehe 😉".
- A time-of-day greeting when the notch starts, "Welcome back! 👋" when you unlock, "Yum, power ⚡" when you plug in,
  "Ooh, nice track 🎶", "On it! 💪" when work starts, "Done! ✅" when it finishes, "Battery's low 🥺".
- Every so often, while things are calm, a friendly nudge ("Stay hydrated 💧", "Time to stretch? 🧘").
- Turn it off with **Control → Eyes talk**.

### Notifications

Notifications are macOS-style **frosted banners** that drop out of the notch: a black droplet falls from the pill,
splats and blooms into a separate glass card floating just below it. The card shows the app's icon, its name, a bold
title and a two-line message. Hover it for the **✕** in its corner and the **Reply** / **Open <app>** buttons; while you
hover it never closes. Notifications that arrive together stack ("+2", with a card peeking out underneath). When it's
done, the card shrinks back into a droplet that rises into the notch.

With more than one waiting, the stack shows a **View all · N** badge. Click it and, like on an iPhone, the stack unfolds
into a scrolling frosted list: each card slides down out of the pile into its own place. **Show less** (or moving the
mouse away) folds it back up; **Clear** swipes them all away. Every notification is also kept in the **Alerts** tab,
even ones that arrive while the notch is open.

### To-do and reminders

The **To-do** tab is a quick task list with reminders. Type in plain words: "call mom at 5pm", "stretch in 20 min",
"pay rent tomorrow", "17:30 stand-up". The time is picked up and shown before you press Enter, or tap a chip
(+15 min, +1 hour, Tonight, Tomorrow 9:00). Due times are coloured (orange soon, red overdue). When a task is due, the
eyes jump and a reminder banner drops from the notch with **Done** and **Snooze 10 min**. It stays up for 20 seconds.
Tasks are saved in `%LOCALAPPDATA%\WindowsNotch\todo.json`.

| View all | Reminder | Alerts tab | To-do |
|---|---|---|---|
| ![](docs/screenshots/1e4-viewall.png) | ![](docs/screenshots/1e5-reminder.png) | ![](docs/screenshots/16-alerts.png) | ![](docs/screenshots/17-todo.png) |

The frosted glass is a heavily blurred picture of what's behind the card, taken as it appears, so it works on any
Windows build. Windows' own blur draws a square box on some builds.

### The open notch floats

When it opens, the island lets go of the screen edge: it drops a little, rounds all four corners and sits on frosted
glass washed with the colours of whatever is playing.

### Holiday mode, glow and flying screenshots

- **Holiday mode 🎄** follows the calendar. Through December: snow drifts out of the notch now and then, Jango wears a
  Santa hat and a scarf, and once a day the notch counts down ("🎄 18 days to Christmas!", "🎅 Merry Christmas!"). After
  Christmas: a party hat, "🎆 4 days to 2027!", a 10-second countdown at 23:59:50 on 31 December and fireworks out of
  the pill at midnight. **Control → 🎄 Holiday** turns it off.
- **Voice orb 🔮**: while you talk to the notch, a glowing rainbow orb sits just left of the pill. The colours swirl
  inside it, it swells with your voice, and it ripples while the notch answers. **Control → 🔮 Orb**.
- **A sky inside the notch 🌦️**: the closed pill shows the real weather where you are. The sun travels across it from
  sunrise to sunset, and the moon and stars come out at night. Clouds drift, rain falls, snow drifts, fog rolls and
  wind streaks past, with thunder flashes in a storm. In December, Christmas snow falls inside the pill too. Ask
  "what's the weather?", or "set my weather city to Kigali" if the location is wrong. **Control → 🌦️**.
- **Screenshots fly into the notch 📸**: take one (Win+Shift+S, Win+PrtScn) and it pops up with a flash, flies into
  the notch and lands on your shelf, ready to drag into a chat or email. **Control → 📸 Shots**.

### Standby clock

Windows' real lock screen runs on a protected desktop that no app can draw on, so the notch can't show there. Instead,
after 5 minutes away (or **Control → Standby clock**) it shows a lock-screen-style clock on **every monitor**: soft glowing
aurora waves drifting over black (in the album art's colours while music plays), a big stacked clock with Jango asleep
beside it (or the sleepy eyes), the date and battery, and a now-playing card with previous / play / next. Nothing of
what was on your screens shows through. Notifications that arrive meanwhile stack up like on a phone: the newest in
full, the one before on a line underneath, then "6 more from Slack, Yelp, and LinkedIn". Move the mouse or press a key and Jango wakes up and the scene slides away. It never covers a fullscreen video.
Turn the automatic clock off with the switch next to the button.

The privacy, standby and break screens also show the **weather, big**: a realistic sun crossing the sky through the
day, the moon in its real phase with a starfield at night, drifting clouds, rain with splashes, snow at different depths,
wind, fog and thunderstorms with lightning. In December they get a **Christmas scene**: a string of twinkling lights
across the top, a decorated tree with a glowing star and presents, and a snowbank (switch it off with Control → 🎄).

**Privacy screen:** open it yourself any time with the lock button at the top of the open notch, **Control → Privacy
screen**, or **Ctrl+Alt+P** from anywhere. Opened this way it stays up when the mouse moves (so a bumped desk doesn't
reveal your screen); swipe up, click or press any key to return. Ctrl+Alt+P again also closes it. Ask the voice AI for an
away message and it shows on the screen: "privacy on, say I'm in a meeting until 3:30".

### Look

When small, the island is a little floating frosted capsule showing just the time, the eyes and battery %; when open it is dark smoked glass, with smooth rounded corners. Gradients are kept to a
minimum: flat colours, glass tiles and soft glows. (Windows' own blur can be tried with `"SystemBlur": true` in settings,
but some Windows builds draw it as a square box.)

### Plug-in animations

| Charger plugged in | Charger unplugged | USB / device |
|---|---|---|
| ![](docs/screenshots/1f-charging.png) | ![](docs/screenshots/1g-unplugged.png) | ![](docs/screenshots/1h-usb.png) |
| The battery fills, the bolt bursts in, green rings ripple and the % counts up | The bolt shrinks away, the level settles and the time left is shown | A cable slides in, the icon plugs in with a spark and a badge shows the type (drive, phone, audio, keyboard, mouse, camera…). Removing it slides the icon out |

| Idle | Happy | Volume | Wi-Fi | Notification |
|---|---|---|---|---|
| ![](docs/screenshots/1-collapsed.png) | ![](docs/screenshots/1b-eyes-happy.png) | ![](docs/screenshots/1c-hud-volume.png) | ![](docs/screenshots/1d-hud-wifi.png) | ![](docs/screenshots/1e-notification.png) |

Running jobs (Claude Code, terminal builds…) are listed in the **Activity** tab. They only show in the small pill if
you turn on **Show in pill** there.

Expanded tabs:

- **Media**: big artwork, title/artist, seekable progress bar, previous/play/next. Click the source chip to switch between Chrome, Spotify, VLC and so on. **Lyrics** shows time-synced lyrics (automatic for Spotify, from LRCLIB). **CC** shows live captions for YouTube, Chrome or any audio, using Windows 11 Live Captions with its window hidden.
- **Apps**: every open window (VS Code, VLC, Terminal, Chrome…). Click to switch to it; hover and press ✕ to close it.
- **Shelf**: drag files, folders or text onto the notch to keep them. Double-click to open, drag out to use, right-click to show in Explorer. Saved between restarts.
- **Control**: Lock · Sleep · Restart · Shut down, the hand-gesture switch, clap control, and Start with Windows.

### The eyes speak 🔊

Control → **Voice** makes the eyes say their speech bubbles out loud: greetings, reactions to pokes, nudges, charger
messages. **Four claps 👏👏👏👏** switch the voice on or off (with Claps on), and it tells you so.

- Click the voice chip to paste an **ElevenLabs API key** (it starts with `sk_`) and a voice ID; **Test** plays a sample.
  The key is stored encrypted for your Windows account on this PC only. It's never put in the code or the releases.
- Without a key, the notch uses the voice built into Windows.
- Each phrase is made once and kept in `%APPDATA%\WindowsNotch\voice`, so the usual lines use ElevenLabs credits only the first time.
- It stays quiet while music plays, so it never talks over your song.

### Talk with the notch 🎙 (Gemini Live)

A real spoken conversation: click the **mic** in the header, press **Ctrl+Alt+T**, or **clap four times**. The notch
greets you, and you just talk.
- **How it answers:** Gemini listens, answers out loud in its own voice (Kore by default; Puck, Aoede, Charon and others
  in the setup), and notices when you stop speaking.
- **Captions:** both sides are captioned live in the pill (🗣 you, ✨ the notch), and the eyes bob while it speaks.
- **Ending it:** click the stop button or press Ctrl+Alt+T again. It also ends by itself after about a minute of
  silence, or when the PC locks.
- **Echo:** while it speaks, your mic is muted, so it never hears and answers itself through the speakers. Claps are
  ignored while the notch is talking.
- **Setup:** add a Gemini API key from aistudio.google.com in the voice setup (the voice chip in Control). It's stored
  encrypted on this PC only. With a Gemini key, four claps start and stop the conversation; without one, they switch
  the speaking voice on and off.
**Ask it to do things.** While you talk, the notch can act on your PC:

| Say something like | It will |
|---|---|
| "Open VS Code", "open Spotify", "open the start menu" | open the app (anything in the Start menu, including Store apps), or bring it to the front if it's already open |
| "Close Chrome", "close Notepad", "what's open?" | close open apps (like clicking their X, so they can still ask to save) or list them |
| "Put on privacy", "privacy off", "privacy on, say I'm at lunch" | show or hide the privacy screen (big clock on every monitor), with an optional away message |
| (highlight text) "Make this more polite", "fix the grammar", "translate this to French", "shorter" | rewrites the highlighted text right where it is (Ctrl+Z undoes it) |
| "What did I miss?", "catch me up" | sums up the notifications that came in while you were away, people first |
| "Make it snow", "show me fireworks", "confetti!" | plays snow, fireworks or confetti out of the notch |
| "Play Calm Down by Rema", "play some lofi beats" | find it on YouTube and play it in the notch's player |
| "Pause", "next song", "go back" | control whatever is playing |
| "What's playing?" | tell you the song |
| "Search for flights to Kigali", "open github.com" | search the web or open a site in your browser |
| "Remind me to call mom at 5pm" | add it to the to-do list, with a reminder |
| "Lock my PC" | lock the PC |
| "Write a letter to my landlord about the leaking tap and save it on my Desktop" | write it and save it as a Word file (or .txt, .md, code…) in the folder you name, then open it |
| "Open that file", "open my Documents" | open a file or folder |
| "Open my CV", "find the PDF I downloaded yesterday", "open what I was working on" | search your files by name or type (Desktop, Documents, Downloads, Pictures, OneDrive, other drives) or your recent files, and open the right one |
| "What's this error?", "help me with this", "read this for me" | look at your screen and answer from what it sees |
| "Turn the volume down", "mute", "brightness to 60" | change the sound volume or the screen brightness |
| "Turn off Wi-Fi", "Bluetooth on", "dark mode" | flip Wi-Fi, Bluetooth, or dark / light mode |
| "Open Bluetooth settings", "open Windows Update", "Task Manager" | open any Settings page or system tool |
| "Snap Chrome to the left", "maximize this", "show the desktop" | arrange windows |
| "Type 'see you at 5' in WhatsApp", "press ctrl+s" | type text or press shortcuts in the app in front (or the one named) |
| "Read what I copied", "copy this address" | read or fill the clipboard |
| "Take a screenshot" | save one in Pictures\Screenshots |
| "Why is my PC slow?", "how much space is left?" | check CPU, memory, disks, battery, Wi-Fi and the apps using the most memory |
| "Chrome is frozen, force close it" | force-close a stuck app (never Windows' own processes) |
| "Install VLC" | install an app with winget, in a window you can see, after you confirm |
| "Restart", "shut down", "sleep", "sign out", "cancel!" | do it behind the notch's countdown, which you (or "cancel") can stop |
| "Empty the recycle bin" | tell you how much is in it, and empty it only after you say yes |

It chains actions by itself for bigger jobs ("open Notepad and write a shopping list" → opens it, types the list, saves).

**Watch and help 👀.** "Watch my screen while I code", "check my homework as I go": the notch looks at your screen every few
seconds (only when it changed) and speaks up when something is clearly wrong — *"You have a SyntaxError on line 10:
the bracket after sum(numbers isn't closed"* — in the chat if you're talking, else as a bubble and a card. Minor or
uncertain things are ignored and it never repeats itself. "Stop watching" ends it; it stops by itself after an hour
(or the time you said) and while the PC is locked. The screenshots go to Gemini only while watch mode is on.

**Your phone, linked 📱💻** (with Notch Island for Android, same Wi-Fi). Pair once: **Control → Phone** shows a 6-digit
code; in the phone app, **Link with your PC → Find my PC**, then type the code.
- The phone's battery shows on the Phone chip, with a heads-up when it's low or full.
- The phone's notifications pop up on the PC, and its chats land in the Chats tab — reply from the PC and it's sent
  through the phone's own Reply.
- **"Find my phone"** makes it ring loudly (even on silent) and vibrate for 30 seconds.
- "Send this file / link to my phone" (files land in Download/Notch); on the phone, Share → **Send to PC** (files land in
  Downloads\From phone).
- The AI can message people through the phone's WhatsApp — still only after you've said yes.
- Private by design: only devices on your local network, only with the key made when you paired; nothing goes through
  the internet. Windows may ask to allow Notch on private networks the first time.

**It chats for you 💬** (Windows and Android). Give people nicknames and talk naturally:
- "My mom is Mukamana Alice on WhatsApp, I call her Mama" → saved. Also works with an Instagram username or a phone number.
- "Tell Mama I'll be home late" → it reads the message back — *"To Mama on WhatsApp: 'I'll be home late tonight.' Send it?"* —
  and sends only after you say yes. Change the words and it reads the new version back again.
- "What did Bro say?", "who wrote to me?" → it reads the latest messages.
- **How it's sent:** through the chat notification's own Reply box (any personal WhatsApp / Instagram / Telegram account,
  for people who wrote to you while the notch was on). Otherwise it opens their chat — WhatsApp with the message typed in,
  Instagram with it copied — and you press send.
- **Instagram Business / Creator accounts** can also connect Instagram's official API (Control → voice setup → Instagram
  access token, from your own Meta app with `instagram_business_basic` + `instagram_business_manage_messages`, and
  "Allow access to messages" on in Instagram's Connected tools). Then DMs arrive in the Chats tab even without
  notifications and replies go straight through Instagram. Meta's rules apply: without App Review the app can only
  message people who have a role on it, and you can only reply to people who wrote to you first.
- Nicknames stay on your device (`%APPDATA%\WindowsNotch\contacts.json` on Windows).

**It writes for you.** Letters, emails, essays, CVs, notes, lists, code: say what you need and where to save it
(Desktop, Documents, Downloads, a sub-folder like "Documents\Letters", or a full path like "D:\School"). Word files are
made directly, no Office needed. It never overwrites a file unless you ask (it saves a "(2)" copy instead), never writes
into Windows or Program Files, and never creates programs or scripts (.exe, .bat, .ps1…).

**It gets to know you 👋.** In your first chats the notch introduces itself and asks:
- your name;
- what you'd like to call it (give it any name you like);
- what you enjoy doing.

After that it calls you by name and remembers your hobbies; tell it anything new any time. All of this is kept on this
PC only (`%APPDATA%\WindowsNotch\profile.json`).
- **"Hey <its name>"** starts a conversation, like "Hey Zuri". Windows' offline speech recognizer listens only for
  that phrase ("hey / hi / okay / hello" plus the name, or "Notch"), so nothing is recorded or sent anywhere.
- **It starts chats too:** now and then (at most 3 a day, 9:00–21:00, only when you're at the PC and nothing is playing
  or full screen) it greets you and shares something about one of your hobbies, or a "this day in history" fact, then
  keeps the conversation going.
- **Fresh news** uses Google Search when your Gemini key's plan allows it; otherwise it falls back to what Gemini knows.
- Both can be switched off in the voice setup.

**Healthy breaks ☕.** Switch on **Control → Breaks**. After 2 hours of using the PC you get a 5-minute break.
- **How it counts:** only time you actually use the PC counts. Being away from it counts as rest, and 5 minutes away
  resets the timer.
- **Before the break:** a minute before, the notch says so; you can take **"5 more minutes"** once.
- **During the break:** a break screen covers the PC with a countdown and ideas (stretch, water, rest your eyes). It
  can't be closed early: clicks, keys and Alt+F4 are blocked. Each time you try, it shakes a warning and the notch says
  something about it, more firmly each time.
- **The notch keeps you company:** with a Gemini key it starts a live chat by itself and stays with you for the whole
  break. It won't end the break early, however nicely you ask.
- **Emergency only:** hold **Ctrl+Shift+E for 5 seconds**. The next break then comes after 30 minutes.
- **By voice:** "when's my next break?", "take a break now", "breaks every 90 minutes", "make breaks 10 minutes".
- **Breaks you ask for:** "give me a 20-minute break now", or "at 15:00, give me a 15-minute break" (any length from 1 to
  120 minutes). These work even with automatic breaks off. Once a break has started or been planned, it can't be
  cancelled, by you or by the notch; only the emergency keys end one.
- The Breaks row shows the time until your next break, or the planned one.

**Reminders that talk.** When a to-do is due, the notch starts a live chat by itself (or speaks up in the one you're
having), tells you the task, gives two or three ideas or first steps, and offers to help, for example by writing
something for it. It stays quiet while the PC is locked. Switch it off in the voice setup:
"Talk to me when a to-do is due".

**Music and talking together.** After "play …" the chat stays open: say "stop it", "next song" or just keep talking.
While you talk, the notch's own music plays quieter, and only your voice (clearly louder than the music) is passed
to Gemini, so it doesn't answer the lyrics. With music on, the chat stays open for up to 15 quiet minutes.
Gemini ends each connection after about 10 minutes, so the notch reconnects and carries on the same conversation.

**It remembers, and keeps you on track.**
- **Recent chats:** the last 300 exchanges are kept, and the most recent ones are part of every chat, so "what were
  we talking about?" works.
- **Long-term notes:** when you mention a goal, plan, project, deadline or something you agreed on ("my maths exam is
  on 15 December"), the notch saves a short note. It keeps those notes in mind in every chat and follows up ("how did
  the exam go?"). Finished notes are removed.
- **Older chats:** it searches them when you ask ("what did we say about my birthday plan?").
- **Where it's kept:** `%APPDATA%\WindowsNotch\talk-memory.json` and `talk-notes.json`, on this PC only.
  "Forget our conversations" clears everything.
Restart and shut down are deliberately not voice actions; they stay on the buttons and gestures.
### Lyrics on the lock screen

When a song with synced lyrics plays, the big-clock lock / privacy screen shows the lyrics in the middle: the line being
sung large and glowing, with the lines before and after dimmed. They move along with the song.
### Camera hand gestures

| Gesture (hand **close** to the camera, held ~1 s) | Action |
|---|---|
| ✊ Closed fist | **Lock** the PC |
| 🖐 Open palm | **Restart**, after a 5-second countdown you can cancel |
| ✊ during a countdown | **Cancel** the restart / shutdown |

- **Camera preview** (Control → Hand gestures → *Camera preview*): a small always-on-top window with the live camera,
  the tracked hand skeleton, the recognised gesture and a "move closer" meter. Close it any time; gestures keep working.
  The camera image is never saved or sent anywhere.
- "Near the camera only": the hand has to fill about 30 % of the frame (`MinHandSize`), so people in the background are ignored.
- The camera is released while the PC is locked, and gestures are never acted on from the lock screen.

**Two gesture engines.** The notch picks one automatically:

| Engine | Used when | Notes |
|---|---|---|
| **Python** (recommended) | Python 3.9–3.12 with `opencv-python` + `mediapipe` installed | Reads the camera through DirectShow, cleans the picture (stripe removal, denoise, exposure fix) before detection. Best for cheap or noisy webcams. |
| Built-in | otherwise | MediaPipe in a hidden WebView2. Nothing to install. |

Install the Python engine's packages once:

```bash
py -3.12 -m pip install -r python/requirements.txt
```

Check your camera's picture quality with `python python/camera_probe.py` (lower `stripes` / `colnoise` is better).

### Clap control (no camera needed)

For PCs whose camera can't see hands well: Control → Gestures & claps → **Claps 👏** listens with the microphone.
It works on its own, or together with the camera gestures. Switch on either one, or both.

| Claps | Action |
|---|---|
| 👏👏 Two claps | **Lock** the PC |
| 👏👏👏 Three claps | **Restart**, after the countdown you can cancel |
| 👏👏 during a countdown | **Cancel** the restart / shutdown |

- Clap in a steady rhythm, about half a second apart. The pill shows each clap it hears.
- Ignored while your hands are on the keyboard or mouse (so typing never locks the PC), while music or a video plays,
  for a few seconds after unlocking, and on the lock screen. The microphone is released while the PC is locked.
- Talking, knocks, music and applause (four or more claps) don't count. Sound is analysed live and never recorded.
- Needs **Settings → Privacy → Microphone → "Let desktop apps access your microphone"**.

## Download

Grab `WindowsNotch-v*-win-x64.zip` from the [Releases](../../releases) page, unzip it anywhere and run `WindowsNotch.exe`.
It's self-contained: no .NET install needed.

### Automatic updates

The notch keeps itself up to date. 90 seconds after it starts (then every 6 hours) it looks for a newer release on
GitHub, downloads it, and checks it against the SHA-256 fingerprint GitHub publishes for that file. A banner says
**Update ready** with an **Update now** button; otherwise it installs by itself the next time you're away (3 minutes
idle, nothing playing): the island retracts, the new files are copied in, and it comes back on the new version with an
**Updated to vX ✨** banner. Your settings, shelf and to-dos are kept.

**Control → Auto-update** turns the automatic part off; the chip next to it shows your version and checks or installs on
click. A copy that can't replace its own files (in a protected folder like Program Files, or a developer build) just
tells you a new version is out and links to the download.

## Android: Notch Island

The same island for Android phones (Android 8+), in [`android/`](android): a pill around your front camera hole with
the 3D eyes, the droplet launch intro, now-playing media (artwork, progress, controls, karaoke lyrics from LRCLIB),
notification pop-ups with the app's icon, and charging / volume animations.

**Install:** download `NotchIsland-v*.apk` from [Releases](../../releases) and open it on your phone (allow installing
from your browser or file manager when asked). Then open **Notch Island** and:

1. **Turn on the island**: Settings → Accessibility → Notch Island → On. It only draws the island and doesn't read your
   screen. On Android 13+ a sideloaded app's accessibility switch is greyed out at first. Open *App info → ⋮ →
   Allow restricted settings* and try again.
2. **Allow media & notifications**: Notification access → Notch Island → On.

**Small phones (Android Go, 2–3 GB)** such as the Tecno Pop 10C, Itel A-series or Samsung Galaxy A0x work too:
- Android Go has no Notification access, so step 2 isn't needed there: once the island is on, it shows what's playing
  and your notifications through its accessibility service.
- **Lite mode** switches on by itself: the hidden YouTube player only loads when you play a song (and is freed a minute
  after you stop), idle animations rest, and pictures are kept small.

Tap the island to open it, tap outside to close it. Tap the big eyes in the open view to poke them, or double-tap them to wink.

The small pill shows the time, the eyes and battery %, on smoked glass tinted with the colour of what's playing. While
music plays the eyes step aside for the artwork and equaliser, and the current lyric line runs under the pill.

- **Alerts**: every notification is kept here. When several arrive together the pop-up shows **View all · N**; tap it
  and the stack unfolds into a list, card by card, like on an iPhone. **Clear all** swipes them away.
- **To-do**: type tasks in plain words ("call mom at 5pm", "stretch in 20 min", "pay rent tomorrow") or tap a quick
  time. When one is due, the eyes jump and a ringing reminder drops from the island with **Done** and **Snooze 10 min**.
- **Search**: YouTube songs play right inside the island.
- **Clap control 👏** (switch on the setup screen): clap twice to **lock the phone**, three times to open the **power
  menu**. Android doesn't let apps restart the phone, so that step is yours. It uses the microphone (you're asked
  once) and shows a small "Listening for claps" notification. Claps are ignored while music plays, during calls and
  when the phone is locked. Nothing is recorded.
  **Four claps** start or end a live chat.
- **Talk with Notch 🎙** (Gemini Live): paste a free Gemini key from aistudio.google.com on the setup screen, then tap
  the **mic** at the end of the open island's tabs, or clap four times. Talk normally; captions run under the pill.
  - **Text chat ✍️**: tap the keyboard icon beside the mic to write to Notch and read its reply in a softly animated panel under the island. It uses the same Gemini key, profile and conversation memory, and does not start the microphone.
  - **Things you can ask:** open apps ("open WhatsApp"), play music ("play some Afrobeats" plays in the island), pause,
    skip, "what's playing?", search the web, open a website, add a to-do with a reminder, go to the home screen, or lock
    the phone.
  - **It controls the phone too:** "volume to 50", "flashlight on", "open Wi-Fi settings", "go back", "show my
    notifications", "take a screenshot", "wake me up at 6:30", "set a timer for 10 minutes", "call 0788 123 456" (opens
    the dialer), "why is my phone slow?" (battery, memory, storage).
  - **Music:** the chat stays open while music plays, so you can say "stop it". Other apps' music is turned down while
    the notch speaks.
  - **Memory:** it remembers earlier chats; "forget our conversations" clears them.
  - **Android limits:** it can't close other apps (it goes to the home screen instead), or restart the phone.
  - **Where things are kept:** the key and the memory stay in the app on your phone.
- **Voice 🔊**: the eyes read their speech bubbles out loud with your phone's own voice.
- **It gets to know you** (same as on Windows): it asks your name, asks you to give it a name, learns your hobbies, and
  now and then starts a chat with hobby news or a bit of history. **Reminders talk:** when a to-do is due it starts a
  chat, says the task and gives ideas.
- **Writes for you**: letters, notes, essays, code. It saves them as Word or text files in Documents/Notch, Download
  or a folder you name, then opens them.
- **Privacy screen**: "put on privacy" covers the phone with a big clock; tap to go back.
- **The sky 🌦️** (switch on the setup screen): the small pill shows the real weather where you are. The sun crosses it
  from sunrise to sunset, the moon (in its real phase) and stars come out at night, and clouds, rain, snow, fog, wind
  and thunder follow the weather. The privacy and break screens show it big. Ask "what's the weather?", or "set my
  weather city to Kigali" if the place is wrong. It uses Open-Meteo and needs no location permission.
- **Holiday mode 🎄** (switch on the setup screen): in December, snow falls in the island, the privacy and break screens
  get a string of twinkling Christmas lights, a decorated tree with presents and a snowbank, and the island counts down
  ("🎄 18 days to Christmas!"). At New Year it counts the last 10 seconds, then fireworks burst out of the island.
- **Healthy breaks ☕** (switch on the setup screen): after 2 hours of screen time, a 5-minute break screen you can't
  close early. The island keeps you company in a live chat and warns you if you try to leave. Emergency only: press
  and hold the screen for 5 seconds.
- No wake phrase on Android: Android has no way for an app to listen for one word in the background without a large
  speech model. Use the mic button or four claps.
- **Automatic updates**: the app checks GitHub every few hours. When a new version is out it downloads it, checks it
  against GitHub's fingerprint, and shows **Update ready**. Tap **Install** and confirm in Android's installer.
  The first time, Android asks you to allow Notch Island to install updates.

Build it yourself with JDK 17 and the Android SDK (platform 35): `cd android` then `gradlew assembleRelease`.

## Linux: Notch for Linux

The notch for Linux desktops (Ubuntu, Debian, Fedora, Arch, openSUSE…), in [`linux/`](linux): Python + GTK 3.
- **The pill:** a small island at the top of the screen with the time, the living eyes and a battery icon. While music
  plays it shows the album cover, equalizer bars and the current lyric line (LRCLIB), tinted in the cover's colour.
- **Hover to open** (icon tabs, like on Windows):
  - **Media:** what's playing in Spotify, Firefox, Chrome, VLC or any MPRIS player, and songs the notch plays itself:
    big cover, title, a seekable progress bar, previous / play / next, a three-line lyrics stage, and a YouTube search
    that plays in the background with mpv (or in the browser).
  - **To-do:** tasks in plain words, with reminders (late ones in red).
  - **Apps:** every open window with its icon: switch to it or close it, or type an app's name to open it.
  - **Talk:** start or stop a chat, see what was said, and what the notch remembers about you (forget a note with ✕).
  - **Control:** lock, sleep, restart and shut down (with a countdown), and switches.
- **Talk with the notch** (Gemini Live): the Talk tab, or four claps. It's the same as on Windows:
  - it opens, switches to and closes apps, plays and controls music (turned down while you talk), searches, adds
    to-dos, and writes documents (.docx or text) to the folder you name;
  - it shows the privacy screen and locks the PC (then the chat ends);
  - it knows your name and hobbies, remembers your chats and notes, and starts chats now and then;
  - long chats carry on past Gemini's 10-minute connection limit;
  - when you switch it off it stays off: nothing restarts it for a while (no echo, no double press, no chat on its own
    within 45 minutes);
  - due to-dos start a conversation.
- **Healthy breaks**, plus breaks you ask for, now or at a set time. The break screen can't be closed early (emergency
  only: hold Ctrl+Shift+E for 5 s).
- **Claps 👏:** two claps lock, four start a chat. Ignored while you type, while music plays, or while the notch talks.
- **The sky 🌦️** (Control switch): the pill shows the real weather. The sun crosses it through the day, the moon and
  stars come out at night, and clouds, rain, snow, fog, wind and thunder follow the weather. The privacy and break
  screens show it big. Ask "what's the weather?" or "set my weather city to …".
- **Holiday mode 🎄** (Control switch): in December, snow falls in the pill, the privacy and break screens get twinkling
  Christmas lights, a decorated tree and a snowbank, and the notch counts down to Christmas and New Year, with fireworks
  at midnight.
- **Automatic updates** from the `linux-v…` GitHub releases, checked against their SHA-256.

**Install:** download `NotchLinux-v*.tar.gz` from [Releases](../../releases), unpack it, and run:

```bash
bash notch-linux/install.sh
```

It installs the few packages it needs (Python GObject, GTK 3, python3-websockets, pulseaudio-utils, wmctrl; mpv and
yt-dlp if available), adds Notch to your apps menu, starts it at login and starts it now. `uninstall.sh` removes it.
Your settings, to-dos and memory stay in `~/.config/notch` and `~/.local/share/notch`, readable only by you.

**Desktops:** the island runs as an X11 window, so it can sit at the top of the screen and stay above other windows.
On Wayland desktops (GNOME and KDE on Ubuntu, Fedora…) it runs through XWayland automatically. There are no hand
gestures and no "Hey <name>" wake phrase on Linux yet.

## iPhone: Notch Island for iOS

The island for iPhone (iOS 16.2+), in [`ios/`](ios). It lives in your **Dynamic Island**: when you leave the app, the
eyes and battery stay up top. Long-press it to see what's playing and your next to-do with a live countdown (also shown on
the lock screen).

- In the app, the island is a pill with the time, the eyes and battery, and the lyric line while music plays. Tap it for:
  - **Music**: what's playing in the Music app, with controls and synced lyrics from LRCLIB.
  - **To-do**: tasks with reminders, which arrive as normal iPhone notifications.
  - **Control**: the privacy screen, clap control, the Dynamic Island switch and Eyes talk.
- **Clap control 👏**: clap twice for the **privacy screen** (and twice again to leave it). Clap three times to
  **play/pause** music.
- **Privacy screen**: a big clock over a blur.

What iOS doesn't allow, so the iPhone version can't do it:
- lock or restart the phone (so claps work only while the app is open);
- read other apps' notifications;
- see what Spotify or YouTube are playing (only the Music app);
- draw over other apps (the Dynamic Island is the way to stay on screen).

**Install:** download `NotchIsland-iOS-v*-unsigned.ipa` from [Releases](../../releases) and install it with
[AltStore](https://altstore.io) or [Sideloadly](https://sideloadly.io), which sign it with your own Apple ID. With a free
Apple ID the app has to be refreshed every 7 days.

The `.ipa` is built on GitHub's Mac runners by [`.github/workflows/ios.yml`](.github/workflows/ios.yml). To build it
yourself on a Mac: `brew install xcodegen`, then `cd ios && xcodegen generate`, and open `NotchIsland.xcodeproj`.

## Build from source

```bash
dotnet build -c Release
```

Then start `bin\Release\net8.0-windows10.0.19041.0\WindowsNotch.exe`. Use **Control → Start with Windows** to have it start at sign-in.

Requirements: Windows 10 2004+ (Windows 11 22H2+ for captions), .NET 8 runtime, and the WebView2 runtime, which comes with Windows 11.
Gestures need **Settings → Privacy → Camera → "Let desktop apps access your camera"** turned on, plus internet the first
time to download the MediaPipe model (about 8 MB, cached afterwards). Captions: if nothing appears, press **Win + Ctrl + L** once to finish Live Captions setup.

## Settings

`%APPDATA%\WindowsNotch\settings.json`:

```json
{
  "GesturesEnabled": true,
  "ClapsEnabled": false,       // clap control through the microphone
  "MinHandSize": 0.30,          // raise to require the hand even closer
  "HoldMs": 900,                // how long to hold a gesture
  "PowerCountdownSec": 5,
  "CollapseDelaySec": 3,
  "LyricsEnabled": true,
  "CaptionsEnabled": false,
  "HideInFullscreen": true      // fades out over fullscreen video (still opens on hover)
}
```

Logs, including each gesture that fired: `%APPDATA%\WindowsNotch\notch.log`.

## Known limits

- **It can't appear on the lock screen.** Windows draws the lock and PIN screen on a separate secure desktop that normal apps aren't allowed to draw on. Only Windows itself or a signed credential provider can. The notch is back as soon as you unlock.
- Media info comes from Windows' media controls. VLC 3.x doesn't report there (VLC 4 does), but VLC still shows in **Apps**.
- Lyrics depend on LRCLIB having the song. Spotify doesn't offer a public lyrics API.
