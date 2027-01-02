package com.f1controller.ui

import org.junit.Assert.assertEquals
import org.junit.Test

class LapFormatTest {
    @Test
    fun formatSplitUnderAMinuteAndOver() {
        assertEquals("54.584", formatSplit(54584))
        assertEquals("1:05.948", formatSplit(65948))
    }

    @Test
    fun s2SplitIsS1PlusS2() {
        assertEquals("54.584", s2Split(27062, 27522))
        assertEquals("1:05.948", s2Split(28151, 37797))
    }

    @Test
    fun s2AloneLeavesOutS1() {
        assertEquals("(37.797)", s2Alone(28151, 37797))
        assertEquals("(1:02.100)", s2Alone(28151, 62100))
    }

    @Test
    fun splitWithMissingSectorsIsDash() {
        assertEquals("—", s2Split(0, 27522))
        assertEquals("—", s2Split(27062, 0))
        assertEquals("", s2Alone(0, 27522))
        assertEquals("", s2Alone(27062, 0))
    }
}
