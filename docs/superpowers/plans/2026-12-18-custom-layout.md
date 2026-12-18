# Custom Layout Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans. Steps use checkbox (`- [ ]`) syntax.

**Goal:** Users move/resize every driving-screen control in an edit mode with light snapping.
**Architecture:** A pure-Kotlin layout model (rects as screen fractions, snap, overlap, (de)serialise) drives `ControllerScreen`, which places each control absolutely. Edit mode = the real `ControllerScreen` scaled under a top bar, with a touch layer on top that swallows all input.
**Tech Stack:** Kotlin, Jetpack Compose, JUnit 4.
**Spec:** docs/superpowers/specs/2026-12-18-custom-layout-design.md

## Global Constraints
- Default layout must look like today's screen.
- No input reaches the PC in edit mode.
- Pref key `layout_v1`, format `NAME:x,y,w,h;…`.
- No helper text or taglines in the UI (user's rule).

## Review Focus
- Corrupt/partial `layout_v1` string → falls back per control to default (test in Task 1).
- A control dragged past the edge → clamped inside (test in Task 1).
- Resize below the minimum → held at the minimum (test in Task 1).
- Swap sides toggled with a custom layout → pedals exchange places, nothing else moves (test in Task 1).
- Pedal held when entering edit mode → released (transport zeroed on dispose; manual check in Task 4).

---

### Task 1: Layout model
**Files:** Create `android/app/src/main/java/com/f1controller/ui/layout/LayoutModel.kt`; Test `android/app/src/test/java/com/f1controller/ui/layout/LayoutModelTest.kt`
**Produces:**
- `enum class Control { CENTER, INFO, BACK, START, GEAR_DOWN, ERS, DRS, GEAR_UP, DPAD, FACE, BRAKE, THROTTLE }` (draw order) with `minW: Dp`-free `minDp: Pair<Int, Int>`
- `data class Box01(x: Float, y: Float, w: Float, h: Float)` with `contains`, `overlaps`, `right`, `bottom`
- `typealias Layout = Map<Control, Box01>`; `fun defaultLayout(): Layout`
- `fun encode(l: Layout): String`, `fun decode(s: String?): Layout`
- `fun swapPedals(l: Layout): Layout`
- `fun overlapping(l: Layout): Set<Control>`
- `data class Snap(val box: Box01, val guidesX: List<Float>, val guidesY: List<Float>)`
- `fun snapMove(start: Box01, dx: Float, dy: Float, others: Collection<Box01>, tx: Float, ty: Float): Snap`
- `fun snapResize(start: Box01, dw: Float, dh: Float, others: Collection<Box01>, tx: Float, ty: Float, minW: Float, minH: Float): Snap`
- [ ] Tests: round-trip encode/decode; garbage and missing entries fall back to default; default has no overlaps; move snaps left edge to a neighbour's right edge within threshold and not beyond; move clamps inside [0,1]; resize holds min size and snaps to an equal width; swapPedals exchanges only BRAKE/THROTTLE.
- [ ] Run `./gradlew :app:testDebugUnitTest --tests '*LayoutModelTest*'` → FAIL, implement, → PASS. Commit.

### Task 2: Driving screen draws from layout
**Files:** Modify `ui/ControllerScreen.kt`, `ui/PedalSettings.kt` (add `var layout by mutableStateOf(defaultLayout())`), `MainActivity.kt` (load/save `layout_v1`; migrate swap_pedals when no saved layout).
- [ ] `ControllerScreen(..., layout: Layout = pedalSettings.layout, modifier: Modifier = Modifier, overlay: (@Composable BoxScope.(W: Dp, H: Dp) -> Unit)? = null)`; padded `BoxWithConstraints`, each control in a `Box(offset/size)` filling it. Pedal slots no longer used.
- [ ] Build `./gradlew :app:assembleDebug` → BUILD SUCCESSFUL; all unit tests pass. Commit.

### Task 3: Edit mode + Layout page
**Files:** Create `ui/layout/LayoutEditor.kt`; Modify `ui/settings/LayoutPage.kt`, `ui/settings/SettingsKit.kt` (`PrimaryPill(enabled)`), `MainActivity.kt` (route `layout_edit`).
- [ ] Editor: top bar Reset / Cancel / Done(disabled while `overlapping` non-empty); ControllerScreen at screen aspect under it; overlay draws outlines+names, selected cyan with corner handle, overlaps red, guide lines; drag body = move, drag handle (28dp) = resize; thresholds 8dp; mins from `Control.minDp`.
- [ ] Layout page: mini preview of the saved rects, row "Layout" with "Edit" pill, Swap sides row calls `swapPedals`.
- [ ] Build + tests pass. Commit.

### Task 4: Phone test
- [ ] Build debug APK, send through NectarLink `files_send`, user installs; check default looks unchanged, edit/move/resize/snap/red/reset/cancel/done, swap sides, settings survive restart.
