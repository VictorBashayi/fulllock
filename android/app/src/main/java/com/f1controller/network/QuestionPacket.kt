package com.f1controller.network

import java.nio.ByteBuffer
import java.nio.ByteOrder

private const val QUESTION_MARKER = 0xFFFFFFFA.toInt()

private const val HEARD_MARKER = 0xFFFFFFF9.toInt()

const val QUESTION_SIZE = 8
const val HEARD_SIZE = 128

/** Question payload: [FFFFFFFA][id:u16][topic:u8][target:u8], little-endian; sealed like a control packet. */
fun writeQuestion(id: Int, topic: Int, target: Int): ByteArray =
    ByteBuffer.allocate(QUESTION_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        .putInt(QUESTION_MARKER)
        .putShort(id.toShort())
        .put(topic.toByte())
        .put(target.toByte())
        .array()

/** What was heard, for the PC's log: [FFFFFFF9][id:u16][length:u16][UTF-8 text:120], little-endian. */
fun writeHeard(id: Int, text: String): ByteArray {
    val bytes = text.toByteArray().let { it.copyOf(minOf(it.size, HEARD_SIZE - 8)) }
    return ByteBuffer.allocate(HEARD_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        .putInt(HEARD_MARKER)
        .putShort(id.toShort())
        .putShort(bytes.size.toShort())
        .put(bytes)
        .array()
}
