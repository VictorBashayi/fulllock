# Offline race engineer: design

Date: 2027-01-01. Status: approved 2027-01-01. Nothing is built.

## Goal

The driver taps a radio button on the phone, asks a race question out loud, and hears a short answer
based on the live race. No internet, no API key, no account.

**Hard requirement: no added control delay.** Steering, pedals and buttons must respond exactly as fast as today.

## Decided by the user

- Works offline.
- Radio button first. Hands-free ("Radio…") comes later as its own piece of work.
- Control latency must not get worse.
- Must cover what a real driver and engineer talk about in a race. Gaps, when to pit, where you come out and
  safety car stops were only examples.

## Approaches

| Approach | Trade-off |
|---|---|
| **Fixed race questions, answered by code (chosen)** | Fast, can't invent numbers, easy to test. Only answers questions we support. |
| Small local language model | Freer conversation, but slow, heavy on memory, and can make up numbers. On the PC it would compete with the game for 2 cores. |
| Online model (Gemini, the old test app) | Best conversation, but needs internet and a key. The user wants offline. |

## What the driver does

1. Taps RADIO once (no holding: both thumbs are on the pedals). Short buzz, button lights up.
2. Asks. Listening ends when they stop talking, or after 6 s. A second tap cancels.
3. Hears the answer, which also shows on the existing engineer banner.

Not understood: "Say again?". No live race data (menus, paused, PC not connected): "No race data right now."

## What you can talk about

The user wants it to cover what a real driver and engineer discuss, not only the examples they gave. Example
wordings below; natural variations must work too.

**A** = FullLock already has the data. **B** = the game has a field for it, but FullLock must start reading it (names
confirmed from a third-party F1 2021 library, positions to be checked on recorded packets). **C** = our own
estimate, must be proven on recorded races before it is switched on.

| Topic | You ask | |
|---|---|---|
| **Cars around you** | Gap ahead? Gap behind? Am I catching him? Is he catching me? | A |
| | Who's ahead / behind? What tyres is he on, and how old? Has he stopped? | B |
| | What lap times is he doing? Where am I losing time to him (sector)? | B |
| | Does he have a penalty or damage? | B |
| | When will I catch him? | C |
| **The race** | What position am I? How many laps left? | A |
| | Gap to the leader, or to any position ("gap to P3")? Who's leading? | B |
| | Who has pitted, who hasn't? Who's out? Where's my teammate? | B |
| | Who has the fastest lap? | B |
| **Pit stops** | When should I pit? What's the latest I can go? | B |
| | If I pit now, where do I come out? How many places do I lose? | B |
| | Who will I come out behind? Will I be in traffic? | C |
| | Undercut or stay out? Is he going to undercut me? | C |
| | If I pit under this safety car, what do I lose? | C |
| **Tyres** | How are my tyres? Which is worst? Temperatures? How old are they? | A |
| | Can I make it to the end on these? How many laps are left in them? | C |
| | Which tyre next? | C |
| **Pace** | Last lap? Best lap? How was that sector? | A |
| | Where am I losing time? Sector by sector, against my own best sectors, the biggest loss first | A |
| | The same against the car ahead, my teammate or the fastest lap | B |
| | Which part of the sector? ("Mostly the second half of sector 2"), from the 10 m lap trace FullLock keeps | C |
| | Is my pace good compared with the cars around me? What time do I need? | B |
| **Fuel and battery** | How's fuel? Do I need to save? | A |
| | How much battery? | A |
| **Flags and penalties** | Safety car or flag status? | A |
| | Any penalties? How many warnings? Am I at risk on track limits? | B |
| | If I finish here with my penalty, where do I end up? | C |
| | What's my safety car delta? | B |
| **Weather** | Is it going to rain, and when? | A |
| | How heavy? Track temperature? Is it time for inters? | B / B / C |
| **The car** | Any damage? How bad? | A |
| | Engine or gearbox wear? Brake temperatures? DRS fault? | B |
| **Anything else** | How are we doing? (position, gaps, tyres, fuel in one short answer) | A |

**You can also tell it things**
- "Say again" and "Copy".
- "Box this lap": it confirms, reminds you near the pit entry, and gives the stop result afterwards.
- "Stay out": it stops suggesting a stop for 5 laps.
- "Give me the gap every lap" and "Stop the gaps".
- "Quiet" and "You can talk": changes automatic calls until the race ends.
- Follow-ups: after "Gap ahead?", "And behind?" or "What tyres is he on?" means the car just discussed.

**It also speaks first,** as now (tyres, fuel, flags, rain, damage, gaps). New automatic calls: pit window open, car
ahead or behind has pitted, a rival on fresher tyres is catching you, close to a track-limits penalty.
They follow the existing chattiness setting so it doesn't talk over the whole race.

**Limits**
- It can't feel the car. "I've got understeer" gets "Copy" plus tyre state and damage, not setup advice.
- Online opponents may hide their tyres, damage and fuel. Then it says it can't see that.
- Names may be misheard, because driver surnames may be missing from the speech model. "Car ahead", "car behind",
  "leader", "teammate" and "P3" always work.

If a value is missing, the engineer says so. It never guesses silently, and estimates are worded as estimates.

**Pit fields.** So far only the field names are confirmed, from a third-party F1 2021 library. Step 1 checks
their position and values against packets recorded from the user's own races, including which race
lengths and modes fill them in.

**Safety car.** It is unknown whether the game's rejoin prediction allows for a safety car. Otherwise we
count the cars behind that would pass during a stop. That needs two things FullLock lacks: gaps to every
car (today only the neighbours, over about 30 s) and the time a stop costs on that track under a safety
car. The game sends every car's distance and time in the pit lane, so both can be
learned during the race by watching others stop. Until a recorded race proves it, the answer is "I can't call
that one yet."

## How it works

```
RADIO tap > phone mic > speech to text > question number > PC > answer from race data > radio packet > phone speaks
```

**Phone**
- New `RADIO` control in the layout editor. Default: a strip at the top of the centre panel, which gets
  shorter to make room. With a saved custom layout, the centre panel shrinks the same way.
- Settings > Engineer gets a "Radio button" switch, off by default. Off means no button, no microphone
  and no speech model in memory. Microphone permission is asked when it is switched on.
- Always uses the phone's own microphone, so a Bluetooth headset isn't pushed into call mode.
- A plain, tested function turns the heard words into a topic plus a car (ahead, behind, leader, teammate, position), so
  one topic covers many wordings. It remembers the last car for follow-ups.
- Engineer calls wait while the microphone is open, except critical ones, which cancel listening.

**Speech.** Start with Vosk, limited to race words: it already ran on this phone in the old test app and has a
ready Android library. TinyASR may be more accurate but needs a custom Android build, so try it only if
Vosk misses the target below.

**Phone to PC.** One small fixed-size packet: marker, question id, question number, and which car it is about. It goes through the existing
`sealAndSend` and is sent 3 times like radio calls; the PC ignores repeats. Its size differs from ping and
control packets, and `Session.Accept` rejects unknown sizes, so older PC versions drop it and it can never be
read as steering. The new PC checks it by size before `ControlPacket.Parse`.

**PC.** The control receive loop only stores the question. The answer is worked out on the
telemetry thread at the next race snapshot. If none arrives within 1 s, a timer sends "No race data right now."
Answers use the existing radio packet with a new "answer" category. They skip call spacing, cooldowns, the
warm-up, the pit-lane filter and the phone's chattiness filter, so they play even when automatic calls are Off.

## Protecting control latency

- The 250 Hz control sender is not changed.
- Speech runs on its own low-priority thread with a limited number of cores, only between tap and answer.
- The speech model loads when the driving screen opens, never on a tap.
- No audio goes over the network, only the tiny question packet.
- **Test:** same phone, PC and network, 5 minutes each with the feature off, on but idle, and asking a question every
  15 s. Compare send rate, round-trip average and p99 (phone), and jitter and packet loss (PC). Any
  difference beyond the normal spread between repeated "off" runs blocks release.

## Order of work

1. Record real race packets (dry, wet, safety car) and confirm every **B** field.
2. Button and listening inside FullLock, with the latency test. **Stop here if latency suffers.**
   Speech target: at least 18 of 20 questions understood with game sound playing.
3. Every **A** answer, plus "say again", "copy" and quiet. Usable in a race from here.
4. Every **B** answer, other cars, follow-ups, "box this lap" and the new automatic calls.
5. **C** estimates one at a time, each only after it matches recorded races.

Automated tests cover question matching, the new packet (including an old PC rejecting it), every answer
with known race data, missing values, and the filters answers must skip.

## Not included

Hands-free wake word, general chat, other F1 games, a radio button on the DualShock 4 (the phone button still
works beside it), and speaking through the PC.
