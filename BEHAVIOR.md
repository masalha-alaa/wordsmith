# Wordsmith Pen behavior and past fixes

Use the relevant sections as regression checks when changing the app.

## Displays, toolbar and windows

- Scale UI per monitor. Keep ink, pointer input and captures in physical desktop pixels, even when a drag crosses displays with different scaling or negative origins.
- Restore position and orientation before showing the toolbar. Default to vertical. Name the rotation command for the destination layout. Keep the toolbar on screen after rotation or display changes.
- Anchor the icon menu flush to the visible toolbar edge. Size the native window to that edge before first show so invisible space cannot push Settings away.
- Open menus and dialogs toward the monitor center within the work area. Settings follows the toolbar and extends to the menu button in vertical mode.
- Open the selection menu at the click using that monitor's DPI. Align the Fill picker with the selection's top edge, preferring the left side. Bottom-align the ink picker beside a vertical toolbar.
- The eye hides ink, passes input through and folds the toolbar toward its icon. Rapid toggles and rotation mid-animation must preserve the final visibility state.
- **Hide toolbar** hides all Wordsmith windows and releases hotkeys. One left tray click restores the tool, position, ink visibility and eligible hotkeys. Right-click offers Exit without restoring the windows.
- Start on Desktop. Remember the last whiteboard or blackboard for the surface button. Choosing the active board again returns to Desktop. Limit the board to the toolbar monitor, including in captures.

## Flyouts, menus and focus

- Open flyouts flush against the toolbar after 100 ms of hover. Cancel pending opens on leave. Allow 350 ms to reach the panel. Keep the popup stationary between tools to prevent flashing.
- Reuse flyout measurements across opens. Remeasure when DPI, available space, shortcuts, custom shapes or active controls change. Reserve enough width for aligned shortcut labels before positioning.
- Skip hints for tools that open on hover. Elsewhere, show hints on each visit and dismiss them on leave or click. Toolbar and selection menu highlights must follow the pointer even while Ctrl is held.
- Clicking a toolbar button closes its open flyout, even on first activation. Choosing Pen or Number steps **inside** Drawing tools keeps it open with focus off the canvas. Show only the active tool's controls.
- Open custom shape actions at the pointer. Keep the row highlighted until the menu closes. Close child menus with Shapes so the next hover works after editing or deleting.
- Use Segoe UI with ClearType for labels and themed dialogs for drawing and capture messages. Avoid extra focus outlines on toolbar buttons, Fill, Include background and screenshot output choices.

## Drawing, erasing and history

- Accumulate partial wheel turns over the canvas or toolbar. Share the 1–64 px width across Pen, Highlighter, shapes, Number steps, idle Text and Partial erase. Skip resizing during selection, text entry and Whole mark erase.
- Show width as a centered, resizing circle without digits. Center the Highlighter cursor on the pointer and match its actual stroke width.
- Pen applies Smoothness on release, preserving dots, corners and endpoints. Remember 0–100% in 5% steps, default 50%. At 0% keep the original points. Save the result as ordinary Pen ink.
- Clicking the Smoothness track jumps to the nearest step and starts dragging immediately. Follow the pointer until release and keep the track neutral on focus.
- Eraser remembers its mode. Whole mark and Partial erase have independent shortcuts. Fast partial sweeps must cut every intersected layer, including fills. Preserve cuts through transforms and recoloring.
- Fade for one second **after** the selected delay. Remove expired marks from selections, menus and edits. Undo and redo must never revive them.
- Record one undo step per gesture or multi-mark command, including connected marks. Preserve layer order on undo. Redo works after Clear and a new edit discards redo history.
- With drawing, shape or eraser tools active, Ctrl+Z undoes and Ctrl+Y or Ctrl+Shift+Z redoes from canvas or toolbar. Focused text fields keep their own editing shortcuts.

## Text and Number steps

- Double-click text or choose **Edit text** to edit in place. Preserve the anchor, layer, color, size, scale and rotation. Erasures on old letters do not cut replacement letters.
- Enter or clicking elsewhere in Wordsmith commits an edit. Shift+Enter inserts a line break. Esc cancels. Switching applications leaves the draft open. A blank edit preserves the original.
- Center each badge at the click. Hide the next preview until the pointer moves. Accept up to four digits on typing or paste. Clamp to 0–1000 and keep placing 1000 at the limit.
- Start at 1 unless the saved restart value is 0. Apply that choice at launch, on Restart or on canvas right-click with Number steps active. Enter and Restart close the flyout.
- Switching tools or changing the restart preference preserves the sequence. Undo and redo adjust the counter only for placements in the current sequence.

## Selection and layers

- The pointer shortcut cycles Cursor, Highlighted cursor and Select shapes. Both cursor modes pass desktop input through while ink stays visible.
- Holding Ctrl with a drawing or shape tool temporarily selects without changing the toolbar tool. Finish an active stroke before switching and finish a selection drag even if Ctrl is released mid-drag.
- Ctrl+A selects all drawings from canvas or toolbar only in explicit Select shapes mode. With canvas focus, Delete removes the selection and Ctrl+Delete works during temporary selection.
- Hit-test front to back within 6 px of ink. Click through any number of unfilled or zero-alpha interiors to the first ink behind them. Keep outlines selectable. Any positive fill alpha blocks clicks in that region.
- If no ink is hit, select the frontmost empty interior. Dragging anywhere inside the current selection box moves it, even over other ink. A plain click can switch targets without reordering.
- A marquee in either direction selects fully enclosed drawings. Selecting one group member includes the whole group. Ungroup restores nested groups and lets independent members move separately.
- Resize along the selection's rotated axes with the opposite side or corner fixed. Rotate around its center. Shift preserves proportions or snaps rotation to 15° increments.
- Show the current layer or selected count above the commands. Refresh totals when ink expires. Move layers one step while preserving relative order. Keep Edit text immediately before Delete when available.
- Duplicate nearby or paste at the clicked destination. Preserve spacing, rotation and cuts, restart fade timers and give copies independent groups and connections.

## Shapes, snapping and alignment

- A click centers a shape at the configured size. Preserve short drags. Scale custom shapes proportionally from the pressed corner. Keep a triangle's tip fixed even when dragging past it.
- On canvas and in the editor, Shift constrains rectangles, ellipses and triangles to squares, circles and equilateral triangles. Lines and arrows snap to 15° steps. Update previews on modifier changes without requiring pointer movement.
- **Attach shapes** defaults on. Respect an explicit opt-out. Disabling it prevents new snaps while existing connections continue to follow their targets.
- Use a 16 px snap distance. Show all available anchors on the target and clear guides on departure or release. Lines and arrows join at endpoints, never shaft midpoints.
- Moving a shape to a free endpoint can attach it. Prefer an existing endpoint over a coincident shape anchor. Skip erased anchors. A moving stamp's internal strokes never act as independent connectors.
- Moving a target updates attached ends in preview and on drop. Dragging an endpoint away releases just that end. Joined ends share a target and stay joined at their last position if it is deleted.
- Alt-drag aligns the visible bounds of shapes and Number steps badges, including whole custom stamps. Match edges and centers in any combination, independently per axis. Nearest wins, with edge-to-edge preferred on ties.
- Show dashed guides while aligned. Releasing Alt restores free movement. Connector snaps take priority. Existing connections follow the aligned move, but only the user's drag can create a new connection.

## Custom shape editor

- Fit the toolbar monitor's work area before the editor appears and refit after DPI changes. Editing must leave canvas ink untouched. Hide the editor's Fill checkbox.
- Allow five shapes, 64 strokes each, with unique names up to 18 characters. Reject empty drawings and built-in name collisions. Keep loading older long names. New shapes have no shortcut.
- Match saved shape icons to their toolbar previews. Confirm deletion by name. Release the deleted shape's shortcut and preserve already placed copies through edits and deletion.
- Ctrl-hover shows the move cursor on ink or inside closed shapes and loops. Ctrl-drag moves the topmost hit within the frame without resizing or rotating. Losing capture cancels the move.
- Ctrl+Z undoes strokes and moves in order. Leave name-field undo alone. Remember grid snapping (off by default) and size guides (on by default) independently.
- Highlight the nearest anchor. Use corners, edge midpoints, eight ellipse points and stroke endpoints. Prefer anchors over outline or grid snaps. Preserve freehand middles and Shift angles on the grid.
- Size guides match dimensions, lengths and level tips. Allow line and arrow ends anywhere on an outline while guides are on, including during moves. Turning guides off preserves point snapping.
- In the editor and saved stamps, expose only the outer ends of recognized dashed paths, including repeated gaps and arrow tips. Keep individual endpoints for ambiguous forks or unrelated strokes.

## Ink, fills and palette

- The Shapes Fill toggle starts unchecked each session. Keep it usable with every tool and retain its state across switches. Fill only closed regions, including those in custom stamps.
- **Fill…** changes interiors independently of outlines and current ink. Regular ink changes recolor selected outlines and existing fills together, even when the outline already matches. Keep the selection active.
- Use monospaced picker values and fit all of `#RRGGBBAA`. Six digits imply `FF`. Keep saved alpha-first values compatible. Preserve alpha through RGB edits, fill swatches and Quick colors.
- Reject invalid color input. Arrow keys adjust opacity. Drag the window from empty padding and leave control gestures intact.
- Preview the latest color on selected ink without changing the document or captures. Cancel clears the preview. Apply commits the latest value once. Limit previews to 30 fps and suspend them after two consecutive slow frames.
- Quick colors default to cyan, yellow, magenta and light gray. Right-click toggles a pin. Enable Apply only for a changed set of four. Preserve shortcut slots. Dismissing the palette discards unapplied edits.
- Applying or canceling Custom color leaves the palette closed. Preserve the pin draft for reopening after the picker.
- Keep the pin count visible and Apply stationary. Show pinning instructions on hover even with toolbar tooltips off. Keep pin controls out of the Fill picker.

## Settings, shortcuts and Tips

- Update Settings toggles in place without scrolling. Center Click shape size across the field. Limit typing and paste to three digits and clamp to 4–512 px, default 32 px.
- Reuse tabs for the window lifetime. On return, clear search and recording, reset scroll and refresh changed bindings. Keep Shortcuts and Tips headers pinned while the wheel scrolls their lists.
- Search only action names or tip titles, ignoring case and outer spaces. Limit queries to 32 characters. Highlight every match, hide empty groups and return focus to search after clearing.
- Reserve scrollbar and shortcut column space during filtering, recording and reset. Editing a custom shortcut must keep its row in place. Match icon and warning tooltip styling, delay and repeat-hover behavior.
- Rebinding takes effect immediately. Reject duplicates or unavailable keys without losing the old binding. Esc cancels recording. Ignore stale hotkey messages and prioritize saved assignments over new defaults.
- Disabling one shortcut releases it and hides its hint while retaining its keys. Reset restores defaults and enables individual rows without changing the global switch.
- When loading older preferences, map Eraser bindings to Whole mark. Keep the former Smooth Pen strength on Pen and retire its separate shortcut.
- Hidden ink retains only the visibility hotkey. Release all hotkeys during recording, modal drawing dialogs or while global shortcuts are off.
- Show unavailable shortcuts in red, overriding yellow warnings about built-in key conflicts. Explain the conflict on hover and clear warnings when resolved.
- Render keyboard shortcuts in Tips as keycaps with accessible text.
- Windows startup is opt-in. Reflect the actual Windows setting. In the Store edition, check for updates inside About and offer the product listing when an update is available.

## Screenshots and editable PNGs

- The camera and its shortcut repeat the last mode, initially the toolbar monitor. Remember Include background across all modes. Toggling it keeps the flyout open.
- Area capture accepts reverse and cross-monitor drags. A click alone leaves selection open. Esc cancels without changing tools. Exclude hidden ink, controls, guides, previews and prior copy notices.
- With background off, preserve transparency in saved and copied PNGs. Remember Save, Copy or Both. Default to Save and map older copy-enabled preferences to Both.
- In Both mode copy before opening Save and still offer Save if copying fails. Copy alone skips the file dialog.
- Show one click-through **Drawing copied** notice only after a successful copy. Center it horizontally on the toolbar monitor. Fade around a 2.5-second hold even while the Save dialog blocks the main window.
- Export a nonempty drawing across monitors as a transparent, editable PNG. Snapshot the preview and data together. Restore visible opacity without restarting timers and omit expired ink.
- Append new tools to the `Tool` enum. Reordering existing values changes how saved custom shapes and editable PNGs interpret strokes.
- Import only validated Wordsmith exports. Preserve editable text, transforms, layers, erasures, fills, groups, connectors, numbering and custom shapes independently of the local library. Scale larger canvases down proportionally.
- Confirm before replacing existing ink. Cancel, plain PNGs and damaged files leave the drawing intact. Reveal successful imports and restore the prior drawing and numbering in one undo.

## UI regression checks

- Place test ink inside a monitor's work area using virtual desktop coordinates. The virtual origin can fall outside every display.
- On the private desktop, wait for the popup to paint and route mouse input to its window. Verify that the slider itself takes capture on press.
- Isolate first-use palette checks from custom color previews. Space outline probes beyond nearby anchors' snap radius. Keep expected Tips order in sync with the displayed topics.
