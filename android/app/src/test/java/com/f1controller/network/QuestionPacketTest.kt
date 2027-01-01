package com.f1controller.network

import org.junit.Assert.assertEquals
import org.junit.Test

class QuestionPacketTest {

    @Test
    fun heardMatchesVector() {
        // the PC parses the same bytes in SessionTests.cs
        val p = writeHeard(0x1234, "gap")
        assertEquals(HEARD_SIZE, p.size)
        assertEquals("f9ffffff34120300676170", p.copyOf(11).joinToString("") { "%02x".format(it) })
        assertEquals(120, writeHeard(1, "x".repeat(300))[6].toInt())
    }

    @Test
    fun questionMatchesVector() {
        // the PC parses the same bytes in SessionTests.cs
        assertEquals("faffffff34120501", writeQuestion(0x1234, 5, 1).joinToString("") { "%02x".format(it) })
    }
}
