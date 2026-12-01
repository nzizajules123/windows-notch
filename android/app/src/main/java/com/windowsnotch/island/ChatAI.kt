package com.windowsnotch.island

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.SystemClock
import org.json.JSONArray
import org.json.JSONObject

/**
 * The AI chats for you on the phone: "tell Mama I'm on my way", "what did Bro say?". Nicknames map to people; messages
 * go out through the chat notification's own Reply action (WhatsApp, Instagram, Telegram… — any personal account),
 * else the person's chat is opened with the message ready. Nothing is sent before the user heard the exact message and
 * said yes: the code enforces that, not only the prompt.
 */
object ChatAI {
    private const val PREFS = "contacts"
    private var pending: Triple<String, String, Long>? = null   // who, text, valid until (elapsedRealtime)

    private val PKGS = mapOf(
        "whatsapp" to "com.whatsapp", "instagram" to "com.instagram.android", "telegram" to "org.telegram.messenger",
        "messenger" to "com.facebook.orca", "signal" to "org.thoughtcrime.securesms",
    )

    // ------------------------------------------------------------------ nicknames
    data class Contact(val nickname: String, val name: String, val app: String, val instagram: String?, val phone: String?)

    private fun norm(s: String) = s.lowercase().replace("@", "").replace(Regex("[^\\p{L}\\p{N} ]"), " ").replace(Regex("\\s+"), " ").trim()

    fun contacts(c: Context): List<Contact> = runCatching {
        val a = JSONArray(c.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString("list", "[]"))
        (0 until a.length()).map { i ->
            val o = a.getJSONObject(i)
            Contact(o.optString("nickname"), o.optString("name"), o.optString("app"), o.optString("instagram").ifBlank { null }, o.optString("phone").ifBlank { null })
        }
    }.getOrDefault(emptyList())

    private fun save(c: Context, list: List<Contact>) {
        val a = JSONArray()
        list.forEach { a.put(JSONObject().put("nickname", it.nickname).put("name", it.name).put("app", it.app).put("instagram", it.instagram ?: "").put("phone", it.phone ?: "")) }
        c.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().putString("list", a.toString()).apply()
    }

    fun find(c: Context, who: String): Contact? {
        val w = norm(who); if (w.isEmpty()) return null
        val all = contacts(c)
        return all.firstOrNull { norm(it.nickname) == w }
            ?: all.firstOrNull { norm(it.name) == w || (it.instagram != null && norm(it.instagram) == w) }
            ?: all.firstOrNull { w.length >= 3 && (norm(it.nickname).contains(w) || norm(it.name).contains(w)) }
    }

    private fun resolve(c: Context, who: String, app: String): Pair<Contact?, ChatThread?> {
        val k = find(c, who)
        val names = listOfNotNull(k?.name, k?.instagram, k?.nickname, who).filter { it.isNotBlank() }.map { norm(it) }
        val wantApp = app.ifBlank { k?.app.orEmpty() }
        val pool = Island.chats.filter { wantApp.isBlank() || it.app.equals(wantApp, true) }
        for (n in names) {
            val t = pool.firstOrNull { norm(it.title) == n } ?: pool.firstOrNull { n.length >= 3 && (norm(it.title).contains(n) || n.contains(norm(it.title))) }
            if (t != null) return k to t
        }
        return k to null
    }

    // ------------------------------------------------------------------ tools
    private fun str(d: String) = JSONObject().put("type", "STRING").put("description", d)
    private fun choice(d: String, vararg v: String) = JSONObject().put("type", "STRING").put("description", d).put("enum", JSONArray(v.toList()))
    private fun tool(name: String, desc: String, vararg p: Pair<String, JSONObject>, required: List<String> = emptyList()): JSONObject {
        val o = JSONObject().put("name", name).put("description", desc)
        if (p.isNotEmpty()) {
            val props = JSONObject(); p.forEach { (k, v) -> props.put(k, v) }
            val params = JSONObject().put("type", "OBJECT").put("properties", props)
            if (required.isNotEmpty()) params.put("required", JSONArray(required))
            o.put("parameters", params)
        }
        return o
    }

    fun tools(): List<JSONObject> = listOf(
        tool("send_message", "Send a chat message for the user to a person (WhatsApp, Instagram, Telegram, Messenger…). 'who' can be a nickname the user gave (\"Mama\", \"Bro\"), a name, or an Instagram username. ALWAYS two steps: first call it without confirmed — nothing is sent, you get the exact message back; read it to the user word for word with who it goes to and ask \"Send it?\". Only after a clear yes call it again with the SAME who and text and confirmed=true. Write the message in the user's voice (first person), in the language they'd use with that person.",
            "who" to str("Who it's for: nickname, name or Instagram username"), "text" to str("The exact message to send"),
            "app" to choice("Which app, if the user said (else leave out)", "WhatsApp", "Instagram", "Telegram", "Messenger", "Signal"),
            "confirmed" to JSONObject().put("type", "BOOLEAN").put("description", "true only after the user heard this exact message and said yes"),
            required = listOf("who", "text")),
        tool("read_messages", "Read the latest messages from someone (e.g. 'what did Mama say?'). Only messages that arrived as notifications while the island was on.",
            "who" to str("Nickname, name or Instagram username"), required = listOf("who")),
        tool("list_chats", "Who wrote recently (unread first) and the nicknames the user has saved."),
        tool("remember_contact", "Save a nickname for a person so the user can say 'tell Mama…': e.g. 'Mama is Mukamana Alice on WhatsApp', 'Bro is @kevin_rw on Instagram'. Save the name exactly as it shows in that app's chats/notifications.",
            "nickname" to str("What the user calls them, e.g. Mama"), "name" to str("Their name as it shows in the chat app"),
            "app" to choice("Where they chat", "WhatsApp", "Instagram", "Telegram", "Messenger", "Signal"),
            "instagram_username" to str("Instagram username without @ (optional)"), "phone" to str("Phone number with country code, for WhatsApp (optional)"),
            required = listOf("nickname")),
        tool("forget_contact", "Remove a saved nickname.", "nickname" to str("The nickname"), required = listOf("nickname")),
    )

    /** Null = not one of these actions. Runs on the main thread. */
    fun act(ctx: Context, name: String, a: JSONObject): String? = when (name) {
        "remember_contact" -> {
            val nick = a.optString("nickname").trim()
            if (nick.isEmpty()) "A nickname is needed." else {
                val list = contacts(ctx).toMutableList()
                val old = list.firstOrNull { norm(it.nickname) == norm(nick) }
                list.remove(old)
                val ig = a.optString("instagram_username").trim().trimStart('@').ifBlank { old?.instagram }
                val phone = a.optString("phone").filter { it.isDigit() || it == '+' }.ifBlank { old?.phone }
                val k = Contact(nick, a.optString("name").trim().ifBlank { old?.name ?: ig ?: nick }, a.optString("app").trim().ifBlank { old?.app.orEmpty() }, ig, phone)
                list.add(k); save(ctx, list)
                "Saved: \"${k.nickname}\" is ${k.name}" + (if (k.app.isNotBlank()) " on ${k.app}" else "") +
                    (k.instagram?.let { " (@$it)" } ?: "") + (k.phone?.let { " ($it)" } ?: "") + "."
            }
        }
        "forget_contact" -> {
            val w = norm(a.optString("nickname")); val list = contacts(ctx)
            val keep = list.filterNot { norm(it.nickname) == w || norm(it.name) == w }
            save(ctx, keep); if (keep.size < list.size) "Forgot that nickname." else "No such nickname."
        }
        "list_chats" -> {
            val recent = Island.chats.take(10).map { t -> "${t.title} (${t.app}${if (t.unread > 0) ", ${t.unread} unread" else ""}): \"${t.messages.lastOrNull()?.text.orEmpty()}\"" }
            val nicks = contacts(ctx).map { "${it.nickname} = ${it.name}${if (it.app.isNotBlank()) " on ${it.app}" else ""}" }
            (if (recent.isEmpty()) "No chats since the island started." else "Recent chats:\n" + recent.joinToString("\n")) +
                (if (nicks.isEmpty()) "\nNo nicknames saved yet." else "\nNicknames: " + nicks.joinToString("; "))
        }
        "read_messages" -> {
            val (k, t) = resolve(ctx, a.optString("who"), "")
            if (t == null) "No messages from ${k?.name ?: a.optString("who")} since the island started (it only sees chats that arrive as notifications)."
            else {
                t.unread = 0
                val fmt = java.text.SimpleDateFormat("HH:mm", java.util.Locale.getDefault())
                "Latest with ${t.title} on ${t.app}:\n" + t.messages.takeLast(8).joinToString("\n") { m -> "[${fmt.format(java.util.Date(m.time))}] ${if (m.mine) "You" else m.from}: ${m.text}" }
            }
        }
        "send_message" -> send(ctx, a)
        else -> null
    }

    private fun send(ctx: Context, a: JSONObject): String {
        val who = a.optString("who").trim(); val text = a.optString("text").trim(); val app = a.optString("app").trim()
        if (text.isEmpty()) return "The message is empty."
        val (k, t) = resolve(ctx, who, app)
        if (k == null && t == null)
            return "I don't know who \"$who\" is yet: no chat from them since the island started and no nickname saved. Ask the user for their name exactly as it shows in WhatsApp / Instagram (or their Instagram username, or phone number for WhatsApp), save it with remember_contact, then try again."
        val label = k?.let { if (norm(it.nickname) == norm(it.name)) it.name else "${it.nickname} (${it.name})" } ?: t!!.title
        val route = when {
            t?.canReply == true -> t.app
            k?.phone != null && (app.isBlank() || app.equals("WhatsApp", true)) && (k.app.isBlank() || k.app.equals("WhatsApp", true)) -> "WhatsApp"
            k?.instagram != null -> "Instagram"
            else -> t?.app ?: app.ifBlank { k?.app?.ifBlank { null } ?: "their chat app" }
        }
        val key = norm(k?.nickname ?: t?.title ?: who)
        val p = pending
        val ok = a.optBoolean("confirmed") && p != null && p.third > SystemClock.elapsedRealtime() && p.first == key && p.second == text
        if (!ok) {
            pending = Triple(key, text, SystemClock.elapsedRealtime() + 180_000)
            return "NOT SENT YET. Ready to send to $label on $route: \"$text\". Read this exact message to the user and ask if you should send it. " +
                "Only after a clear yes, call send_message again with the same who and text and confirmed=true. If they want changes, call it again (unconfirmed) with the new text."
        }
        pending = null
        // 1) the notification's own Reply action
        if (t != null && t.canReply && Chats.reply(ctx, t, text)) { Island.react(EyeMood.Happy, 1000); return "Sent to $label on ${t.app}." }
        // 2) open their chat with the message ready
        copy(ctx, text)
        fun open(u: String) = runCatching { (IslandService.instance ?: ctx).startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(u)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.isSuccess
        if (k?.phone != null && (app.isBlank() || app.equals("WhatsApp", true)) && (k.app.isBlank() || k.app.equals("WhatsApp", true))) {
            val digits = k.phone.filter { it.isDigit() }
            if (open("https://wa.me/$digits?text=" + Uri.encode(text))) return "Opened WhatsApp with the message to $label typed in: the user just presses send."
        }
        if (k?.instagram != null && open("https://ig.me/m/" + Uri.encode(k.instagram)))
            return "Opened the Instagram chat with @${k.instagram} and copied the message: the user pastes it and presses send."
        val pkg = t?.pkg ?: PKGS[(app.ifBlank { k?.app.orEmpty() }).lowercase()]
        pkg?.let { ctx.packageManager.getLaunchIntentForPackage(it) }?.let { runCatching { (IslandService.instance ?: ctx).startActivity(it.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } }
        return "Couldn't send it directly (their notification is gone). I copied the message and opened the app: open the chat with $label, paste and send. " +
            "Tip: saving their phone number (WhatsApp) or Instagram username with remember_contact lets me open the right chat next time."
    }

    /**
     * A message the PC's AI asks the phone to send. The user already heard it and said yes on the PC, so it goes out:
     * through the chat's notification Reply, else WhatsApp / Instagram open with it ready. Starts with "I don't know"
     * when the phone can't place the person (the PC then tries its own ways).
     */
    fun deliverFromPc(ctx: Context, who: String, nickname: String, text: String, app: String, instagram: String?, phone: String?): String {
        if (text.isBlank()) return "The message is empty."
        var (k, t) = resolve(ctx, nickname.ifBlank { who }, app)
        if (t == null && nickname.isNotBlank()) t = resolve(ctx, who, app).second
        val name = k?.name ?: who
        if (t != null && t.canReply && Chats.reply(ctx, t, text)) { Island.react(EyeMood.Happy, 1000); return "Sent to $name on ${t.app}." }
        val ph = phone ?: k?.phone
        val ig = instagram ?: k?.instagram
        copy(ctx, text)
        fun open(u: String) = runCatching { (IslandService.instance ?: ctx).startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(u)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.isSuccess
        if (ph != null && (app.isBlank() || app.equals("WhatsApp", true)) && open("https://wa.me/${ph.filter { it.isDigit() }}?text=" + Uri.encode(text)))
            return "Opened WhatsApp on the phone with the message to $name typed in: the user presses send on the phone."
        if (ig != null && open("https://ig.me/m/" + Uri.encode(ig)))
            return "Opened the Instagram chat with @$ig on the phone and copied the message: the user pastes it and presses send there."
        return "I don't know how to reach $name from the phone (no recent chat from them, no WhatsApp number or Instagram username saved)."
    }

    private fun copy(ctx: Context, text: String) = runCatching {
        ctx.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("Notch", text))
    }
}
