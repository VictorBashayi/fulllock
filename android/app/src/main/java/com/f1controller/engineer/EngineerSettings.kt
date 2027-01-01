package com.f1controller.engineer

import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue

/** Chattiness levels, indexed by [EngineerSettings.level]. */
val ENGINEER_LEVEL_NAMES = listOf("Off", "Quiet", "Balanced", "Talkative")

/**
 * How the race engineer reaches the driver. Compose state so Settings and the
 * radio react immediately.
 */
class EngineerSettings {
    var level by mutableIntStateOf(2)   // Balanced
    var voice by mutableStateOf(true)
    var vibrate by mutableStateOf(true)
    var radioButton by mutableStateOf(false)
}

/**
 * Whether a call of [priority] (0 chatter … 3 critical) plays at chattiness [level]:
 * Off plays nothing, Quiet important and critical, Balanced info and up, Talkative all.
 */
fun shouldPlay(level: Int, priority: Int): Boolean = level > 0 && priority >= 3 - level

/** Radio category of an answer to a question the driver asked. */
const val CATEGORY_REPLY = 8

/** [shouldPlay], except that an answer the driver asked for always plays. */
fun playsCall(category: Int, priority: Int, level: Int): Boolean =
    category == CATEGORY_REPLY || shouldPlay(level, priority)

/**
 * Whether a new call of [priority] should cut off the speech in progress ([inFlight] =
 * priorities still queued or speaking). Critical calls interrupt lesser ones but queue
 * behind another critical call, so a burst (e.g. several parts damaged at once) is all heard.
 */
fun shouldInterrupt(priority: Int, inFlight: Collection<Int>): Boolean =
    priority >= 3 && inFlight.none { it >= 3 }

/**
 * Rate-limits speech engine reconnects to one per [minIntervalMs], so an engine that
 * stays broken doesn't get rebuilt on every call. Refused attempts don't restart the wait.
 */
class ReconnectGate(private val minIntervalMs: Long) {
    private var lastMs: Long? = null

    fun tryAcquire(nowMs: Long): Boolean {
        val last = lastMs
        if (last != null && nowMs - last < minIntervalMs) return false
        lastMs = nowMs
        return true
    }
}
