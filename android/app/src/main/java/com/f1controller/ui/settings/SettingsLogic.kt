package com.f1controller.ui.settings

import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Headset
import androidx.compose.material.icons.filled.Info
import androidx.compose.material.icons.filled.SettingsInputAntenna
import androidx.compose.material.icons.filled.SportsMotorsports
import androidx.compose.material.icons.filled.SwapHoriz
import androidx.compose.material.icons.filled.Timer
import androidx.compose.material.icons.filled.Tune
import androidx.compose.material.icons.filled.VerticalAlignBottom
import androidx.compose.ui.graphics.vector.ImageVector
import com.f1controller.network.TrackNames

enum class SettingsPage(val label: String, val icon: ImageVector) {
    CONNECTION("Connection", Icons.Default.SettingsInputAntenna),
    STEERING("Steering", Icons.Default.SportsMotorsports),
    PEDALS("Pedals", Icons.Default.VerticalAlignBottom),
    ENGINEER("Engineer", Icons.Default.Headset),
    LAP_TIMES("Lap times", Icons.Default.Timer),
    LAYOUT("Layout", Icons.Default.SwapHoriz),
    ADVANCED("Advanced", Icons.Default.Tune),
    ABOUT("About", Icons.Default.Info),
}

/** Unpaired users land on Connection; otherwise the page they last used this session, else Steering. */
fun startPage(paired: Boolean, last: SettingsPage?): SettingsPage =
    if (!paired) SettingsPage.CONNECTION else last ?: SettingsPage.STEERING

/** The Connection preview's one-line status. */
fun connectionSummary(paired: Boolean, connected: Boolean, rttMs: Float): String = when {
    !paired -> "Not paired"
    !connected -> "Looking for PC…"
    else -> "Connected · ${rttMs.toInt()} ms"
}

fun pedalModeLine(asButton: Boolean): String =
    if (asButton) "Button: press for full, let go for none" else "Slider: drag up for more pressure"

/** How much steering the game gets at [angleDeg] of phone turn, as the Steering preview shows it. */
fun steeringPercent(angleDeg: Float, lockDeg: Float, curve: Float): Int {
    val x = (kotlin.math.abs(angleDeg) / lockDeg).coerceIn(0f, 1f)
    return (com.f1controller.input.SteeringProcessor.applyCurve(x, curve) * 100f).toInt()
}

/**
 * First launch only. [seen] is null when the pref was never written: then someone already paired or
 * with saved settings is upgrading and skips it. Once first launch writes false, settings saved on
 * pause can't turn a killed first run into an "upgrade".
 */
fun shouldShowWalkthrough(seen: Boolean?, isPaired: Boolean, hasSavedSettings: Boolean): Boolean =
    seen?.not() ?: (!isPaired && !hasSavedSettings)

/** The pairing sheet opens by itself once, and never on top of the walkthrough. */
fun shouldAutoOpenPairing(
    status: com.f1controller.network.PairingStatus,
    alreadyOpened: Boolean,
    walkthroughShowing: Boolean,
): Boolean = status == com.f1controller.network.PairingStatus.NEEDS_PAIRING && !alreadyOpened && !walkthroughShowing

/**
 * F1 2021's calendar order (track ids), as the game lists its circuits: Bahrain first, Abu Dhabi last,
 * then Shanghai. Tracks outside it (short layouts, Hockenheim, Hanoi) follow by id.
 */
private val GameOrder = listOf(3, 27, 28, 4, 5, 20, 6, 1, 17, 7, 9, 10, 26, 11, 18, 12, 13, 15, 19, 16, 0, 29, 14, 2)

/** Lap times rail: tracks with laps, plus the current one even with no laps yet, in the game's order. */
fun lapTrackOrder(tracks: Set<Int>, current: Int): List<Int> {
    val all = if (current >= 0) tracks + current else tracks
    return all.sortedWith(compareBy({ GameOrder.indexOf(it).let { i -> if (i < 0) Int.MAX_VALUE else i } }, { it }))
}

/** S3 on its own: what is left of the lap after S1 and S2; 0 if either sector is missing. */
fun s3Ms(ms: Long, s1: Int, s2: Int): Long = if (s1 > 0 && s2 > 0) ms - s1 - s2 else 0L
