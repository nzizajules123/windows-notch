package com.windowsnotch.island

import android.content.Context
import android.os.Handler
import android.os.Looper
import org.json.JSONArray
import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL
import java.util.concurrent.atomic.AtomicLong
import kotlin.concurrent.thread
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue

data class TextChatMessage(val id: Long, val text: String, val fromUser: Boolean)

/** Keyboard-first Gemini chat. It shares Talk's key, profile and memory, without starting the microphone. */
object TextChat {
    private const val PREFS = "text_chat"
    private const val HISTORY_KEY = "messages"
    private const val MAX_MESSAGES = 80
    private const val MODELS_URL = "https://generativelanguage.googleapis.com/v1beta/models?pageSize=200"
    private val main = Handler(Looper.getMainLooper())
    private val ids = AtomicLong(System.currentTimeMillis())
    private var loaded = false
    @Volatile private var model: String? = null
    @Volatile private var modelCandidates: List<String>? = null

    val messages = mutableStateListOf<TextChatMessage>()
    var sending by mutableStateOf(false)
        private set
    var error by mutableStateOf<String?>(null)
        private set

    @Synchronized
    fun load(context: Context) {
        if (loaded) return
        loaded = true
        val saved = runCatching {
            JSONArray(context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(HISTORY_KEY, "[]"))
        }.getOrDefault(JSONArray())
        for (i in 0 until saved.length()) {
            val item = saved.optJSONObject(i) ?: continue
            val text = item.optString("text").takeIf { it.isNotBlank() } ?: continue
            messages.add(TextChatMessage(item.optLong("id", ids.incrementAndGet()), text, item.optBoolean("user")))
        }
        while (messages.size > MAX_MESSAGES) messages.removeAt(0)
    }

    fun send(context: Context, draft: String) {
        val text = draft.trim().take(4000)
        if (text.isEmpty() || sending) return
        load(context)
        request(context.applicationContext, text, appendUser = true)
    }

    /** Retry the last failed user turn without adding a duplicate bubble. */
    fun retry(context: Context) {
        if (sending || error == null) return
        val text = messages.lastOrNull()?.takeIf { it.fromUser }?.text ?: return
        request(context.applicationContext, text, appendUser = false)
    }

    private fun request(app: Context, text: String, appendUser: Boolean) {
        if (text.isEmpty() || sending) return
        val key = Talk.key(app)
        if (key.isBlank()) {
            error = "Add your Gemini API key in Notch Island settings to start chatting."
            return
        }

        if (appendUser) {
            messages.add(TextChatMessage(ids.incrementAndGet(), text, true))
            while (messages.size > MAX_MESSAGES) messages.removeAt(0)
            persist(app)
        }
        error = null
        sending = true

        thread(name = "notch-text-chat") {
            val result = runCatching {
                generateWithFallback(key, Talk.textPrompt(app), text)
            }
            main.post {
                sending = false
                result.onSuccess { answer ->
                    messages.add(TextChatMessage(ids.incrementAndGet(), answer, false))
                    while (messages.size > MAX_MESSAGES) messages.removeAt(0)
                    Talk.remember(app, text, answer)
                    persist(app)
                    error = null
                }.onFailure { failure ->
                    error = failure.message?.take(220) ?: "Couldn't reach Gemini. Check your internet connection and try again."
                }
            }
        }
    }

    private fun persist(context: Context) {
        val saved = JSONArray()
        messages.forEach { m ->
            saved.put(JSONObject().put("id", m.id).put("text", m.text).put("user", m.fromUser))
        }
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().putString(HISTORY_KEY, saved.toString()).apply()
    }

    private fun findModels(key: String): List<String> {
        val connection = URL(MODELS_URL).openConnection() as HttpURLConnection
        connection.requestMethod = "GET"
        connection.setRequestProperty("x-goog-api-key", key)
        connection.connectTimeout = 12_000
        connection.readTimeout = 12_000
        try {
            val status = connection.responseCode
            val stream = if (status in 200..299) connection.inputStream else connection.errorStream
            val body = stream?.bufferedReader()?.use { it.readText() }.orEmpty()
            if (status !in 200..299) throw apiError(status, body)

            val available = JSONObject(body).optJSONArray("models") ?: JSONArray()
            val names = (0 until available.length()).mapNotNull { i ->
                val item = available.optJSONObject(i) ?: return@mapNotNull null
                val methods = item.optJSONArray("supportedGenerationMethods") ?: return@mapNotNull null
                if ((0 until methods.length()).none { methods.optString(it) == "generateContent" }) return@mapNotNull null
                item.optString("name").removePrefix("models/").takeIf { it.startsWith("gemini-") }
            }
            val preferred = listOf(
                "gemini-2.5-flash-lite", "gemini-3.8-flash", "gemini-3.7-flash", "gemini-3.6-flash", "gemini-3.5-flash",
                "gemini-3.1-flash-preview", "gemini-2.5-flash",
            )
            val flash = names.filter { it.contains("flash", ignoreCase = true) }
            val ordered = (preferred.filter { it in flash } + flash.filterNot { it in preferred }.sortedDescending()).distinct()
            return ordered.ifEmpty {
                names.firstOrNull()?.let(::listOf)
                    ?: throw IllegalStateException("No Gemini text model is available for this API key.")
            }
        } finally {
            connection.disconnect()
        }
    }

    private fun generateWithFallback(key: String, systemPrompt: String, text: String): String {
        val available = modelCandidates ?: findModels(key).also { modelCandidates = it }
        val attempts = (listOfNotNull(model) + available.filterNot { it == model }).take(4)
        var overloaded = false
        var lastError: GeminiHttpError? = null
        for (candidate in attempts) {
            try {
                val answer = generate(key, candidate, systemPrompt, text)
                model = candidate
                return answer
            } catch (failure: GeminiHttpError) {
                if (!failure.isTemporaryAvailabilityError) throw failure
                overloaded = true
                lastError = failure
            }
        }
        if (overloaded) {
            model = null
            modelCandidates = null // refresh the available models before the next retry
            throw IllegalStateException("Gemini's text models are busy right now. Please try again in a minute.", lastError)
        }
        throw IllegalStateException("No Gemini text model is available for this API key.")
    }

    private fun generate(key: String, model: String, systemPrompt: String, text: String): String {
        val body = JSONObject()
            .put("systemInstruction", JSONObject().put("parts", JSONArray().put(JSONObject().put("text", systemPrompt))))
            .put("contents", JSONArray().put(
                JSONObject().put("role", "user").put("parts", JSONArray().put(JSONObject().put("text", text))),
            ))
        val connection = URL("https://generativelanguage.googleapis.com/v1beta/models/${model}:generateContent").openConnection() as HttpURLConnection
        connection.requestMethod = "POST"
        connection.setRequestProperty("x-goog-api-key", key)
        connection.setRequestProperty("Content-Type", "application/json; charset=utf-8")
        connection.connectTimeout = 12_000
        connection.readTimeout = 60_000
        connection.doOutput = true
        try {
            connection.outputStream.use { it.write(body.toString().toByteArray(Charsets.UTF_8)) }
            val status = connection.responseCode
            val stream = if (status in 200..299) connection.inputStream else connection.errorStream
            val raw = stream?.bufferedReader()?.use { it.readText() }.orEmpty()
            if (status !in 200..299) throw apiError(status, raw)
            val candidates = JSONObject(raw).optJSONArray("candidates")
                ?: throw IllegalStateException("Gemini didn't return a text answer. Please try again.")
            val parts = candidates.optJSONObject(0)?.optJSONObject("content")?.optJSONArray("parts")
                ?: throw IllegalStateException("Gemini didn't return a text answer. Please try again.")
            val answer = (0 until parts.length()).mapNotNull { parts.optJSONObject(it)?.optString("text") }
                .filter { it.isNotBlank() }.joinToString("\n").trim()
            if (answer.isEmpty()) throw IllegalStateException("Gemini didn't return a text answer. Please try again.")
            return answer
        } finally {
            connection.disconnect()
        }
    }

    private class GeminiHttpError(val statusCode: Int, message: String) : IllegalStateException(message) {
        val isTemporaryAvailabilityError get() = statusCode in setOf(500, 502, 503, 504)
    }

    private fun apiError(status: Int, body: String): GeminiHttpError {
        val detail = runCatching { JSONObject(body).optJSONObject("error")?.optString("message") }.getOrNull()
        val message = when (status) {
            401, 403 -> "Gemini didn't accept this API key. Check it in Notch Island settings."
            429 -> "Gemini is busy or this key reached its usage limit. Try again shortly."
            else -> detail?.takeIf { it.isNotBlank() }?.take(180) ?: "Gemini returned an error ($status). Please try again."
        }
        return GeminiHttpError(status, message)
    }
}
