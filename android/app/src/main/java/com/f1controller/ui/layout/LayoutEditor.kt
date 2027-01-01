package com.f1controller.ui.layout

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.f1controller.ui.settings.OutlinePill
import com.f1controller.ui.settings.PrimaryPill
import com.f1controller.ui.settings.PaletteSlider
import androidx.compose.ui.text.font.FontFamily
import kotlin.math.roundToInt
import com.f1controller.ui.theme.Condensed
import com.f1controller.ui.theme.Palette
import kotlin.math.abs

/**
 * Edit mode: the real driving screen, scaled to fit under a top bar, with a touch layer over it that
 * swallows every touch, so nothing reaches the PC. Drag a control to move it, its corner to resize.
 */
@Composable
fun LayoutEditor(
    initial: Layout,
    swapped: Boolean,
    onDone: (Layout) -> Unit,
    onCancel: () -> Unit,
    screen: @Composable (Layout, Modifier, @Composable BoxScope.(Dp, Dp) -> Unit) -> Unit,
) {
    val draft = remember { mutableStateOf(initial) }
    val selected = remember { mutableStateOf<Control?>(null) }
    val cfg = LocalConfiguration.current
    val contentAspect = contentAspect(cfg.screenWidthDp, cfg.screenHeightDp)
    val bad = overlapping(draft.value, contentAspect)
    // Minimum sizes are thumb sizes on the real (full-size) driving screen
    val realW = cfg.screenWidthDp - PAD_X_DP
    val realH = cfg.screenHeightDp - PAD_Y_DP
    // Has every control, RADIO too, for the size slider's 100%
    val defaults = remember(contentAspect) { withRadio(defaultLayout(contentAspect)) }

    Column(Modifier.fillMaxSize().background(Palette.BgEdge)) {
        Row(
            Modifier.fillMaxWidth().height(64.dp).padding(horizontal = 20.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            val sel = selected.value
            if (sel == null) {
                Text("Layout", fontFamily = Condensed, fontSize = 20.sp, color = Palette.Text)
                Spacer(Modifier.weight(1f))
            } else {
                // Size slider, as in the big mobile HUD editors: 100% = the default size
                val cur = draft.value.getValue(sel)
                val pct = cur.w / defaults.getValue(sel).w
                Text(sel.label, fontFamily = Condensed, fontSize = 16.sp, color = Palette.Cyan,
                    maxLines = 1, modifier = Modifier.widthIn(min = 72.dp))
                Box(Modifier.weight(1f)) {
                    PaletteSlider(pct.coerceIn(MIN_PCT, MAX_PCT), MIN_PCT..MAX_PCT) { v ->
                        val now = draft.value.getValue(sel)
                        val f = v / (now.w / defaults.getValue(sel).w)
                        draft.value = withPartnerSize(draft.value + (sel to scaleBox(now, f,
                            sel.minDp.first / realW, sel.minDp.second / realH)), sel)
                    }
                }
                Text("${(pct * 100).roundToInt()}%", fontFamily = FontFamily.Monospace, fontSize = 13.sp,
                    color = Palette.Text, modifier = Modifier.widthIn(min = 44.dp))
            }
            OutlinePill("Reset") {
                draft.value = resetLayout(draft.value, contentAspect, swapped)
                selected.value = null
            }
            OutlinePill("Cancel", onCancel)
            PrimaryPill("Done", { onDone(draft.value) }, enabled = bad.isEmpty())
        }
        BoxWithConstraints(
            Modifier.fillMaxWidth().weight(1f).padding(start = 20.dp, end = 20.dp, bottom = 12.dp),
            contentAlignment = Alignment.Center
        ) {
            val aspect = cfg.screenWidthDp.toFloat() / cfg.screenHeightDp
            val w = minOf(maxWidth, maxHeight * aspect)
            val shape = RoundedCornerShape(16.dp)
            // Lay the screen out at full size and scale the picture, so text and padding shrink with it
            val scale = w.value / cfg.screenWidthDp
            Box(
                Modifier.size(w, w / aspect).clip(shape).border(1.dp, Palette.PanelBorder, shape),
                contentAlignment = Alignment.Center
            ) {
                screen(
                    draft.value,
                    Modifier
                        .requiredSize(cfg.screenWidthDp.dp, cfg.screenHeightDp.dp)
                        .graphicsLayer { scaleX = scale; scaleY = scale },
                ) { cw, ch -> EditLayer(draft, selected, bad, cw, ch, realW, realH, scale) }
            }
        }
    }
}

private const val MIN_PCT = 0.5f
private const val MAX_PCT = 2.5f

@Composable
private fun BoxScope.EditLayer(
    draft: MutableState<Layout>,
    selected: MutableState<Control?>,
    bad: Set<Control>,
    w: Dp,
    h: Dp,
    realW: Float,
    realH: Float,
    scale: Float,
) {
    var guides by remember { mutableStateOf(Snap(Box01(0f, 0f, 0f, 0f), emptyList(), emptyList())) }

    Box(
        Modifier
            .matchParentSize()
            .pointerInput(Unit) {
                awaitEachGesture {
                    val down = awaitFirstDown(requireUnconsumed = false)
                    down.consume()
                    val sw = size.width.toFloat()
                    val sh = size.height.toFloat()
                    // Touch sizes are in on-screen dp; this layer is drawn scaled down
                    val handle = 28.dp.toPx() / scale
                    val layout = draft.value
                    val topFirst = Control.entries.reversed()
                    // Edges and corners of the selected control resize it; the inner band is at most a third of
                    // the control, so a small one can still be grabbed in the middle and moved
                    val edges = selected.value?.let { c ->
                        edgesAt(layout.getValue(c), down.position.x, down.position.y, sw, sh, handle)
                    } ?: Edges()
                    val resizing = if (edges.any) selected.value else null
                    val target = resizing ?: topFirst.firstOrNull {
                        layout[it]?.contains(down.position.x / sw, down.position.y / sh) == true
                    }
                    selected.value = target
                    val start = target?.let { layout.getValue(it) }
                    val others = layout.filterKeys { it != target }.values
                    val tx = 8.dp.toPx() / scale / sw
                    val ty = 8.dp.toPx() / scale / sh
                    while (true) {
                        val event = awaitPointerEvent()
                        val change = event.changes.firstOrNull { it.id == down.id } ?: break
                        change.consume()
                        if (!change.pressed) break
                        if (target == null || start == null) continue
                        val dx = (change.position.x - down.position.x) / sw
                        val dy = (change.position.y - down.position.y) / sh
                        val snap = if (resizing != null) {
                            snapResizeEdges(start, dx, dy, edges, others, tx, ty,
                                minW = target.minDp.first / realW, minH = target.minDp.second / realH)
                        } else snapMove(start, dx, dy, others, tx, ty)
                        draft.value = (draft.value + (target to snap.box)).let {
                            if (resizing != null) withPartnerSize(it, target) else it
                        }
                        guides = snap
                    }
                    guides = guides.copy(guidesX = emptyList(), guidesY = emptyList())
                }
            }
            .drawBehind {
                val r = 12.dp.toPx()
                draft.value.forEach { (c, b) ->
                    val tl = Offset(b.x * size.width, b.y * size.height)
                    val sz = Size(b.w * size.width, b.h * size.height)
                    val isBad = c in bad
                    val isSel = c == selected.value
                    val line = when { isBad -> Palette.Red; isSel -> Palette.Cyan; else -> Color.White.copy(alpha = 0.35f) }
                    val fill = when { isBad -> Palette.Red.copy(alpha = 0.25f); isSel -> Palette.Cyan.copy(alpha = 0.10f); else -> Color.Black.copy(alpha = 0.30f) }
                    drawRoundRect(fill, tl, sz, CornerRadius(r))
                    drawRoundRect(line, tl, sz, CornerRadius(r), style = Stroke((if (isSel || isBad) 2 else 1).dp.toPx()))
                    if (isSel) {
                        // Corner dots and edge bars: every side of the selected control can be dragged
                        val dot = 7.dp.toPx() / scale
                        val bar = 22.dp.toPx() / scale
                        val thick = 5.dp.toPx() / scale
                        for (cx in listOf(tl.x, tl.x + sz.width)) for (cy in listOf(tl.y, tl.y + sz.height))
                            drawCircle(Palette.Cyan, dot, Offset(cx, cy))
                        val mx = tl.x + sz.width / 2
                        val my = tl.y + sz.height / 2
                        for (cy in listOf(tl.y, tl.y + sz.height))
                            drawLine(Palette.Cyan, Offset(mx - bar / 2, cy), Offset(mx + bar / 2, cy), thick)
                        for (cx in listOf(tl.x, tl.x + sz.width))
                            drawLine(Palette.Cyan, Offset(cx, my - bar / 2), Offset(cx, my + bar / 2), thick)
                    }
                }
                val dash = PathEffect.dashPathEffect(floatArrayOf(8f, 6f))
                guides.guidesX.forEach { gx ->
                    drawLine(Palette.Cyan, Offset(gx * size.width, 0f), Offset(gx * size.width, size.height), 1.dp.toPx(), pathEffect = dash)
                }
                guides.guidesY.forEach { gy ->
                    drawLine(Palette.Cyan, Offset(0f, gy * size.height), Offset(size.width, gy * size.height), 1.dp.toPx(), pathEffect = dash)
                }
            }
    ) {
        draft.value.forEach { (c, b) ->
            Text(
                c.label,
                fontFamily = Condensed, fontSize = 10.sp, letterSpacing = 1.sp, maxLines = 1,
                color = if (c in bad) Palette.Red else if (c == selected.value) Palette.Cyan else Palette.TextDim,
                modifier = Modifier.offset(w * b.x + 8.dp, h * b.y + 5.dp)
            )
        }
    }
}

/** Which sides of [b] a touch at (px, py) grabs: [band] outside the box, at most a third of it inside. */
private fun edgesAt(b: Box01, px: Float, py: Float, sw: Float, sh: Float, band: Float): Edges {
    val l = b.x * sw; val r = b.right * sw; val t = b.y * sh; val btm = b.bottom * sh
    val inX = minOf(band, (r - l) / 3); val inY = minOf(band, (btm - t) / 3)
    val withinY = py in (t - band)..(btm + band)
    val withinX = px in (l - band)..(r + band)
    return Edges(
        left = withinY && px in (l - band)..(l + inX),
        right = withinY && px in (r - inX)..(r + band),
        top = withinX && py in (t - band)..(t + inY),
        bottom = withinX && py in (btm - inY)..(btm + band),
    )
}
