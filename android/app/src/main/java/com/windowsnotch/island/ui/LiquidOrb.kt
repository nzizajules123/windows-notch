package com.windowsnotch.island.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.clipPath
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.unit.dp
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.pow
import kotlin.math.sin

/**
 * Standalone floating Liquid-Aurora Voice Orb shown at the top-center of the screen during live AI
 * voice chats. Displays ONLY the orb (no dark notch pill behind it, no caption box beneath it),
 * with a vibrant rotating aurora mesh gradient that comes alive while talking and a compact size
 * that never blocks app headers. Tap the orb anytime to end the live chat.
 */
@Composable
fun LiquidVoiceOrb(
    state: String,
    level: Float,
    onTapStop: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val speaking = state == "speaking"
    val connecting = state == "connecting"

    // Spring-damper physics & smooth palette cross-fade state
    var phase by remember { mutableFloatStateOf(0f) }
    var energy by remember { mutableFloatStateOf(0f) }
    var energyVel by remember { mutableFloatStateOf(0f) }
    var rippleImpulse by remember { mutableFloatStateOf(0f) }
    var prevTarget by remember { mutableFloatStateOf(0f) }
    var speakBlend by remember { mutableFloatStateOf(if (speaking) 1f else 0f) }
    var connectBlend by remember { mutableFloatStateOf(if (connecting) 1f else 0f) }

    val targetLevel = level.coerceIn(0f, 1f)

    LaunchedEffect(Unit) {
        var lastNs = 0L
        while (true) {
            withFrameNanos { ns ->
                if (lastNs != 0L) {
                    val dt = ((ns - lastNs) / 1e9f).coerceIn(0.001f, 0.04f)
                    val k = 140f
                    val d = 11.5f
                    val acc = (targetLevel - energy) * k - energyVel * d
                    energyVel += acc * dt
                    energy = (energy + energyVel * dt).coerceIn(0f, 1.35f)

                    val delta = targetLevel - prevTarget
                    if (delta > 0.08f) {
                        rippleImpulse = (rippleImpulse + delta * 1.4f).coerceAtMost(1.2f)
                    }
                    prevTarget = targetLevel
                    rippleImpulse *= (1f - dt * 3.2f).coerceAtLeast(0f)

                    val blendK = 1f - 0.002f.pow(dt)
                    speakBlend += ((if (state == "speaking") 1f else 0f) - speakBlend) * blendK
                    connectBlend += ((if (state == "connecting") 1f else 0f) - connectBlend) * blendK

                    phase += dt * (1.25f + energy * 2.35f)
                }
                lastNs = ns
            }
        }
    }

    Box(
        modifier = modifier
            .padding(top = 2.dp)
            .size(62.dp)
            .clickable(
                interactionSource = remember { MutableInteractionSource() },
                indication = null,
                onClick = onTapStop,
            ),
        contentAlignment = Alignment.Center,
    ) {
        Canvas(Modifier.size(62.dp)) {
            val cx = size.width / 2f
            val cy = size.height / 2f
            val e = energy.coerceIn(0f, 1.25f)
            val sb = speakBlend.coerceIn(0f, 1f)
            val cb = connectBlend.coerceIn(0f, 1f)

            val baseR = size.minDimension * (0.31f + e * 0.042f)
            val wobbleAmp = baseR * (
                (0.018f + sb * 0.020f) +
                    e * 0.038f +
                    rippleImpulse * 0.048f
                )

            // Smoothly blended aurora palettes:
            // Listening: radiant sapphire -> sky cyan -> mint teal -> periwinkle
            // Speaking:  vivid electric violet -> neon magenta -> electric cyan -> solar coral-gold
            // Connecting: soft twilight indigo -> ice cyan -> lavender
            var cBase1 = lerp(Color(0xFF163B8F), Color(0xFF3B1D8F), sb)
            var cBase2 = lerp(Color(0xFF0284C7), Color(0xFFA824B8), sb)
            var cBase3 = lerp(Color(0xFF0D9488), Color(0xFFEC4899), sb)
            val cBase4 = lerp(Color(0xFF4F46E5), Color(0xFF06D6F2), sb)

            var cPrimary = lerp(Color(0xFF38BDF8), Color(0xFF00F5FF), sb)
            var cSecondary = lerp(Color(0xFF818CF8), Color(0xFFFF3CAC), sb)
            val cTertiary = lerp(Color(0xFF2DD4BF), Color(0xFF8B5CF6), sb)
            val cAccent = lerp(Color(0xFFA5F3FC), Color(0xFFFFBE5C), sb)

            if (cb > 0.01f) {
                cBase1 = lerp(cBase1, Color(0xFF1E1B4B), cb)
                cBase2 = lerp(cBase2, Color(0xFF4338CA), cb)
                cBase3 = lerp(cBase3, Color(0xFF0EA5E9), cb)
                cPrimary = lerp(cPrimary, Color(0xFF7DD3FC), cb)
                cSecondary = lerp(cSecondary, Color(0xFFC084FC), cb)
            }

            // 1. Soft vibrant outer atmospheric halo
            val auraR = minOf(cx - 1f, baseR * (1.44f + e * 0.14f))
            drawCircle(
                brush = Brush.radialGradient(
                    colors = listOf(
                        cPrimary.copy(alpha = 0.34f + e * 0.18f),
                        cSecondary.copy(alpha = 0.22f + e * 0.14f),
                        cTertiary.copy(alpha = 0.08f + e * 0.06f),
                        Color.Transparent,
                    ),
                    center = Offset(cx, cy),
                    radius = auraR,
                ),
                radius = auraR,
                center = Offset(cx, cy),
            )

            // 2. Organic coupled capillary surface-tension contour
            val steps = 72
            val contour = Path()
            for (i in 0..steps) {
                val a = (i.toFloat() / steps) * (2f * PI.toFloat())
                val m2 = sin(a * 2f + phase * 1.55f) * 0.34f
                val m3 = cos(a * 3f - phase * 2.05f) * 0.32f
                val m4 = sin(a * 4f + phase * 2.85f) * (0.20f + rippleImpulse * 0.22f)
                val m5 = cos(a * 5f - phase * 3.35f) * (0.14f + rippleImpulse * 0.18f)
                val rad = baseR + wobbleAmp * (m2 + m3 + m4 + m5)
                val px = cx + cos(a) * rad
                val py = cy + sin(a) * rad
                if (i == 0) contour.moveTo(px, py) else contour.lineTo(px, py)
            }
            contour.close()

            // 3. Luminous rotating aurora mesh-gradient core
            clipPath(contour) {
                val gradAngle = phase * 0.65f
                val gx = cos(gradAngle) * baseR * 1.15f
                val gy = sin(gradAngle) * baseR * 1.15f
                drawRect(
                    brush = Brush.linearGradient(
                        colors = listOf(
                            cBase1.copy(alpha = 0.94f),
                            cBase2.copy(alpha = 0.92f),
                            cBase3.copy(alpha = 0.92f),
                            cBase4.copy(alpha = 0.95f),
                        ),
                        start = Offset(cx - gx, cy - gy),
                        end = Offset(cx + gx, cy + gy),
                    ),
                )

                // 4 swirling translucent aurora plasma clouds
                val orbitR = baseR * (0.34f + e * 0.16f)
                fun drawCloud(center: Offset, radius: Float, col: Color, alpha: Float) {
                    drawCircle(
                        brush = Brush.radialGradient(
                            colors = listOf(
                                col.copy(alpha = alpha),
                                col.copy(alpha = alpha * 0.36f),
                                Color.Transparent,
                            ),
                            center = center,
                            radius = radius,
                        ),
                        radius = radius,
                        center = center,
                    )
                }

                drawCloud(
                    Offset(cx + cos(phase * 1.08f) * orbitR, cy + sin(phase * 1.28f) * orbitR),
                    baseR * (0.94f + e * 0.10f),
                    cPrimary,
                    (0.76f + e * 0.12f).coerceAtMost(1f),
                )
                drawCloud(
                    Offset(cx + cos(phase * 0.86f + 2.1f) * orbitR, cy + sin(phase * 1.14f + 2.1f) * orbitR),
                    baseR * (0.92f + e * 0.12f),
                    cSecondary,
                    (0.74f + sb * 0.14f).coerceAtMost(1f),
                )
                drawCloud(
                    Offset(cx + cos(-phase * 1.16f + 4.2f) * orbitR * 0.92f, cy + sin(-phase * 0.94f + 4.2f) * orbitR * 0.92f),
                    baseR * 0.86f,
                    cTertiary,
                    0.68f,
                )
                drawCloud(
                    Offset(cx + cos(phase * 1.42f + 5.2f) * orbitR * 0.78f, cy + sin(-phase * 1.32f + 5.2f) * orbitR * 0.78f),
                    baseR * (0.68f + e * 0.16f),
                    cAccent,
                    (0.42f + sb * 0.28f + e * 0.15f).coerceAtMost(1f),
                )

                // Subtle 3D spherical inner edge vignette for glass depth
                drawRect(
                    brush = Brush.radialGradient(
                        colorStops = arrayOf(
                            0.0f to Color.Transparent,
                            0.64f to Color.Transparent,
                            1.0f to Color(0x520B0A26),
                        ),
                        center = Offset(cx - baseR * 0.08f, cy - baseR * 0.12f),
                        radius = baseR * 1.15f,
                    ),
                )

                // Silky voice-reactive plasma wave ribbons (glow + bright filament)
                for (waveIdx in 0..1) {
                    val wPath = Path()
                    val wSegs = 40
                    val freq = if (waveIdx == 0) 2.8f else 4.4f
                    val amp = baseR * (0.12f + e * 0.24f) * (if (waveIdx == 0) 1f else 0.74f)
                    val wPhase = phase * (if (waveIdx == 0) 2.7f else -3.2f) + waveIdx * 1.5f
                    for (j in 0..wSegs) {
                        val u = (j.toFloat() / wSegs) * 2f - 1f
                        val env = (1f - u * u).coerceAtLeast(0f)
                        val x = cx + u * baseR * 0.90f
                        val y = cy + sin(u * freq * PI.toFloat() + wPhase) * amp * env
                        if (j == 0) wPath.moveTo(x, y) else wPath.lineTo(x, y)
                    }

                    // Soft outer ribbon glow
                    drawPath(
                        path = wPath,
                        brush = Brush.horizontalGradient(
                            colors = listOf(
                                Color.Transparent,
                                (if (waveIdx == 0) cPrimary else cSecondary).copy(alpha = (0.34f + e * 0.22f).coerceAtMost(1f)),
                                Color.White.copy(alpha = (0.45f + e * 0.18f).coerceAtMost(1f)),
                                (if (waveIdx == 0) cAccent else cTertiary).copy(alpha = (0.32f + e * 0.18f).coerceAtMost(1f)),
                                Color.Transparent,
                            ),
                            startX = cx - baseR,
                            endX = cx + baseR,
                        ),
                        style = Stroke(width = (3.6f + e * 1.8f) * density, cap = StrokeCap.Round),
                    )

                    // Crisp bright inner filament
                    drawPath(
                        path = wPath,
                        brush = Brush.horizontalGradient(
                            colors = listOf(
                                Color.Transparent,
                                (if (waveIdx == 0) cPrimary else cAccent).copy(alpha = (0.72f + e * 0.20f).coerceAtMost(1f)),
                                Color.White.copy(alpha = 0.92f),
                                (if (waveIdx == 0) cSecondary else cPrimary).copy(alpha = 0.68f),
                                Color.Transparent,
                            ),
                            startX = cx - baseR,
                            endX = cx + baseR,
                        ),
                        style = Stroke(width = (1.3f + e * 0.55f) * density, cap = StrokeCap.Round),
                    )
                }

                // Luminous pulsing heart glow
                val coreR = baseR * (0.24f + e * 0.15f) * 1.65f
                drawCircle(
                    brush = Brush.radialGradient(
                        colors = listOf(
                            Color.White.copy(alpha = (0.78f + e * 0.16f).coerceAtMost(1f)),
                            lerp(cPrimary, cAccent, sb * 0.5f).copy(alpha = 0.42f),
                            Color.Transparent,
                        ),
                        center = Offset(cx, cy),
                        radius = coreR,
                    ),
                    radius = coreR,
                    center = Offset(cx, cy),
                )

                // Bottom-right internal refractive caustic reflection
                drawOval(
                    brush = Brush.radialGradient(
                        colors = listOf(lerp(cPrimary, cAccent, sb * 0.45f).copy(alpha = 0.52f), Color.Transparent),
                        center = Offset(cx + baseR * 0.26f, cy + baseR * 0.48f),
                        radius = baseR * 0.56f,
                    ),
                    topLeft = Offset(cx - baseR * 0.26f, cy + baseR * 0.14f),
                    size = Size(baseR * 1.06f, baseR * 0.68f),
                )

                // Physical solid-glass top-left specular crescent highlight
                drawOval(
                    brush = Brush.linearGradient(
                        colors = listOf(
                            Color.White.copy(alpha = 0.80f),
                            Color.White.copy(alpha = 0.22f),
                            Color.Transparent,
                        ),
                        start = Offset(cx - baseR * 0.56f, cy - baseR * 0.74f),
                        end = Offset(cx + baseR * 0.12f, cy - baseR * 0.04f),
                    ),
                    topLeft = Offset(cx - baseR * 0.56f, cy - baseR * 0.72f),
                    size = Size(baseR * 0.78f, baseR * 0.46f),
                )

                // Crisp specular lens pinpoint glint
                drawCircle(
                    color = Color.White.copy(alpha = 0.95f),
                    radius = baseR * 0.082f,
                    center = Offset(cx - baseR * 0.34f, cy - baseR * 0.42f),
                )
            }

            // 4. Rotating iridescent chromatic-dispersion Fresnel glass rim
            val rimAngle = phase * 0.5f
            val rx = cos(rimAngle) * baseR
            val ry = sin(rimAngle) * baseR
            drawPath(
                path = contour,
                brush = Brush.linearGradient(
                    colors = listOf(
                        Color.White.copy(alpha = 0.88f),
                        cPrimary.copy(alpha = 0.72f),
                        cSecondary.copy(alpha = 0.68f),
                        cAccent.copy(alpha = 0.62f),
                        Color.White.copy(alpha = 0.48f),
                    ),
                    start = Offset(cx - rx, cy - ry),
                    end = Offset(cx + rx, cy + ry),
                ),
                style = Stroke(width = 1.55f * density),
            )
        }
    }
}
