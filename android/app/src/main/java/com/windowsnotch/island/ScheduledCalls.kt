package com.windowsnotch.island

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.provider.ContactsContract
import androidx.core.content.ContextCompat
import org.json.JSONArray
import org.json.JSONObject
import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale
import java.util.UUID

/**
 * Lets the user tell the Notch AI to call someone now or at a scheduled time
 * (e.g. "at 5 PM, call my mother", "in 20 minutes, call Mama").
 *
 * Looks up numbers from ChatAI's saved nicknames/contacts, Android Contacts (when READ_CONTACTS
 * is granted), or a spoken phone number. Uses ACTION_CALL when CALL_PHONE is granted, otherwise
 * opens the dialer (ACTION_DIAL) ready to call.
 */
object ScheduledCalls {
    private const val PREFS = "scheduled_calls"

    data class Entry(
        val id: String,
        val who: String,
        val number: String,
        val at: Long,
        val fired: Boolean = false,
    )

    private fun str(d: String) = JSONObject().put("type", "STRING").put("description", d)
    private fun int(d: String) = JSONObject().put("type", "INTEGER").put("description", d)
    private fun tool(
        name: String,
        desc: String,
        vararg params: Pair<String, JSONObject>,
        required: List<String> = emptyList(),
    ): JSONObject {
        val o = JSONObject().put("name", name).put("description", desc)
        if (params.isNotEmpty()) {
            val props = JSONObject()
            params.forEach { (k, v) -> props.put(k, v) }
            val p = JSONObject().put("type", "OBJECT").put("properties", props)
            if (required.isNotEmpty()) p.put("required", JSONArray(required))
            o.put("parameters", p)
        }
        return o
    }

    fun tools(): List<JSONObject> = listOf(
        tool(
            "call_contact",
            "Call a person right now by nickname, contact name, or phone number (e.g. 'call my mother', 'call Mama').",
            "who" to str("Nickname, contact name, or phone number"),
            "phone" to str("Optional phone number if the user gave it directly"),
            required = listOf("who"),
        ),
        tool(
            "schedule_call",
            "Schedule a phone call for a specific time (e.g. 'at 17:00 call my mother', 'in 15 minutes call Mama'). At that time the Notch automatically places the call or opens the dialer.",
            "who" to str("Nickname, contact name, or phone number to call"),
            "at_time" to str("24-hour HH:mm time (today, or tomorrow if that time already passed)"),
            "in_minutes" to int("Or: how many minutes from now"),
            "phone" to str("Optional phone number if the user gave it directly"),
            required = listOf("who"),
        ),
        tool("list_scheduled_calls", "List upcoming scheduled calls."),
        tool(
            "cancel_scheduled_call",
            "Cancel a scheduled call by person name/nickname, or 'all' to cancel all.",
            "match" to str("Name/nickname of the person, or 'all'"),
            required = listOf("match"),
        ),
    )

    // ------------------------------------------------------------------ storage
    private fun load(ctx: Context): MutableList<Entry> = runCatching {
        val arr = JSONArray(ctx.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString("items", "[]"))
        (0 until arr.length()).map { i ->
            val o = arr.getJSONObject(i)
            Entry(
                id = o.optString("id"),
                who = o.optString("who"),
                number = o.optString("number"),
                at = o.optLong("at"),
                fired = o.optBoolean("fired"),
            )
        }.toMutableList()
    }.getOrDefault(mutableListOf())

    private fun save(ctx: Context, list: List<Entry>) {
        val arr = JSONArray()
        list.forEach {
            arr.put(
                JSONObject()
                    .put("id", it.id)
                    .put("who", it.who)
                    .put("number", it.number)
                    .put("at", it.at)
                    .put("fired", it.fired),
            )
        }
        ctx.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().putString("items", arr.toString()).apply()
    }

    // ------------------------------------------------------------------ phone number lookup
    private fun cleanPhone(raw: String): String =
        raw.filter { it.isDigit() || it == '+' || it == '*' || it == '#' }

    private fun resolveNumber(ctx: Context, who: String, explicitPhone: String): Pair<String, String>? {
        val direct = cleanPhone(explicitPhone)
        if (direct.length >= 3) return who.ifBlank { direct } to direct

        val whoClean = cleanPhone(who)
        if (whoClean.length >= 5 && who.none { it.isLetter() }) return whoClean to whoClean

        // 1. Check Notch's saved contacts/nicknames (ChatAI)
        val saved = ChatAI.find(ctx, who)
        if (saved?.phone != null && cleanPhone(saved.phone).length >= 3) {
            return saved.nickname.ifBlank { saved.name } to cleanPhone(saved.phone)
        }

        // 2. Check Android Contacts if READ_CONTACTS is granted
        if (ContextCompat.checkSelfPermission(ctx, Manifest.permission.READ_CONTACTS) == PackageManager.PERMISSION_GRANTED) {
            val queries = listOfNotNull(saved?.name, saved?.nickname, who)
                .map { it.trim() }
                .filter { it.isNotEmpty() }
                .distinct()
            for (q in queries) {
                val found = lookupAndroidContact(ctx, q)
                if (found != null) return found
            }
        }
        return null
    }

    private fun lookupAndroidContact(ctx: Context, query: String): Pair<String, String>? = runCatching {
        val q = query.lowercase().trim()
        val cr = ctx.contentResolver
        val cursor = cr.query(
            ContactsContract.CommonDataKinds.Phone.CONTENT_URI,
            arrayOf(
                ContactsContract.CommonDataKinds.Phone.DISPLAY_NAME,
                ContactsContract.CommonDataKinds.Phone.NUMBER,
            ),
            null,
            null,
            null,
        ) ?: return null
        var best: Pair<String, String>? = null
        var bestScore = 0
        cursor.use { c ->
            val nameIdx = c.getColumnIndex(ContactsContract.CommonDataKinds.Phone.DISPLAY_NAME)
            val numIdx = c.getColumnIndex(ContactsContract.CommonDataKinds.Phone.NUMBER)
            while (c.moveToNext()) {
                val name = c.getString(nameIdx)?.trim().orEmpty()
                val num = cleanPhone(c.getString(numIdx).orEmpty())
                if (name.isEmpty() || num.length < 3) continue
                val low = name.lowercase()
                val score = when {
                    low == q -> 100
                    low.startsWith(q) -> 80
                    low.contains(q) -> 60
                    q.length >= 3 && q.contains(low) -> 40
                    else -> 0
                }
                if (score > bestScore) {
                    bestScore = score
                    best = name to num
                }
            }
        }
        best
    }.getOrNull()

    // ------------------------------------------------------------------ placing calls
    private fun placeCall(ctx: Context, label: String, number: String): Boolean {
        val starter: Context = IslandService.instance ?: ctx
        val canCall = ContextCompat.checkSelfPermission(ctx, Manifest.permission.CALL_PHONE) == PackageManager.PERMISSION_GRANTED
        val action = if (canCall) Intent.ACTION_CALL else Intent.ACTION_DIAL
        val intent = Intent(action, Uri.parse("tel:" + Uri.encode(number))).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        return runCatching {
            starter.startActivity(intent)
            Island.hint("${if (canCall) "Calling" else "Dialing"} $label 📞")
            true
        }.getOrDefault(false)
    }

    // ------------------------------------------------------------------ periodic tick from IslandService
    fun tick(ctx: Context) {
        val now = System.currentTimeMillis()
        val list = load(ctx)
        var changed = false
        for (i in list.indices) {
            val e = list[i]
            if (!e.fired && e.at <= now) {
                list[i] = e.copy(fired = true)
                changed = true
                placeCall(ctx, e.who, e.number)
            }
        }
        if (changed) {
            // Prune fired entries older than 24 hours
            val keep = list.filter { !it.fired || now - it.at < 24 * 3600_000L }
            save(ctx, keep)
        }
    }

    // ------------------------------------------------------------------ time parsing
    private fun parseTimeMillis(rawTime: String, inMinutes: Int): Long? {
        if (inMinutes > 0) return System.currentTimeMillis() + inMinutes * 60_000L
        val t = rawTime.trim().lowercase(Locale.getDefault())
        if (t.isEmpty()) return null
        // Supports "17:30", "5:30", "17:30:00", "5:30 pm", "5pm", "5 am"
        val m = Regex("^(\\d{1,2})(?::(\\d{2}))?(?::\\d{2})?\\s*(am|pm)?$").find(t) ?: return null
        var h = m.groupValues[1].toIntOrNull() ?: return null
        val min = m.groupValues[2].toIntOrNull() ?: 0
        val ampm = m.groupValues[3]
        if (ampm == "pm" && h in 1..11) h += 12
        else if (ampm == "am" && h == 12) h = 0
        if (h !in 0..23 || min !in 0..59) return null
        return Calendar.getInstance().apply {
            set(Calendar.HOUR_OF_DAY, h)
            set(Calendar.MINUTE, min)
            set(Calendar.SECOND, 0)
            set(Calendar.MILLISECOND, 0)
            if (timeInMillis <= System.currentTimeMillis()) add(Calendar.DAY_OF_YEAR, 1)
        }.timeInMillis
    }

    // ------------------------------------------------------------------ PC-triggered calls
    fun callFromPc(ctx: Context, who: String, phone: String): String =
        act(ctx, "call_contact", JSONObject().put("who", who).put("phone", phone))
            ?: "Couldn't place the call."

    fun scheduleFromPc(ctx: Context, who: String, phone: String, atTime: String, inMinutes: Int): String =
        act(
            ctx,
            "schedule_call",
            JSONObject()
                .put("who", who)
                .put("phone", phone)
                .put("at_time", atTime)
                .put("in_minutes", inMinutes),
        ) ?: "Couldn't schedule the call."

    // ------------------------------------------------------------------ tool execution
    fun act(ctx: Context, name: String, a: JSONObject): String? {
        val fmt = SimpleDateFormat("HH:mm", Locale.getDefault())
        return when (name) {
            "call_contact" -> {
                val who = a.optString("who").trim()
                val phone = a.optString("phone").trim()
                val resolved = resolveNumber(ctx, who, phone)
                    ?: return "I don't have a phone number for \"$who\" yet. Tell me their number and I can save it with remember_contact and call them."
                val canCall = ContextCompat.checkSelfPermission(ctx, Manifest.permission.CALL_PHONE) == PackageManager.PERMISSION_GRANTED
                if (placeCall(ctx, resolved.first, resolved.second)) {
                    if (canCall) "Calling ${resolved.first} (${resolved.second})."
                    else "Opened the dialer for ${resolved.first} (${resolved.second}) — press call (or grant Phone permission for automatic calling)."
                } else {
                    "Couldn't start the phone app."
                }
            }
            "schedule_call" -> {
                val who = a.optString("who").trim()
                val phone = a.optString("phone").trim()
                val resolved = resolveNumber(ctx, who, phone)
                    ?: return "I don't have a phone number for \"$who\" yet. Ask the user for their phone number so I can schedule the call."
                val at = parseTimeMillis(a.optString("at_time"), a.optInt("in_minutes", 0))
                    ?: return "I need a time (like 17:30 or 5:30 PM) or a number of minutes from now."
                val list = load(ctx)
                list.add(Entry(UUID.randomUUID().toString(), resolved.first, resolved.second, at, fired = false))
                save(ctx, list)
                Island.react(EyeMood.Happy, 1000)
                "Scheduled a call to ${resolved.first} (${resolved.second}) at ${fmt.format(Date(at))}."
            }
            "list_scheduled_calls" -> {
                val upcoming = load(ctx).filter { !it.fired }.sortedBy { it.at }
                if (upcoming.isEmpty()) "No calls are scheduled."
                else upcoming.joinToString("\n") { "- ${it.who} (${it.number}) at ${fmt.format(Date(it.at))}" }
            }
            "cancel_scheduled_call" -> {
                val m = a.optString("match").trim()
                val list = load(ctx)
                val keep = if (m.equals("all", true)) list.filter { it.fired }
                else list.filter { it.fired || !it.who.contains(m, true) }
                val removed = list.size - keep.size
                save(ctx, keep)
                if (removed == 0) "No scheduled call matched \"$m\"." else "Cancelled $removed scheduled call(s)."
            }
            else -> null
        }
    }
}
