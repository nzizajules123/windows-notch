package com.windowsnotch.island

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.PixelFormat
import android.os.Build
import android.view.View
import android.view.WindowManager
import kotlin.math.cos
import kotlin.math.sin
import kotlin.random.Random

/** A view that keeps the big sky moving behind the privacy and break screens (10 frames a second). */
class SkyView(context: Context, private val christmas: Boolean, private val newYear: Boolean) : View(context) {
    private val scene = SkyScene(big = true)
    private var last = System.nanoTime()

    override fun onDraw(canvas: Canvas) {
        val now = System.nanoTime()
        val dt = ((now - last) / 1e9f).coerceIn(0f, 0.25f)
        last = now
        val sky = Weather.now(context)
        scene.step(dt, width.toFloat(), height.toFloat(), sky, christmas)
        scene.draw(canvas, sky, christmas, newYear)
        if (isAttachedToWindow) postInvalidateDelayed(100)
    }
}

/**
 * Fireworks bursting out of the island at the top of the screen (New Year): a full-screen layer that lets every touch
 * through and removes itself when the last spark has faded.
 */
object Celebrate {
    private var showing: View? = null

    fun fireworks(c: Context, seconds: Int) {
        val svc = IslandService.instance ?: return
        if (showing != null) return
        val view = Fireworks(svc, seconds) { v -> runCatching { svc.getSystemService(WindowManager::class.java).removeView(v) }; showing = null }
        val p = WindowManager.LayoutParams(-1, -1, WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE or WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS,
            PixelFormat.TRANSLUCENT)
        if (Build.VERSION.SDK_INT >= 28) p.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
        runCatching { svc.getSystemService(WindowManager::class.java).addView(view, p); showing = view }
    }

    private class Fireworks(c: Context, private val seconds: Int, private val done: (View) -> Unit) : View(c) {
        private class P(var x: Float, var y: Float, var vx: Float, var vy: Float, val size: Float, val life: Float, val color: Int, val rocket: Boolean, val phase: Float) { var age = 0f }
        private val ps = ArrayList<P>()
        private val rng = Random(System.nanoTime())
        private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
        private val start = System.nanoTime()
        private var last = start
        private var nextRocket = 0f
        private val colors = intArrayOf(Color.rgb(255, 63, 134), Color.rgb(255, 196, 46), Color.rgb(63, 213, 255), Color.rgb(122, 108, 255), Color.rgb(92, 230, 138), Color.rgb(255, 138, 43), Color.WHITE)
        private fun r(a: Float, b: Float) = a + rng.nextFloat() * (b - a)

        override fun onDraw(canvas: Canvas) {
            val now = System.nanoTime()
            val dt = ((now - last) / 1e9f).coerceIn(0f, 0.06f)
            last = now
            val t = (now - start) / 1e9f
            val k = resources.displayMetrics.density
            val fromX = width / 2f; val fromY = 30 * k
            if (t < seconds && t >= nextRocket) {
                repeat(if (rng.nextFloat() < 0.35f) 2 else 1) {
                    val ang = r(0.18f, 0.82f) * Math.PI.toFloat(); val sp = r(300f, 470f) * k
                    ps += P(fromX, fromY, cos(ang) * sp, sin(ang) * sp, 3 * k, r(0.55f, 0.85f), Color.rgb(255, 240, 200), true, 0f)
                }
                nextRocket = t + r(0.28f, 0.55f)
            }
            val it = ps.listIterator()
            while (it.hasNext()) {
                val p = it.next()
                p.age += dt
                if (p.rocket) {
                    p.vx *= 1 - 1.2f * dt; p.vy *= 1 - 1.2f * dt
                    if (p.age >= p.life) {
                        it.remove()
                        val c1 = colors[rng.nextInt(colors.size)]; val c2 = colors[rng.nextInt(colors.size)]
                        val n = rng.nextInt(64, 92)
                        for (i in 0 until n) {
                            val ang = (Math.PI * 2 * i / n).toFloat() + r(-0.05f, 0.05f); val sp = r(100f, 250f) * k
                            it.add(P(p.x, p.y, cos(ang) * sp, sin(ang) * sp, r(2.4f, 3.9f) * k, r(1.2f, 1.8f), if (i % 3 == 0) c2 else c1, false, r(0f, 6.28f)))
                        }
                        continue
                    }
                } else { p.vy += 120 * k * dt; p.vx *= 1 - 0.9f * dt; p.vy *= 1 - 0.9f * dt }
                p.x += p.vx * dt; p.y += p.vy * dt
                if (p.age >= p.life || p.y > height + 20) it.remove()
            }
            for (p in ps) {
                val a = ((p.life - p.age) / 0.6f).coerceIn(0f, 1f)
                if (p.rocket) {
                    paint.color = Color.WHITE; paint.alpha = 255; canvas.drawCircle(p.x, p.y, 2.6f * k, paint)
                    paint.color = p.color
                    for (q in 1..3) { paint.alpha = (64 * (4 - q)); canvas.drawCircle(p.x - p.vx * 0.018f * q, p.y - p.vy * 0.018f * q, 1.6f * k, paint) }
                } else {
                    val tw = if (p.age > p.life * 0.6f) 0.55f + 0.45f * sin(p.age * 40 + p.phase) else 1f
                    paint.color = p.color
                    paint.alpha = (a * tw * 0.45f * 255).toInt().coerceIn(0, 255); canvas.drawCircle(p.x - p.vx * 0.035f, p.y - p.vy * 0.035f, p.size * 0.42f, paint)
                    paint.alpha = (a * tw * 255).toInt().coerceIn(0, 255); canvas.drawCircle(p.x, p.y, p.size * 0.6f, paint)
                }
            }
            if (t >= seconds && ps.isEmpty()) { done(this); return }
            postInvalidateOnAnimation()
        }
    }
}
