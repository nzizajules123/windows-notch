package com.windowsnotch.island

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
import java.io.ByteArrayOutputStream
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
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
    private const val PREFS = "pclink"
    private val main = Handler(Looper.getMainLooper())
    private val http = OkHttpClient.Builder().pingInterval(20, TimeUnit.SECONDS).readTimeout(0, TimeUnit.MILLISECONDS).build()
    private var app: Context? = null
    private var ws: WebSocket? = null
    @Volatile private var running = false
    private var retryMs = 5_000L
    private var lastBattery = -1 to false
    private val incoming = HashMap<String, Pair<String, ByteArrayOutputStream>>()

    /** "off" | "connecting" | "connected" — shown on the setup screen. */
    var state by mutableStateOf("off")
        private set
    var pcName by mutableStateOf("")
        private set

    data class FoundPc(val name: String, val host: String, val port: Int)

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

    /** Pairs with the code shown on the PC. Returns null when paired, else the reason. */
    fun pair(ctx: Context, pc: FoundPc, code: String, done: (String?) -> Unit) {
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

    fun unpair(ctx: Context) {
        prefs(ctx).edit().clear().apply()
        stop()
    }

    // ------------------------------------------------------------------ staying connected
    fun start(ctx: Context) {
        app = ctx.applicationContext
        if (running || !paired(ctx)) return
        running = true
        retryMs = 5_000L
        connect()
    }

    fun restart(ctx: Context) { stop(); start(ctx) }

    fun stop() {
        running = false
        ws?.close(1000, "bye"); ws = null
        state = "off"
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
        http.newWebSocket(Request.Builder().url("ws://$host:$port/").build(), object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                ws = webSocket
                failures = 0
                retryMs = 5_000L
                val (pct, ch) = Battery.read(c)
                lastBattery = pct to ch
                webSocket.send(JSONObject().put("type", "hello").put("token", p.getString("token", "")).put("device", device())
                    .put("battery", pct).put("charging", ch).toString())
                main.post { state = "connected" }
            }
            override fun onMessage(webSocket: WebSocket, text: String) { runCatching { handle(c, JSONObject(text)) } }
            override fun onClosed(webSocket: WebSocket, code: Int, reason: String) = lost(webSocket)
            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) = lost(webSocket)
        })
    }

    private fun lost(w: WebSocket) {
        if (ws === w) ws = null
        main.post {
            if (!running) return@post
            state = "connecting"
            // the PC's address may have changed (Wi-Fi gave it a new one): look for it by name now and then
            if (++failures % 3 == 0) thread(name = "pclink-find") {
                val c = app ?: return@thread
                val name = prefs(c).getString("pc", "")
                discover().firstOrNull { it.name.equals(name, true) }?.let { prefs(c).edit().putString("host", it.host).putInt("port", it.port).apply() }
            }
            main.postDelayed({ if (running && ws == null) connect() }, retryMs)
            retryMs = (retryMs * 2).coerceAtMost(60_000L)
        }
    }

    private fun send(o: JSONObject) = ws?.send(o.toString()) ?: false

    // ------------------------------------------------------------------ phone → PC
    fun battery(pct: Int, charging: Boolean) {
        if (lastBattery == (pct to charging)) return
        lastBattery = pct to charging
        send(JSONObject().put("type", "battery").put("battery", pct).put("charging", charging))
    }

    fun notification(app: String, title: String, text: String, chatKey: String?, canReply: Boolean) {
        if (ws == null) return
        send(JSONObject().put("type", "notif").put("app", app).put("title", title).put("text", text.take(1000))
            .put("chat", chatKey ?: "").put("canReply", canReply))
    }

    fun sendText(text: String): Boolean = send(JSONObject().put("type", "text").put("text", text))

    /** Sends a file to the PC in pieces (saved in Downloads\From phone there). */
    fun sendFile(name: String, bytes: ByteArray): Boolean {
        if (ws == null) return false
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

    val connected get() = ws != null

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
