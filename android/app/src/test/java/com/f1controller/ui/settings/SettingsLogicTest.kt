package com.f1controller.ui.settings

import org.junit.Assert.assertEquals
import org.junit.Test

class SettingsLogicTest {

    @Test
    fun s3IsWhatIsLeftOfTheLap() {
        assertEquals(22000L, s3Ms(76000, 27000, 27000))
        assertEquals(0L, s3Ms(76000, 0, 27000))
        assertEquals(0L, s3Ms(76000, 27000, 0))
    }

    @Test
    fun startPageUnpairedIsConnection() {
        assertEquals(SettingsPage.CONNECTION, startPage(false, SettingsPage.ENGINEER))
    }

    @Test
    fun startPageKeepsLastPage() {
        assertEquals(SettingsPage.ADVANCED, startPage(true, SettingsPage.ADVANCED))
    }

    @Test
    fun connectionSummaryStates() {
        assertEquals("Not paired", connectionSummary(paired = false, connected = false, rttMs = 0f))
        assertEquals("Looking for PC…", connectionSummary(paired = true, connected = false, rttMs = 0f))
        assertEquals("Connected · 3 ms", connectionSummary(paired = true, connected = true, rttMs = 3.4f))
    }

    @Test
    fun pedalModeLines() {
        assertEquals("Slider: drag up for more pressure", pedalModeLine(false))
        assertEquals("Button: press for full, let go for none", pedalModeLine(true))
    }

    @Test
    fun steeringPercentLinearAndClamped() {
        assertEquals(50, steeringPercent(angleDeg = -45f, lockDeg = 90f, curve = 0f))
        assertEquals(100, steeringPercent(angleDeg = 200f, lockDeg = 90f, curve = 0f))
    }

    @Test
    fun steeringPercentFollowsCurve() {
        val expected = (com.f1controller.input.SteeringProcessor.applyCurve(0.25f, 0.5f) * 100f).toInt()
        assertEquals(expected, steeringPercent(angleDeg = 22.5f, lockDeg = 90f, curve = 0.5f))
    }

    @Test
    fun walkthroughFreshInstall() {
        assertEquals(true, shouldShowWalkthrough(seen = null, isPaired = false, hasSavedSettings = false))
    }

    @Test
    fun walkthroughResumesAfterKill() {
        // First launch wrote seen=false; settings saved on pause must not turn it into an "upgrade"
        assertEquals(true, shouldShowWalkthrough(seen = false, isPaired = false, hasSavedSettings = true))
    }

    @Test
    fun walkthroughOnUpgradeIsSkipped() {
        assertEquals(false, shouldShowWalkthrough(seen = null, isPaired = true, hasSavedSettings = false))
        assertEquals(false, shouldShowWalkthrough(seen = null, isPaired = false, hasSavedSettings = true))
    }

    @Test
    fun walkthroughSeen() {
        assertEquals(false, shouldShowWalkthrough(seen = true, isPaired = false, hasSavedSettings = false))
    }

    @Test
    fun autoPairWaitsForWalkthrough() {
        val np = com.f1controller.network.PairingStatus.NEEDS_PAIRING
        assertEquals(false, shouldAutoOpenPairing(np, alreadyOpened = false, walkthroughShowing = true))
        assertEquals(true, shouldAutoOpenPairing(np, alreadyOpened = false, walkthroughShowing = false))
    }

    @Test
    fun autoPairOnlyOnce() {
        val np = com.f1controller.network.PairingStatus.NEEDS_PAIRING
        assertEquals(false, shouldAutoOpenPairing(np, alreadyOpened = true, walkthroughShowing = false))
    }

    @Test
    fun startPageDefaultPaired() {
        assertEquals(SettingsPage.STEERING, startPage(true, null))
    }

    @Test
    fun gameOrderWithCurrentTrackEvenWithoutLaps() {
        // F1 2021 order: 3 Sakhir, 27 Imola, 5 Monaco, ..., 0 Melbourne, 14 Abu Dhabi, 2 Shanghai
        assertEquals(listOf(3, 5, 0), lapTrackOrder(setOf(5, 0), 3))
        assertEquals(listOf(27, 5, 0, 14, 2), lapTrackOrder(setOf(2, 14, 0, 5, 27), -1))
    }

    @Test
    fun tracksOutsideTheCalendarGoLast() {
        // 22 Silverstone Short and 8 Hockenheim aren't in the F1 2021 calendar
        assertEquals(listOf(7, 8, 22), lapTrackOrder(setOf(22, 8, 7), -1))
    }

    @Test
    fun noCurrentTrack() {
        assertEquals(listOf(5), lapTrackOrder(setOf(5), -1))
        assertEquals(emptyList<Int>(), lapTrackOrder(emptySet(), -1))
    }
}
