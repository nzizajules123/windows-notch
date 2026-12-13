package com.windowsnotch.island.ui

import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.clipPath
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.sin

/**
 * A clean, physical, semi-transparent Liquid-Glass Voice Orb shown beneath the Android Notch
 * during live AI voice chats, with frosted-glass live captions underneath.
 *
 * Keeps everything contained inside the translucent crystal sphere:
 * - Spring-damper capillary surface-tension ripples driven by live voice energy
 * - Swirling iridescent liquid probability lobes & soft internal standing-wave glow
 * - Luminous core singularity, prismatic Fresnel glass rim, top-left lens specular & bottom caustic
 */
@Composable
fun LiquidVoiceOrb(
    state: String,
    level: Float,
    caption: String?,
    onTapStop: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val speaking = state == "speaking"
    val connecting = state == "connecting"

    // Spring-damper physics state for tactile liquid inertia
    var phase by remember { mutableFloatStateOf(0f) }
    var energy by remember { mutableFloatStateOf(0f) }
    var energyVel by remember { mutableFloatStateOf(0f) }
    var rippleImpulse by remember { mutableFloatStateOf(0f) }
    var prevTarget by remember { mutableFloatStateOf(0f) }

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

                    phase += dt * (1.15f + energy * 2.1f)
                }
                lastNs = ns
            }
        }
    }

    Column(
        modifier = modifier.padding(top = 6.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Box(
            modifier = Modifier
                .size(68.dp)
                .clickable(
                    interactionSource = remember { MutableInteractionSource() },
                    indication = null,
                    onClick = onTapStop,
                ),
            contentAlignment = Alignment.Center,
        ) {
            Canvas(Modifier.size(68.dp)) {
                val cx = size.width / 2f
                val cy = size.height / 2f
                val e = energy.coerceIn(0f, 1.25f)
                val baseR = size.minDimension * (0.355f + e * 0.048f)
                val wobbleAmp = baseR * (
                    (if (speaking) 0.036f else 0.018f) +
                        e * 0.042f +
                        rippleImpulse * 0.055f
                    )

                val cCyan = when {
                    connecting -> Color(0xFF7DD3FC)
                    speaking -> Color(0xFF38F2FF)
                    else -> Color(0xFF22D3EE)
                }
                val cViolet = when {
                    connecting -> Color(0xFFA78BFA)
                    speaking -> Color(0xFF9B5CFF)
                    else -> Color(0xFF6366F1)
                }
                val cMagenta = when {
                    connecting -> Color(0xFF38BDF8)
                    speaking -> Color(0xFFFF4FD8)
                    else -> Color(0xFF34D399)
                }
                val cGold = Color(0xFFFFC078)

                // 1. Soft atmospheric glow behind the glass sphere
                drawCircle(
                    brush = Brush.radialGradient(
                        colors = listOf(
                            cCyan.copy(alpha = 0.26f + e * 0.16f),
                            cViolet.copy(alpha = 0.15f + e * 0.10f),
                            cMagenta.copy(alpha = 0.06f + e * 0.05f),
                            Color.Transparent,
                        ),
                        center = Offset(cx, cy),
                        radius = baseR * 1.55f,
                    ),
                    radius = baseR * 1.55f,
                    center = Offset(cx, cy),
                )

                // 2. Coupled capillary surface-tension contour (clean liquid circle with damped ripples)
                val steps = 72
                val contour = Path()
                for (i in 0..steps) {
                    val a = (i.toFloat() / steps) * (2f * PI.toFloat())
                    val m2 = sin(a * 2f + phase * 1.6f) * 0.34f
                    val m3 = cos(a * 3f - phase * 2.1f) * 0.32f
                    val m4 = sin(a * 4f + phase * 2.9f) * (0.20f + rippleImpulse * 0.22f)
                    val m5 = cos(a * 5f - phase * 3.4f) * (0.14f + rippleImpulse * 0.18f)
                    val rad = baseR + wobbleAmp * (m2 + m3 + m4 + m5)
                    val px = cx + cos(a) * rad
                    val py = cy + sin(a) * rad
                    if (i == 0) contour.moveTo(px, py) else contour.lineTo(px, py)
                }
                contour.close()

                // 3. Semi-transparent crystal core + inner fluid & quantum wave design
                clipPath(contour) {
                    drawRect(
                        brush = Brush.radialGradient(
                            colors = listOf(
                                Color(0x66161F38),
                                Color(0x990D1224),
                                Color(0xC2070A14),
                            ),
                            center = Offset(cx - baseR * 0.22f, cy - baseR * 0.22f),
                            radius = baseR * 1.38f,
                        ),
                    )

                    // Swirling internal liquid density lobes
                    val orbitR = baseR * (0.30f + e * 0.14f)
                    val b1 = Offset(cx + cos(phase * 1.05f) * orbitR, cy + sin(phase * 1.25f) * orbitR)
                    val b2 = Offset(cx + cos(phase * 0.88f + 2.09f) * orbitR, cy + sin(phase * 1.12f + 2.09f) * orbitR)
                    val b3 = Offset(cx + cos(-phase * 1.18f + 4.18f) * orbitR * 0.92f, cy + sin(-phase * 0.92f + 4.18f) * orbitR * 0.92f)

                    drawCircle(
                        brush = Brush.radialGradient(
                            colors = listOf(cCyan.copy(alpha = 0.68f), cCyan.copy(alpha = 0.16f), Color.Transparent),
                            center = b1,
                            radius = baseR * 0.92f,
                        ),
                        radius = baseR * 0.92f,
                        center = b1,
                    )
                    drawCircle(
                        brush = Brush.radialGradient(
                            colors = listOf(cViolet.copy(alpha = 0.66f), cViolet.copy(alpha = 0.15f), Color.Transparent),
                            center = b2,
                            radius = baseR * 0.88f,
                        ),
                        radius = baseR * 0.88f,
                        center = b2,
                    )
                    drawCircle(
                        brush = Brush.radialGradient(
                            colors = listOf(cMagenta.copy(alpha = 0.58f), cMagenta.copy(alpha = 0.14f), Color.Transparent),
                            center = b3,
                            radius = baseR * 0.80f,
                        ),
                        radius = baseR * 0.80f,
                        center = b3,
                    )

                    // Inner standing-wave light ribbons inside the liquid core
                    for (waveIdx in 0..1) {
                        val wPath = Path()
                        val wSegs = 40
                        val freq = if (waveIdx == 0) 3.0f else 5.0f
                        val amp = baseR * (0.14f + e * 0.22f) * (if (waveIdx == 0) 1f else 0.72f)
                        val wPhase = phase * (if (waveIdx == 0) 2.6f else -3.1f) + waveIdx * 1.4f
                        for (j in 0..wSegs) {
                            val u = (j.toFloat() / wSegs) * 2f - 1f
                            val env = (1f - u * u).coerceAtLeast(0f)
                            val x = cx + u * baseR * 0.92f
                            val y = cy + sin(u * freq * PI.toFloat() + wPhase) * amp * env
                            if (j == 0) wPath.moveTo(x, y) else wPath.lineTo(x, y)
                        }
                        drawPath(
                            path = wPath,
                            brush = Brush.horizontalGradient(
                                colors = listOf(
                                    Color.Transparent,
                                    (if (waveIdx == 0) cCyan else cMagenta).copy(alpha = 0.62f + e * 0.25f),
                                    Color.White.copy(alpha = 0.75f),
                                    (if (waveIdx == 0) cViolet else cGold).copy(alpha = 0.55f),
                                    Color.Transparent,
                                ),
                                startX = cx - baseR,
                                endX = cx + baseR,
                            ),
                            style = Stroke(width = (1.35f + e * 0.6f) * density, cap = StrokeCap.Round),
                        )
                    }

                    // Luminous quantum core singularity
                    val coreR = baseR * (0.20f + e * 0.12f)
                    drawCircle(
                        brush = Brush.radialGradient(
                            colors = listOf(Color.White.copy(alpha = 0.88f), cCyan.copy(alpha = 0.35f), Color.Transparent),
                            center = Offset(cx, cy),
                            radius = coreR * 1.8f,
                        ),
                        radius = coreR * 1.8f,
                        center = Offset(cx, cy),
                    )

                    // Bottom-right internal refractive caustic reflection
                    drawOval(
                        brush = Brush.radialGradient(
                            colors = listOf(cCyan.copy(alpha = 0.45f), Color.Transparent),
                            center = Offset(cx + baseR * 0.28f, cy + baseR * 0.48f),
                            radius = baseR * 0.56f,
                        ),
                        topLeft = Offset(cx - baseR * 0.26f, cy + baseR * 0.14f),
                        size = Size(baseR * 1.06f, baseR * 0.68f),
                    )

                    // Physical solid-glass top-left specular crescent highlight
                    drawOval(
                        brush = Brush.linearGradient(
                            colors = listOf(
                                Color.White.copy(alpha = 0.74f),
                                Color.White.copy(alpha = 0.16f),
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
                        color = Color.White.copy(alpha = 0.92f),
                        radius = baseR * 0.085f,
                        center = Offset(cx - baseR * 0.34f, cy - baseR * 0.42f),
                    )
                }

                // 4. Prismatic chromatic-dispersion Fresnel glass rim
                drawPath(
                    path = contour,
                    brush = Brush.linearGradient(
                        colors = listOf(
                            Color.White.copy(alpha = 0.82f),
                            cCyan.copy(alpha = 0.55f),
                            cViolet.copy(alpha = 0.48f),
                            cMagenta.copy(alpha = 0.52f),
                            Color.White.copy(alpha = 0.32f),
                        ),
                        start = Offset(cx - baseR, cy - baseR),
                        end = Offset(cx + baseR, cy + baseR),
                    ),
                    style = Stroke(width = 1.45f * density),
                )
            }
        }

        // ---- Small semi-transparent frosted-glass caption pill beneath the orb
        val displayLine = caption?.takeIf { it.isNotBlank() }
            ?: when (state) {
                "connecting" -> "Connecting…"
                "speaking" -> "Speaking…"
                else -> "Listening…"
            }

        Spacer(Modifier.height(3.dp))
        val capShape = RoundedCornerShape(14.dp)
        Box(
            modifier = Modifier
                .widthIn(min = 96.dp, max = 280.dp)
                .clip(capShape)
                .background(
                    Brush.verticalGradient(
                        listOf(Color(0x9E141826), Color(0xBA0A0D16)),
                    ),
                )
                .border(0.8.dp, Color(0x42FFFFFF), capShape)
                .padding(horizontal = 12.dp, vertical = 5.dp),
            contentAlignment = Alignment.Center,
        ) {
            AnimatedContent(
                targetState = displayLine,
                transitionSpec = {
                    (fadeIn(tween(180)) + slideInVertically { it / 3 }) togetherWith fadeOut(tween(110))
                },
                label = "orbCaption",
            ) { line ->
                BasicText(
                    text = line,
                    style = TextStyle(
                        color = Color(0xF2F5F7FF),
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.Medium,
                        textAlign = TextAlign.Center,
                    ),
                    maxLines = 2,
                    overflow = TextOverflow.Ellipsis,
                )
            }
        }
    }
}
