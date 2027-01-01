package com.f1controller.network

import org.junit.Assert.assertEquals
import org.junit.Test

class QuestionPacketTest {

    @Test
    fun questionMatchesVector() {
        // the PC parses the same bytes in SessionTests.cs
        assertEquals("faffffff34120501", writeQuestion(0x1234, 5, 1).joinToString("") { "%02x".format(it) })
    }
}
