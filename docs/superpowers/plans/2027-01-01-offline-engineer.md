# Offline Engineer (first usable version) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax.

**Goal:** Tap RADIO on the phone, ask a race question aloud, hear an answer from live race data, fully offline.
**Architecture:** The phone turns speech into a topic + car and sends an 8-byte question on the existing authenticated link. The PC answers from the next race snapshot on the telemetry thread and replies with the existing radio packet.
**Tech Stack:** C# / .NET 8 / xUnit; Kotlin / Jetpack Compose / JUnit 4; Vosk 0.3.75.
**Spec:** docs/superpowers/specs/2027-01-01-offline-engineer-design.md (this plan covers order-of-work items 1 to 3; **B** and **C** topics get their own plans once races are recorded).

## Global Constraints
- **No added control delay.** Don't change `UdpTransport.sendLoop`, the steering/pedal path, or what the PC does for a control packet. The PC receive loop may only authenticate, dedupe and store a question.
- Offline: no internet calls, no API keys.
- Radio button is off by default. Off = no button, no microphone, no speech model in memory.
- Answers ≤ 120 UTF-8 bytes. Missing value: say so, never guess.
- F1 2021 only. UI copy: short, no taglines.
- Match surrounding style. Small comments, only the why. No new dependency except `vosk-android` and `jna`.
- Commit by path, messages like `feat(engineer): …`. **No Co-Authored-By line. Never push.**
- The PC has 2 cores: run one build at a time, never in parallel, leave nothing running.
- PC tests: `dotnet test windows-receiver/F1Controller.Tests`. Phone tests, from `android/`, with `JAVA_HOME=~/.jdks/jbr-21.0.11`: `./gradlew :app:testDebugUnitTest`.

## Review Focus
- Same question arrives 3 times → answered once (Task 2).
- Old PC version gets a question → rejected by size, controls unaffected (Task 2).
- Question asked while paused or in menus → "No race data right now." after 1 s, once, never followed by a late real answer (Task 3).
- Leader asks the gap ahead; last car asks the gap behind → a sensible sentence, not a missing number (Task 3).
- A critical call arrives while listening → listening stops and the call is heard (Task 5).

---

### Task 1: Race recorder (PC)
**Files:** Create `windows-receiver/F1Controller/Validation/RaceRecorder.cs`; Modify `Validation/TelemetryReceiver.cs`, `Core/EngineOptions.cs`, `Core/Engine.cs`, command-line parsing; Test `F1Controller.Tests/RaceRecorderTests.cs`, `CommandLineTests.cs`
**Produces:** `sealed class RaceRecorder : IDisposable { RaceRecorder(Stream output); void Record(byte packetId, ReadOnlySpan<byte> datagram, long elapsedMs); static IEnumerable<(uint Ms, byte[] Data)> Read(Stream s); }`; `EngineOptions.RecordRace` from `--record-race`; `TelemetryReceiver.Recorder { get; set; }`.
- Entry: `[elapsedMs:u32][length:u16][datagram]`, little-endian. Keeps packet ids 1, 2, 3, 4, 7, 10, 11 of format 2021. Ids 2, 7, 10 at most once per 200 ms each, 11 at most once per 100 ms; 1, 3, 4 always. File: `AppPaths.LogFile("race", "bin")`.
- A write failure stops recording and never reaches the telemetry loop.
- [ ] Tests: round trip of two entries; id 6 is skipped; id 2 at 0, 100, 200 ms keeps 0 and 200; id 3 at 0 and 1 ms keeps both; a truncated last entry is ignored by `Read`; a stream that throws on write doesn't throw out of `Record`; `--record-race` sets the option, default false.
- [ ] See them fail, implement, all PC tests pass, commit.

### Task 2: Question packet (PC and phone)
**Files:** Modify `Transport/PacketParser.cs`, `Security/Session.cs`, `Transport/UdpReceiver.cs`; phone `network/UdpTransport.kt`; Create phone `network/QuestionPacket.kt`; Test `SessionTests.cs`, `UdpReceiverLoopbackTests.cs`, `QuestionPacketTest.kt`; document it in `docs/DEVELOPMENT.md` and the `UdpTransport.kt` header.
**Produces:**
- Payload, 8 bytes, little-endian: `[marker:u32 = 0xFFFFFFFA][id:u16][topic:u8][target:u8]`, sealed exactly like a control packet (context = pcSession ‖ phone nonce, same counter).
- C#: `ControlPacket.QuestionMarker`, `ControlPacket.QuestionSize = 8`, `readonly record struct Question(ushort Id, byte Topic, byte Target)` in `F1Controller.Engineer`, `static Question? ControlPacket.ParseQuestion(ReadOnlySpan<byte>)`, `AcceptResult.Question`, `event Action<Question>? UdpReceiver.OnQuestion`.
- Kotlin: `fun writeQuestion(id: Int, topic: Int, target: Int): ByteArray`, `fun UdpTransport.ask(topic: Int, target: Int): Boolean` (false when no valid pong yet).
- `Session` accepts a question only from the active phone with a counter above its last one, and never changes the active phone or endpoint. `UdpReceiver` drops a question whose id equals the last one seen; a new phone clears that memory.
- `ask` starts ids at a random u16 and sends 3 times, 30 ms apart, from its own short-lived thread through `sealAndSend`. `sendLoop` is untouched.
- [ ] C# tests: an active phone's question → `Question`; before any control packet → `Rejected`; replayed → `Rejected`; right size but wrong marker → `Rejected`; a control packet still works after a question; loopback: three sends of one id raise `OnQuestion` once and leave `LastPacket` and packet loss unchanged.
- [ ] Kotlin test: `writeQuestion(0x1234, 5, 1)` is `FA FF FF FF 34 12 05 01`. The same bytes parse in a C# test.
- [ ] See them fail, implement, both suites pass, commit.

### Task 3: Answers from race data (PC)
**Files:** Create `Engineer/EngineerAnswers.cs`, `Engineer/QuestionDesk.cs`; Modify `Engineer/RadioCall.cs`, `Engineer/RaceSnapshot.cs`, `Validation/RaceTracker.cs`, `Validation/TelemetryReceiver.cs`, `Core/Engine.cs`; Test `EngineerAnswersTests.cs`, `QuestionDeskTests.cs`, `RaceTrackerTests.cs`
**Consumes:** `Question`, `UdpReceiver.OnQuestion`.
**Produces:**
- `RadioCategory.Answer = 8`. Answers use priority `Info`, key `answer`.
- `enum Topic : byte { Gap = 1, Catching = 2, Position = 3, LapsLeft = 4, Tyres = 5, TyreTemps = 6, TyreAge = 7, LastLap = 8, BestLap = 9, SectorLoss = 10, Fuel = 11, Battery = 12, Flags = 13, Rain = 14, Damage = 15, Summary = 16 }`, `enum Target : byte { None = 0, Ahead = 1, Behind = 2 }`.
- `RaceSnapshot` gains `byte? ErsPercent = null`. `RaceInfo` gains `LastS1/LastS2/LastS3` and `MyBestS1/MyBestS2/MyBestS3` (uint ms, 0 = none). `LastS*` are set only when a whole lap was driven (both sector times seen), and cleared when the newest lap wasn't whole.
- `static string EngineerAnswers.Answer(Question q, RaceSnapshot s, GapTrend trend)`; `sealed class GapTrend { void Update(RaceSnapshot s); int? PerLapMs(Target t); void Reset(); }`. `PerLapMs` is the average gap change per lap over up to the last 3 laps against the same car; negative = shrinking; null before one full lap of history.
- `sealed class QuestionDesk : IDisposable { QuestionDesk(Action<RadioCall> send, Action<Exception>? onError = null, TimeSpan? timeout = null); void Ask(Question q); void OnSnapshot(RaceSnapshot s); }`. `Ask` only swaps in the pending question and arms a 1 s timer. Whichever of the snapshot or the timer takes the pending question (`Interlocked.Exchange`) answers it, so there is exactly one reply. A newer question replaces an unanswered one. Snapshot errors go to `onError` and never reach the telemetry loop.
- `Engine` sends desk replies straight to `RadioSender` and the call log, not through `RadioDispatcher`, so spacing, cooldowns, warm-up and the pit-lane filter don't apply.

Exact wording (seconds to one decimal, invariant culture; reuse the existing formatting helpers):

| Topic | Answer |
|---|---|
| Gap | `1.8 to the car ahead.` / `0.9 to the car behind.`; P1 ahead: `You're leading, nobody ahead.`; no car behind: `Nobody behind you.`; that car in the pits: `The car ahead is in the pits.`; unknown: `I don't have that gap.` |
| Catching | ahead `You're catching the car ahead, 0.3 a lap.` / `The car ahead is pulling away, 0.3 a lap.`; behind `The car behind is closing, 0.3 a lap.` / `You're pulling away from the car behind, 0.3 a lap.`; under 0.05: `The gap is steady.`; no trend: `Ask me again in a lap.` |
| Position | `P6.` |
| LapsLeft | `Lap 12 of 29, 17 to go after this one.`; final: `This is the last lap.`; not a race: `No race distance in this session.` |
| Tyres | `Mediums, 11 laps old. Worst is the front left, 41 percent worn.` |
| TyreTemps | `Fronts 98 and 96, rears 101 and 99.` (surface, left then right) |
| TyreAge | `11 laps old.` / `1 lap old.` |
| LastLap / BestLap | `1:31.204.`; none: `No lap time yet.` |
| SectorLoss | last whole lap against own best sectors, biggest first, skipping under 0.05: `Most in sector 2, 0.4. Then sector 1, 0.1.`; none: `Nothing lost, that matched your best sectors.`; no whole lap: `I need a full lap first.` |
| Fuel | `Fuel's good, 0.4 laps spare.` / `Short by 0.3 laps, lift and coast.` |
| Battery | `Battery at 62 percent.` / unknown: `I don't have the battery level.` |
| Flags | `Safety car is out.` / `Virtual safety car.` / `Red flag.` / `Yellow flag.` / `Blue flag.` / `Track is clear.` (in that order of priority) |
| Rain | `It's raining.` / `Rain any minute now.` / `Rain in about 9 minutes.` / `No rain in the forecast.` |
| Damage | biggest first: `Front wing 30 percent, floor 10 percent.` / `No damage.` |
| Summary | `P6. 1.8 ahead, 0.9 behind. Mediums, worst 41 percent. Fuel 0.4 spare.`, leaving out unknown parts |
| Unknown topic | `I can't answer that one yet.` |
| Timeout | `No race data right now.` |

- [ ] Tests: every row above including each alternative; every answer ≤ 120 bytes with worst-case values; trend resets when the car ahead changes and on a new session; desk: one reply per question, snapshot before the timeout gives the real answer only, no snapshot gives the timeout line only, a second question replaces the first, asking in the pit lane and during warm-up still answers; tracker: `LastS*`/`MyBestS*` after a whole lap, unset after a partial one.
- [ ] See them fail, implement, all PC tests pass, commit.

### Task 4: Understanding the question (phone, pure code)
**Files:** Create `engineer/QuestionParser.kt`; Test `engineer/QuestionParserTest.kt`
**Produces:**
- `enum class Topic(val code: Int)` with the same names (`GAP`, `CATCHING`, … `SUMMARY`) and numbers as Task 3; `enum class Target(val code: Int) { NONE(0), AHEAD(1), BEHIND(2) }`.
- `sealed interface Heard { data class Ask(val topic: Topic, val target: Target) : Heard; object SayAgain : Heard; object Copy : Heard; object Quiet : Heard; object Talk : Heard; object NotYet : Heard; object Unknown : Heard }`
- `class QuestionParser { fun parse(text: String): Heard; fun reset() }`. Remembers the last topic and target for follow-ups.
- `val RACE_WORDS: List<String>`: every word the parser uses plus common filler, lowercase, for the recogniser.
- Rules: specific topics beat general ones; numbers and filler are ignored; no target on Gap/Catching means the remembered car, else ahead. `NotYet` covers pit, box, undercut, teammate, leader, penalty and other **B**/**C** topics.
- [ ] Tests, text → result:
  `what's the gap to the car ahead`, `how far is the guy in front` → Gap Ahead; `gap behind`, `who's close behind me how far` → Gap Behind; after Gap Ahead, `and behind` → Gap Behind; `am i catching him` → Catching Ahead; `is he catching me` → Catching Behind; `what position am i in` → Position; `how many laps left` → LapsLeft; `how are my tyres`, `how are my tires` → Tyres; `tyre temperatures` → TyreTemps; `how old are these tyres` → TyreAge; `what was my last lap` → LastLap; `my best lap` → BestLap; `where am i losing time` → SectorLoss; `do i need to save fuel` → Fuel; `how much battery` → Battery; `is the safety car out` → Flags; `is it going to rain` → Rain; `any damage` → Damage; `how are we doing` → Summary; `say again` → SayAgain; `copy that` → Copy; `quiet please`, `leave me alone` → Quiet; `you can talk` → Talk; `when should i pit`, `box this lap`, `if i pit under this safety car what do i lose` → NotYet; empty, `banana` → Unknown.
- [ ] Test: every word in the sentences above except `banana` is in `RACE_WORDS`.
- [ ] See them fail, implement, all phone tests pass, commit.

### Task 5: Radio button, microphone and replies (phone)
**Files:** Create `engineer/RadioListener.kt`, `engineer/RadioTalk.kt`; Modify `ui/layout/LayoutModel.kt`, `ui/ControllerScreen.kt`, `ui/layout/LayoutEditor.kt`, `engineer/EngineerRadio.kt`, `engineer/EngineerSettings.kt`, `ui/settings/EngineerPage.kt`, `MainActivity.kt`, `AndroidManifest.xml`, `app/build.gradle.kts`, `.gitignore`, phone `THIRD-PARTY-NOTICES.txt`; Test `LayoutModelTest.kt`, `EngineerSettingsTest.kt`, `RadioTalkTest.kt`
**Consumes:** `UdpTransport.ask`, `QuestionParser`, `RACE_WORDS`, radio category 8.
**Produces:**
- Dependencies `com.alphacephei:vosk-android:0.3.75@aar`, `net.java.dev.jna:jna:5.18.1@aar`; ABIs `arm64-v8a`, `armeabi-v7a`. Permission `RECORD_AUDIO`, microphone feature not required.
- Model in `app/src/main/assets/model-en-us`, copied from `~/Downloads/F1/fulllock-radio-test/app/src/main/assets/model-en-us`. **It is 68 MB: gitignored, never committed.** Without it the build still succeeds and the switch is disabled with "Speech files missing".
- `class RadioListener(context)`: `load()`, `unload()`, `start(onDone: (String) -> Unit)`, `cancel()`, `state: StateFlow<State>` with `OFF, LOADING, READY, LISTENING, MISSING, FAILED`. One thread at `THREAD_PRIORITY_BACKGROUND`. 16 kHz mono, `VOICE_RECOGNITION` source, preferred device = built-in microphone. Vosk recogniser limited to `RACE_WORDS` + `[unk]`. Ends on a final result with words, 800 ms without a new word once words have been heard, or 6 s. The microphone is released on every path, including `onPause`.
- `class RadioTalk`: pure state machine joining button, listener, parser, `ask` and replies, its dependencies passed in as functions. Tap while idle: stop engineer speech, buzz, listen. Tap while listening: cancel silently. Unknown → "Say again?"; NotYet → "I can't call that one yet."; SayAgain → repeats the last call; Copy → silent; Quiet → mutes automatic calls until `Talk` or a new session (current lap goes backwards); `ask` false → "No race data right now."
- `EngineerRadio`: category 8 always plays, whatever the chattiness or mute. While listening, calls below critical wait and then play (keep the newest 3); a critical call cancels listening and plays at once.
- `EngineerSettings.radioButton` (default false), pref `engineer_radio_button`. Settings > Engineer row "Radio button" / "Tap and ask about the race"; turning it on asks for the microphone, and a refusal turns it back off. The model loads when the switch is on and the app is in front.
- Layout: `Control.RADIO("RADIO", 64 to 40)`. `fun withRadio(l: Layout): Layout` returns `l` if it already has RADIO; otherwise RADIO takes the top 18% of CENTER's box, a 0.01 gap follows, and CENTER keeps the rest. Applied only when the switch is on, for the driving screen and the editor. `defaultLayout` stays as it is; `decode` keeps a saved RADIO box. The button lights cyan while listening and never touches `transport.buttons`.
- [ ] Tests: old saved layout without RADIO decodes unchanged; `withRadio(default)` has no overlaps; a saved RADIO box survives encode/decode and is left alone; category 8 plays at level Off and when muted; RadioTalk: each reply above, second tap cancels, critical call while listening cancels and plays, held calls play afterwards (newest 3), mute ends on a new session.
- [ ] See them fail, implement, all phone tests pass, `./gradlew :app:assembleDebug` succeeds, commit. Confirm `git ls-files | grep model-en-us` is empty.

### Task 6: On the phone (with the user)
- [ ] Build the release-signed APK and the PC app. Installing on the phone or replacing the installed PC app needs the user's go-ahead.
- [ ] Control latency: 5 minutes each with radio off, on but idle, off again, and a question every 15 s. Compare send rate, round-trip average and p99, jitter and loss. Worse than the spread between the two "off" runs blocks release.
- [ ] Speech: at least 18 of 20 questions understood over game sound.
- [ ] Record a race with `--record-race` for the next plan.

Before any public release: the release workflow must supply the speech model with a pinned checksum.
