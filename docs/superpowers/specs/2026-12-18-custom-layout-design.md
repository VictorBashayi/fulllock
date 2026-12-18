# Custom driving-screen layout — design (short)

**Why:** FullLock is public; one fixed phone layout doesn't fit every phone or hand. Users move and resize every control themselves. Editing must be easy and safe: nothing moves while driving, one-tap reset.

**Goals:** free placement and resizing of every driving-screen control, with a light snap assist. Default layout looks like today's screen.
**Non-goals:** hiding controls, adding controls, multiple saved layouts, per-control colours.
**Anti-goals:** accidental edits mid-race; overlapping touch targets; a layout that breaks on another phone size.

## Approaches
1. **Every control has a saved rectangle (fractions of the screen); the driving screen draws from them** — picked. Allows free placement; survives phone changes.
2. Keep the fixed rows, let users change row/column weights — smaller, but can't do free placement. Rejected.

## Decided (with the user)
- Free placement; snap only when near another control's edge/centre or the screen edge (thin guide line). Sizes snap to edges and to other controls' sizes.
- Settings › Layout › Edit layout opens edit mode; no input reaches the PC there. Top bar: Reset, Cancel, Done. System back = Cancel.
- Controls can't leave the screen. Overlap allowed while dragging, overlapping controls turn red, Done disabled until none overlap. Minimum size per control (thumb-hittable).
- D-pad and ABXY move/resize as clusters. Centre panel (wheel, pages, status) movable/resizable.

## Builder's calls
- Controls: GEAR_DOWN, ERS, BACK, START, INFO (race strip), DRS, GEAR_UP, BRAKE, THROTTLE, DPAD, FACE, CENTER.
- Stored in SharedPreferences `layout_v1` as `NAME:x,y,w,h;…`; unknown/missing entries fall back to the default, so new controls can be added later.
- **Swap sides keeps today's meaning** (swaps the two pedals' places) rather than mirroring the whole screen: mirroring would put gear down on the right. Toggling it exchanges the BRAKE/THROTTLE rectangles; existing users with swap on get the default with pedals swapped.
- Edit mode shows the real driving screen, scaled to fit under the top bar at the same aspect ratio, with a full-screen touch layer on top that swallows every touch.
- Saved on pause like all other settings.
