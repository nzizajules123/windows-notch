package com.windowsnotch.island

import android.app.Activity
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.OpenableColumns
import android.widget.Toast
import kotlin.concurrent.thread

/** Share → "Send to PC": a link, some text or a file goes to the linked PC (files land in Downloads\From phone there). */
class ShareToPcActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (!PcLink.paired(this)) { say("Link with your PC first: open Notch Island → Link with your PC"); finish(); return }
        PcLink.start(this)
        val i = intent
        @Suppress("DEPRECATION")
        val stream: Uri? = if (Build.VERSION.SDK_INT >= 33) i.getParcelableExtra(Intent.EXTRA_STREAM, Uri::class.java) else i.getParcelableExtra(Intent.EXTRA_STREAM)
        val text = i.getStringExtra(Intent.EXTRA_TEXT)
        thread(name = "share-to-pc") {
            // give the link a moment to connect if it was asleep
            repeat(25) { if (!PcLink.connected) Thread.sleep(200) }
            val msg = when {
                !PcLink.connected -> "Your PC isn't reachable — same Wi-Fi, and the notch running on it?"
                stream != null -> sendFile(stream)
                !text.isNullOrBlank() -> if (PcLink.sendText(text)) "Sent to ${PcLink.pcName} ✓" else "Couldn't send it."
                else -> "Nothing to send."
            }
            runOnUiThread { say(msg); finish() }
        }
    }

    private fun sendFile(uri: Uri): String {
        var name = "file"
        var size = -1L
        runCatching {
            contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { c ->
                if (c.moveToFirst()) { name = c.getString(0) ?: name; size = c.getLong(1) }
            }
        }
        if (size > 100L * 1024 * 1024) return "That file is over 100 MB — too big to send this way."
        val bytes = runCatching { contentResolver.openInputStream(uri)?.use { it.readBytes() } }.getOrNull() ?: return "Couldn't read the file."
        return if (PcLink.sendFile(name, bytes)) "Sent $name to ${PcLink.pcName} ✓" else "The transfer didn't finish."
    }

    private fun say(s: String) = Toast.makeText(this, s, Toast.LENGTH_LONG).show()
}
