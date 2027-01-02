package com.f1controller.ui.settings

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.f1controller.network.LapEntry
import com.f1controller.network.TrackNames
import com.f1controller.network.UdpTransport
import com.f1controller.ui.formatLap
import com.f1controller.ui.formatSplit
import com.f1controller.ui.s2Alone
import com.f1controller.ui.s2Split
import com.f1controller.ui.theme.Condensed
import com.f1controller.ui.theme.Palette
import java.time.format.DateTimeFormatter
import java.util.Locale

/** F1's "fastest" colour: best lap and best sector splits in the list. */
private val Purple = Color(0xFFA855F7)
private val ShortDate = DateTimeFormatter.ofPattern("d MMM", Locale.ENGLISH)

/** Top 10 Time Trial laps per track: track rail on the left, the chosen track's laps as a table on the right. */
@Composable
fun RowScope.LapTimesPage(transport: UdpTransport) {
    val laps by transport.laps.collectAsState()
    val race by transport.race.collectAsState()
    val order = lapTrackOrder(laps.keys, race?.trackId ?: -1)
    var picked by rememberSaveable { mutableStateOf<Int?>(null) }
    // In the game's order, but the track you're on is the one shown first
    val current = race?.trackId ?: -1
    val shown = picked?.takeIf { it in order } ?: current.takeIf { it in order } ?: order.firstOrNull()
    val track = shown?.let { laps[it] }

    Column(
        Modifier.width(124.dp).fillMaxHeight().verticalScroll(rememberScrollState()),
        verticalArrangement = Arrangement.spacedBy(2.dp)
    ) {
        for (id in order) TrackItem(TrackNames.short(id), id == shown) { picked = id }
    }

    SettingsGroup(Modifier.weight(1f).fillMaxHeight()) {
        var wetPicked by rememberSaveable(shown) { mutableStateOf(false) }
        val hasWet = track?.wet?.isNotEmpty() == true
        val wet = wetPicked && hasWet
        Row(
            Modifier.fillMaxWidth().heightIn(min = 56.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(shown?.let { TrackNames.short(it).uppercase() } ?: "LAP TIMES", fontFamily = Condensed,
                fontSize = 20.sp, color = Palette.Text, modifier = Modifier.weight(1f))
            if (hasWet) PaletteChips(listOf("DRY", "WET"), if (wet) 1 else 0) { wetPicked = it == 1 }
        }
        val list = if (wet) track!!.wet else track?.dry.orEmpty()
        if (list.isEmpty()) {
            Text("No Time Trial laps yet", fontFamily = Condensed, fontSize = 16.sp, color = Palette.TextDim,
                modifier = Modifier.padding(vertical = 12.dp))
            return@SettingsGroup
        }
        HeaderRow()
        HorizontalDivider(color = Palette.PanelBorder, thickness = 1.dp)
        val best = list.first().ms
        val bestS1 = list.filter { it.s1 > 0 }.minOfOrNull { it.s1 }
        val bestS2 = list.filter { it.s1 > 0 && it.s2 > 0 }.minOfOrNull { it.s1 + it.s2 }
        val bestS2Alone = list.filter { it.s1 > 0 && it.s2 > 0 }.minOfOrNull { it.s2 }
        val bestS3 = list.map { s3Ms(it.ms, it.s1, it.s2) }.filter { it > 0 }.minOrNull()
        Column(Modifier.verticalScroll(rememberScrollState())) {
            list.forEachIndexed { i, lap ->
                val s3 = s3Ms(lap.ms, lap.s1, lap.s2)
                LapRow(i + 1, lap, best, lap.s1 > 0 && lap.s1 == bestS1,
                    lap.s1 > 0 && lap.s2 > 0 && lap.s1 + lap.s2 == bestS2, lap.s2 == bestS2Alone, s3, s3 > 0 && s3 == bestS3)
                if (i < list.lastIndex) HorizontalDivider(color = Palette.PanelBorder.copy(alpha = 0.5f), thickness = 1.dp)
            }
        }
    }
}

/** Same look as the Settings page list: the chosen track sits in a rounded panel. */
@Composable
private fun TrackItem(name: String, selected: Boolean, onClick: () -> Unit) {
    val shape = RoundedCornerShape(50)
    Text(
        name, fontSize = 15.sp,
        color = if (selected) Palette.Cyan else Palette.TextDim,
        fontWeight = if (selected) FontWeight.Bold else FontWeight.Normal,
        modifier = Modifier
            .fillMaxWidth()
            .heightIn(min = 44.dp)
            .then(if (selected) Modifier.background(Palette.Panel, shape).border(1.dp, Palette.PanelBorder, shape) else Modifier)
            .clickable(onClick = onClick)
            .wrapContentHeight(Alignment.CenterVertically)
            .padding(horizontal = 14.dp),
    )
}

// Column widths shared by the header and the rows; LAP takes the rest.
private val PosW = 20.dp
private val GapW = 54.dp
private val SplitW = 58.dp
private val DateW = 50.dp

@Composable
private fun HeaderRow() {
    Row(Modifier.fillMaxWidth().padding(vertical = 6.dp)) {
        Head("#", PosW, TextAlign.Start)
        Text("LAP", fontFamily = Condensed, fontSize = 12.sp, letterSpacing = 2.sp, color = Palette.TextDim,
            modifier = Modifier.weight(1f))
        Head("GAP", GapW)
        Head("S1", SplitW)
        Head("S2", SplitW)
        Head("S3", SplitW)
        Head("DATE", DateW)
    }
}

@Composable
private fun Head(text: String, width: Dp, align: TextAlign = TextAlign.End) =
    Text(text, fontFamily = Condensed, fontSize = 11.sp, letterSpacing = 2.sp, color = Palette.TextDim,
        textAlign = align, modifier = Modifier.width(width))

@Composable
private fun LapRow(pos: Int, lap: LapEntry, best: Long, bestS1: Boolean, bestS2: Boolean, bestS2Alone: Boolean, s3: Long, bestS3: Boolean) {
    val first = pos == 1
    Row(
        Modifier
            .fillMaxWidth()
            .heightIn(min = 40.dp)
            .then(if (first) Modifier.background(Purple.copy(alpha = 0.10f), RoundedCornerShape(8.dp)) else Modifier),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Cell("$pos", PosW, if (first) Purple else Palette.TextDim, TextAlign.Start)
        Text(formatLap(lap.ms), fontFamily = FontFamily.Monospace, fontSize = 14.sp, maxLines = 1, softWrap = false,
            fontWeight = if (first) FontWeight.Bold else FontWeight.Normal,
            color = if (first) Purple else Palette.Text, modifier = Modifier.weight(1f))
        Cell(if (first) "—" else "+%.3f".format((lap.ms - best) / 1000.0), GapW,
            if (first) Palette.TextDim else Palette.Yellow)
        Cell(if (lap.s1 > 0) formatSplit(lap.s1.toLong()) else "—", SplitW, if (bestS1) Purple else Palette.Text)
        Column {
            Cell(s2Split(lap.s1, lap.s2), SplitW, if (bestS2) Purple else Palette.Text)
            val alone = s2Alone(lap.s1, lap.s2)
            if (alone.isNotEmpty()) Cell(alone, SplitW, if (bestS2Alone) Purple else Palette.TextDim, size = 11.sp)
        }
        Cell(if (s3 > 0) formatSplit(s3) else "—", SplitW, if (bestS3) Purple else Palette.Text)
        Cell(lap.date.format(ShortDate), DateW, Palette.TextDim)
    }
}

@Composable
private fun Cell(text: String, width: Dp, color: Color, align: TextAlign = TextAlign.End, size: TextUnit = 12.sp) =
    Text(text, fontFamily = FontFamily.Monospace, fontSize = size, color = color, maxLines = 1, softWrap = false,
        textAlign = align, modifier = Modifier.width(width))
