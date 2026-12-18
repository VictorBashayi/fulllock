package com.f1controller.ui.layout

import kotlin.math.abs

/** Every movable thing on the driving screen, in draw order. [minDp] = smallest (w, h) a thumb still hits. */
enum class Control(val label: String, val minDp: Pair<Int, Int>) {
    CENTER("WHEEL", 160 to 120),
    INFO("RACE INFO", 120 to 28),
    BACK("BACK", 64 to 40),
    START("START", 64 to 40),
    GEAR_DOWN("GEAR DOWN", 90 to 56),
    ERS("ERS", 80 to 56),
    DRS("DRS", 80 to 56),
    GEAR_UP("GEAR UP", 90 to 56),
    DPAD("D-PAD", 110 to 110),
    FACE("ABXY", 110 to 110),
    BRAKE("BRAKE", 56 to 120),
    THROTTLE("THROTTLE", 56 to 120),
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

/** Today's fixed screen, as boxes. */
fun defaultLayout(): Layout = mapOf(
    Control.GEAR_DOWN to Box01(0f, 0f, 0.19f, 0.25f),
    Control.ERS to Box01(0.205f, 0f, 0.155f, 0.25f),
    Control.BACK to Box01(0.39f, 0f, 0.105f, 0.13f),
    Control.START to Box01(0.505f, 0f, 0.105f, 0.13f),
    Control.INFO to Box01(0.375f, 0.155f, 0.25f, 0.095f),
    Control.DRS to Box01(0.64f, 0f, 0.155f, 0.25f),
    Control.GEAR_UP to Box01(0.81f, 0f, 0.19f, 0.25f),
    Control.BRAKE to Box01(0f, 0.48f, 0.13f, 0.52f),
    Control.DPAD to Box01(0.145f, 0.28f, 0.215f, 0.72f),
    Control.CENTER to Box01(0.375f, 0.28f, 0.25f, 0.72f),
    Control.FACE to Box01(0.64f, 0.28f, 0.215f, 0.72f),
    Control.THROTTLE to Box01(0.87f, 0.48f, 0.13f, 0.52f),
)

fun encode(l: Layout): String =
    l.entries.joinToString(";") { (c, b) -> "${c.name}:${b.x},${b.y},${b.w},${b.h}" }

/** Anything missing, unknown or out of range falls back to the default box. */
fun decode(s: String?): Layout {
    val saved = s.orEmpty().split(';').mapNotNull { entry ->
        val (name, nums) = entry.split(':').takeIf { it.size == 2 } ?: return@mapNotNull null
        val c = Control.entries.firstOrNull { it.name == name } ?: return@mapNotNull null
        val v = nums.split(',').mapNotNull { it.toFloatOrNull() }.takeIf { it.size == 4 } ?: return@mapNotNull null
        val b = Box01(v[0], v[1], v[2], v[3])
        val valid = b.x >= 0f && b.y >= 0f && b.w > 0f && b.h > 0f && b.right <= 1f + EPS && b.bottom <= 1f + EPS
        if (valid) c to b else null
    }.toMap()
    return defaultLayout().mapValues { (c, d) -> saved[c] ?: d }
}

/** Swap sides: the pedals trade places, nothing else moves. */
fun swapPedals(l: Layout): Layout =
    l + mapOf(Control.BRAKE to l.getValue(Control.THROTTLE), Control.THROTTLE to l.getValue(Control.BRAKE))

fun overlapping(l: Layout): Set<Control> {
    val e = l.entries.toList()
    return buildSet {
        for (i in e.indices) for (j in i + 1 until e.size)
            if (e[i].value.overlaps(e[j].value)) { add(e[i].key); add(e[j].key) }
    }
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

/** Drag the bottom-right corner by (dw, dh): snap the edge to nearby edges, or the size to another control's size. */
fun snapResize(
    start: Box01, dw: Float, dh: Float, others: Collection<Box01>,
    tx: Float, ty: Float, minW: Float, minH: Float,
): Snap {
    fun axis(pos: Float, size: Float, d: Float, edges: List<Float>, sizes: List<Float>, t: Float, min: Float): Pair<Float, Float?> {
        val max = 1f - pos
        val raw = (size + d).coerceIn(min.coerceAtMost(max), max)
        val byEdge = nearest(listOf(pos + raw), edges, t)
        val bySize = nearest(listOf(raw), sizes, t)
        val snapped = when {
            byEdge != null && (bySize == null || abs(byEdge.first) <= abs(bySize.first)) -> raw + byEdge.first to byEdge.second
            bySize != null -> raw + bySize.first to null
            else -> raw to null
        }
        val s = snapped.first.coerceIn(min.coerceAtMost(max), max)
        return s to snapped.second.takeIf { s == snapped.first }
    }
    val (w, gx) = axis(start.x, start.w, dw, xTargets(others), others.map { it.w }, tx, minW)
    val (h, gy) = axis(start.y, start.h, dh, yTargets(others), others.map { it.h }, ty, minH)
    return Snap(start.copy(w = w, h = h), listOfNotNull(gx), listOfNotNull(gy))
}
