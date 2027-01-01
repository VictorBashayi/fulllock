package com.f1controller.network

import java.nio.ByteBuffer
import java.nio.ByteOrder

private const val QUESTION_MARKER = 0xFFFFFFFA.toInt()

const val QUESTION_SIZE = 8

/** Question payload: [FFFFFFFA][id:u16][topic:u8][target:u8], little-endian; sealed like a control packet. */
fun writeQuestion(id: Int, topic: Int, target: Int): ByteArray =
    ByteBuffer.allocate(QUESTION_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        .putInt(QUESTION_MARKER)
        .putShort(id.toShort())
        .put(topic.toByte())
        .put(target.toByte())
        .array()
