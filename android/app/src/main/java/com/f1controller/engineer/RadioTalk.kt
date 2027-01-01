package com.f1controller.engineer

import com.f1controller.network.RadioCall
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow

const val NO_DATA = "No race data right now."
private const val CRITICAL = 3
private const val ANSWER_TIMEOUT_MS = 2500L
/** The PC can't tell two questions closer than this from a repeat. */
private const val ASK_GAP_MS = 100L
/** How long a critical call that cut listening off keeps the banner before the held calls. */
private const val CRITICAL_HOLD_MS = 4000L
/** Automatic calls wait for an answer to finish, but never longer than this. */
private const val REPLY_MAX_MS = 12_000L

/**
 * Joins the RADIO button, the microphone, the question parser and the PC's answers, and gates
 * automatic calls while listening or muted. Everything runs on the main thread.
 */
class RadioTalk(
    private val ready: () -> Boolean,
    private val listen: ((String) -> Unit) -> Unit,
    private val cancelListen: () -> Unit,
    private val stopSpeech: () -> Unit,
    private val buzz: () -> Unit,
    private val play: (RadioCall) -> Unit,
    /** Whether the chattiness setting lets an automatic call through. */
    private val wanted: (RadioCall) -> Boolean,
    private val ask: (topic: Int, target: Int) -> Boolean,
    private val parse: (String) -> Heard,
    private val resetParser: () -> Unit,
    /** Runs the block after the delay; returns a function that cancels it. */
    private val after: (Long, () -> Unit) -> (() -> Unit),
    private val now: () -> Long,
    /** Takes what was heard and how it was read, for the PC's log. */
    private val log: (String) -> Unit,
) {
    private val _listening = MutableStateFlow(false)
    val listening: StateFlow<Boolean> = _listening

    private var muted = false
    private var lastLap = 0
    private var lastCall: RadioCall? = null
    private var lastAskMs: Long? = null
    /** Cancels the unanswered question's timer; null = no question waiting. */
    private var pending: (() -> Unit)? = null
    private val held = ArrayDeque<RadioCall>()
    /** Cancels the longest wait for the reply being given; null = no reply being given. */
    private var replying: (() -> Unit)? = null

    fun tap() {
        if (_listening.value) return cancel()
        if (!ready()) return
        dropPending()
        endReply()
        stopSpeech()  // before the microphone opens, so the engineer never hears itself
        buzz()
        _listening.value = true
        listen(::heard)
    }

    fun cancel() {
        if (!_listening.value) return
        stopListening()
        flush()
    }

    /** The radio button was switched off. */
    fun stop() {
        cancel()
        dropPending()
        muted = false
        replyDone()
    }

    /** The banner cleared: whatever was being said is finished. */
    fun replyDone() {
        endReply()
        flush()
    }

    fun onCall(call: RadioCall) {
        if (call.category == CATEGORY_REPLY) {
            // Nothing waiting: a late answer, or the PC's own "no data" after ours
            if (pending == null) return
            dropPending()
            reply { say(call) }
        } else if (muted || !wanted(call)) {
            return
        } else if (!busy()) {
            say(call)
        } else if (call.priority < CRITICAL) {
            held.addLast(call)
            if (held.size > 3) held.removeFirst()
        } else {
            if (_listening.value) stopListening()
            endReply()
            say(call)
            after(CRITICAL_HOLD_MS, ::flush)
        }
    }

    /** A lap number going backwards is a new session: mute and "and behind?" don't carry over. */
    fun onLap(lap: Int) {
        if (lap < lastLap) {
            muted = false
            resetParser()
        }
        lastLap = lap
    }

    private fun heard(text: String) {
        if (!_listening.value) return
        _listening.value = false
        val h = parse(text)
        log("\"$text\" -> ${h.label()}")
        when (h) {
            is Heard.Ask -> question(h.topic.code, h.target.code)
            Heard.Unknown -> local("Say again?")
            Heard.NotYet -> local("I can't call that one yet.")
            Heard.SayAgain -> lastCall?.let { reply { play(it.copy(category = CATEGORY_REPLY)) } }
            Heard.Quiet -> { muted = true; held.clear() }
            Heard.Talk -> muted = false
            Heard.Copy -> {}
        }
        flush()
    }

    private fun question(topic: Int, target: Int) {
        val wait = lastAskMs?.let { it + ASK_GAP_MS - now() } ?: 0L
        if (wait > 0) {
            pending = after(wait) { question(topic, target) }
            return
        }
        pending = null
        lastAskMs = now()
        if (!ask(topic, target)) return local(NO_DATA)
        pending = after(ANSWER_TIMEOUT_MS) {
            pending = null
            local(NO_DATA)
        }
    }

    private fun stopListening() {
        _listening.value = false
        cancelListen()
    }

    private fun dropPending() {
        pending?.invoke()
        pending = null
    }

    private fun say(call: RadioCall) {
        lastCall = call
        play(call)
    }

    /** The phone's own replies play at any chattiness and aren't what "say again" repeats. */
    private fun local(text: String) = reply { play(RadioCall(-1, 1, CATEGORY_REPLY, text)) }

    /** Automatic calls are held from the tap until the answer has been given. */
    private fun busy() = _listening.value || pending != null || replying != null

    private fun reply(give: () -> Unit) {
        endReply()
        replying = after(REPLY_MAX_MS) { replyDone() }
        give()
    }

    private fun endReply() {
        replying?.invoke()
        replying = null
    }

    private fun Heard.label() = when (this) {
        is Heard.Ask -> if (target == Target.NONE) topic.name else "$topic $target"
        else -> this::class.java.simpleName
    }

    private fun flush() {
        while (!busy() && held.isNotEmpty()) say(held.removeFirst())
    }
}

/** When to stop listening: a final result with words, 800 ms without a new one, or 6 s. */
class Utterance(private val startMs: Long) {
    var text = ""
        private set
    private var newWordMs = 0L

    /** Takes the recogniser's latest partial or [final] result; true = done. */
    fun heard(result: String, final: Boolean, nowMs: Long): Boolean {
        val words = result.split(' ').filter { it.isNotBlank() && it != "[unk]" }.joinToString(" ")
        if (words.isNotEmpty() && words != text) {
            text = words
            newWordMs = nowMs
        }
        return final && words.isNotEmpty() ||
            text.isNotEmpty() && nowMs - newWordMs >= 800 ||
            nowMs - startMs >= 6000
    }
}
