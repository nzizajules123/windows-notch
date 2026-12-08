package com.windowsnotch.island

import android.content.Context
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder
import java.util.Calendar
import kotlin.concurrent.thread

enum class Sky { Clear, PartlyCloudy, Cloudy, Fog, Rain, Snow, Thunder }

/** What the sky looks like now: the weather, wind, how far the sun (or at night the moon) is across its path 0..1. */
data class SkyNow(val sky: Sky, val windy: Boolean, val f: Float, val night: Boolean)

/**
 * The weather where you are, for the little sky in the island and the big one on the privacy and break screens.
 * From Open-Meteo (free, no key), every 15 minutes. Where you are: the city you set ("set my weather city to Kigali"),
 * else a rough city-level guess from your internet connection (no location permission needed).
 */
object Weather {
    var sky by mutableStateOf(Sky.Clear); private set
    var windy by mutableStateOf(false); private set
    var tempC by mutableStateOf(Double.NaN); private set
    var windKmh = 0.0; private set
    var place = ""; private set
    var sunrise = 0L; private set
    var sunset = 0L; private set
    var nextSunrise = 0L; private set
    var updated by mutableStateOf(0L); private set
    val hasData get() = updated > 0

    private var where: Triple<Double, Double, String>? = null
    private var whereFor: String? = null
    private var busy = false

    private fun prefs(c: Context) = c.getSharedPreferences("island", Context.MODE_PRIVATE)
    fun enabled(c: Context) = prefs(c).getBoolean("weather", true)
    fun city(c: Context): String? = prefs(c).getString("weather_city", null)
    fun setEnabled(c: Context, on: Boolean) = prefs(c).edit().putBoolean("weather", on).apply()
    fun setCity(c: Context, city: String?) {
        prefs(c).edit().apply { if (city.isNullOrBlank()) remove("weather_city") else putString("weather_city", city.trim()) }.apply()
        where = null
    }

    /** The sky right now, or null before the first forecast (or with the weather switched off). */
    fun now(c: Context): SkyNow? {
        if (!hasData || !enabled(c)) return null
        val t = System.currentTimeMillis()
        if (t in sunrise..sunset) return SkyNow(sky, windy, ((t - sunrise).toFloat() / (sunset - sunrise)).coerceIn(0f, 1f), false)
        val from = if (t > sunset) sunset else sunset - 86_400_000L
        val to = if (t > sunset) nextSunrise else sunrise
        return SkyNow(sky, windy, ((t - from).toFloat() / (to - from).coerceAtLeast(1)).coerceIn(0f, 1f), true)
    }

    /** Fetches the forecast in the background (at most one at a time); [done] runs on that thread. */
    fun refresh(c: Context, done: (() -> Unit)? = null) {
        if (busy || !enabled(c)) { done?.invoke(); return }
        busy = true
        val city = city(c)
        thread(name = "weather") {
            try {
                if (where == null || whereFor != (city ?: "")) { where = locate(city); whereFor = city ?: "" }
                val w = where ?: return@thread
                val url = "https://api.open-meteo.com/v1/forecast?latitude=%.3f&longitude=%.3f".format(java.util.Locale.US, w.first, w.second) +
                    "&current=temperature_2m,weather_code,wind_speed_10m,is_day&daily=sunrise,sunset&forecast_days=2&timezone=auto"
                val j = JSONObject(get(url))
                val cur = j.getJSONObject("current")
                tempC = cur.getDouble("temperature_2m")
                windKmh = cur.getDouble("wind_speed_10m")
                sky = fromCode(cur.getInt("weather_code"))
                windy = windKmh >= 25
                val daily = j.getJSONObject("daily")
                val rises = daily.getJSONArray("sunrise"); val sets = daily.getJSONArray("sunset")
                sunrise = local(rises.getString(0)); sunset = local(sets.getString(0))
                nextSunrise = if (rises.length() > 1) local(rises.getString(1)) else sunrise + 86_400_000L
                place = w.third
                updated = System.currentTimeMillis()
            } catch (e: Exception) {
                android.util.Log.w("Weather", "refresh: ${e.message}")
            } finally {
                busy = false
                done?.invoke()
            }
        }
    }

    /** "2026-12-08T06:05" (the place's own local time, which is the phone's) → epoch ms. */
    private fun local(s: String): Long {
        val d = s.substringBefore('T').split('-'); val h = s.substringAfter('T').split(':')
        return Calendar.getInstance().apply {
            set(d[0].toInt(), d[1].toInt() - 1, d[2].toInt(), h[0].toInt(), h[1].toInt(), 0); set(Calendar.MILLISECOND, 0)
        }.timeInMillis
    }

    fun fromCode(c: Int) = when (c) {
        0 -> Sky.Clear
        1, 2 -> Sky.PartlyCloudy
        3 -> Sky.Cloudy
        45, 48 -> Sky.Fog
        in 51..67, in 80..82 -> Sky.Rain
        in 71..77, 85, 86 -> Sky.Snow
        in 95..99 -> Sky.Thunder
        else -> Sky.Cloudy
    }

    fun describe(): String = when (sky) {
        Sky.Clear -> "clear and sunny"
        Sky.PartlyCloudy -> "partly cloudy"
        Sky.Cloudy -> "cloudy"
        Sky.Fog -> "foggy"
        Sky.Rain -> "raining"
        Sky.Snow -> "snowing"
        Sky.Thunder -> "stormy (thunder)"
    } + if (windy) " and windy" else ""

    private fun locate(city: String?): Triple<Double, Double, String>? {
        if (!city.isNullOrBlank()) runCatching {
            val r = JSONObject(get("https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + URLEncoder.encode(city, "UTF-8"))).optJSONArray("results")
            if (r != null && r.length() > 0) {
                val p = r.getJSONObject(0)
                return Triple(p.getDouble("latitude"), p.getDouble("longitude"), p.optString("name", city))
            }
        }
        return runCatching {
            val r = JSONObject(get("https://ipapi.co/json/"))
            Triple(r.getDouble("latitude"), r.getDouble("longitude"), r.optString("city", ""))
        }.getOrNull()
    }

    private fun get(url: String): String {
        val c = URL(url).openConnection() as HttpURLConnection
        c.connectTimeout = 10_000; c.readTimeout = 12_000
        c.setRequestProperty("User-Agent", "NotchIsland-Weather")
        return c.inputStream.bufferedReader().use { it.readText() }.also { c.disconnect() }
    }
}

/**
 * Holiday mode, following the calendar: 1–26 December is Christmas (snow in the island, the big Christmas scene on the
 * privacy and break screens, "18 days to Christmas!"), 27 December – 1 January is New Year (gold lights, "4 days to
 * 2027!", a countdown at 23:59:50 on 31 December and fireworks at midnight).
 */
object Holiday {
    private fun prefs(c: Context) = c.getSharedPreferences("island", Context.MODE_PRIVATE)
    fun enabled(c: Context) = prefs(c).getBoolean("holiday", true)
    fun setEnabled(c: Context, on: Boolean) = prefs(c).edit().putBoolean("holiday", on).apply()

    /** "christmas", "newyear" or "" for a day. */
    fun season(cal: Calendar = Calendar.getInstance()): String {
        val m = cal.get(Calendar.MONTH); val d = cal.get(Calendar.DAY_OF_MONTH)
        return when {
            m == Calendar.DECEMBER && d <= 26 -> "christmas"
            (m == Calendar.DECEMBER && d >= 27) || (m == Calendar.JANUARY && d == 1) -> "newyear"
            else -> ""
        }
    }

    fun active(c: Context) = enabled(c) && season().isNotEmpty()

    fun greeting(cal: Calendar = Calendar.getInstance()): String? {
        val m = cal.get(Calendar.MONTH); val d = cal.get(Calendar.DAY_OF_MONTH); val y = cal.get(Calendar.YEAR)
        return when {
            m == Calendar.DECEMBER && d <= 23 -> "🎄 ${25 - d} days to Christmas!"
            m == Calendar.DECEMBER && d == 24 -> "🎄 It's Christmas Eve! 🎁"
            m == Calendar.DECEMBER && d == 25 -> "🎅 Merry Christmas! 🎄"
            m == Calendar.DECEMBER && d == 26 -> "🎁 Hope you had a lovely Christmas!"
            m == Calendar.DECEMBER && d <= 30 -> "🎆 ${32 - d} days to ${y + 1}!"
            m == Calendar.DECEMBER && d == 31 -> "🎆 Last day of $y! See you in ${y + 1} ✨"
            m == Calendar.JANUARY && d == 1 -> "🎉 Happy New Year $y! 🎆"
            else -> null
        }
    }

    private var countingDown = false

    /** Called every 15 s by the island: the day's greeting (once), and the New Year countdown and fireworks. */
    fun tick(c: Context) {
        if (!enabled(c)) return
        val cal = Calendar.getInstance()
        val today = "%d-%02d-%02d".format(cal.get(Calendar.YEAR), cal.get(Calendar.MONTH) + 1, cal.get(Calendar.DAY_OF_MONTH))
        if (season(cal).isNotEmpty() && prefs(c).getString("holiday_greeted", "") != today) {
            prefs(c).edit().putString("holiday_greeted", today).apply()
            greeting(cal)?.let { Island.hint(it) }
            if (cal.get(Calendar.MONTH) == Calendar.JANUARY && cal.get(Calendar.DAY_OF_MONTH) == 1) Celebrate.fireworks(c, 9)
        }
        // the last minute of the year: count down, then fireworks
        if (!countingDown && cal.get(Calendar.MONTH) == Calendar.DECEMBER && cal.get(Calendar.DAY_OF_MONTH) == 31 &&
            cal.get(Calendar.HOUR_OF_DAY) == 23 && cal.get(Calendar.MINUTE) >= 59) {
            countingDown = true
            val midnight = Calendar.getInstance().apply { add(Calendar.DAY_OF_MONTH, 1); set(Calendar.HOUR_OF_DAY, 0); set(Calendar.MINUTE, 0); set(Calendar.SECOND, 0); set(Calendar.MILLISECOND, 0) }.timeInMillis
            val main = android.os.Handler(android.os.Looper.getMainLooper())
            for (s in 10 downTo 1) main.postAtTime({ Island.hint("🎆  $s") }, android.os.SystemClock.uptimeMillis() + (midnight - s * 1000L - System.currentTimeMillis()))
            main.postAtTime({
                val y = Calendar.getInstance().get(Calendar.YEAR)
                Island.hint("🎆 Happy New Year $y! 🎉")
                Celebrate.fireworks(c, 14)
                prefs(c).edit().putString("holiday_greeted", "%d-01-01".format(y)).apply()
                countingDown = false
            }, android.os.SystemClock.uptimeMillis() + (midnight - System.currentTimeMillis()))
        }
    }
}
