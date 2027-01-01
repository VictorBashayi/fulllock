package com.f1controller.ui.layout

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class LayoutModelTest {

    @Test
    fun roundTrip() {
        val l = defaultLayout() + (Control.ERS to Box01(0.1f, 0.2f, 0.3f, 0.25f))
        assertEquals(l, decode(encode(l)))
    }

    @Test
    fun garbageAndMissingFallBackToDefault() {
        assertEquals(defaultLayout(), decode(null))
        assertEquals(defaultLayout(), decode("nonsense;;ERS:1,2"))
        val d = decode("ERS:0.1,0.2,0.3,0.25;NOPE:0,0,1,1;DRS:x,0,0,0")
        assertEquals(Box01(0.1f, 0.2f, 0.3f, 0.25f), d[Control.ERS])
        assertEquals(defaultLayout()[Control.DRS], d[Control.DRS])
        // RADIO is only there when saved or added by withRadio
        assertEquals(Control.entries.toSet() - Control.RADIO, d.keys)
    }

    @Test
    fun outOfRangeEntryFallsBack() {
        assertEquals(defaultLayout()[Control.ERS], decode("ERS:0.9,0,0.5,0.2")[Control.ERS])
    }

    @Test
    fun defaultHasNoOverlapsOnAnyPhoneShape() {
        for (a in listOf(1.6f, 1.9f, 2.28f, 2.6f)) assertTrue("aspect $a", overlapping(defaultLayout(a), a).isEmpty())
    }

    @Test
    fun everyDpadAndFaceButtonIsItsOwnControl() {
        val d = defaultLayout()
        for (c in listOf(Control.DPAD_UP, Control.DPAD_DOWN, Control.DPAD_LEFT, Control.DPAD_RIGHT,
            Control.Y, Control.X, Control.B, Control.A)) assertTrue(c.name, c in d)
        // Up sits above down, left left of right, in the old D-pad's area
        assertTrue(d.getValue(Control.DPAD_UP).bottom <= d.getValue(Control.DPAD_DOWN).y)
        assertTrue(d.getValue(Control.DPAD_LEFT).right <= d.getValue(Control.DPAD_RIGHT).x)
        assertTrue(d.getValue(Control.DPAD_LEFT).x >= 0.145f - 1e-4f)
        assertTrue(d.getValue(Control.B).x > d.getValue(Control.X).x)
    }

    @Test
    fun roundButtonsOverlapOnlyWhenTheCirclesDo() {
        val a = 2f
        // Two face buttons whose boxes touch at a corner but whose circles don't
        val l = mapOf(
            Control.Y to Box01(0.30f, 0.0f, 0.2f, 0.4f),
            Control.X to Box01(0.15f, 0.3f, 0.2f, 0.4f),
        )
        assertTrue(Control.Y !in overlapping(l, a))
        val hit = l + (Control.X to Box01(0.30f, 0.2f, 0.2f, 0.4f))
        assertTrue(Control.Y in overlapping(hit, a))
    }

    @Test
    fun contentAspectIgnoresOrientation() {
        assertEquals(contentAspect(915, 412), contentAspect(412, 915), 1e-6f)
        assertEquals((915f - 40f) / (412f - 28f), contentAspect(915, 412), 1e-6f)
    }

    @Test
    fun overlapsAreFound() {
        val l = defaultLayout() + (Control.ERS to defaultLayout().getValue(Control.DRS))
        assertEquals(setOf(Control.ERS, Control.DRS), overlapping(l))
    }

    @Test
    fun moveSnapsToNeighbourEdgeWithinThreshold() {
        val other = Box01(0.0f, 0.0f, 0.2f, 0.2f)
        val start = Box01(0.5f, 0.5f, 0.1f, 0.1f)
        // left edge lands at 0.205: 0.005 from other's right edge (0.2)
        val s = snapMove(start, -0.295f, 0f, listOf(other), tx = 0.01f, ty = 0.01f)
        assertEquals(0.2f, s.box.x, 1e-5f)
        assertEquals(listOf(0.2f), s.guidesX)
        // 0.05 away: no snap
        val far = snapMove(start, -0.25f, 0f, listOf(other), tx = 0.01f, ty = 0.01f)
        assertEquals(0.25f, far.box.x, 1e-5f)
        assertTrue(far.guidesX.isEmpty())
    }

    @Test
    fun moveIsClampedInsideScreen() {
        val s = snapMove(Box01(0.5f, 0.5f, 0.2f, 0.2f), 2f, -2f, emptyList(), 0.01f, 0.01f)
        assertEquals(Box01(0.8f, 0f, 0.2f, 0.2f), s.box)
    }

    @Test
    fun resizeHoldsMinimumAndScreenEdge() {
        val start = Box01(0.5f, 0.5f, 0.2f, 0.2f)
        val small = snapResize(start, -1f, -1f, emptyList(), 0.01f, 0.01f, minW = 0.1f, minH = 0.15f)
        assertEquals(0.1f, small.box.w, 1e-5f); assertEquals(0.15f, small.box.h, 1e-5f)
        val big = snapResize(start, 2f, 2f, emptyList(), 0.01f, 0.01f, 0.1f, 0.1f)
        assertEquals(0.5f, big.box.w, 1e-5f); assertEquals(0.5f, big.box.h, 1e-5f)
    }

    @Test
    fun resizeSnapsToEqualWidth() {
        val other = Box01(0.0f, 0.0f, 0.25f, 0.9f)
        val s = snapResize(Box01(0.4f, 0.1f, 0.2f, 0.2f), 0.046f, 0f, listOf(other), 0.01f, 0.001f, 0.05f, 0.05f)
        assertEquals(0.25f, s.box.w, 1e-5f)
    }

    @Test
    fun swapPedalsExchangesOnlyPedals() {
        val d = defaultLayout()
        val s = swapPedals(d)
        assertEquals(d[Control.BRAKE], s[Control.THROTTLE])
        assertEquals(d[Control.THROTTLE], s[Control.BRAKE])
        assertEquals(d - Control.BRAKE - Control.THROTTLE, s - Control.BRAKE - Control.THROTTLE)
    }

    @Test
    fun leftEdgeResizeKeepsRightEdge() {
        val start = Box01(0.4f, 0.4f, 0.2f, 0.2f)
        val grow = snapResizeEdges(start, -0.1f, 0f, Edges(left = true), emptyList(), 0.001f, 0.001f, 0.05f, 0.05f)
        assertEquals(0.3f, grow.box.x, 1e-5f); assertEquals(0.3f, grow.box.w, 1e-5f)
        val past = snapResizeEdges(start, -1f, 0f, Edges(left = true), emptyList(), 0.001f, 0.001f, 0.05f, 0.05f)
        assertEquals(0f, past.box.x, 1e-5f); assertEquals(0.6f, past.box.right, 1e-5f)
        val tiny = snapResizeEdges(start, 1f, 0f, Edges(left = true), emptyList(), 0.001f, 0.001f, 0.05f, 0.05f)
        assertEquals(0.05f, tiny.box.w, 1e-5f); assertEquals(0.6f, tiny.box.right, 1e-5f)
    }

    @Test
    fun topEdgeSnapsToNeighbourBottom() {
        val other = Box01(0f, 0f, 1f, 0.3f)
        val s = snapResizeEdges(Box01(0.4f, 0.5f, 0.2f, 0.2f), 0f, -0.195f, Edges(top = true), listOf(other), 0.01f, 0.01f, 0.05f, 0.05f)
        assertEquals(0.3f, s.box.y, 1e-5f); assertEquals(0.7f, s.box.bottom, 1e-5f)
        assertEquals(listOf(0.3f), s.guidesY)
    }

    @Test
    fun scaleKeepsCentreAndShape() {
        val b = scaleBox(Box01(0.4f, 0.4f, 0.2f, 0.1f), 1.5f, 0.05f, 0.05f)
        assertEquals(0.5f, b.x + b.w / 2, 1e-5f); assertEquals(0.45f, b.y + b.h / 2, 1e-5f)
        assertEquals(0.3f, b.w, 1e-5f); assertEquals(0.15f, b.h, 1e-5f)
    }

    @Test
    fun scaleStopsAtMinimumAndStaysOnScreen() {
        val small = scaleBox(Box01(0.4f, 0.4f, 0.2f, 0.1f), 0.1f, 0.05f, 0.05f)
        assertEquals(0.1f, small.w, 1e-5f); assertEquals(0.05f, small.h, 1e-5f)
        val corner = scaleBox(Box01(0.9f, 0.9f, 0.1f, 0.1f), 2f, 0.05f, 0.05f)
        assertEquals(1f, corner.right, 1e-5f); assertEquals(1f, corner.bottom, 1e-5f)
        assertEquals(0.2f, corner.w, 1e-5f)
        val huge = scaleBox(Box01(0.4f, 0.4f, 0.2f, 0.5f), 10f, 0.05f, 0.05f)
        assertEquals(1f, huge.h, 1e-5f); assertEquals(0f, huge.y, 1e-5f)
    }

    @Test
    fun oppositeButtonsShareSize() {
        assertEquals(Control.DPAD_DOWN, Control.DPAD_UP.partner)
        assertEquals(Control.DPAD_RIGHT, Control.DPAD_LEFT.partner)
        assertEquals(Control.A, Control.Y.partner)
        assertEquals(Control.B, Control.X.partner)
        assertEquals(null, Control.ERS.partner)
        val d = defaultLayout()
        val down = d.getValue(Control.DPAD_DOWN)
        val l = withPartnerSize(d + (Control.DPAD_UP to Box01(0.2f, 0.3f, 0.1f, 0.5f)), Control.DPAD_UP)
        val nd = l.getValue(Control.DPAD_DOWN)
        assertEquals(0.1f, nd.w, 1e-5f); assertEquals(0.5f, nd.h, 1e-5f)
        // keeps its own centre, but stays on screen
        assertEquals(down.x + down.w / 2, nd.x + nd.w / 2, 1e-5f)
        assertEquals(1f, nd.bottom, 1e-5f)
        assertEquals(d - Control.DPAD_UP - Control.DPAD_DOWN, l - Control.DPAD_UP - Control.DPAD_DOWN)
        assertEquals(d, withPartnerSize(d, Control.ERS))
    }

    @Test
    fun oldSavedLayoutDecodesWithoutRadio() {
        val old = defaultLayout() + (Control.CENTER to Box01(0.4f, 0.3f, 0.2f, 0.6f))
        assertEquals(old, decode(encode(old)))
        assertTrue(Control.RADIO !in decode(encode(old)))
    }

    @Test
    fun withRadioSplitsTheCentreBox() {
        val d = defaultLayout()
        val r = withRadio(d)
        val c = d.getValue(Control.CENTER)
        val radio = r.getValue(Control.RADIO)
        val rest = r.getValue(Control.CENTER)
        assertEquals(c.x, radio.x, 1e-5f); assertEquals(c.y, radio.y, 1e-5f)
        assertEquals(c.w, radio.w, 1e-5f); assertEquals(c.h * 0.18f, radio.h, 1e-5f)
        assertEquals(radio.bottom + 0.01f, rest.y, 1e-5f); assertEquals(c.bottom, rest.bottom, 1e-5f)
        assertEquals(c.x, rest.x, 1e-5f); assertEquals(c.w, rest.w, 1e-5f)
        assertEquals(d - Control.CENTER, r - Control.CENTER - Control.RADIO)
        for (a in listOf(1.6f, 1.9f, 2.28f, 2.6f)) assertTrue("aspect $a", overlapping(withRadio(defaultLayout(a)), a).isEmpty())
    }

    @Test
    fun savedRadioBoxSurvivesAndIsLeftAlone() {
        val l = defaultLayout() + (Control.RADIO to Box01(0.4f, 0.28f, 0.1f, 0.2f))
        assertEquals(l, decode(encode(l)))
        assertEquals(l, withRadio(l))
        assertTrue(Control.RADIO !in decode("RADIO:0.9,0,0.5,0.2"))
    }

    @Test
    fun radioCountsForOverlaps() {
        val r = withRadio(defaultLayout())
        val bad = overlapping(r + (Control.RADIO to r.getValue(Control.CENTER)))
        assertEquals(setOf(Control.RADIO, Control.CENTER), bad)
    }

    @Test
    fun resetAndSwapKeepRadioOnlyWhenItWasThere() {
        val d = defaultLayout()
        val moved = withRadio(d) + (Control.RADIO to Box01(0.4f, 0.4f, 0.1f, 0.1f))
        assertEquals(withRadio(d), resetLayout(moved, DEFAULT_ASPECT, false))
        assertEquals(swapPedals(withRadio(d)), resetLayout(moved, DEFAULT_ASPECT, true))
        assertEquals(d, resetLayout(d, DEFAULT_ASPECT, false))
        assertEquals(moved[Control.RADIO], swapPedals(moved)[Control.RADIO])
    }

    @Test
    fun radioOffHidesTheBoxAndEditingKeepsIt() {
        val saved = withRadio(defaultLayout())
        val shown = shownLayout(saved, radio = false, aspect = DEFAULT_ASPECT)
        assertEquals(saved - Control.RADIO, shown)
        assertEquals(saved, savedAfterEdit(shown, saved, radio = false))
        // With the box back, turning the radio on does not shrink the centre again
        assertEquals(saved, shownLayout(savedAfterEdit(shown, saved, radio = false), radio = true, aspect = DEFAULT_ASPECT))
    }

    @Test
    fun radioOnAddsTheBoxAndSavesWhatWasEdited() {
        val saved = defaultLayout()
        assertEquals(withRadio(saved), shownLayout(saved, radio = true, aspect = DEFAULT_ASPECT))
        val edited = withRadio(saved)
        assertEquals(edited, savedAfterEdit(edited, saved, radio = true))
    }

    @Test
    fun aSavedRadioBoxThatNowCollidesIsCutAgain() {
        val base = defaultLayout()
        val saved = base + (Control.RADIO to base.getValue(Control.BRAKE))
        assertEquals(withRadio(base), shownLayout(saved, radio = true, aspect = DEFAULT_ASPECT))
    }
}
