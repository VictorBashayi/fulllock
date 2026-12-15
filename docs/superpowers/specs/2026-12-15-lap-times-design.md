# Lap times page + game-style S2 (design)

## Intent
The user wants to see whether they are getting faster on a track over time. Today the PC keeps only one lap per track (the PB), so there is no history. They also misread sector 2: F1 2021 shows the S2 split as S1 + S2 (time on the clock leaving sector 2), while the phone shows sector 2 alone.

## Goals
- New **Lap times** page in phone Settings: track list on the left (current track first), top 10 Time Trial laps for the chosen track on the right, dry and wet separately. Row: `1  1:16.204  S1 27.062  S2 54.584  2026-11-20`.
- Time Trial laps only (session type 13). Only laps that already reach the PB recorder count (valid, clean lap completions).
- S2 shown game-style (S1 + S2) everywhere the phone shows sectors: timing page sector bars, PB page sector line, the new Lap times page.

## Non-goals
Other session types in the list, deleting laps, graphs, recovering laps from before this update (they were never saved), changing the engineer's sector calls.

## Approaches
1. **PC keeps a new top-10 store, sends one packet per track (chosen).** Telemetry and the PB store already live on the PC; per-track packets stay under the phone's 1024-byte receive buffer.
2. Phone records laps itself from race-state packets: loses laps whenever the phone app is closed, and the phone never sees sector times of a finished lap cleanly. Rejected.
3. One packet with every track's top 10: 20+ tracks × 20 laps × 10 bytes is ~4 KB, over the 1024-byte buffer. Rejected.

## Design
- **Store (PC):** `LapHistory` in `windows-receiver/F1Controller/Validation/`, file `laps.json` next to `pbs.json` (`AppPaths.LapsFile`). Key `trackId/dry|wet` → list of `{Ms, S1, S2, Date}` sorted fastest first, max 10. Same safety rules as `PbStore`: atomic write (tmp + move), corrupt file → `.bad` copy and start empty, save errors never throw. `TryRecord(trackId, wet, ms, s1, s2)` returns true if the lap entered the top 10; raises `Changed`.
- **Seeding:** when `laps.json` does not exist yet, seed each list with the existing Time Trial PB (with its date and sectors) from `PbStore`, so entry #1 is not lost.
- **Hook:** `TelemetryReceiver.OnLapCompleted` also calls `LapHistory.TryRecord` when `SessionType == PbStore.TimeTrialSession`.
- **Packet (PC → phone, HMAC like the others),** new marker `0xFFFFFFF9` (check it is unused): `[marker:u32][trackId:i8][dryCount:u8]` then dryCount × lap, `[wetCount:u8]` then wetCount × lap; lap = `[ms:u32][s1:u16][s2:u16][days:u16]` (days since 1970-01-01). Max 4+1+1+100+1+100 = 207 bytes. Sent per track: all tracks every 2 s on the existing PB timer and the changed track right after `Changed`.
- **Phone:** `UdpTransport` decodes into `StateFlow<Map<Int, TrackLaps>>` (merge per track). New `SettingsPage.LAP_TIMES` ("Lap times", placed after Engineer) → `LapTimesPage(transport)`: track rail (current track first, then by track name) and a DRY / WET list of up to 10 rows. Empty state: "No Time Trial laps yet". Old phones ignore the unknown marker.
- **S2:** a shared helper formats the S2 split as `s1 + s2` (`m:ss.mmm` from 60 s up, `ss.mmm` below). Timing page S2 bar shows the split; PB page line becomes `S1 28.151  S2 1:05.948  S3 22.3` (S3 stays the sector-only time, since the lap time above it already is the S3 split).

## Constraints
F1 2021 only. Tests: LapHistory (top-10 cut, sort, dry/wet separate, restart, corrupt file, seeding from PbStore), packet round-trip on both sides incl. max size, S2 formatting, TT-only hook.

## Left to the builder
Exact row styling (follow the existing Settings pages and Palette), rail order ties, the icon (`Icons.Default.Timer`).
