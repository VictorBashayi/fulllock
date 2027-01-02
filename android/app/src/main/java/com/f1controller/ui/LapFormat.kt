package com.f1controller.ui

/** 91902 → "1:31.902"; 0 → "—" */
internal fun formatLap(ms: Long): String {
    if (ms <= 0) return "—"
    val min = ms / 60000
    val sec = (ms % 60000) / 1000.0
    return if (min > 0) "%d:%06.3f".format(min, sec) else "%.3f".format(sec)
}

/** A split is formatted like a lap: "54.584" under a minute, "1:05.948" from a minute up. */
internal fun formatSplit(ms: Long): String = formatLap(ms)

/** Game-style S2: the time on the clock leaving sector 2, i.e. s1 + s2. "—" if either sector is missing. */
internal fun s2Split(s1: Int, s2: Int): String =
    if (s1 > 0 && s2 > 0) formatSplit(s1.toLong() + s2) else "—"

/** Sector 2 on its own, shown with [s2Split]: "(37.181)". Empty if either sector is missing. */
internal fun s2Alone(s1: Int, s2: Int): String =
    if (s1 > 0 && s2 > 0) "(${formatSplit(s2.toLong())})" else ""
