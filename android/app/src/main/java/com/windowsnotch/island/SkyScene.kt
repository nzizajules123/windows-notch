package com.windowsnotch.island

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RadialGradient
import android.graphics.Shader
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sin
import kotlin.random.Random

/**
 * A sky, drawn with the native canvas: the real weather (a realistic sun crossing the sky through the day, the moon in
 * its real phase and stars at night, clouds, rain, snow at different depths, wind, fog, thunder with lightning) and the
 * Christmas season (snow; in the big version also a string of twinkling lights, a decorated tree with presents and a
 * snowbank). [big] = the privacy / break screen; otherwise the little sky inside the island's pill.
 * Soft glows are made once (a unit circle) and scaled into place, so a frame allocates almost nothing.
 */
class SkyScene(private val big: Boolean) {
    private class Flake(var x: Float, var y: Float, val z: Float, val phase: Float)
    private class Drop(var x: Float, var y: Float, val vx: Float, val vy: Float)
    private class Splash(val x: Float, val y: Float, var age: Float)
    private class Streak(var x: Float, var y: Float, val len: Float, val v: Float)
    private class Bulb(val x: Float, val y: Float, val color: Int, val phase: Float)

    private val rng = Random(System.nanoTime())
    private val flakes = ArrayList<Flake>()
    private val drops = ArrayList<Drop>()
    private val splashes = ArrayList<Splash>()
    private val streaks = ArrayList<Streak>()
    private val stars = ArrayList<FloatArray>()           // x, y, r, phase
    private val clouds = Array(5) { FloatArray(4) }       // x, y, size, speed
    private val bulbs = ArrayList<Bulb>()
    private val treeLights = ArrayList<FloatArray>()      // x, y, color, phase
    private var wire: Path? = null
    private var decor: Bitmap? = null
    private var w = 0f; private var h = 0f; private var t = 0f
    private var flashUntil = 0L; private var nextFlash = System.currentTimeMillis() + 4000
    private var bolt: FloatArray? = null
    // the tree (big only)
    private var treeX = 0f; private var groundY = 0f; private var treeH = 0f; private var treeW = 0f; private var starY = 0f

    private val fill = Paint(Paint.ANTI_ALIAS_FLAG)
    private val stroke = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeCap = Paint.Cap.ROUND }
    private val glow = Paint(Paint.ANTI_ALIAS_FLAG)

    private fun r(a: Float, b: Float) = a + rng.nextFloat() * (b - a)

    // ------------------------------------------------------------------ size
    private fun layout(nw: Float, nh: Float) {
        w = nw; h = nh
        stars.clear()
        repeat(if (big) 150 else 7) { stars += floatArrayOf(r(0f, w), r(0f, h * if (big) 0.62f else 0.9f), r(0.6f, 1.9f) * u(), r(0f, 6.28f)) }
        for (c in clouds) { c[0] = r(-0.1f, 1.1f) * w; c[1] = h * if (big) r(0.06f, 0.36f) else r(0.28f, 0.5f); c[2] = if (big) h * r(0.04f, 0.07f) else h * 0.24f; c[3] = r(8f, 18f) * u() }
        flakes.clear(); drops.clear(); streaks.clear()
        if (big) layoutChristmas()
    }

    /** One "unit" of size: the little pill is drawn about the size it was designed at; the big sky in proportion. */
    private fun u() = if (big) h / 1080f else h / 32f

    private val bulbColors = intArrayOf(Color.rgb(255, 59, 59), Color.rgb(255, 200, 58), Color.rgb(60, 214, 110), Color.rgb(63, 168, 255), Color.rgb(255, 92, 200))
    private val goldColors = intArrayOf(Color.rgb(255, 215, 106), Color.rgb(255, 244, 214), Color.rgb(255, 184, 63), Color.rgb(255, 233, 168), Color.rgb(255, 200, 58))

    private fun layoutChristmas() {
        val k = u()
        groundY = h * 0.962f; treeH = min(h * 0.36f, w * 0.62f); treeW = treeH * 0.64f
        treeX = max(treeW * 0.62f, w * 0.16f); starY = groundY - treeH * 0.97f
        // the string of lights: sagging spans across the top
        bulbs.clear()
        val p = Path()
        val spans = if (w > h) 5 else 3
        val sag = h * 0.03f
        var idx = 0
        for (s in 0 until spans) {
            val x0 = w * s / spans; val x1 = w * (s + 1) / spans
            p.moveTo(x0, 3 * k)
            for (i in 1..24) { val q = i / 24f; p.lineTo(x0 + (x1 - x0) * q, 3 * k + sag * 4 * q * (1 - q)) }
            val n = max(4, ((x1 - x0) / (54 * k)).toInt())
            for (b in 1 until n) { val q = b / n.toFloat(); bulbs += Bulb(x0 + (x1 - x0) * q, 3 * k + sag * 4 * q * (1 - q), idx++ % 5, r(0f, 6.28f)) }
        }
        wire = p
        treeLights.clear()
        for ((y0, hw, sg) in garlands()) for (i in 0..8) {
            val q = i / 8f
            treeLights += floatArrayOf(treeX - hw + 2 * hw * q, y0 + sg * 4 * q * (1 - q), rng.nextInt(5).toFloat(), r(0f, 6.28f))
        }
        decor?.recycle()
        decor = Bitmap.createBitmap(max(1, w.toInt()), max(1, h.toInt()), Bitmap.Config.ARGB_8888).also { drawDecor(Canvas(it)) }
    }

    private fun tiers(): List<Triple<Float, Float, Float>> {
        val trunk = treeH * 0.09f
        return (0 until 4).map { i -> val bottom = groundY - trunk - i * treeH * 0.2f; Triple(bottom, bottom - treeH * (if (i == 3) 0.3f else 0.34f), treeW / 2 * (1 - i * 0.21f)) }
    }
    private fun garlands() = tiers().take(3).map { (b, tp, hw) -> Triple(b - (b - tp) * 0.38f, hw * 0.62f, treeH * 0.035f) }

    // ------------------------------------------------------------------ moving on
    fun step(dt: Float, nw: Float, nh: Float, s: SkyNow?, christmas: Boolean) {
        if (nw < 4 || nh < 4) return
        if (nw != w || nh != h || (big && christmas && decor == null)) layout(nw, nh)
        t += dt
        val k = u()
        val raining = s != null && (s.sky == Sky.Rain || s.sky == Sky.Thunder)
        val snowing = (s?.sky == Sky.Snow) || (christmas && !raining)
        val windy = s?.windy == true
        val area = if (big) w * h / (1080f * 2340f) else w / (200f * k)

        for (c in clouds) { c[0] += (c[3] + if (windy) 45 * k else 0f) * dt; if (c[0] - c[2] * 4 > w) c[0] = -c[2] * 4 }

        val flakesWanted = if (!snowing) 0 else ((if (s?.sky == Sky.Snow) (if (big) 200 else 16) else (if (big) 120 else 11)) * area).roundToInt()
        while (flakes.size < flakesWanted) flakes += Flake(r(0f, w), r(-h, 0f), r(0.3f, 1f), r(0f, 6.28f))
        val fi = flakes.iterator()
        while (fi.hasNext()) {
            val f = fi.next()
            f.x += (sin(t * 0.9f + f.phase) * 22 * f.z + if (windy) -90 * f.z else 0f) * k * dt
            f.y += (24 + 70 * f.z) * k * (if (big) 1f else 0.45f) * dt
            if (f.y > h + 10 || f.x < -20 || f.x > w + 20) {
                if (flakes.size > flakesWanted) { fi.remove(); continue }
                f.y = r(-30f, -5f) * k; f.x = r(0f, w + if (windy) 200 * k else 0f)
            }
        }
        val dropsWanted = if (raining) ((if (big) 230 else 10) * area).roundToInt() else 0
        while (drops.size < dropsWanted) drops += Drop(r(0f, w + 200 * k), if (big) r(-h, 0f) else r(-h * 0.4f, h), (if (windy) r(-420f, -320f) else r(-140f, -90f)) * k * (if (big) 1f else 0.25f), r(1000f, 1250f) * k * (if (big) 1f else 0.18f))
        val di = drops.iterator()
        while (di.hasNext()) {
            val d = di.next()
            d.x += d.vx * dt; d.y += d.vy * dt
            if (d.y > h * (if (big) 0.955f else 1.05f)) {
                if (big && splashes.size < 60 && rng.nextFloat() < 0.5f) splashes += Splash(d.x, h * r(0.955f, 0.99f), 0f)
                if (drops.size > dropsWanted) { di.remove(); continue }
                // (in the small pill they start just above it, or they'd spend most of their time out of sight)
                d.y = if (big) r(-60f, -10f) * k else r(-h * 0.4f, 0f); d.x = r(0f, w + 300 * k)
            }
        }
        splashes.removeAll { it.age += dt; it.age > 0.3f }
        val streaksWanted = if (windy) (if (big) 14 else 2) else 0
        while (streaks.size < streaksWanted) streaks += Streak(r(-w, 0f), r(0.05f, 0.9f) * h, r(140f, 320f) * k * (if (big) 1f else 0.6f), r(700f, 1000f) * k * (if (big) 1f else 0.18f))
        val si = streaks.iterator()
        while (si.hasNext()) {
            val st = si.next()
            st.x += st.v * dt
            if (st.x - st.len > w) { if (streaks.size > streaksWanted) { si.remove(); continue }; st.x = r(-400f, -50f) * k; st.y = r(0.05f, 0.9f) * h }
        }
        if (s?.sky == Sky.Thunder && System.currentTimeMillis() >= nextFlash) {
            flashUntil = System.currentTimeMillis() + 260
            nextFlash = System.currentTimeMillis() + (r(5f, 11f) * 1000).toLong()
            if (big) {
                val pts = ArrayList<Float>(); var x = r(w * 0.2f, w * 0.8f); var y = 0f
                while (y < h * 0.45f) { pts += x; pts += y; x += r(-40f, 40f) * k; y += r(30f, 60f) * k }
                bolt = pts.toFloatArray()
            }
        }
    }

    // ------------------------------------------------------------------ drawing
    fun draw(c: Canvas, s: SkyNow?, christmas: Boolean, newYear: Boolean) {
        if (w < 4) return
        val k = u()
        if (s != null) {
            val x = w * (if (big) 0.06f else 0.05f) + w * (if (big) 0.88f else 0.9f) * s.f
            val y = if (big) h * 0.42f - sin(s.f * PI.toFloat()) * h * 0.24f else h * 0.8f - sin(s.f * PI.toFloat()) * h * 0.52f
            val body = s.sky == Sky.Clear || s.sky == Sky.PartlyCloudy || s.sky == Sky.Cloudy
            if (s.night) {
                if (s.sky == Sky.Clear || s.sky == Sky.PartlyCloudy) for (st in stars) {
                    fill.color = Color.WHITE; fill.alpha = ((0.35f + 0.35f * sin(t * (0.8f + st[2] / k) + st[3])) * 255).toInt().coerceIn(0, 255)
                    c.drawCircle(st[0], st[1], st[2], fill)
                }
                if (body) moon(c, x, y, if (big) h * 0.03f else 4.4f * k, if (s.sky == Sky.Cloudy) 0.55f else 1f)
            } else if (body) sun(c, x, y, s.f, if (s.sky == Sky.Cloudy) 0.5f else 1f, if (big) h / 115f * 0.5f else k, if (big) h * 0.44f else h)
            // clouds
            val n = when (s.sky) { Sky.PartlyCloudy -> 3; Sky.Cloudy, Sky.Rain, Sky.Thunder, Sky.Snow -> 5; else -> 0 }
            val dark = s.sky == Sky.Rain || s.sky == Sky.Thunder
            for (i in 0 until min(n, if (big) 5 else 3)) {
                val (cx, cy, sz) = Triple(clouds[i][0], clouds[i][1], clouds[i][2])
                cloud(c, cx, cy, sz * 2.2f, sz, dark); cloud(c, cx + sz * 1.4f, cy + sz * 0.25f, sz * 1.7f, sz * 0.8f, dark)
                cloud(c, cx - sz * 1.5f, cy + sz * 0.3f, sz * 1.5f, sz * 0.7f, dark); cloud(c, cx + sz * 0.4f, cy - sz * 0.45f, sz * 1.3f, sz * 0.75f, dark)
            }
            if (s.sky == Sky.Fog) for (i in 0 until if (big) 5 else 3) {
                val span = w * 1.6f
                val fx = ((t * (14 + i * 6) * k + i * span / 5) % span) - w * 0.3f
                cloud(c, fx, h * (0.25f + 0.14f * i) * (if (big) 1f else 1.4f), w * 0.32f, if (big) h * 0.05f else h * 0.12f, false)
            }
            if (System.currentTimeMillis() < flashUntil) {
                val left = (flashUntil - System.currentTimeMillis()) / 260f
                fill.color = Color.WHITE; fill.alpha = (0.16f * left * 255).toInt(); c.drawRect(0f, 0f, w, h, fill)
                bolt?.let { b ->
                    for (i in 2 until b.size step 2) {
                        stroke.color = Color.rgb(200, 216, 255); stroke.alpha = (0.3f * left * 255).toInt(); stroke.strokeWidth = 9 * k
                        c.drawLine(b[i - 2], b[i - 1], b[i], b[i + 1], stroke)
                        stroke.color = Color.WHITE; stroke.alpha = (0.95f * left * 255).toInt(); stroke.strokeWidth = 2.4f * k
                        c.drawLine(b[i - 2], b[i - 1], b[i], b[i + 1], stroke)
                    }
                }
            }
        }
        // rain, splashes, wind
        stroke.color = Color.rgb(169, 204, 245); stroke.alpha = if (big) 102 else 150; stroke.strokeWidth = 1.3f * if (big) k else 1.1f
        for (d in drops) c.drawLine(d.x, d.y, d.x - d.vx * 0.022f, d.y - d.vy * 0.022f, stroke)
        stroke.color = Color.rgb(196, 220, 248); stroke.strokeWidth = k
        val oval = android.graphics.RectF()
        for (sp in splashes) {
            val q = sp.age / 0.3f
            stroke.alpha = (0.45f * (1 - q) * 255).toInt()
            oval.set(sp.x - (3 + 9 * q) * k, sp.y - (1 + 2.5f * q) * k, sp.x + (3 + 9 * q) * k, sp.y + (1 + 2.5f * q) * k)
            c.drawOval(oval, stroke)
        }
        stroke.color = Color.rgb(220, 230, 242); stroke.alpha = 34; stroke.strokeWidth = 1.3f * if (big) k else 0.6f
        for (st in streaks) c.drawLine(st.x - st.len, st.y, st.x, st.y, stroke)

        // Christmas: the decorations, the twinkling lights, the star's glow
        if (big && christmas) {
            decor?.let { c.drawBitmap(it, 0f, 0f, null) }
            wire?.let { stroke.color = Color.rgb(28, 58, 38); stroke.alpha = 255; stroke.strokeWidth = 2.2f * k; c.drawPath(it, stroke) }
            val colors = if (newYear) goldColors else bulbColors
            for (b in bulbs) {
                val g = 0.55f + 0.3f * sin(t * 2.1f - b.x / k * 0.012f) + 0.15f * sin(t * 3.3f + b.phase)
                val col = colors[b.color]
                soft(c, b.x, b.y + 9 * k, (15 + 13 * g) * k, col, 0.55f * g)
                fill.color = Color.rgb(36, 42, 38); fill.alpha = 255
                c.drawRect(b.x - 2.6f * k, b.y, b.x + 2.6f * k, b.y + 4.5f * k, fill)
                fill.color = col; fill.alpha = ((0.75f + 0.25f * g) * 255).toInt().coerceIn(0, 255)
                oval.set(b.x - 4.3f * k, b.y + 3.3f * k, b.x + 4.3f * k, b.y + 15.7f * k); c.drawOval(oval, fill)
                fill.color = Color.WHITE; fill.alpha = (0.55f * g * 255).toInt().coerceIn(0, 255)
                oval.set(b.x - 2.6f * k, b.y + 5.6f * k, b.x, b.y + 9.4f * k); c.drawOval(oval, fill)
            }
            for (l in treeLights) {
                val g = 0.5f + 0.5f * sin(t * 2.6f + l[3])
                val col = colors[l[2].toInt()]
                soft(c, l[0], l[1], (9 + 6 * g) * k, col, 0.6f * g)
                fill.color = col; fill.alpha = ((0.65f + 0.35f * g) * 255).toInt().coerceIn(0, 255)
                c.drawCircle(l[0], l[1], 2.6f * k, fill)
            }
            soft(c, treeX, starY, treeH * 0.13f * (1 + 0.12f * sin(t * 1.8f)), Color.rgb(255, 215, 106), 0.55f)
        }
        // snow in front of everything
        for (f in flakes) {
            val rr = (1.1f + 3.6f * f.z) * (if (big) k else k * 0.4f)
            if (big && f.z > 0.7f) soft(c, f.x, f.y, rr * 1.5f, Color.WHITE, 1f)
            else { fill.color = Color.WHITE; fill.alpha = ((0.3f + 0.6f * f.z) * 255 * (if (big) 1f else fadeLow(f.y))).toInt().coerceIn(0, 255); c.drawCircle(f.x, f.y, rr, fill) }
        }
    }

    /** In the little pill the flakes melt away near its bottom edge. */
    private fun fadeLow(y: Float) = ((h - y) / (h * 0.35f)).coerceIn(0f, 1f)

    // ---- soft round glows: one unit radial gradient per colour, scaled into place
    private val glowCache = HashMap<Int, RadialGradient>()
    private fun soft(c: Canvas, x: Float, y: Float, radius: Float, color: Int, alpha: Float) {
        if (radius <= 0 || alpha <= 0.01f) return
        val shader = glowCache.getOrPut(color) {
            RadialGradient(0f, 0f, 1f, intArrayOf(color, Color.argb(110, Color.red(color), Color.green(color), Color.blue(color)), Color.argb(0, Color.red(color), Color.green(color), Color.blue(color))),
                floatArrayOf(0f, 0.35f, 1f), Shader.TileMode.CLAMP)
        }
        glow.shader = shader; glow.alpha = (alpha * 255).toInt().coerceIn(0, 255)
        c.save(); c.translate(x, y); c.scale(radius, radius); c.drawCircle(0f, 0f, 1f, glow); c.restore()
    }

    private val cloudLight = RadialGradient(0f, 0f, 1f, intArrayOf(Color.argb(58, 232, 236, 244), Color.argb(26, 232, 236, 244), Color.argb(0, 232, 236, 244)), floatArrayOf(0f, 0.55f, 1f), Shader.TileMode.CLAMP)
    private val cloudDark = RadialGradient(0f, 0f, 1f, intArrayOf(Color.argb(72, 138, 148, 168), Color.argb(34, 138, 148, 168), Color.argb(0, 138, 148, 168)), floatArrayOf(0f, 0.55f, 1f), Shader.TileMode.CLAMP)
    private fun cloud(c: Canvas, x: Float, y: Float, rx: Float, ry: Float, dark: Boolean) {
        glow.shader = if (dark) cloudDark else cloudLight; glow.alpha = if (big) 255 else 160   // lighter in the small pill
        c.save(); c.translate(x, y); c.scale(rx, ry); c.drawCircle(0f, 0f, 1f, glow); c.restore()
    }

    // ---- the sun: a white-hot core going golden at its edge, a corona, a wide bloom, faint turning beams;
    //      low in the sky it grows, turns orange and warms the horizon
    private val sunCache = HashMap<Int, Array<Shader>>()
    private fun mix(a: Int, b: Int, q: Float) = Color.rgb((Color.red(a) + (Color.red(b) - Color.red(a)) * q).toInt(), (Color.green(a) + (Color.green(b) - Color.green(a)) * q).toInt(), (Color.blue(a) + (Color.blue(b) - Color.blue(a)) * q).toInt())
    private fun a(c: Int, al: Float) = Color.argb((al.coerceIn(0f, 1f) * 255).toInt(), Color.red(c), Color.green(c), Color.blue(c))
    private fun sunShaders(low: Float, dim: Float): Array<Shader> = sunCache.getOrPut((low * 10).roundToInt() * 100 + (dim * 10).roundToInt()) {
        val kk = (low * 10).roundToInt() / 10f; val d = (dim * 10).roundToInt() / 10f
        val hot = mix(Color.rgb(255, 253, 242), Color.rgb(255, 226, 176), kk)
        val edge = mix(Color.rgb(255, 210, 74), Color.rgb(255, 122, 46), kk)
        val halo = mix(Color.rgb(255, 184, 63), Color.rgb(255, 82, 46), kk)
        arrayOf(
            RadialGradient(-0.16f, -0.2f, 1.16f, intArrayOf(a(hot, d), a(mix(hot, edge, 0.5f), d), a(edge, d), a(edge, 0.6f * d)), floatArrayOf(0f, 0.6f, 0.86f, 1f), Shader.TileMode.CLAMP),
            RadialGradient(0f, 0f, 1f, intArrayOf(a(mix(hot, halo, 0.4f), 0.75f * d), a(halo, 0.42f * d), a(halo, 0.12f * d), a(halo, 0f)), floatArrayOf(0f, 0.35f, 0.7f, 1f), Shader.TileMode.CLAMP),
            RadialGradient(0f, 0f, 1f, intArrayOf(a(halo, 0.16f * d), a(halo, 0.05f * d), a(halo, 0f)), floatArrayOf(0f, 0.6f, 1f), Shader.TileMode.CLAMP),
            LinearGradient(0f, 0f, 1f, 0f, a(mix(hot, halo, 0.3f), 0.32f * d), a(halo, 0f), Shader.TileMode.CLAMP),
            RadialGradient(0f, 0f, 1f, intArrayOf(a(mix(halo, Color.rgb(255, 63, 134), 0.25f), 0.4f * d), a(halo, 0f)), null, Shader.TileMode.CLAMP),
        )
    }

    private fun sun(c: Canvas, x: Float, y: Float, f: Float, dim: Float, scale: Float, horizonY: Float) {
        val low = 1 - sin(f.coerceIn(0f, 1f) * PI.toFloat())
        val sh = sunShaders(low, dim)
        val size = (1 + 0.18f * low) * scale
        val breathe = 1 + 0.05f * sin(t * 1.7f)
        fun disc(shader: Shader, cx: Float, cy: Float, rx: Float, ry: Float = rx) {
            glow.shader = shader; glow.alpha = 255
            c.save(); c.translate(cx, cy); c.scale(rx, ry); c.drawCircle(0f, 0f, 1f, glow); c.restore()
        }
        if (low > 0.55f) disc(sh[4], x, horizonY, w * 0.32f * (low - 0.3f), if (big) h * 0.2f else h * 0.75f)
        disc(sh[2], x, y, 26 * size * breathe)
        val thick = 1 + (scale - 1) * 0.35f
        for (i in 0 until 12) {
            val ang = t * 0.12f + i * PI.toFloat() / 6
            val len = (if (i % 2 == 0) 15 else 10) * size * (0.85f + 0.15f * sin(t * 1.3f + i * 1.7f))
            val bt = (if (i % 2 == 0) 1.8f else 1.2f) * thick
            glow.shader = sh[3]; glow.alpha = 255
            c.save(); c.translate(x, y); c.rotate(Math.toDegrees(ang.toDouble()).toFloat()); c.translate(3.5f * size, 0f); c.scale(len, bt)
            c.drawRect(0f, -0.5f, 1f, 0.5f, glow); c.restore()
        }
        disc(sh[1], x, y, 10.5f * size * breathe)
        disc(sh[0], x, y, 4.3f * size)
    }

    // ---- the moon, in its real phase
    private val moonDisc = RadialGradient(-0.2f, -0.3f, 1.25f, intArrayOf(Color.rgb(253, 252, 255), Color.rgb(228, 225, 242), Color.rgb(194, 190, 216)), floatArrayOf(0f, 0.7f, 1f), Shader.TileMode.CLAMP)
    private val moonGlow = RadialGradient(0f, 0f, 1f, intArrayOf(Color.argb(80, 200, 210, 255), Color.argb(24, 200, 210, 255), Color.argb(0, 200, 210, 255)), floatArrayOf(0f, 0.4f, 1f), Shader.TileMode.CLAMP)
    private fun moon(c: Canvas, x: Float, y: Float, rad: Float, dim: Float) {
        glow.shader = moonGlow; glow.alpha = (255 * dim).toInt()
        c.save(); c.translate(x, y); c.scale(rad * 5, rad * 5); c.drawCircle(0f, 0f, 1f, glow); c.restore()
        glow.shader = moonDisc; glow.alpha = (255 * dim).toInt()
        c.save(); c.translate(x, y); c.scale(rad, rad); c.drawCircle(0f, 0f, 1f, glow); c.restore()
        fill.color = Color.rgb(156, 152, 180)
        for (cr in arrayOf(floatArrayOf(-0.3f, -0.2f, 0.22f), floatArrayOf(0.25f, 0.15f, 0.16f), floatArrayOf(-0.05f, 0.4f, 0.12f))) {
            fill.alpha = (64 * dim).toInt(); c.drawCircle(x + cr[0] * rad, y + cr[1] * rad, cr[2] * rad, fill)
        }
        val days = (System.currentTimeMillis() - 947_182_440_000L) / 86_400_000.0   // since a new moon (6 Jan 2000 18:14 UTC)
        val phase = ((days % 29.530589) / 29.530589).toFloat()
        val lit = 1 - abs(1 - 2 * phase)
        if (lit < 0.97f) {
            val clip = Path().apply { addCircle(x, y, rad, Path.Direction.CW) }
            c.save(); c.clipPath(clip)
            fill.color = Color.rgb(11, 10, 20); fill.alpha = (225 * dim).toInt()
            c.drawCircle(x + (if (phase < 0.5f) -1 else 1) * 2 * rad * lit, y, rad * 1.02f, fill)
            c.restore()
        }
    }

    // ---- what stays still: the snowbank, the tree, presents, ornaments, the star (drawn once into a bitmap)
    private fun drawDecor(c: Canvas) {
        val p = Paint(Paint.ANTI_ALIAS_FLAG)
        val k = u()
        // snowbank
        val bank = Path().apply {
            moveTo(0f, h); lineTo(0f, h * 0.955f)
            for (i in 1..12) {
                val x = w * i / 12f
                quadTo(x - w / 24f, h * (0.935f + 0.012f * sin(i * 1.7f)), x, h * (0.952f + 0.008f * cos(i * 2.3f)))
            }
            lineTo(w, h); close()
        }
        p.shader = LinearGradient(0f, h * 0.93f, 0f, h, Color.argb(242, 244, 247, 255), Color.argb(200, 201, 212, 236), Shader.TileMode.CLAMP)
        c.drawPath(bank, p); p.shader = null
        // trunk
        val trunkH = treeH * 0.09f
        p.shader = LinearGradient(treeX - treeW * 0.06f, 0f, treeX + treeW * 0.06f, 0f, Color.rgb(107, 63, 34), Color.rgb(62, 34, 16), Shader.TileMode.CLAMP)
        c.drawRoundRect(treeX - treeW * 0.06f, groundY - trunkH - 4 * k, treeX + treeW * 0.06f, groundY + 2 * k, 3 * k, 3 * k, p); p.shader = null
        // presents
        fun gift(x: Float, gw: Float, gh: Float, box: Int, ribbon: Int) {
            val top = groundY - gh + 2 * k
            p.shader = LinearGradient(0f, top, 0f, top + gh, box, mix(box, Color.BLACK, 0.3f), Shader.TileMode.CLAMP)
            c.drawRoundRect(x, top, x + gw, top + gh, 3 * k, 3 * k, p); p.shader = null
            p.color = ribbon
            c.drawRect(x + gw / 2 - gw * 0.08f, top, x + gw / 2 + gw * 0.08f, top + gh, p)
            c.drawRect(x, top + gh * 0.38f, x + gw, top + gh * 0.52f, p)
            val bow = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeWidth = 3 * k; color = ribbon }
            c.drawOval(x + gw / 2 - gw * 0.24f, top - 9 * k, x + gw / 2, top + k, bow)
            c.drawOval(x + gw / 2, top - 9 * k, x + gw / 2 + gw * 0.24f, top + k, bow)
        }
        val g = treeH
        gift(treeX - treeW * 0.52f, g * 0.16f, g * 0.13f, Color.rgb(216, 42, 60), Color.rgb(255, 215, 106))
        gift(treeX + treeW * 0.14f, g * 0.19f, g * 0.11f, Color.rgb(47, 124, 224), Color.rgb(244, 244, 255))
        gift(treeX + treeW * 0.36f, g * 0.12f, g * 0.16f, Color.rgb(46, 160, 92), Color.rgb(255, 79, 143))
        // the tiers
        val snowPen = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeCap = Paint.Cap.ROUND; strokeWidth = max(3f, g * 0.014f); color = Color.argb(216, 244, 247, 255) }
        for ((bottom, top, half) in tiers()) {
            val tier = Path().apply {
                moveTo(treeX, top)
                quadTo(treeX + half * 0.45f, top + (bottom - top) * 0.55f, treeX + half, bottom)
                quadTo(treeX, bottom + (bottom - top) * 0.14f, treeX - half, bottom)
                quadTo(treeX - half * 0.45f, top + (bottom - top) * 0.55f, treeX, top)
                close()
            }
            p.shader = LinearGradient(treeX - half, top, treeX + half, bottom, Color.rgb(46, 154, 85), Color.rgb(11, 62, 34), Shader.TileMode.CLAMP)
            c.drawPath(tier, p); p.shader = null
            c.drawPath(Path().apply { moveTo(treeX - half * 0.98f, bottom - 1); quadTo(treeX, bottom + (bottom - top) * 0.14f, treeX + half * 0.98f, bottom - 1) }, snowPen)
        }
        // garlands
        val gold = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeWidth = 2.2f * k; color = Color.argb(208, 255, 210, 106) }
        for ((y0, hw, sg) in garlands()) c.drawPath(Path().apply { moveTo(treeX - hw, y0); quadTo(treeX, y0 + sg * 2, treeX + hw, y0) }, gold)
        // ornaments
        val rr = Random(7)
        val balls = intArrayOf(Color.rgb(224, 43, 62), Color.rgb(255, 194, 58), Color.rgb(63, 140, 255), Color.rgb(200, 76, 255), Color.rgb(244, 244, 255))
        for ((bottom, top, half) in tiers()) for (i in 0 until 4) {
            val q = (i + 0.5f) / 4f
            val by = bottom - (bottom - top) * (0.12f + rr.nextFloat() * 0.12f)
            val spread = half * 0.8f * (1 - (bottom - by) / (bottom - top))
            val bx = treeX - spread + 2 * spread * q
            val col = balls[rr.nextInt(balls.size)]
            val rad = g * 0.022f
            p.shader = RadialGradient(bx - rad * 0.3f, by - rad * 0.4f, rad * 1.3f, mix(col, Color.WHITE, 0.25f), col, Shader.TileMode.CLAMP)
            c.drawCircle(bx, by, rad, p); p.shader = null
            p.color = Color.argb(204, 255, 255, 255); c.drawCircle(bx - rad * 0.35f, by - rad * 0.35f, rad * 0.25f, p)
        }
        // the star on top
        val sr = g * 0.055f
        val star = Path()
        for (i in 0 until 10) {
            val ang = -PI / 2 + i * PI / 5
            val rad = if (i % 2 == 0) sr else sr * 0.45f
            val px = treeX + cos(ang).toFloat() * rad; val py = starY + sin(ang).toFloat() * rad
            if (i == 0) star.moveTo(px, py) else star.lineTo(px, py)
        }
        star.close()
        p.shader = RadialGradient(treeX, starY, sr, Color.rgb(255, 246, 200), Color.rgb(255, 184, 46), Shader.TileMode.CLAMP)
        c.drawPath(star, p); p.shader = null
    }
}
