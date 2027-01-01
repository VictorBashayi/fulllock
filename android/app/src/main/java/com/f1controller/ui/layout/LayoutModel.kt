package com.f1controller.ui.layout

import kotlin.math.abs

/**
 * Every movable thing on the driving screen, in draw order. [minDp] = smallest (w, h) a thumb still hits.
 * [round] controls are circles drawn inside their box, so only the circles count for overlaps.
 */
enum class Control(val label: String, val minDp: Pair<Int, Int>, val round: Boolean = false) {
    CENTER("WHEEL", 160 to 120),
    INFO("RACE INFO", 120 to 28),
    BACK("BACK", 64 to 40),
    START("START", 64 to 40),
    RADIO("RADIO", 64 to 40),
    GEAR_DOWN("GEAR DOWN", 90 to 56),
    ERS("ERS", 80 to 56),
    DRS("DRS", 80 to 56),
    GEAR_UP("GEAR UP", 90 to 56),
    DPAD_UP("UP", 48 to 48),
    DPAD_LEFT("LEFT", 48 to 48),
    DPAD_RIGHT("RIGHT", 48 to 48),
    DPAD_DOWN("DOWN", 48 to 48),
    Y("Y", 48 to 48, round = true),
    X("X", 48 to 48, round = true),
    B("B", 48 to 48, round = true),
    A("A", 48 to 48, round = true),
    BRAKE("BRAKE", 56 to 120),
    THROTTLE("THROTTLE", 56 to 120),
}

/** Opposite D-pad and face buttons share one size: resizing one resizes the other. */
val Control.partner: Control?
    get() = when (this) {
        Control.DPAD_UP -> Control.DPAD_DOWN
        Control.DPAD_DOWN -> Control.DPAD_UP
        Control.DPAD_LEFT -> Control.DPAD_RIGHT
        Control.DPAD_RIGHT -> Control.DPAD_LEFT
        Control.Y -> Control.A
        Control.A -> Control.Y
        Control.X -> Control.B
        Control.B -> Control.X
        else -> null
    }

/** Give [c]'s partner the same size, around the partner's own centre, kept on screen. */
fun withPartnerSize(l: Layout, c: Control): Layout {
    val p = c.partner ?: return l
    val src = l.getValue(c)
    val old = l.getValue(p)
    val x = (old.x + old.w / 2 - src.w / 2).coerceIn(0f, 1f - src.w)
    val y = (old.y + old.h / 2 - src.h / 2).coerceIn(0f, 1f - src.h)
    return l + (p to Box01(x, y, src.w, src.h))
}

/** A rectangle in fractions (0..1) of the driving screen's content area, so it fits any phone. */
data class Box01(val x: Float, val y: Float, val w: Float, val h: Float) {
    val right get() = x + w
    val bottom get() = y + h
    fun contains(px: Float, py: Float) = px in x..right && py in y..bottom
    fun overlaps(o: Box01) = x < o.right - EPS && o.x < right - EPS && y < o.bottom - EPS && o.y < bottom - EPS
}

typealias Layout = Map<Control, Box01>

private const val EPS = 1e-4f

/** Driving-screen padding (ControllerScreen), in dp, around the area the boxes are fractions of. */
const val PAD_X_DP = 40f
const val PAD_Y_DP = 28f

/** Width / height of the boxes' area, in real units; the app is landscape-only. */
fun contentAspect(widthDp: Int, heightDp: Int): Float =
    (maxOf(widthDp, heightDp) - PAD_X_DP) / (minOf(widthDp, heightDp) - PAD_Y_DP)

/** A typical phone (Red Magic 7 Pro), for when the screen isn't known (tests, fallback). */
const val DEFAULT_ASPECT = (915f - PAD_X_DP) / (412f - PAD_Y_DP)

/**
 * Four buttons in a cross inside the largest square that fits [area] ([aspect] = area units). [key] = button
 * side as a share of the square's side. Order: up, left, right, down.
 */
private fun cross(area: Box01, aspect: Float, key: Float): List<Box01> {
    val side = minOf(area.w * aspect, area.h)  // in height units
    val sqW = side / aspect
    val left = area.x + (area.w - sqW) / 2
    val top = area.y + (area.h - side) / 2
    val kw = side * key / aspect
    val kh = side * key
    val midX = left + (sqW - kw) / 2
    val midY = top + (side - kh) / 2
    return listOf(
        Box01(midX, top, kw, kh),
        Box01(left, midY, kw, kh),
        Box01(left + sqW - kw, midY, kw, kh),
        Box01(midX, top + side - kh, kw, kh),
    )
}

/** Today's fixed screen, as boxes. D-pad keys stay a third of the cross so their boxes don't touch. */
fun defaultLayout(aspect: Float = DEFAULT_ASPECT): Layout = mapOf(
    Control.GEAR_DOWN to Box01(0f, 0f, 0.19f, 0.25f),
    Control.ERS to Box01(0.205f, 0f, 0.155f, 0.25f),
    Control.BACK to Box01(0.39f, 0f, 0.105f, 0.13f),
    Control.START to Box01(0.505f, 0f, 0.105f, 0.13f),
    Control.INFO to Box01(0.375f, 0.155f, 0.25f, 0.095f),
    Control.DRS to Box01(0.64f, 0f, 0.155f, 0.25f),
    Control.GEAR_UP to Box01(0.81f, 0f, 0.19f, 0.25f),
    Control.BRAKE to Box01(0f, 0.48f, 0.13f, 0.52f),
    Control.CENTER to Box01(0.375f, 0.28f, 0.25f, 0.72f),
    Control.THROTTLE to Box01(0.87f, 0.48f, 0.13f, 0.52f),
) +
    listOf(Control.DPAD_UP, Control.DPAD_LEFT, Control.DPAD_RIGHT, Control.DPAD_DOWN)
        .zip(cross(Box01(0.145f, 0.28f, 0.215f, 0.72f), aspect, 1f / 3)) +
    listOf(Control.Y, Control.X, Control.B, Control.A)
        .zip(cross(Box01(0.64f, 0.28f, 0.215f, 0.72f), aspect, 0.4f))

fun encode(l: Layout): String =
    l.entries.joinToString(";") { (c, b) -> "${c.name}:${b.x},${b.y},${b.w},${b.h}" }

/** Anything missing, unknown or out of range falls back to the default box. */
fun decode(s: String?, aspect: Float = DEFAULT_ASPECT): Layout {
    val saved = s.orEmpty().split(';').mapNotNull { entry ->
        val (name, nums) = entry.split(':').takeIf { it.size == 2 } ?: return@mapNotNull null
        val c = Control.entries.firstOrNull { it.name == name } ?: return@mapNotNull null
        val v = nums.split(',').mapNotNull { it.toFloatOrNull() }.takeIf { it.size == 4 } ?: return@mapNotNull null
        val b = Box01(v[0], v[1], v[2], v[3])
        val valid = b.x >= 0f && b.y >= 0f && b.w > 0f && b.h > 0f && b.right <= 1f + EPS && b.bottom <= 1f + EPS
        if (valid) c to b else null
    }.toMap()
    val base = defaultLayout(aspect).mapValues { (c, d) -> saved[c] ?: d }
    // RADIO has no default box (withRadio adds it), so only a saved one is kept
    return saved[Control.RADIO]?.let { base + (Control.RADIO to it) } ?: base
}

/** [l] with a RADIO box cut from the top of the centre view; a layout that already has one is left alone. */
fun withRadio(l: Layout): Layout {
    if (Control.RADIO in l) return l
    val c = l.getValue(Control.CENTER)
    val h = c.h * 0.18f
    return l + (Control.RADIO to c.copy(h = h)) +
        (Control.CENTER to c.copy(y = c.y + h + 0.01f, h = c.h - h - 0.01f))
}

/** [saved] as drawn: no RADIO box with the radio off; with it on, one that now collides is cut again. */
fun shownLayout(saved: Layout, radio: Boolean, aspect: Float): Layout = when {
    !radio -> saved - Control.RADIO
    Control.RADIO in overlapping(saved, aspect) -> withRadio(saved - Control.RADIO)
    else -> withRadio(saved)
}

/** The editor's result as stored: with the radio off it never saw the saved RADIO box, so put it back. */
fun savedAfterEdit(edited: Layout, saved: Layout, radio: Boolean): Layout {
    val box = saved[Control.RADIO]
    return if (!radio && box != null) edited + (Control.RADIO to box) else edited
}

/** The editor's Reset: default boxes, keeping the swapped sides and RADIO if [current] had it. */
fun resetLayout(current: Layout, aspect: Float, swapped: Boolean): Layout =
    defaultLayout(aspect)
        .let { if (swapped) swapPedals(it) else it }
        .let { if (Control.RADIO in current) withRadio(it) else it }

/** Swap sides: the pedals trade places, nothing else moves. */
fun swapPedals(l: Layout): Layout =
    l + mapOf(Control.BRAKE to l.getValue(Control.THROTTLE), Control.THROTTLE to l.getValue(Control.BRAKE))

/** Controls whose touch areas overlap; [aspect] turns fractions into real shapes for round buttons. */
fun overlapping(l: Layout, aspect: Float = DEFAULT_ASPECT): Set<Control> {
    val e = l.entries.toList()
    return buildSet {
        for (i in e.indices) for (j in i + 1 until e.size)
            if (hits(e[i].key, e[i].value, e[j].key, e[j].value, aspect)) { add(e[i].key); add(e[j].key) }
    }
}

private fun hits(ca: Control, a: Box01, cb: Control, b: Box01, aspect: Float): Boolean {
    if (!a.overlaps(b)) return false
    if (!ca.round && !cb.round) return true
    // Work in height units so circles are circles
    fun circle(x: Box01) = Triple((x.x + x.w / 2) * aspect, x.y + x.h / 2, minOf(x.w * aspect, x.h) / 2)
    if (ca.round && cb.round) {
        val (ax, ay, ar) = circle(a); val (bx, by, br) = circle(b)
        val d = ar + br - EPS
        return (ax - bx) * (ax - bx) + (ay - by) * (ay - by) < d * d
    }
    val (cx, cy, r) = circle(if (ca.round) a else b)
    val box = if (ca.round) b else a
    val nx = cx.coerceIn(box.x * aspect, box.right * aspect)
    val ny = cy.coerceIn(box.y, box.bottom)
    val rr = r - EPS
    return (cx - nx) * (cx - nx) + (cy - ny) * (cy - ny) < rr * rr
}

/** A snapped box plus the guide lines (x and y positions) it lined up with. */
data class Snap(val box: Box01, val guidesX: List<Float>, val guidesY: List<Float>)

private fun xTargets(others: Collection<Box01>) = listOf(0f, 1f) + others.flatMap { listOf(it.x, it.x + it.w / 2, it.right) }
private fun yTargets(others: Collection<Box01>) = listOf(0f, 1f) + others.flatMap { listOf(it.y, it.y + it.h / 2, it.bottom) }

/** Smallest shift (and its target) that lines one of [edges] up with a target, if within [threshold]. */
private fun nearest(edges: List<Float>, targets: List<Float>, threshold: Float): Pair<Float, Float>? {
    var best: Pair<Float, Float>? = null
    for (e in edges) for (t in targets) {
        val d = t - e
        if (abs(d) <= threshold && (best == null || abs(d) < abs(best.first))) best = d to t
    }
    return best
}

/** Drag by (dx, dy): clamp inside the screen, then line any edge or centre up with a nearby one. */
fun snapMove(start: Box01, dx: Float, dy: Float, others: Collection<Box01>, tx: Float, ty: Float): Snap {
    var x = (start.x + dx).coerceIn(0f, 1f - start.w)
    var y = (start.y + dy).coerceIn(0f, 1f - start.h)
    val sx = nearest(listOf(x, x + start.w / 2, x + start.w), xTargets(others), tx)
    val sy = nearest(listOf(y, y + start.h / 2, y + start.h), yTargets(others), ty)
    sx?.let { x = (x + it.first).coerceIn(0f, 1f - start.w) }
    sy?.let { y = (y + it.first).coerceIn(0f, 1f - start.h) }
    return Snap(start.copy(x = x, y = y), listOfNotNull(sx?.second), listOfNotNull(sy?.second))
}

/** Which sides of a box a resize drag moves. */
data class Edges(val left: Boolean = false, val right: Boolean = false, val top: Boolean = false, val bottom: Boolean = false) {
    val any get() = left || right || top || bottom
}

/** One axis of a resize growing towards 1: new size and the guide it lined up with, if any. */
private fun resizeAxis(pos: Float, size: Float, d: Float, edges: List<Float>, sizes: List<Float>, t: Float, min: Float): Pair<Float, Float?> {
    val max = 1f - pos
    val lo = min.coerceAtMost(max)
    val raw = (size + d).coerceIn(lo, max)
    val byEdge = nearest(listOf(pos + raw), edges, t)
    val bySize = nearest(listOf(raw), sizes, t)
    val snapped = when {
        byEdge != null && (bySize == null || abs(byEdge.first) <= abs(bySize.first)) -> raw + byEdge.first to byEdge.second
        bySize != null -> raw + bySize.first to null
        else -> raw to null
    }
    val s = snapped.first.coerceIn(lo, max)
    return s to snapped.second.takeIf { s == snapped.first }
}

/**
 * Drag the given [edges] by (dx, dy): each moving side snaps to nearby edges, or the size to another
 * control's size. A left/top drag is the same maths mirrored, so the opposite side stays put.
 */
fun snapResizeEdges(
    start: Box01, dx: Float, dy: Float, edges: Edges, others: Collection<Box01>,
    tx: Float, ty: Float, minW: Float, minH: Float,
): Snap {
    var b = start
    var gx: Float? = null
    var gy: Float? = null
    val xs = xTargets(others); val ws = others.map { it.w }
    val ys = yTargets(others); val hs = others.map { it.h }
    if (edges.right) {
        val (w, g) = resizeAxis(b.x, b.w, dx, xs, ws, tx, minW); b = b.copy(w = w); gx = g
    } else if (edges.left) {
        val (w, g) = resizeAxis(1f - b.right, b.w, -dx, xs.map { 1f - it }, ws, tx, minW)
        b = b.copy(x = b.right - w, w = w); gx = g?.let { 1f - it }
    }
    if (edges.bottom) {
        val (h, g) = resizeAxis(b.y, b.h, dy, ys, hs, ty, minH); b = b.copy(h = h); gy = g
    } else if (edges.top) {
        val (h, g) = resizeAxis(1f - b.bottom, b.h, -dy, ys.map { 1f - it }, hs, ty, minH)
        b = b.copy(y = b.bottom - h, h = h); gy = g?.let { 1f - it }
    }
    return Snap(b, listOfNotNull(gx), listOfNotNull(gy))
}

/**
 * The Size slider: scale [b] by [factor] around its centre, keeping its shape, never below the
 * minimum or bigger than the screen, then nudged back on screen.
 */
fun scaleBox(b: Box01, factor: Float, minW: Float, minH: Float): Box01 {
    val f = factor.coerceIn(maxOf(minW / b.w, minH / b.h), minOf(1f / b.w, 1f / b.h))
    val w = b.w * f
    val h = b.h * f
    val x = (b.x + b.w / 2 - w / 2).coerceIn(0f, 1f - w)
    val y = (b.y + b.h / 2 - h / 2).coerceIn(0f, 1f - h)
    return Box01(x, y, w, h)
}

/** Drag the bottom-right corner by (dw, dh). */
fun snapResize(
    start: Box01, dw: Float, dh: Float, others: Collection<Box01>,
    tx: Float, ty: Float, minW: Float, minH: Float,
): Snap = snapResizeEdges(start, dw, dh, Edges(right = true, bottom = true), others, tx, ty, minW, minH)
