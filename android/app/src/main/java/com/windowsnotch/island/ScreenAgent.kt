package com.windowsnotch.island

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.GestureDescription
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.graphics.Path
import android.graphics.Rect
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.accessibility.AccessibilityNodeInfo
import android.view.accessibility.AccessibilityWindowInfo
import org.json.JSONArray
import org.json.JSONObject
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

/**
 * Gives the Notch voice AI full hands-free control over the phone's screen through IslandService:
 * reading what is on screen, tapping or long-pressing elements, typing/clearing/submitting text
 * in active fields, scrolling, scrolling until something appears, searching inside any app, and swiping.
 *
 * Designed to run on a background worker thread (multi-step actions like scroll_to and search_in_app
 * pause briefly between steps so apps can render). Never interacts with Notch's own overlay window.
 */
object ScreenAgent {

    private val TOOL_NAMES = setOf(
        "read_screen",
        "tap_element",
        "type_text",
        "clear_text",
        "press_enter",
        "scroll_screen",
        "scroll_to",
        "search_in_app",
        "swipe_screen",
    )

    fun handles(name: String): Boolean = name in TOOL_NAMES

    private data class SnapshotItem(
        val index: Int,
        val label: String,
        val bounds: Rect,
        val role: String,
        val clickable: Boolean,
        val editable: Boolean,
        val focused: Boolean,
    )

    @Volatile
    private var lastSnapshot: List<SnapshotItem> = emptyList()

    private val main = Handler(Looper.getMainLooper())

    // ------------------------------------------------------------------ Gemini tool declarations
    private fun str(d: String) = JSONObject().put("type", "STRING").put("description", d)
    private fun bool(d: String) = JSONObject().put("type", "BOOLEAN").put("description", d)
    private fun int(d: String) = JSONObject().put("type", "INTEGER").put("description", d)
    private fun choice(d: String, vararg v: String) =
        JSONObject().put("type", "STRING").put("description", d).put("enum", JSONArray(v.toList()))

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
            "read_screen",
            "Read what is currently on the phone's screen: the active app, any focused text box, and numbered buttons, links, inputs, and visible text. Call this before tapping when you aren't sure what is on screen.",
            "filter" to str("Optional keyword to only list matching elements"),
        ),
        tool(
            "tap_element",
            "Tap (or long-press) a button, link, tab, input field, or item on screen by its visible text/label or by its #number from read_screen.",
            "target" to str("Visible text, label, or hint of the element to tap"),
            "index" to int("Optional #number from the last read_screen result"),
            "long_press" to bool("True to long-press instead of a normal tap (default false)"),
        ),
        tool(
            "type_text",
            "Type or write text into the currently active/focused text box (e.g. when the user is about to type a message, search, note, or form), or into a named field. Can replace or append, and optionally press Send/Search/Enter.",
            "text" to str("The exact text to write"),
            "target" to str("Optional label/hint of a specific text field to focus first; omit to type into whichever field is currently active"),
            "append" to bool("True to add onto the existing text instead of replacing it (default false)"),
            "submit" to bool("True to press Enter / Send / Search right after typing (default false)"),
            required = listOf("text"),
        ),
        tool(
            "clear_text",
            "Clear all text from the currently active text field (or a named field).",
            "target" to str("Optional label/hint of the text field to clear"),
        ),
        tool(
            "press_enter",
            "Submit the currently active text field by pressing Enter / Search / Send / Go.",
        ),
        tool(
            "scroll_screen",
            "Scroll the current screen up, down, left, or right and report what is now visible.",
            "direction" to choice("Direction to move the viewport ('down' reveals content further down)", "down", "up", "left", "right"),
            "amount" to choice("How far to scroll (default 'normal')", "small", "normal", "large"),
            required = listOf("direction"),
        ),
        tool(
            "scroll_to",
            "Keep scrolling in a direction until a specific text or item appears on screen (e.g. 'scroll down until you see Settings'). Optionally tap it once found.",
            "target" to str("Text or item to look for while scrolling"),
            "direction" to choice("Direction to scroll (default 'down')", "down", "up", "left", "right"),
            "max_scrolls" to int("Maximum scroll steps to try (1-15, default 8)"),
            "tap_when_found" to bool("True to tap the item as soon as it is found (default false)"),
            required = listOf("target"),
        ),
        tool(
            "search_in_app",
            "Search inside the current app — or open a specific app first, tap its search bar, type the query, and submit it.",
            "query" to str("What to search for"),
            "app" to str("Optional app name to open first (e.g. YouTube, WhatsApp, Settings, Play Store)"),
            required = listOf("query"),
        ),
        tool(
            "swipe_screen",
            "Perform a quick swipe gesture across the screen (e.g. next video/short, switch tabs, dismiss a card).",
            "direction" to choice("Direction the finger moves", "up", "down", "left", "right"),
            required = listOf("direction"),
        ),
    )

    // ------------------------------------------------------------------ dispatch
    fun act(ctx: Context, name: String, a: JSONObject): String? {
        if (!handles(name)) return null
        val svc = IslandService.instance
            ?: return "Screen control needs Notch Island turned on in Accessibility settings."
        return when (name) {
            "read_screen" -> readScreen(ctx, svc, a.optString("filter").trim())
            "tap_element" -> tapElement(
                svc,
                a.optString("target").trim(),
                if (a.has("index")) a.optInt("index", -1) else -1,
                a.optBoolean("long_press", false),
            )
            "type_text" -> typeText(
                ctx,
                svc,
                a.optString("text"),
                a.optString("target").trim(),
                a.optBoolean("append", false),
                a.optBoolean("submit", false),
            )
            "clear_text" -> clearText(ctx, svc, a.optString("target").trim())
            "press_enter" -> pressEnter(svc)
            "scroll_screen" -> scrollScreen(
                ctx,
                svc,
                a.optString("direction", "down").lowercase(),
                a.optString("amount", "normal").lowercase(),
            )
            "scroll_to" -> scrollTo(
                ctx,
                svc,
                a.optString("target").trim(),
                a.optString("direction", "down").lowercase(),
                a.optInt("max_scrolls", 8).coerceIn(1, 15),
                a.optBoolean("tap_when_found", false),
            )
            "search_in_app" -> searchInApp(
                ctx,
                svc,
                a.optString("query").trim(),
                a.optString("app").trim(),
            )
            "swipe_screen" -> swipeScreen(svc, a.optString("direction", "up").lowercase())
            else -> null
        }
    }

    // ------------------------------------------------------------------ active window & tree helpers
    private fun activeRoot(svc: AccessibilityService): AccessibilityNodeInfo? {
        val own = svc.packageName
        val primary = runCatching { svc.rootInActiveWindow }.getOrNull()
        if (primary != null && primary.packageName?.toString() != own) return primary
        val wins = runCatching { svc.windows }.getOrNull().orEmpty()
        // Pick the topmost non-Notch application window
        val appWin = wins
            .filter { it.type == AccessibilityWindowInfo.TYPE_APPLICATION }
            .sortedByDescending { it.layer }
            .firstOrNull { w ->
                val r = runCatching { w.root }.getOrNull()
                r != null && r.packageName?.toString() != own
            }
        return appWin?.root ?: primary
    }

    private fun noScreenMsg(): String =
        "I can't read the screen yet — please toggle Notch Island off and back on once in Android Accessibility settings so it gets screen-reading permission."

    private fun appLabel(ctx: Context, pkg: String?): String {
        if (pkg.isNullOrBlank()) return "Unknown app"
        return runCatching {
            val pm = ctx.packageManager
            pm.getApplicationLabel(pm.getApplicationInfo(pkg, 0)).toString()
        }.getOrDefault(pkg)
    }

    private fun nodeLabel(n: AccessibilityNodeInfo): String {
        val t = n.text?.toString()?.trim().orEmpty()
        val d = n.contentDescription?.toString()?.trim().orEmpty()
        val h = if (Build.VERSION.SDK_INT >= 26) n.hintText?.toString()?.trim().orEmpty() else ""
        return when {
            t.isNotEmpty() && d.isNotEmpty() && !t.equals(d, true) -> "$t ($d)"
            t.isNotEmpty() -> t
            d.isNotEmpty() -> d
            h.isNotEmpty() -> h
            else -> ""
        }
    }

    private fun nodeRole(n: AccessibilityNodeInfo): String {
        val cls = n.className?.toString().orEmpty()
        return when {
            n.isEditable || cls.contains("EditText", true) -> "input"
            cls.contains("Switch", true) || cls.contains("Toggle", true) -> "switch"
            cls.contains("CheckBox", true) -> "checkbox"
            cls.contains("Button", true) -> "button"
            cls.contains("Tab", true) -> "tab"
            n.isClickable -> "clickable"
            else -> "text"
        }
    }

    private fun collectNodes(root: AccessibilityNodeInfo): List<AccessibilityNodeInfo> {
        val out = ArrayList<AccessibilityNodeInfo>(128)
        val stack = ArrayDeque<AccessibilityNodeInfo>()
        stack.add(root)
        while (stack.isNotEmpty() && out.size < 450) {
            val cur = stack.removeFirst()
            if (!cur.isVisibleToUser) continue
            out.add(cur)
            val count = cur.childCount
            for (i in 0 until count) {
                val c = cur.getChild(i) ?: continue
                stack.add(c)
            }
        }
        return out
    }

    // ------------------------------------------------------------------ read_screen
    private fun readScreen(ctx: Context, svc: AccessibilityService, filter: String): String {
        val root = activeRoot(svc) ?: return noScreenMsg()
        val pkg = root.packageName?.toString()
        val app = appLabel(ctx, pkg)
        val all = collectNodes(root)

        val focusedInput = runCatching { root.findFocus(AccessibilityNodeInfo.FOCUS_INPUT) }.getOrNull()
            ?: all.firstOrNull { it.isEditable && it.isFocused }

        val items = ArrayList<SnapshotItem>()
        val seen = HashSet<String>()
        var idx = 1

        for (n in all) {
            val rawLabel = nodeLabel(n).replace(Regex("\\s+"), " ").take(90)
            val editable = n.isEditable || n.className?.toString()?.contains("EditText", true) == true
            val interactive = n.isClickable || editable || n.isCheckable
            if (rawLabel.isEmpty() && !editable) continue
            if (filter.isNotEmpty() && !rawLabel.contains(filter, true) &&
                !(n.viewIdResourceName?.contains(filter, true) == true)
            ) continue

            val rect = Rect()
            n.getBoundsInScreen(rect)
            if (rect.width() <= 0 || rect.height() <= 0) continue

            val label = rawLabel.ifEmpty { "Empty text field" }
            val key = "${label.lowercase()}|${rect.left / 20}|${rect.top / 20}"
            if (!seen.add(key)) continue
            if (!interactive && label.length < 2) continue

            items.add(
                SnapshotItem(
                    index = idx++,
                    label = label,
                    bounds = rect,
                    role = nodeRole(n),
                    clickable = n.isClickable,
                    editable = editable,
                    focused = n.isFocused,
                ),
            )
            if (items.size >= 55) break
        }
        lastSnapshot = items

        val sb = StringBuilder()
        sb.append("App: $app.")
        if (focusedInput != null) {
            val curText = focusedInput.text?.toString()?.take(80).orEmpty()
            val hint = if (Build.VERSION.SDK_INT >= 26) focusedInput.hintText?.toString().orEmpty() else ""
            sb.append(" Active text field: ")
            if (hint.isNotEmpty()) sb.append("\"$hint\" ")
            sb.append(if (curText.isNotEmpty()) "(currently: \"$curText\")." else "(empty, ready to type).")
        }
        if (items.isEmpty()) {
            sb.append(if (filter.isNotEmpty()) " No elements matching \"$filter\"." else " No readable text elements visible.")
        } else {
            sb.append("\nVisible elements:\n")
            for (it in items) {
                val flags = buildString {
                    append(it.role)
                    if (it.focused) append(",focused")
                }
                sb.append("#${it.index} [$flags] ${it.label}\n")
            }
        }
        return sb.toString().trim()
    }

    // ------------------------------------------------------------------ tap_element
    private fun findBestNode(nodes: List<AccessibilityNodeInfo>, query: String, preferEditable: Boolean = false): AccessibilityNodeInfo? {
        val q = query.lowercase().trim()
        if (q.isEmpty()) return null
        fun score(n: AccessibilityNodeInfo): Int {
            val t = n.text?.toString()?.trim()?.lowercase().orEmpty()
            val d = n.contentDescription?.toString()?.trim()?.lowercase().orEmpty()
            val h = if (Build.VERSION.SDK_INT >= 26) n.hintText?.toString()?.trim()?.lowercase().orEmpty() else ""
            val id = n.viewIdResourceName?.substringAfterLast('/')?.lowercase().orEmpty()
            var s = when {
                t == q || d == q || h == q -> 100
                t.startsWith(q) || d.startsWith(q) || h.startsWith(q) -> 80
                t.contains(q) || d.contains(q) || h.contains(q) -> 60
                id.contains(q) -> 40
                else -> 0
            }
            if (s == 0) return 0
            if (preferEditable && (n.isEditable || n.className?.toString()?.contains("EditText", true) == true)) s += 35
            if (n.isClickable) s += 15
            if (n.isFocused) s += 5
            return s
        }
        return nodes.mapNotNull { n -> val sc = score(n); if (sc > 0) n to sc else null }
            .maxByOrNull { it.second }?.first
    }

    private fun clickNodeOrTap(svc: AccessibilityService, node: AccessibilityNodeInfo, longPress: Boolean): Boolean {
        val action = if (longPress) AccessibilityNodeInfo.ACTION_LONG_CLICK else AccessibilityNodeInfo.ACTION_CLICK
        var cur: AccessibilityNodeInfo? = node
        var hops = 0
        while (cur != null && hops < 5) {
            val ok = if (longPress) cur.isLongClickable else cur.isClickable
            if (ok && runCatching { cur.performAction(action) }.getOrDefault(false)) return true
            cur = cur.parent
            hops++
        }
        // Fallback: dispatch a real touch gesture at the node's center
        val r = Rect()
        node.getBoundsInScreen(r)
        if (r.width() <= 0 || r.height() <= 0) return false
        return gestureTap(svc, r.exactCenterX(), r.exactCenterY(), if (longPress) 700L else 60L)
    }

    private fun tapElement(svc: AccessibilityService, target: String, index: Int, longPress: Boolean): String {
        val root = activeRoot(svc) ?: return noScreenMsg()
        if (index > 0) {
            val snap = lastSnapshot.firstOrNull { it.index == index }
                ?: return "No element #$index in the last screen reading. Call read_screen first."
            val ok = gestureTap(svc, snap.bounds.exactCenterX(), snap.bounds.exactCenterY(), if (longPress) 700L else 60L)
            return if (ok) "${if (longPress) "Long-pressed" else "Tapped"} \"${snap.label}\"." else "Couldn't tap \"${snap.label}\"."
        }
        if (target.isEmpty()) return "Tell me what to tap (a label or #number)."
        val nodes = collectNodes(root)
        val match = findBestNode(nodes, target)
            ?: return "I don't see \"$target\" on screen right now."
        val label = nodeLabel(match).ifEmpty { target }
        val ok = clickNodeOrTap(svc, match, longPress)
        return if (ok) "${if (longPress) "Long-pressed" else "Tapped"} \"$label\"." else "Found \"$label\" but couldn't tap it."
    }

    // ------------------------------------------------------------------ type_text / clear_text / press_enter
    private fun findTargetInput(svc: AccessibilityService, root: AccessibilityNodeInfo, target: String): AccessibilityNodeInfo? {
        val nodes = collectNodes(root)
        if (target.isNotEmpty()) {
            val match = findBestNode(nodes, target, preferEditable = true)
            if (match != null) {
                clickNodeOrTap(svc, match, false)
                runCatching { match.performAction(AccessibilityNodeInfo.ACTION_FOCUS) }
                Thread.sleep(280)
                // Re-fetch focused node after tapping
                val freshRoot = activeRoot(svc)
                val focused = freshRoot?.let { runCatching { it.findFocus(AccessibilityNodeInfo.FOCUS_INPUT) }.getOrNull() }
                return focused ?: match
            }
        }
        val focused = runCatching { root.findFocus(AccessibilityNodeInfo.FOCUS_INPUT) }.getOrNull()
        if (focused != null && (focused.isEditable || focused.className?.toString()?.contains("EditText", true) == true)) {
            return focused
        }
        // Fallback: any focused editable node in the tree, or the first visible editable field
        val editables = nodes.filter { it.isEditable || it.className?.toString()?.contains("EditText", true) == true }
        val chosen = editables.firstOrNull { it.isFocused } ?: editables.firstOrNull()
        if (chosen != null) {
            clickNodeOrTap(svc, chosen, false)
            runCatching { chosen.performAction(AccessibilityNodeInfo.ACTION_FOCUS) }
            Thread.sleep(220)
        }
        return chosen
    }

    private fun setNodeText(ctx: Context, node: AccessibilityNodeInfo, text: String): Boolean {
        val args = Bundle().apply {
            putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, text)
        }
        if (runCatching { node.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT, args) }.getOrDefault(false)) {
            return true
        }
        // Fallback for custom WebView/Compose fields: paste via clipboard
        val latch = CountDownLatch(1)
        var pasted = false
        main.post {
            runCatching {
                val cm = ctx.getSystemService(ClipboardManager::class.java)
                val prev = cm.primaryClip
                cm.setPrimaryClip(ClipData.newPlainText("notch_type", text))
                // Select all before pasting if replacing
                val sel = Bundle().apply {
                    putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_START_INT, 0)
                    putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_END_INT, node.text?.length ?: 0)
                }
                runCatching { node.performAction(AccessibilityNodeInfo.ACTION_SET_SELECTION, sel) }
                pasted = runCatching { node.performAction(AccessibilityNodeInfo.ACTION_PASTE) }.getOrDefault(false)
                if (prev != null) {
                    main.postDelayed({ runCatching { cm.setPrimaryClip(prev) } }, 600)
                }
            }
            latch.countDown()
        }
        latch.await(2, TimeUnit.SECONDS)
        return pasted
    }

    private fun typeText(
        ctx: Context,
        svc: AccessibilityService,
        text: String,
        target: String,
        append: Boolean,
        submit: Boolean,
    ): String {
        val root = activeRoot(svc) ?: return noScreenMsg()
        val field = findTargetInput(svc, root, target)
            ?: return if (target.isNotEmpty()) "Couldn't find an input field called \"$target\"."
            else "No active text box is on screen right now. Tap a text box first or tell me which field to write in."

        val hint = if (Build.VERSION.SDK_INT >= 26) field.hintText?.toString().orEmpty() else ""
        val existing = field.text?.toString().orEmpty().let { if (it == hint) "" else it }
        val finalText = if (append && existing.isNotEmpty()) {
            val sep = if (existing.endsWith(" ") || existing.endsWith("\n") || text.startsWith(" ")) "" else " "
            existing + sep + text
        } else {
            text
        }

        val ok = setNodeText(ctx, field, finalText)
        if (!ok) return "I found the text field, but this app blocked typing into it."

        if (submit) {
            Thread.sleep(200)
            submitFocused(svc, field)
            return "Typed \"$text\" and submitted."
        }
        return "Typed \"$text\"."
    }

    private fun clearText(ctx: Context, svc: AccessibilityService, target: String): String {
        val root = activeRoot(svc) ?: return noScreenMsg()
        val field = findTargetInput(svc, root, target)
            ?: return "No active text field to clear."
        return if (setNodeText(ctx, field, "")) "Cleared the text field." else "Couldn't clear that text field."
    }

    private fun submitFocused(svc: AccessibilityService, focused: AccessibilityNodeInfo?): Boolean {
        if (Build.VERSION.SDK_INT >= 30 && focused != null) {
            val ok = runCatching {
                focused.performAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_IME_ENTER.id)
            }.getOrDefault(false)
            if (ok) return true
        }
        // Fallback: look for a visible Send / Search / Go / Done button
        val root = activeRoot(svc) ?: return false
        val nodes = collectNodes(root)
        val sendKeywords = listOf("send", "search", "go", "done", "submit", "post")
        val btn = nodes.firstOrNull { n ->
            if (!n.isClickable) return@firstOrNull false
            val lbl = nodeLabel(n).lowercase()
            val id = n.viewIdResourceName?.substringAfterLast('/')?.lowercase().orEmpty()
            sendKeywords.any { k -> lbl == k || lbl.startsWith("$k ") || id.contains(k) }
        }
        return btn != null && clickNodeOrTap(svc, btn, false)
    }

    private fun pressEnter(svc: AccessibilityService): String {
        val root = activeRoot(svc) ?: return noScreenMsg()
        val focused = runCatching { root.findFocus(AccessibilityNodeInfo.FOCUS_INPUT) }.getOrNull()
        return if (submitFocused(svc, focused)) "Pressed enter." else "Couldn't find an Enter or Send action on this screen."
    }

    // ------------------------------------------------------------------ gestures & scrolling
    private fun gestureTap(svc: AccessibilityService, x: Float, y: Float, durationMs: Long): Boolean {
        val path = Path().apply { moveTo(x, y) }
        val stroke = GestureDescription.StrokeDescription(path, 0, durationMs)
        return dispatchAndWait(svc, GestureDescription.Builder().addStroke(stroke).build())
    }

    private fun gestureSwipe(svc: AccessibilityService, x1: Float, y1: Float, x2: Float, y2: Float, durationMs: Long): Boolean {
        val path = Path().apply { moveTo(x1, y1); lineTo(x2, y2) }
        val stroke = GestureDescription.StrokeDescription(path, 0, durationMs)
        return dispatchAndWait(svc, GestureDescription.Builder().addStroke(stroke).build())
    }

    private fun dispatchAndWait(svc: AccessibilityService, gesture: GestureDescription): Boolean {
        val latch = CountDownLatch(1)
        var ok = false
        val dispatched = runCatching {
            svc.dispatchGesture(
                gesture,
                object : AccessibilityService.GestureResultCallback() {
                    override fun onCompleted(gestureDescription: GestureDescription?) {
                        ok = true; latch.countDown()
                    }
                    override fun onCancelled(gestureDescription: GestureDescription?) {
                        ok = false; latch.countDown()
                    }
                },
                null,
            )
        }.getOrDefault(false)
        if (!dispatched) return false
        latch.await(2, TimeUnit.SECONDS)
        return ok
    }

    private fun performScroll(svc: AccessibilityService, direction: String, amount: String): Boolean {
        val dm = svc.resources.displayMetrics
        val w = dm.widthPixels.toFloat()
        val h = dm.heightPixels.toFloat()
        val frac = when (amount) {
            "small" -> 0.25f
            "large" -> 0.62f
            else -> 0.44f
        }
        val cx = w * 0.5f
        val cy = h * 0.52f
        val dy = h * frac * 0.5f
        val dx = w * frac * 0.5f
        // Scrolling "down" means moving finger UP to reveal lower content
        val (x1, y1, x2, y2) = when (direction) {
            "up" -> listOf(cx, (cy - dy).coerceAtLeast(h * 0.18f), cx, (cy + dy).coerceAtMost(h * 0.85f))
            "left" -> listOf((cx - dx).coerceAtLeast(w * 0.12f), cy, (cx + dx).coerceAtMost(w * 0.88f), cy)
            "right" -> listOf((cx + dx).coerceAtMost(w * 0.88f), cy, (cx - dx).coerceAtLeast(w * 0.12f), cy)
            else -> listOf(cx, (cy + dy).coerceAtMost(h * 0.82f), cx, (cy - dy).coerceAtLeast(h * 0.20f))
        }
        if (gestureSwipe(svc, x1, y1, x2, y2, 320L)) return true
        // Fallback: accessibility scroll action on first scrollable container
        val root = activeRoot(svc) ?: return false
        val scrollable = collectNodes(root).firstOrNull { it.isScrollable } ?: return false
        val action = if (direction == "up" || direction == "left") {
            AccessibilityNodeInfo.ACTION_SCROLL_BACKWARD
        } else {
            AccessibilityNodeInfo.ACTION_SCROLL_FORWARD
        }
        return runCatching { scrollable.performAction(action) }.getOrDefault(false)
    }

    private fun scrollScreen(ctx: Context, svc: AccessibilityService, direction: String, amount: String): String {
        if (!performScroll(svc, direction, amount)) {
            return "Couldn't scroll $direction — make sure Notch Island's Accessibility permission is refreshed."
        }
        Thread.sleep(450)
        val preview = readScreen(ctx, svc, "").lines().take(12).joinToString("\n")
        return "Scrolled $direction.\n$preview"
    }

    private fun screenSignature(nodes: List<AccessibilityNodeInfo>): String =
        nodes.mapNotNull { nodeLabel(it).takeIf { s -> s.isNotEmpty() } }.take(20).joinToString("|")

    private fun scrollTo(
        ctx: Context,
        svc: AccessibilityService,
        target: String,
        direction: String,
        maxScrolls: Int,
        tapWhenFound: Boolean,
    ): String {
        if (target.isEmpty()) return "Tell me what you want me to scroll until I see."
        var prevSig = ""
        for (step in 0..maxScrolls) {
            val root = activeRoot(svc) ?: return noScreenMsg()
            val nodes = collectNodes(root)
            val match = findBestNode(nodes, target)
            if (match != null) {
                val label = nodeLabel(match).ifEmpty { target }
                if (tapWhenFound) {
                    val tapped = clickNodeOrTap(svc, match, false)
                    return if (tapped) "Found \"$label\" after $step scroll(s) and tapped it."
                    else "Found \"$label\" after $step scroll(s), but couldn't tap it."
                }
                return "Found \"$label\" on screen${if (step > 0) " after $step scroll(s)" else ""}."
            }
            val sig = screenSignature(nodes)
            if (step > 0 && sig == prevSig) {
                return "Reached the end of the screen after $step scroll(s) and didn't see \"$target\"."
            }
            prevSig = sig
            if (step == maxScrolls) break
            if (!performScroll(svc, direction, "normal")) {
                return "Couldn't scroll $direction."
            }
            Thread.sleep(520)
        }
        return "Scrolled $direction $maxScrolls times and didn't see \"$target\"."
    }

    // ------------------------------------------------------------------ search_in_app
    private fun openAppByName(ctx: Context, svc: AccessibilityService, appName: String): String? {
        val want = appName.lowercase().replace(Regex("\\b(the|app)\\b"), " ").trim().replace(Regex("\\s+"), " ")
        val pm = ctx.packageManager
        val apps = pm.queryIntentActivities(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0)
            .map { it to it.loadLabel(pm).toString() }
        val pick = apps.firstOrNull { it.second.equals(want, true) }
            ?: apps.filter { it.second.lowercase().startsWith(want) }.minByOrNull { it.second.length }
            ?: apps.filter { want.length >= 3 && it.second.lowercase().contains(want) }.minByOrNull { it.second.length }
            ?: apps.firstOrNull { want.length >= 4 && want.contains(it.second.lowercase()) }
            ?: return null
        val intent = Intent(Intent.ACTION_MAIN)
            .addCategory(Intent.CATEGORY_LAUNCHER)
            .setClassName(pick.first.activityInfo.packageName, pick.first.activityInfo.name)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        svc.startActivity(intent)
        return pick.second
    }

    private fun searchInApp(ctx: Context, svc: AccessibilityService, query: String, app: String): String {
        if (query.isEmpty()) return "What should I search for?"
        var openedLabel: String? = null
        if (app.isNotEmpty()) {
            openedLabel = openAppByName(ctx, svc, app)
                ?: return "No app called \"$app\" is on this phone."
            Thread.sleep(1400)
        }
        val root = activeRoot(svc) ?: return noScreenMsg()
        val nodes = collectNodes(root)

        // 1. Check if a search input is already focused or visible
        var input = runCatching { root.findFocus(AccessibilityNodeInfo.FOCUS_INPUT) }.getOrNull()
            ?.takeIf { it.isEditable }
        if (input == null) {
            val searchNode = nodes.firstOrNull { n ->
                val lbl = nodeLabel(n).lowercase()
                val id = n.viewIdResourceName?.substringAfterLast('/')?.lowercase().orEmpty()
                (n.isClickable || n.isEditable) && (
                    lbl == "search" || lbl.startsWith("search ") || lbl.contains("search") ||
                        id.contains("search")
                    )
            }
            if (searchNode != null) {
                clickNodeOrTap(svc, searchNode, false)
                Thread.sleep(500)
                val freshRoot = activeRoot(svc)
                input = freshRoot?.let {
                    runCatching { it.findFocus(AccessibilityNodeInfo.FOCUS_INPUT) }.getOrNull()
                        ?: collectNodes(it).firstOrNull { n -> n.isEditable }
                }
            }
        }
        if (input == null) {
            return if (openedLabel != null) "Opened $openedLabel, but couldn't find its search bar."
            else "Couldn't find a search bar on this screen."
        }

        val ok = setNodeText(ctx, input, query)
        if (!ok) return "Found the search bar, but couldn't type \"$query\" into it."
        Thread.sleep(250)
        submitFocused(svc, input)
        Thread.sleep(750)
        val preview = readScreen(ctx, svc, "").lines().take(10).joinToString("\n")
        val where = if (openedLabel != null) " in $openedLabel" else ""
        return "Searched for \"$query\"$where.\n$preview"
    }

    // ------------------------------------------------------------------ swipe_screen
    private fun swipeScreen(svc: AccessibilityService, direction: String): String {
        val dm = svc.resources.displayMetrics
        val w = dm.widthPixels.toFloat()
        val h = dm.heightPixels.toFloat()
        val (x1, y1, x2, y2) = when (direction) {
            "up" -> listOf(w * 0.5f, h * 0.78f, w * 0.5f, h * 0.22f)
            "down" -> listOf(w * 0.5f, h * 0.25f, w * 0.5f, h * 0.78f)
            "left" -> listOf(w * 0.85f, h * 0.5f, w * 0.15f, h * 0.5f)
            "right" -> listOf(w * 0.15f, h * 0.5f, w * 0.85f, h * 0.5f)
            else -> return "Direction must be up, down, left, or right."
        }
        return if (gestureSwipe(svc, x1, y1, x2, y2, 240L)) "Swiped $direction."
        else "Couldn't swipe $direction — make sure Notch Island's Accessibility permission is refreshed."
    }
}
