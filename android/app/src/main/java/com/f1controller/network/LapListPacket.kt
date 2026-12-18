package com.f1controller.network

import java.nio.ByteBuffer
import java.time.LocalDate

/** One Time Trial lap; times in ms, s1/s2 0 = not recorded. S2 is the second sector alone. */
data class LapEntry(val ms: Long, val s1: Int, val s2: Int, val date: LocalDate)

/** One track's top Time Trial laps, dry and wet, fastest first. */
data class TrackLaps(val trackId: Int, val dry: List<LapEntry>, val wet: List<LapEntry>)

/**
 * Decodes a lap list packet body; [bb] is little-endian and positioned just after the
 * 0xFFFFFFF9 marker: [trackId:i8] then [dryCount:u8]{lap} and [wetCount:u8]{lap}, where
 * lap = [ms:u32][s1:u16][s2:u16][days:u16] (days since 1970-01-01). Layout: PacketParser.cs
 * (WriteLapList). Null if cut short or a count is above 10.
 */
fun decodeLapList(bb: ByteBuffer): TrackLaps? {
    if (bb.remaining() < 1) return null
    val trackId = bb.get().toInt()
    fun laps(): List<LapEntry>? {
        if (bb.remaining() < 1) return null
        val count = bb.get().toInt() and 0xFF
        if (count > 10 || bb.remaining() < count * 10) return null
        return List(count) {
            val ms = bb.int.toLong() and 0xFFFFFFFFL
            val s1 = bb.short.toInt() and 0xFFFF
            val s2 = bb.short.toInt() and 0xFFFF
            val days = bb.short.toInt() and 0xFFFF
            LapEntry(ms, s1, s2, LocalDate.ofEpochDay(days.toLong()))
        }
    }
    val dry = laps() ?: return null
    val wet = laps() ?: return null
    return TrackLaps(trackId, dry, wet)
}

/**
 * The phone's own copy of the lap lists, so Lap times works without the PC:
 * `track|dry|wet` per track, joined by `#`; each list is `ms,s1,s2,days` laps joined by `;`.
 */
fun encodeSavedLaps(laps: Map<Int, TrackLaps>): String =
    laps.values.joinToString("#") { t ->
        fun list(l: List<LapEntry>) = l.joinToString(";") { "${it.ms},${it.s1},${it.s2},${it.date.toEpochDay()}" }
        "${t.trackId}|${list(t.dry)}|${list(t.wet)}"
    }

/** A track that doesn't parse is skipped; the PC resends it on the next connect. */
fun decodeSavedLaps(s: String?): Map<Int, TrackLaps> =
    s.orEmpty().split('#').mapNotNull { entry ->
        val parts = entry.split('|')
        if (parts.size != 3) return@mapNotNull null
        val id = parts[0].toIntOrNull() ?: return@mapNotNull null
        fun list(p: String): List<LapEntry>? = if (p.isEmpty()) emptyList() else p.split(';').map { lap ->
            val v = lap.split(',').map { it.toLongOrNull() ?: return null }
            if (v.size != 4) return null
            LapEntry(v[0], v[1].toInt(), v[2].toInt(), LocalDate.ofEpochDay(v[3]))
        }
        val dry = list(parts[1]) ?: return@mapNotNull null
        val wet = list(parts[2]) ?: return@mapNotNull null
        id to TrackLaps(id, dry, wet)
    }.toMap()

