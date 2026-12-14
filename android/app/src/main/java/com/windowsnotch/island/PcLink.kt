package com.windowsnotch.island

import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothSocket
import android.content.ClipData
import android.content.ClipboardManager
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.media.AudioAttributes
import android.media.AudioManager
import android.media.MediaPlayer
import android.media.RingtoneManager
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.os.Handler
import android.os.Looper
import android.os.VibrationEffect
import android.os.Vibrator
import android.provider.MediaStore
import android.util.Base64
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import org.json.JSONObject
import java.io.BufferedReader
import java.io.ByteArrayOutputStream
import java.io.InputStreamReader
import java.io.OutputStreamWriter
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.util.UUID
import java.util.concurrent.TimeUnit
import kotlin.concurrent.thread

/**
 * The link with your PC (Windows Notch) over your home Wi-Fi: the phone finds the PC with a local broadcast, pairs once
 * with the 6-digit code the PC shows, then stays connected while the island is on. It sends the battery and
 * notifications to the PC; the PC can ring the phone ("find my phone"), send links, text and files, and send chat
 * messages through the phone's notification Reply (or its WhatsApp).
 */
object PcLink {
    const val PORT = 47830
    private const val DISCOVERY_PORT = 47831
    val BT_UUID: UUID = UUID.fromString("7d4b3f10-9e42-4c6a-b8d1-5f92a6e3c104")
    private const val PREFS = "pclink"
    private val main = Handler(Looper.getMainLooper())
    private val http = OkHttpClient.Builder().pingInterval(20, TimeUnit.SECONDS).readTimeout(0, TimeUnit.MILLISECONDS).build()
    private var app: Context? = null
    private var ws: WebSocket? = null
    @Volatile private var btSocket: BluetoothSocket? = null
    @Volatile private var btWriter: OutputStreamWriter? = null
    private val btWriteLock = Any()
    @Volatile private var running = false
    private var retryMs = 5_000L
    private var lastBattery = -1 to false
    private var lastMediaSig = ""
    @Volatile private var lastClipFromPc = ""
    @Volatile private var lastClipSent = ""
    private var clipListenerRegistered = false
    private val incoming = HashMap<String, Pair<String, ByteArrayOutputStream>>()

    /** "off" | "connecting" | "connected" — shown on the setup screen. */
    var state by mutableStateOf("off")
        private set
    var transport by mutableStateOf("")
        private set
    var pcName by mutableStateOf("")
        private set

    data class FoundPc(val name: String, val host: String, val port: Int, val bluetooth: Boolean = false)

    private fun prefs(c: Context) = c.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
    fun paired(c: Context) = prefs(c).getString("token", "").orEmpty().isNotEmpty()
    fun device() = "${Build.MANUFACTURER.replaceFirstChar { it.uppercase() }} ${Build.MODEL}"

    // ------------------------------------------------------------------ finding and pairing
    /** Asks the local network for PCs running the notch (blocking, ~2.5 s). */
    fun discover(): List<FoundPc> {
        val found = LinkedHashMap<String, FoundPc>()
        runCatching {
            DatagramSocket().use { s ->
                s.broadcast = true
                s.soTimeout = 600
                val ask = "NOTCH_DISCOVER".toByteArray()
                repeat(3) { s.send(DatagramPacket(ask, ask.size, InetAddress.getByName("255.255.255.255"), DISCOVERY_PORT)) }
                val until = System.currentTimeMillis() + 2500
                val buf = ByteArray(1024)
                while (System.currentTimeMillis() < until) {
                    val p = DatagramPacket(buf, buf.size)
                    try { s.receive(p) } catch (_: java.net.SocketTimeoutException) { continue }
                    val o = runCatching { JSONObject(String(p.data, 0, p.length)) }.getOrNull() ?: continue
                    val host = p.address.hostAddress ?: continue
                    found[host] = FoundPc(o.optString("pc", host), host, o.optInt("port", PORT))
                }
            }
        }
        return found.values.toList()
    }

    /** Lists Bluetooth-paired devices so the user can link with Windows Notch without Wi-Fi. */
    @android.annotation.SuppressLint("MissingPermission")
    fun discoverBluetooth(ctx: Context): List<FoundPc> = runCatching {
        if (Build.VERSION.SDK_INT >= 31 &&
            androidx.core.content.ContextCompat.checkSelfPermission(ctx, android.Manifest.permission.BLUETOOTH_CONNECT) != android.content.pm.PackageManager.PERMISSION_GRANTED
        ) return emptyList()
        val adapter = ctx.getSystemService(BluetoothManager::class.java)?.adapter ?: return emptyList()
        if (!adapter.isEnabled) return emptyList()
        adapter.bondedDevices.orEmpty().map { dev ->
            val label = runCatching { dev.name }.getOrNull().orEmpty().ifBlank { dev.address }
            FoundPc(name = label, host = "bt:${dev.address}", port = 0, bluetooth = true)
        }
    }.getOrDefault(emptyList())

    /** Finds PCs over both local Wi-Fi and paired Bluetooth. */
    fun discoverAll(ctx: Context): List<FoundPc> = discover() + discoverBluetooth(ctx)

    /** Pairs with the code shown on the PC (over Wi-Fi or Bluetooth). Returns null when paired, else the reason. */
    fun pair(ctx: Context, pc: FoundPc, code: String, done: (String?) -> Unit) {
        if (pc.bluetooth || pc.host.startsWith("bt:")) {
            pairBluetooth(ctx, pc, code, done)
            return
        }
        val req = Request.Builder().url("ws://${pc.host}:${pc.port}/").build()
        var answered = false
        fun finish(err: String?) { if (!answered) { answered = true; main.post { done(err) } } }
        http.newWebSocket(req, object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                webSocket.send(JSONObject().put("type", "pair").put("code", code.filter { it.isDigit() }).put("device", device()).toString())
            }
            override fun onMessage(webSocket: WebSocket, text: String) {
                val o = runCatching { JSONObject(text) }.getOrNull() ?: return
                when (o.optString("type")) {
                    "paired" -> {
                        prefs(ctx).edit().putString("token", o.optString("token")).putString("host", pc.host).putInt("port", pc.port)
                            .putString("pc", o.optString("pc", pc.name)).apply()
                        webSocket.close(1000, "paired")
                        finish(null)
                        main.post { restart(ctx) }
                    }
                    "error" -> { webSocket.close(1000, "no"); finish(o.optString("message", "The PC said no.")) }
                }
            }
            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) = finish("Couldn't reach the PC (${t.message ?: "no answer"}).")
        })
        main.postDelayed({ finish("The PC didn't answer — is Link a phone open on it?") }, 10_000)
    }

    @android.annotation.SuppressLint("MissingPermission")
    private fun pairBluetooth(ctx: Context, pc: FoundPc, code: String, done: (String?) -> Unit) {
        val addr = pc.host.removePrefix("bt:")
        thread(name = "pclink-bt-pair") {
            var sock: BluetoothSocket? = null
            try {
                val adapter = ctx.getSystemService(BluetoothManager::class.java)?.adapter
                    ?: throw IllegalStateException("Bluetooth is not available on this phone.")
                if (!adapter.isEnabled) throw IllegalStateException("Turn on Bluetooth first.")
                val dev = adapter.getRemoteDevice(addr)
                sock = dev.createRfcommSocketToServiceRecord(BT_UUID)
                sock.connect()
                val writer = OutputStreamWriter(sock.outputStream, Charsets.UTF_8)
                val reader = BufferedReader(InputStreamReader(sock.inputStream, Charsets.UTF_8))
                writer.write(JSONObject().put("type", "pair").put("code", code.filter { it.isDigit() }).put("device", device()).toString() + "\n")
                writer.flush()
                val line = reader.readLine() ?: throw IllegalStateException("The PC didn't answer over Bluetooth.")
                val o = JSONObject(line)
                when (o.optString("type")) {
                    "paired" -> {
                        prefs(ctx).edit()
                            .putString("token", o.optString("token"))
                            .putString("host", "bt:$addr")
                            .putString("bt_addr", addr)
                            .putInt("port", 0)
                            .putString("pc", o.optString("pc", pc.name))
                            .apply()
                        runCatching { sock.close() }
                        main.post { done(null); restart(ctx) }
                    }
                    "error" -> {
                        runCatching { sock.close() }
                        main.post { done(o.optString("message", "The PC said no.")) }
                    }
                    else -> {
                        runCatching { sock.close() }
                        main.post { done("Unexpected reply from PC.") }
                    }
                }
            } catch (t: Throwable) {
                runCatching { sock?.close() }
                main.post { done("Bluetooth pairing failed (${t.message ?: "is Windows Notch running with Bluetooth on?"}).") }
            }
        }
    }

    fun unpair(ctx: Context) {
        prefs(ctx).edit().clear().apply()
        stop()
    }

    // ------------------------------------------------------------------ staying connected
    fun start(ctx: Context) {
        app = ctx.applicationContext
        registerClipboardSync(ctx.applicationContext)
        if (running || !paired(ctx)) return
        running = true
        retryMs = 5_000L
        connect()
    }

    private fun registerClipboardSync(ctx: Context) {
        if (clipListenerRegistered) return
        clipListenerRegistered = true
        main.post {
            runCatching {
                val cm = ctx.getSystemService(ClipboardManager::class.java) ?: return@post
                cm.addPrimaryClipChangedListener {
                    if (!connected) return@addPrimaryClipChangedListener
                    val txt = cm.primaryClip?.getItemAt(0)?.coerceToText(ctx)?.toString()?.trim().orEmpty()
                    if (txt.isEmpty() || txt.length > 8000) return@addPrimaryClipChangedListener
                    if (txt == lastClipFromPc || txt == lastClipSent) return@addPrimaryClipChangedListener
                    lastClipSent = txt
                    clipboard(txt)
                }
            }
        }
    }

    fun restart(ctx: Context) { stop(); start(ctx) }

    fun stop() {
        running = false
        ws?.close(1000, "bye"); ws = null
        runCatching { btSocket?.close() }; btSocket = null; btWriter = null
        state = "off"
        transport = ""
    }

    private var failures = 0

    private fun connect() {
        val c = app ?: return
        if (!running) return
        val p = prefs(c)
        val host = p.getString("host", null) ?: return
        val port = p.getInt("port", PORT)
        pcName = p.getString("pc", "your PC").orEmpty()
        state = "connecting"
        if (host.startsWith("bt:")) {
            connectBluetooth(c, host.removePrefix("bt:"), p.getString("token", "").orEmpty())
            return
        }
        http.newWebSocket(Request.Builder().url("ws://$host:$port/").build(), object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                ws = webSocket
                failures = 0
                retryMs = 5_000L
                val (pct, ch) = Battery.read(c)
                lastBattery = pct to ch
                webSocket.send(JSONObject().put("type", "hello").put("token", p.getString("token", "")).put("device", device())
                    .put("battery", pct).put("charging", ch).toString())
                main.post { state = "connected"; transport = "Wi-Fi" }
            }
            override fun onMessage(webSocket: WebSocket, text: String) { runCatching { handle(c, JSONObject(text)) } }
            override fun onClosed(webSocket: WebSocket, code: Int, reason: String) = lost(webSocket)
            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) = lost(webSocket)
        })
    }

    @android.annotation.SuppressLint("MissingPermission")
    private fun connectBluetooth(c: Context, addr: String, token: String) {
        thread(name = "pclink-bt") {
            var sock: BluetoothSocket? = null
            try {
                if (Build.VERSION.SDK_INT >= 31 &&
                    androidx.core.content.ContextCompat.checkSelfPermission(c, android.Manifest.permission.BLUETOOTH_CONNECT) != android.content.pm.PackageManager.PERMISSION_GRANTED
                ) throw IllegalStateException("Bluetooth permission needed")
                val adapter = c.getSystemService(BluetoothManager::class.java)?.adapter ?: throw IllegalStateException("No Bluetooth")
                if (!adapter.isEnabled) throw IllegalStateException("Bluetooth off")
                val dev = adapter.getRemoteDevice(addr)
                sock = dev.createRfcommSocketToServiceRecord(BT_UUID)
                sock.connect()
                val writer = OutputStreamWriter(sock.outputStream, Charsets.UTF_8)
                val reader = BufferedReader(InputStreamReader(sock.inputStream, Charsets.UTF_8))
                btSocket = sock
                btWriter = writer
                failures = 0
                retryMs = 5_000L
                val (pct, ch) = Battery.read(c)
                lastBattery = pct to ch
                send(JSONObject().put("type", "hello").put("token", token).put("device", device())
                    .put("battery", pct).put("charging", ch))
                main.post { state = "connected"; transport = "Bluetooth" }
                while (running) {
                    val line = reader.readLine() ?: break
                    if (line.isBlank()) continue
                    runCatching { handle(c, JSONObject(line)) }
                }
            } catch (_: Throwable) {
                // Retry on timer below
            } finally {
                if (btSocket === sock) { btSocket = null; btWriter = null }
                runCatching { sock?.close() }
                main.post {
                    if (!running) return@post
                    state = "connecting"
                    transport = ""
                    main.postDelayed({ if (running && !connected) connect() }, retryMs)
                    retryMs = (retryMs * 2).coerceAtMost(30_000L)
                }
            }
        }
    }

    private fun lost(w: WebSocket) {
        if (ws === w) ws = null
        main.post {
            if (!running) return@post
            state = "connecting"
            transport = ""
            // the PC's address may have changed (Wi-Fi gave it a new one): look for it by name now and then
            if (++failures % 3 == 0) thread(name = "pclink-find") {
                val c = app ?: return@thread
                val name = prefs(c).getString("pc", "")
                discover().firstOrNull { it.name.equals(name, true) }?.let { prefs(c).edit().putString("host", it.host).putInt("port", it.port).apply() }
            }
            main.postDelayed({ if (running && !connected) connect() }, retryMs)
            retryMs = (retryMs * 2).coerceAtMost(60_000L)
        }
    }

    private fun send(o: JSONObject): Boolean {
        val text = o.toString()
        ws?.let { return it.send(text) }
        val w = btWriter ?: return false
        return synchronized(btWriteLock) {
            runCatching { w.write(text + "\n"); w.flush(); true }.getOrDefault(false)
        }
    }

    // ------------------------------------------------------------------ phone → PC
    fun battery(pct: Int, charging: Boolean) {
        if (lastBattery == (pct to charging)) return
        lastBattery = pct to charging
        send(JSONObject().put("type", "battery").put("battery", pct).put("charging", charging))
    }

    fun notification(app: String, title: String, text: String, chatKey: String?, canReply: Boolean) {
        if (!connected) return
        send(JSONObject().put("type", "notif").put("app", app).put("title", title).put("text", text.take(1000))
            .put("chat", chatKey ?: "").put("canReply", canReply))
    }

    fun sendText(text: String): Boolean = send(JSONObject().put("type", "text").put("text", text))

    fun clipboard(text: String): Boolean =
        connected && send(JSONObject().put("type", "clipboard").put("text", text))

    fun otp(code: String, appName: String, text: String): Boolean =
        connected && send(JSONObject().put("type", "otp").put("code", code).put("app", appName).put("text", text.take(240)))

    fun handoff(url: String, title: String = ""): Boolean =
        connected && send(JSONObject().put("type", "handoff").put("url", url).put("title", title))

    fun media(title: String, artist: String, playing: Boolean) {
        val sig = "$title|$artist|$playing"
        if (sig == lastMediaSig) return
        lastMediaSig = sig
        if (!connected) return
        send(JSONObject().put("type", "phone_media").put("title", title).put("artist", artist).put("playing", playing))
    }

    fun callState(callState: String, caller: String, number: String = "") {
        if (!connected) return
        send(JSONObject().put("type", "call_state").put("state", callState).put("caller", caller).put("number", number))
    }

    /** Sends a file to the PC in pieces (saved in Downloads\From phone there). */
    fun sendFile(name: String, bytes: ByteArray): Boolean {
        if (!connected) return false
        val id = java.util.UUID.randomUUID().toString().take(12)
        val chunk = 192 * 1024
        var off = 0
        if (bytes.isEmpty()) return send(JSONObject().put("type", "file").put("id", id).put("name", name).put("data", "").put("last", true))
        while (off < bytes.size) {
            val n = minOf(chunk, bytes.size - off)
            val ok = send(JSONObject().put("type", "file").put("id", id).put("name", name).put("size", bytes.size)
                .put("data", Base64.encodeToString(bytes, off, n, Base64.NO_WRAP)).put("last", off + n >= bytes.size))
            if (!ok) return false
            off += n
        }
        return true
    }

    val connected get() = ws != null || btWriter != null

    // ------------------------------------------------------------------ PC → phone
    private fun handle(c: Context, o: JSONObject) {
        val id = o.optString("id")
        fun answer(text: String) = send(JSONObject().put("type", "result").put("id", id).put("text", text))
        when (o.optString("type")) {
            "ring" -> main.post { Ringer.start(c) }
            "stop_ring" -> main.post { Ringer.stop() }
            "link" -> main.post {
                val u = o.optString("url")
                if (u.startsWith("http://") || u.startsWith("https://"))
                    runCatching { (IslandService.instance ?: c).startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(u)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
                Island.hint("💻 Opened a link from your PC")
            }
            "text" -> main.post {
                runCatching { c.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("From PC", o.optString("text"))) }
                Island.hint("💻 Copied from your PC: " + o.optString("text").take(40))
            }
            "file" -> receiveFile(c, o)
            "reply" -> main.post {
                val t = Island.chats.firstOrNull { it.key == o.optString("chat") }
                answer(if (t != null && t.canReply && Chats.reply(c, t, o.optString("text"))) "Sent." else "Couldn't reply: that conversation's notification is gone.")
            }
            "send_message" -> main.post {
                answer(ChatAI.deliverFromPc(c, o.optString("who"), o.optString("nickname"), o.optString("text"), o.optString("app"),
                    o.optString("instagram").ifBlank { null }, o.optString("phone").ifBlank { null }))
            }
            "call_phone" -> main.post {
                answer(ScheduledCalls.callFromPc(c, o.optString("who"), o.optString("phone")))
            }
            "schedule_call" -> main.post {
                answer(ScheduledCalls.scheduleFromPc(c, o.optString("who"), o.optString("phone"), o.optString("at_time"), o.optInt("in_minutes", 0)))
            }
            "clipboard" -> main.post {
                val txt = o.optString("text")
                if (txt.isNotEmpty()) {
                    lastClipFromPc = txt
                    runCatching { c.getSystemService(ClipboardManager::class.java)?.setPrimaryClip(ClipData.newPlainText("PC Clipboard", txt)) }
                    Island.hint("📋 Copied from PC")
                }
            }
            "handoff" -> main.post {
                val u = o.optString("url").trim()
                if (u.startsWith("http://") || u.startsWith("https://")) {
                    runCatching { (IslandService.instance ?: c).startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(u)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
                    Island.hint("✨ Continued from PC")
                    if (id.isNotEmpty()) answer("Opened on your phone.")
                } else if (id.isNotEmpty()) {
                    answer("That link wasn't valid.")
                }
            }
            "camera_snap" -> thread(name = "pclink-cam") {
                val front = o.optBoolean("front", false)
                val mode = o.optString("mode", "photo")
                val cap = CameraEye.capture(c, front)
                if (cap.jpeg != null) {
                    val stamp = java.text.SimpleDateFormat("yyyyMMdd_HHmmss", java.util.Locale.US).format(java.util.Date())
                    val prefix = if (mode.equals("document", true)) "Scan" else "PhoneCam"
                    val fname = "${prefix}_$stamp.jpg"
                    val sent = sendFile(fname, cap.jpeg)
                    answer(if (sent) "Captured $fname with your phone camera and dropped it onto your Windows Notch shelf." else "Captured the photo, but failed to send it to your PC.")
                } else {
                    answer(cap.error ?: "Couldn't capture a photo from the phone camera.")
                }
            }
            "call_action" -> main.post {
                answer(handleCallAction(c, o.optString("action"), o.optString("text"), o.optString("number")))
            }
            "phone_media_cmd" -> main.post {
                answer(handlePhoneMediaCmd(o.optString("action")))
            }
        }
    }

    @Suppress("DEPRECATION")
    private fun handleCallAction(c: Context, action: String, smsText: String, number: String): String {
        val tm = c.getSystemService(android.telecom.TelecomManager::class.java)
        val hasAnswer = androidx.core.content.ContextCompat.checkSelfPermission(c, android.Manifest.permission.ANSWER_PHONE_CALLS) == android.content.pm.PackageManager.PERMISSION_GRANTED
        return when (action.lowercase()) {
            "answer" -> {
                if (!hasAnswer) "Grant Phone Call permission on Android to answer calls remotely."
                else if (runCatching { tm?.acceptRingingCall(); true }.getOrDefault(false)) {
                    Island.hint("📞 Answered from PC")
                    "Answered the call on your phone."
                } else "Couldn't answer the call."
            }
            "decline", "end", "hangup" -> {
                if (!hasAnswer) "Grant Phone Call permission on Android to decline calls remotely."
                else if (Build.VERSION.SDK_INT >= 28 && runCatching { tm?.endCall() == true }.getOrDefault(false)) {
                    Island.hint("📞 Declined from PC")
                    "Declined the call on your phone."
                } else "Couldn't decline the call."
            }
            "silence", "mute" -> {
                val ok = if (Build.VERSION.SDK_INT >= 29 && hasAnswer) {
                    runCatching { tm?.silenceRinger(); true }.getOrDefault(false)
                } else {
                    runCatching { c.getSystemService(AudioManager::class.java)?.setStreamVolume(AudioManager.STREAM_RING, 0, 0); true }.getOrDefault(false)
                }
                if (ok) { Island.hint("🔕 Silenced ringer from PC"); "Silenced your phone's ringer." } else "Couldn't silence the ringer."
            }
            "sms" -> {
                val msg = smsText.ifBlank { "I'm busy right now, I'll call you back soon." }
                val uri = Uri.parse("smsto:" + Uri.encode(number))
                val i = Intent(Intent.ACTION_SENDTO, uri).putExtra("sms_body", msg).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                if (runCatching { (IslandService.instance ?: c).startActivity(i); true }.getOrDefault(false)) {
                    if (Build.VERSION.SDK_INT >= 28 && hasAnswer) runCatching { tm?.endCall() }
                    "Opened SMS reply on your phone with: \"$msg\""
                } else "Couldn't open SMS reply."
            }
            else -> "Unknown call action: $action"
        }
    }

    private fun handlePhoneMediaCmd(action: String): String {
        val m = Island.media
        if (action.equals("status", true)) {
            return if (m == null) "Nothing is playing on your phone right now."
            else "${if (m.playing) "Playing" else "Paused"} on your phone: \"${m.title}\"${if (m.artist.isNotBlank()) " by ${m.artist}" else ""}."
        }
        val own = Island.playerMedia != null && m == Island.playerMedia
        val tc = Island.controller?.transportControls
        return when (action.lowercase()) {
            "play" -> { if (own) NotchPlayer.playPause() else tc?.play(); "Resumed playback on your phone." }
            "pause" -> { if (own) NotchPlayer.playPause() else tc?.pause(); "Paused playback on your phone." }
            "toggle" -> { if (own) NotchPlayer.playPause() else if (m?.playing == true) tc?.pause() else tc?.play(); "Toggled playback on your phone." }
            "next" -> { if (own) NotchPlayer.next() else tc?.skipToNext(); "Skipped to next track on your phone." }
            "previous", "prev" -> { if (own) NotchPlayer.previous() else tc?.skipToPrevious(); "Went back to previous track on your phone." }
            else -> "Unknown phone media command: $action"
        }
    }

    private fun receiveFile(c: Context, o: JSONObject) {
        val id = o.optString("id")
        val (name, buf) = incoming.getOrPut(id) { o.optString("name", "file") to ByteArrayOutputStream() }
        buf.write(Base64.decode(o.optString("data"), Base64.DEFAULT))
        if (buf.size() > 100 * 1024 * 1024) { incoming.remove(id); return }
        if (!o.optBoolean("last")) return
        incoming.remove(id)
        val bytes = buf.toByteArray()
        val where = runCatching { saveDownload(c, name, bytes) }.getOrElse { "couldn't save: ${it.message}" }
        main.post { Island.hint("📥 $name from your PC · $where"); Island.react(EyeMood.Happy, 1000) }
    }

    private fun saveDownload(c: Context, name: String, bytes: ByteArray): String {
        val safe = name.replace(Regex("[\\\\/:*?\"<>|]"), "_").ifBlank { "file" }
        if (Build.VERSION.SDK_INT >= 29) {
            val v = ContentValues().apply {
                put(MediaStore.Downloads.DISPLAY_NAME, safe)
                put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS + "/Notch")
            }
            val uri = c.contentResolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, v) ?: error("no storage")
            c.contentResolver.openOutputStream(uri)!!.use { it.write(bytes) }
            return "saved in Download/Notch"
        }
        val dir = c.getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS) ?: c.filesDir
        java.io.File(dir, safe).writeBytes(bytes)
        return "saved in the app's Downloads folder"
    }
}

/** The phone's battery, as the system last reported it. */
object Battery {
    fun read(c: Context): Pair<Int, Boolean> {
        val bm = c.getSystemService(android.os.BatteryManager::class.java)
        return bm.getIntProperty(android.os.BatteryManager.BATTERY_PROPERTY_CAPACITY) to bm.isCharging
    }
}

/** "Find my phone": rings loudly with the alarm sound (even on silent) and vibrates, for 30 seconds. */
object Ringer {
    private var player: MediaPlayer? = null
    private var oldVolume = -1
    private val main = Handler(Looper.getMainLooper())

    fun start(c: Context) {
        stop()
        val am = c.getSystemService(AudioManager::class.java)
        oldVolume = am.getStreamVolume(AudioManager.STREAM_ALARM)
        am.setStreamVolume(AudioManager.STREAM_ALARM, am.getStreamMaxVolume(AudioManager.STREAM_ALARM), 0)
        val uri = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM) ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_RINGTONE)
        player = runCatching {
            MediaPlayer().apply {
                setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ALARM).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build())
                setDataSource(c, uri)
                isLooping = true
                prepare()
                start()
            }
        }.getOrNull()
        runCatching {
            c.getSystemService(Vibrator::class.java)?.vibrate(VibrationEffect.createWaveform(longArrayOf(0, 600, 400), 0))
        }
        Island.hint("📱 Your PC is looking for me! Here I am 👋")
        Island.react(EyeMood.Surprised, 3000)
        main.postDelayed({ stop(c) }, 30_000)
        appCtx = c.applicationContext
    }

    private var appCtx: Context? = null

    fun stop(c: Context? = appCtx) {
        main.removeCallbacksAndMessages(null)
        player?.let { runCatching { it.stop(); it.release() } }
        player = null
        c?.let {
            runCatching { it.getSystemService(Vibrator::class.java)?.cancel() }
            if (oldVolume >= 0) runCatching { it.getSystemService(AudioManager::class.java).setStreamVolume(AudioManager.STREAM_ALARM, oldVolume, 0) }
        }
        oldVolume = -1
    }

    val ringing get() = player != null
}
