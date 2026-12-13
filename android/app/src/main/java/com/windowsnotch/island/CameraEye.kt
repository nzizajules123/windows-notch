package com.windowsnotch.island

import android.Manifest
import android.annotation.SuppressLint
import android.app.Activity
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.ImageFormat
import android.graphics.Matrix
import android.graphics.SurfaceTexture
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.hardware.camera2.CaptureRequest
import android.media.ImageReader
import android.os.Bundle
import android.os.Handler
import android.os.HandlerThread
import android.view.Surface
import androidx.core.content.ContextCompat
import java.io.ByteArrayOutputStream
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicReference

/**
 * Switches on the phone's camera briefly via a translucent foreground activity, grabs a single
 * well-exposed, upright JPEG frame, and shuts the camera straight back off so Gemini Live can
 * see what is in front of the user and explain it aloud ("what is this?").
 */
object CameraEye {
    data class Result(val jpeg: ByteArray? = null, val error: String? = null)

    @Volatile internal var pendingLatch: CountDownLatch? = null
    internal val pendingResult = AtomicReference<Result?>(null)

    fun hasPermission(ctx: Context): Boolean =
        ContextCompat.checkSelfPermission(ctx, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED

    /** Blocks up to [timeoutMs] while [CameraSnapActivity] captures a single JPEG frame. */
    fun capture(ctx: Context, front: Boolean = false, timeoutMs: Long = 12_000L): Result {
        val latch = CountDownLatch(1)
        pendingResult.set(null)
        pendingLatch = latch

        val starter: Context = IslandService.instance ?: ctx
        val intent = Intent(starter, CameraSnapActivity::class.java)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_NO_ANIMATION)
            .putExtra("front", front)
        runCatching { starter.startActivity(intent) }.onFailure {
            pendingLatch = null
            return Result(error = "Couldn't open the camera: ${it.message}")
        }

        val ok = latch.await(timeoutMs, TimeUnit.MILLISECONDS)
        pendingLatch = null
        if (!ok) return Result(error = "The camera took too long to respond.")
        return pendingResult.get() ?: Result(error = "Couldn't capture a photo.")
    }

    internal fun deliver(res: Result) {
        pendingResult.set(res)
        pendingLatch?.countDown()
    }
}

/** Tiny invisible activity so Android 14/15 allows camera access and permission prompts cleanly. */
class CameraSnapActivity : Activity() {
    private val finished = AtomicBoolean(false)
    private var front = false
    private var bgThread: HandlerThread? = null
    private var bgHandler: Handler? = null
    private var cameraDevice: CameraDevice? = null
    private var captureSession: CameraCaptureSession? = null
    private var imageReader: ImageReader? = null
    private var previewTexture: SurfaceTexture? = null
    private var previewSurface: Surface? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        front = intent.getBooleanExtra("front", false)
        if (CameraEye.hasPermission(this)) {
            startCapture()
        } else {
            requestPermissions(arrayOf(Manifest.permission.CAMERA), 91)
        }
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        if (requestCode == 91 && grantResults.firstOrNull() == PackageManager.PERMISSION_GRANTED) {
            startCapture()
        } else {
            done(CameraEye.Result(error = "Camera permission is needed so I can look through the camera and tell you what it is."))
        }
    }

    @SuppressLint("MissingPermission")
    private fun startCapture() {
        Island.hint("📸 Looking with camera…")
        val thread = HandlerThread("camera-eye").also { it.start() }
        val handler = Handler(thread.looper)
        bgThread = thread
        bgHandler = handler

        // Hard safety timeout so the activity never hangs
        handler.postDelayed({ done(CameraEye.Result(error = "Camera timed out.")) }, 9_500L)

        runCatching {
            val mgr = getSystemService(CameraManager::class.java)
            val wantFacing = if (front) CameraCharacteristics.LENS_FACING_FRONT else CameraCharacteristics.LENS_FACING_BACK
            var camId = mgr.cameraIdList.firstOrNull {
                mgr.getCameraCharacteristics(it).get(CameraCharacteristics.LENS_FACING) == wantFacing
            } ?: mgr.cameraIdList.firstOrNull()
            if (camId == null) {
                done(CameraEye.Result(error = "No camera found on this phone."))
                return
            }

            val chars = mgr.getCameraCharacteristics(camId)
            val sensorOrientation = chars.get(CameraCharacteristics.SENSOR_ORIENTATION) ?: 90
            val facing = chars.get(CameraCharacteristics.LENS_FACING) ?: wantFacing
            val map = chars.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP)
            val sizes = map?.getOutputSizes(ImageFormat.JPEG).orEmpty()
            val pick = sizes
                .filter { it.width in 640..1600 && it.height in 480..1200 }
                .minByOrNull { kotlin.math.abs(it.width - 1024) + kotlin.math.abs(it.height - 768) }
                ?: sizes.minByOrNull { kotlin.math.abs(it.width - 800) }
                ?: android.util.Size(640, 480)

            val reader = ImageReader.newInstance(pick.width, pick.height, ImageFormat.JPEG, 2)
            imageReader = reader
            reader.setOnImageAvailableListener({ r ->
                val img = runCatching { r.acquireLatestImage() }.getOrNull() ?: return@setOnImageAvailableListener
                try {
                    val buf = img.planes[0].buffer
                    val raw = ByteArray(buf.remaining())
                    buf.get(raw)
                    val upright = normalizeJpeg(raw, sensorOrientation, facing == CameraCharacteristics.LENS_FACING_FRONT)
                    done(CameraEye.Result(jpeg = upright))
                } catch (t: Throwable) {
                    done(CameraEye.Result(error = "Couldn't read camera image: ${t.message}"))
                } finally {
                    img.close()
                }
            }, handler)

            val tex = SurfaceTexture(1).apply { setDefaultBufferSize(640, 480) }
            val surf = Surface(tex)
            previewTexture = tex
            previewSurface = surf

            mgr.openCamera(camId, object : CameraDevice.StateCallback() {
                override fun onOpened(camera: CameraDevice) {
                    if (finished.get()) { camera.close(); return }
                    cameraDevice = camera
                    runCatching {
                        @Suppress("DEPRECATION")
                        camera.createCaptureSession(
                            listOf(surf, reader.surface),
                            object : CameraCaptureSession.StateCallback() {
                                override fun onConfigured(session: CameraCaptureSession) {
                                    if (finished.get()) return
                                    captureSession = session
                                    runCatching {
                                        // Brief preview warm-up so auto-exposure & auto-focus settle
                                        val previewReq = camera.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW).apply {
                                            addTarget(surf)
                                            set(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE)
                                            set(CaptureRequest.CONTROL_AE_MODE, CaptureRequest.CONTROL_AE_MODE_ON)
                                        }
                                        session.setRepeatingRequest(previewReq.build(), null, handler)

                                        handler.postDelayed({
                                            if (finished.get()) return@postDelayed
                                            runCatching {
                                                val snapReq = camera.createCaptureRequest(CameraDevice.TEMPLATE_STILL_CAPTURE).apply {
                                                    addTarget(reader.surface)
                                                    set(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE)
                                                    set(CaptureRequest.CONTROL_AE_MODE, CaptureRequest.CONTROL_AE_MODE_ON)
                                                }
                                                session.capture(snapReq.build(), null, handler)
                                            }.onFailure { e ->
                                                done(CameraEye.Result(error = "Couldn't snap photo: ${e.message}"))
                                            }
                                        }, 480L)
                                    }.onFailure { e ->
                                        done(CameraEye.Result(error = "Camera preview failed: ${e.message}"))
                                    }
                                }

                                override fun onConfigureFailed(session: CameraCaptureSession) {
                                    done(CameraEye.Result(error = "Couldn't start camera session."))
                                }
                            },
                            handler,
                        )
                    }.onFailure { e ->
                        done(CameraEye.Result(error = "Camera session error: ${e.message}"))
                    }
                }

                override fun onDisconnected(camera: CameraDevice) {
                    camera.close()
                    done(CameraEye.Result(error = "Camera was disconnected."))
                }

                override fun onError(camera: CameraDevice, error: Int) {
                    camera.close()
                    done(CameraEye.Result(error = "Camera error ($error)."))
                }
            }, handler)
        }.onFailure { e ->
            done(CameraEye.Result(error = "Camera failed: ${e.message}"))
        }
    }

    private fun normalizeJpeg(raw: ByteArray, sensorOrientation: Int, isFront: Boolean): ByteArray {
        val bmp = BitmapFactory.decodeByteArray(raw, 0, raw.size) ?: return raw
        val maxSide = 768f
        val scale = minOf(1f, maxSide / maxOf(bmp.width, bmp.height).toFloat())
        val m = Matrix().apply {
            postScale(scale, scale)
            if (sensorOrientation != 0) postRotate(sensorOrientation.toFloat())
            if (isFront) postScale(-1f, 1f)
        }
        val rotated = Bitmap.createBitmap(bmp, 0, 0, bmp.width, bmp.height, m, true)
        if (rotated !== bmp) bmp.recycle()
        val out = ByteArrayOutputStream()
        rotated.compress(Bitmap.CompressFormat.JPEG, 82, out)
        rotated.recycle()
        return out.toByteArray()
    }

    private fun done(res: CameraEye.Result) {
        if (!finished.compareAndSet(false, true)) return
        cleanup()
        CameraEye.deliver(res)
        runOnUiThread {
            finish()
            @Suppress("DEPRECATION")
            overridePendingTransition(0, 0)
        }
    }

    private fun cleanup() {
        runCatching { captureSession?.close() }; captureSession = null
        runCatching { cameraDevice?.close() }; cameraDevice = null
        runCatching { imageReader?.close() }; imageReader = null
        runCatching { previewSurface?.release() }; previewSurface = null
        runCatching { previewTexture?.release() }; previewTexture = null
        runCatching { bgThread?.quitSafely() }; bgThread = null
        bgHandler = null
    }

    override fun onDestroy() {
        if (finished.compareAndSet(false, true)) {
            cleanup()
            CameraEye.deliver(CameraEye.Result(error = "Camera capture cancelled."))
        }
        super.onDestroy()
    }
}
