package com.f1controller.network

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.time.LocalDate

class LapListPacketTest {

    private fun lap(bb: ByteBuffer, ms: Int, s1: Int, s2: Int, days: Int) {
        bb.putInt(ms); bb.putShort(s1.toShort()); bb.putShort(s2.toShort()); bb.putShort(days.toShort())
    }

    /** 2026-11-20 is epoch day 20777. */
    @Test
    fun decodesDryLapWithDate() {
        val bb = ByteBuffer.allocate(4 + 1 + 1 + 10 + 1).order(ByteOrder.LITTLE_ENDIAN)
        bb.putInt(0xFFFFFFF9.toInt()); bb.put(3); bb.put(1)
        lap(bb, 76204, 27062, 27522, 20777)
        bb.put(0)
        bb.position(4)
        assertEquals(
            TrackLaps(3, listOf(LapEntry(76204, 27062, 27522, LocalDate.of(2026, 11, 20))), emptyList()),
            decodeLapList(bb),
        )
    }

    @Test
    fun decodesFullDryAndWetLists() {
        val bb = ByteBuffer.allocate(4 + 1 + 1 + 100 + 1 + 100).order(ByteOrder.LITTLE_ENDIAN)
        bb.putInt(0xFFFFFFF9.toInt()); bb.put(7); bb.put(10)
        for (i in 0 until 10) lap(bb, 80000 + i, 27000, 27000, 20777)
        bb.put(10)
        for (i in 0 until 10) lap(bb, 90000 + i, 30000, 30000, 20778)
        bb.position(4)
        val t = decodeLapList(bb)!!
        assertEquals(7, t.trackId)
        assertEquals(10, t.dry.size)
        assertEquals(10, t.wet.size)
        assertEquals(80000L, t.dry.first().ms)
        assertEquals(90009L, t.wet.last().ms)
        assertEquals(LocalDate.of(2026, 11, 21), t.wet.first().date)
    }

    @Test
    fun cutShortIsNull() {
        val bb = ByteBuffer.allocate(4 + 1 + 1 + 5).order(ByteOrder.LITTLE_ENDIAN)
        bb.putInt(0xFFFFFFF9.toInt()); bb.put(3); bb.put(1)
        bb.position(4)
        assertNull(decodeLapList(bb))
    }

    @Test
    fun countAboveTenIsNull() {
        val bb = ByteBuffer.allocate(4 + 1 + 1 + 11 * 10).order(ByteOrder.LITTLE_ENDIAN)
        bb.putInt(0xFFFFFFF9.toInt()); bb.put(3); bb.put(11)
        for (i in 0 until 11) lap(bb, 80000 + i, 27000, 27000, 20777)
        bb.position(4)
        assertNull(decodeLapList(bb))
    }
}
