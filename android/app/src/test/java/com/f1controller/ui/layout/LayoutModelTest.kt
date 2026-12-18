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
        assertEquals(Control.entries.toSet(), d.keys)
    }

    @Test
    fun outOfRangeEntryFallsBack() {
        assertEquals(defaultLayout()[Control.ERS], decode("ERS:0.9,0,0.5,0.2")[Control.ERS])
    }

    @Test
    fun defaultHasNoOverlaps() {
        assertTrue(overlapping(defaultLayout()).isEmpty())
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
}
