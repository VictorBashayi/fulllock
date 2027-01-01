package com.f1controller.engineer

import android.content.Context
import android.media.AudioDeviceInfo
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioRecord
import android.media.MediaRecorder
import android.os.Handler
import android.os.HandlerThread
import android.os.Looper
import android.os.Process
import android.os.SystemClock
import android.util.Log
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import org.json.JSONArray
import org.json.JSONObject
import org.vosk.Model
import org.vosk.Recognizer
import org.vosk.android.StorageService
import java.io.File

/**
 * The microphone and the offline speech model. Public functions are called on the main thread
 * and return at once; the model, recogniser and microphone live on one background thread.
 */
class RadioListener(context: Context) {
    enum class State { OFF, LOADING, READY, LISTENING, MISSING, FAILED }

    private val app = context.applicationContext
    private val main = Handler(Looper.getMainLooper())
    private val thread = HandlerThread("radio-listen", Process.THREAD_PRIORITY_BACKGROUND).apply { start() }
    private val worker = Handler(thread.looper)

    // Written on the main thread only
    private val _state = MutableStateFlow(if (hasModel()) State.OFF else State.MISSING)
    val state: StateFlow<State> = _state

    // Bumped on the main thread to abandon a load or a listen already under way
    @Volatile private var loadGen = 0
    @Volatile private var listenGen = 0

    // Background thread only
    private var model: Model? = null
    private var recognizer: Recognizer? = null

    private fun hasModel() = app.assets.list(ASSET_DIR)?.contains("uuid") == true

    fun load() {
        if (_state.value != State.OFF && _state.value != State.FAILED) return
        _state.value = State.LOADING
        val gen = ++loadGen
        worker.post {
            if (gen != loadGen) return@post
            val ok = open()
            main.post { if (gen == loadGen) _state.value = if (ok) State.READY else State.FAILED }
        }
    }

    fun unload() {
        if (_state.value == State.MISSING) return
        loadGen++
        cancel()
        _state.value = State.OFF
        worker.post(::close)  // queued behind a load still running, so that gets closed too
    }

    /** Listens for one question; [onDone] gets the words ("" = none) unless cancelled first. */
    fun start(onDone: (String) -> Unit) {
        if (_state.value != State.READY) return
        _state.value = State.LISTENING
        val gen = ++listenGen
        worker.post {
            val text = try {
                record(gen)
            } catch (e: Throwable) {
                Log.w(TAG, "Microphone failed", e)  // busy, or permission gone
                ""
            }
            main.post {
                if (gen == listenGen) {
                    _state.value = State.READY
                    onDone(text)
                }
            }
        }
    }

    fun cancel() {
        listenGen++
        if (_state.value == State.LISTENING) _state.value = State.READY
    }

    fun shutdown() {
        unload()
        thread.quitSafely()
    }

    private fun open(): Boolean {
        var path: String? = null
        return try {
            // Copies the model out of the APK only when its uuid file differs
            path = StorageService.sync(app, ASSET_DIR, "model")
            val m = Model(path)
            model = m
            recognizer = Recognizer(m, RATE.toFloat(), JSONArray(RACE_WORDS + "[unk]").toString())
            true
        } catch (e: Throwable) {  // a missing native library is an Error
            Log.w(TAG, "Speech model didn't load", e)
            close()
            path?.let { File(it).deleteRecursively() }  // copy it afresh next time
            false
        }
    }

    private fun close() {
        recognizer?.close()
        recognizer = null
        model?.close()
        model = null
    }

    @Suppress("MissingPermission")  // without it the microphone fails to open, which start() handles
    private fun record(gen: Int): String {
        val rec = recognizer ?: return ""
        if (gen != listenGen) return ""
        rec.reset()
        val min = AudioRecord.getMinBufferSize(RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT)
        // 2 s of buffer, so recognition running slow on this low priority loses no audio
        val mic = AudioRecord(
            MediaRecorder.AudioSource.VOICE_RECOGNITION, RATE,
            AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, maxOf(min, RATE * 4),
        )
        try {
            check(mic.state == AudioRecord.STATE_INITIALIZED) { "microphone unavailable" }
            app.getSystemService(AudioManager::class.java).getDevices(AudioManager.GET_DEVICES_INPUTS)
                .firstOrNull { it.type == AudioDeviceInfo.TYPE_BUILTIN_MIC }
                ?.let { mic.setPreferredDevice(it) }
            mic.startRecording()
            check(mic.recordingState == AudioRecord.RECORDSTATE_RECORDING) { "microphone busy" }

            val chunk = ShortArray(RATE / 10)
            val utterance = Utterance(SystemClock.elapsedRealtime())
            while (gen == listenGen) {
                // Non-blocking, so a stalled microphone can't outlast a cancel or the 6 s limit
                val n = mic.read(chunk, 0, chunk.size, AudioRecord.READ_NON_BLOCKING)
                check(n >= 0) { "microphone read error $n" }
                if (n == 0) Thread.sleep(20)
                val final = n > 0 && rec.acceptWaveForm(chunk, n)
                val result = if (final) JSONObject(rec.result).optString("text")
                    else JSONObject(rec.partialResult).optString("partial")
                if (utterance.heard(result, final, SystemClock.elapsedRealtime())) break
            }
            // What was still being decoded when it stopped
            utterance.heard(JSONObject(rec.finalResult).optString("text"), true, SystemClock.elapsedRealtime())
            return utterance.text
        } finally {
            mic.release()  // stops recording too
        }
    }

    private companion object {
        const val TAG = "RadioListener"
        const val ASSET_DIR = "model-en-us"
        const val RATE = 16_000
    }
}
