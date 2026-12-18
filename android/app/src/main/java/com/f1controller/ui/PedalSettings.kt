package com.f1controller.ui

import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.f1controller.ui.layout.defaultLayout

/**
 * How each pedal responds to touch. Compose state so the controller
 * screen redraws as soon as it's changed in Settings.
 *
 * Slider: drag height = pressure (0-100%).
 * Button: press = 100%, release = 0%.
 */
class PedalSettings {
    var brakeAsButton by mutableStateOf(true)
    var throttleAsButton by mutableStateOf(true)
    /** Throttle on the left, brake on the right. */
    var swapPedals by mutableStateOf(false)
    /** Where every driving-screen control sits; Swap sides has already been applied to it. */
    var layout by mutableStateOf(defaultLayout())
}
