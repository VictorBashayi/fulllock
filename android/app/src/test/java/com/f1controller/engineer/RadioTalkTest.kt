package com.f1controller.engineer

import com.f1controller.network.RadioCall
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class RadioTalkTest {

    private class Timer(val at: Long, val run: () -> Unit)

    private class Rig {
        var now = 1000L
        private val timers = mutableListOf<Timer>()
        var ready = true
        var connected = true
        var heard: Heard = Heard.Unknown
        var onDone: ((String) -> Unit)? = null
        val played = mutableListOf<String>()
        val log = mutableListOf<String>()
        val asked = mutableListOf<Long>()
        var parserResets = 0
        val heardLog = mutableListOf<String>()
        var level = 2

        val talk = RadioTalk(
            ready = { ready },
            listen = { log += "listen"; onDone = it },
            cancelListen = { log += "cancel" },
            stopSpeech = { log += "stop" },
            buzz = { log += "buzz" },
            play = { played += it.text },
            wanted = { shouldPlay(level, it.priority) },
            ask = { _, _ -> if (connected) asked += now; connected },
            parse = { heard },
            resetParser = { parserResets++ },
            after = { ms, run ->
                val t = Timer(now + ms, run).also { timers += it }
                val cancel: () -> Unit = { timers -= t }
                cancel
            },
            now = { now },
            log = { heardLog += it },
        )

        fun pass(ms: Long) {
            val end = now + ms
            while (true) {
                val t = timers.filter { it.at <= end }.minByOrNull { it.at } ?: break
                timers -= t
                now = t.at
                t.run()
            }
            now = end
        }

        fun say(h: Heard) {
            heard = h
            talk.tap()
            onDone!!("words")
        }

        fun reply(text: String) = talk.onCall(RadioCall(0, 1, CATEGORY_REPLY, text))
        fun call(text: String, priority: Int = 2) = talk.onCall(RadioCall(0, priority, 0, text))
    }

    private val gap = Heard.Ask(Topic.GAP, Target.AHEAD)

    @Test
    fun tapStopsSpeechThenBuzzesThenListens() {
        val r = Rig()
        r.talk.tap()
        assertEquals(listOf("stop", "buzz", "listen"), r.log)
        assertTrue(r.talk.listening.value)
    }

    @Test
    fun secondTapCancelsSilently() {
        val r = Rig()
        r.talk.tap()
        r.talk.tap()
        assertEquals("cancel", r.log.last())
        assertFalse(r.talk.listening.value)
        r.onDone!!("late words")
        assertEquals(emptyList<String>(), r.played)
    }

    @Test
    fun tapBeforeTheListenerIsReadyDoesNothing() {
        val r = Rig().apply { ready = false }
        r.talk.tap()
        assertEquals(emptyList<String>(), r.log)
    }

    @Test
    fun localReplies() {
        val r = Rig()
        r.say(Heard.Unknown)
        r.say(Heard.NotYet)
        r.say(Heard.Copy)
        assertEquals(listOf("Say again?", "I can't call that one yet."), r.played)
    }

    @Test
    fun sayAgainRepeatsTheLastRealCall() {
        val r = Rig()
        r.say(Heard.SayAgain)
        assertEquals(emptyList<String>(), r.played)
        r.call("Yellow flag.")
        r.say(Heard.Unknown)
        r.say(Heard.SayAgain)
        assertEquals(listOf("Yellow flag.", "Say again?", "Yellow flag."), r.played)
    }

    @Test
    fun askPlaysTheAnswerOnceAndNoTimeout() {
        val r = Rig()
        r.say(gap)
        r.pass(400)
        r.reply("Gap 1.2.")
        r.reply("Gap 1.2.")
        r.pass(5000)
        assertEquals(listOf("Gap 1.2."), r.played)
    }

    @Test
    fun askThatCannotBeSentSaysNoData() {
        val r = Rig().apply { connected = false }
        r.say(gap)
        r.pass(5000)
        assertEquals(listOf(NO_DATA), r.played)
    }

    @Test
    fun noAnswerSaysNoDataOnceAndIgnoresALateOne() {
        val r = Rig()
        r.say(gap)
        r.pass(2499)
        assertEquals(emptyList<String>(), r.played)
        r.pass(1)
        r.reply("Gap 1.2.")
        r.pass(5000)
        assertEquals(listOf(NO_DATA), r.played)
    }

    @Test
    fun aNewTapAbandonsThePendingQuestion() {
        val r = Rig()
        r.say(gap)
        r.talk.tap()
        r.reply("old answer")
        r.pass(3000)
        assertEquals(emptyList<String>(), r.played)
    }

    @Test
    fun asksAreNeverLessThan100MsApart() {
        val r = Rig()
        r.say(gap)
        r.pass(30)
        r.say(gap)
        assertEquals(listOf(1000L), r.asked)
        r.pass(70)
        assertEquals(listOf(1000L, 1100L), r.asked)
    }

    @Test
    fun quietMutesUntilTalk() {
        val r = Rig()
        r.say(Heard.Quiet)
        r.call("one", priority = 3)
        r.say(Heard.Talk)
        r.call("two")
        assertEquals(listOf("two"), r.played)
        assertEquals(listOf("\"words\" -> Quiet", "\"words\" -> Talk"), r.heardLog)
    }

    @Test
    fun repliesPlayWhenMutedAndAtLevelOff() {
        val r = Rig().apply { level = 0 }
        r.say(Heard.Quiet)
        r.say(gap)
        r.reply("Gap 1.2.")
        assertEquals(listOf("Gap 1.2."), r.played)
    }

    @Test
    fun muteEndsWhenTheLapGoesBackwards() {
        val r = Rig()
        r.talk.onLap(5)
        r.say(Heard.Quiet)
        r.talk.onLap(6)
        r.call("muted")
        r.talk.onLap(1)
        r.call("new session")
        assertEquals(listOf("new session"), r.played)
        assertEquals(1, r.parserResets)
    }

    @Test
    fun callsWaitWhileListeningNewestThree() {
        val r = Rig()
        r.talk.tap()
        listOf("1", "2", "3", "4").forEach { r.call(it) }
        r.call("filtered", priority = 0)
        assertEquals(emptyList<String>(), r.played)
        r.heard = Heard.Unknown
        r.onDone!!("")
        assertEquals(listOf("Say again?"), r.played)
        r.talk.replyDone()
        assertEquals(listOf("Say again?", "2", "3", "4"), r.played)
    }

    @Test
    fun callsWaitForTheAnswerToBeGiven() {
        val r = Rig()
        r.say(gap)
        r.call("Lap 7, 1:32.5.")
        assertEquals(emptyList<String>(), r.played)
        r.reply("Gap 1.2.")
        r.call("Tyres hot.")
        r.pass(3000)
        assertEquals(listOf("Gap 1.2."), r.played)
        r.talk.replyDone()
        assertEquals(listOf("Gap 1.2.", "Lap 7, 1:32.5.", "Tyres hot."), r.played)
        r.call("free again")
        assertEquals("free again", r.played.last())
        assertEquals("\"words\" -> GAP AHEAD", r.heardLog.single())
    }

    @Test
    fun aReplyThatNeverFinishesLetsTheCallsGo() {
        val r = Rig()
        r.say(gap)
        r.reply("Gap 1.2.")
        r.call("held")
        r.pass(12_000)
        assertEquals(listOf("Gap 1.2.", "held"), r.played)
    }

    @Test
    fun aCriticalCallDoesNotWaitForTheAnswer() {
        val r = Rig()
        r.say(gap)
        r.call("Safety car.", priority = 3)
        r.reply("Gap 1.2.")
        r.call("Red flag.", priority = 3)
        assertEquals(listOf("Safety car.", "Gap 1.2.", "Red flag."), r.played)
    }

    @Test
    fun heldCallsPlayAfterACancel() {
        val r = Rig()
        r.talk.tap()
        r.call("held")
        r.talk.tap()
        assertEquals(listOf("held"), r.played)
    }

    @Test
    fun criticalCallCancelsListeningAndPlaysAtOnceThenTheHeldOnes() {
        val r = Rig()
        r.talk.tap()
        r.call("held")
        r.call("Safety car.", priority = 3)
        assertEquals("cancel", r.log.last())
        assertFalse(r.talk.listening.value)
        assertEquals(listOf("Safety car."), r.played)
        r.pass(4000)
        assertEquals(listOf("Safety car.", "held"), r.played)
    }

    @Test
    fun switchingOffCancelsAndForgetsTheQuestionAndMute() {
        val r = Rig()
        r.say(Heard.Quiet)
        r.say(gap)
        r.talk.stop()
        r.pass(3000)
        r.call("after")
        assertEquals(listOf("after"), r.played)
        r.talk.tap()
        r.talk.stop()
        assertFalse(r.talk.listening.value)
    }

    @Test
    fun utteranceEndsOnAFinalWithWords() {
        val u = Utterance(0)
        assertFalse(u.heard("[unk]", final = true, nowMs = 100))
        assertTrue(u.heard("the gap [unk]", final = true, nowMs = 200))
        assertEquals("the gap", u.text)
    }

    @Test
    fun utteranceEndsAfter800MsWithoutANewWordOrAt6Seconds() {
        val u = Utterance(0)
        assertFalse(u.heard("", final = false, nowMs = 5000))
        val v = Utterance(0)
        assertFalse(v.heard("gap", final = false, nowMs = 1000))
        assertFalse(v.heard("gap", final = false, nowMs = 1799))
        assertTrue(v.heard("gap", final = false, nowMs = 1800))
        assertTrue(Utterance(0).heard("", final = false, nowMs = 6000))
    }
}
