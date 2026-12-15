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
