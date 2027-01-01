package com.f1controller.ui.settings

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.unit.dp
import com.f1controller.ui.PedalSettings
import com.f1controller.ui.layout.Control
import com.f1controller.ui.layout.Layout
import com.f1controller.ui.layout.swapPedals
import com.f1controller.ui.theme.Palette

@Composable
fun RowScope.LayoutPage(pedalSettings: PedalSettings, shown: Layout, onEdit: () -> Unit) {
    PreviewCard {
        // A tiny driving screen drawn from the saved boxes
        BoxWithConstraints(
            Modifier
                .size(160.dp, 80.dp)
                .background(Brush.radialGradient(listOf(Palette.BgCenter, Palette.BgEdge)), RoundedCornerShape(12.dp))
                .border(1.dp, Palette.PanelBorder, RoundedCornerShape(12.dp))
                .padding(6.dp)
        ) {
            shown.forEach { (c, b) ->
                val color = when (c) {
                    Control.BRAKE -> Palette.Red.copy(alpha = 0.85f)
                    Control.THROTTLE -> Palette.Cyan.copy(alpha = 0.85f)
                    else -> Palette.PanelBorder
                }
                Box(
                    Modifier
                        .offset(maxWidth * b.x, maxHeight * b.y)
                        .size(maxWidth * b.w, maxHeight * b.h)
                        .padding(0.5.dp)
                        .background(color, RoundedCornerShape(3.dp))
                )
            }
        }
    }

    SettingsGroup(Modifier.weight(1f).align(Alignment.Top)) {
        SettingsRow("Edit layout", "Move and resize every control") {
            OutlinePill("Edit", onEdit)
        }
        SettingsRow("Swap sides", "Throttle and brake trade places", divider = false) {
            PaletteSwitch(pedalSettings.swapPedals) {
                pedalSettings.swapPedals = it
                pedalSettings.layout = swapPedals(pedalSettings.layout)
            }
        }
    }
}
