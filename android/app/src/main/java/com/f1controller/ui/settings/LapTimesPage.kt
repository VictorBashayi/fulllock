package com.f1controller.ui.settings

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.f1controller.network.LapEntry
import com.f1controller.network.TrackNames
import com.f1controller.network.UdpTransport
import com.f1controller.ui.formatLap
import com.f1controller.ui.formatSplit
import com.f1controller.ui.s2Split
import com.f1controller.ui.theme.Condensed
import com.f1controller.ui.theme.Palette

/** Top 10 Time Trial laps per track: track rail on the left, the chosen track's dry and wet laps on the right. */
@Composable
fun RowScope.LapTimesPage(transport: UdpTransport) {
    val laps by transport.laps.collectAsState()
    val race by transport.race.collectAsState()
    val order = lapTrackOrder(laps.keys, race?.trackId ?: -1)
    var picked by rememberSaveable { mutableStateOf<Int?>(null) }
    val shown = picked?.takeIf { it in order } ?: order.firstOrNull()
    val track = shown?.let { laps[it] }

    SettingsGroup(Modifier.width(150.dp).fillMaxHeight().verticalScroll(rememberScrollState())) {
        for (id in order) {
            val on = id == shown
            Text(
                TrackNames.short(id), fontFamily = Condensed, fontSize = 15.sp,
                color = if (on) Palette.Cyan else Palette.Text,
                fontWeight = if (on) FontWeight.Bold else FontWeight.Normal,
                modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp)
                    .wrapContentHeight(Alignment.CenterVertically).clickable { picked = id },
            )
        }
    }
    SettingsGroup(Modifier.weight(1f).fillMaxHeight().verticalScroll(rememberScrollState())) {
        if (track == null || (track.dry.isEmpty() && track.wet.isEmpty())) {
            Text("No Time Trial laps yet", fontFamily = Condensed, fontSize = 16.sp, color = Palette.TextDim,
                modifier = Modifier.padding(vertical = 12.dp))
        } else {
            LapSection("DRY", track.dry)
            LapSection("WET", track.wet)
        }
    }
}

@Composable
private fun LapSection(title: String, laps: List<LapEntry>) {
    if (laps.isEmpty()) return
    Text(title, fontFamily = Condensed, fontSize = 13.sp, color = Palette.TextDim,
        modifier = Modifier.padding(top = 12.dp, bottom = 4.dp))
    laps.forEachIndexed { i, lap ->
        Text(
            "%2d  %s  S1 %s  S2 %s  %s".format(i + 1, formatLap(lap.ms), formatSplit(lap.s1.toLong()), s2Split(lap.s1, lap.s2), lap.date),
            fontFamily = FontFamily.Monospace, fontSize = 13.sp, color = Palette.Text, maxLines = 1,
            modifier = Modifier.padding(vertical = 4.dp),
        )
    }
}
