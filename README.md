# Wordsmith

Wordsmith is a portable Windows screen annotation app. Its floating charcoal toolbar stays above other apps while you draw, highlight, type, or switch back to the cursor. The mint nib at the top is the drag handle.

## Run

Open `build\Wordsmith.exe`. To build it from a fresh checkout, run this in PowerShell from the repository root:

```powershell
.\build.ps1
.\build\Wordsmith.exe
```

The build uses the C# compiler included with .NET Framework 4.8 or later on Windows 10 and 11. The executable includes its icon and runs as a standard user. No NuGet packages are required.

## Annotate

- With **Pen** or **Highlighter** selected, roll the mouse wheel to change their shared size setting from 1 to 64 px. The toolbar circle grows or shrinks with the setting. Click it for five size presets.
- Hover over a grouped tool to open its choices. The drawing tools include Pen, Highlighter, and Text. The shape tools include Line, Ellipse, Rectangle, and Arrow.
- Click to place a shape centered at the pointer, or drag to draw it at any size. A click places a horizontal line, a right-pointing arrow, a circle, or a square. Change the default of 32 px under **Settings → Ink → Click shape size**.
- Hold **Shift** during a drag on the desktop or in the custom-shape editor to draw a square or circle, or to angle a line or arrow in 15° steps. Release Shift to resume free sizing and rotation.
- Choose **… → Create custom shape** to draw on a separate blackboard. Use **Line**, **Ellipse**, **Rectangle**, **Arrow**, or **Pen** inside the frame, then name the shape and select **Save**. You can keep five shapes, each with up to 64 strokes and 8,192 sampled points.
- A mint ring shows the nearest snap point while drawing. Rectangles offer their corners and edge midpoints, ellipses their top, bottom, left, and right points, and lines and arrows their ends and midpoint. Pen strokes can join at either endpoint while the middle stays freehand.
- Saved shapes appear below the divider in **Shapes**. Click to place one at the configured click size, or drag to scale it proportionally. It uses the current ink color and stroke width. Right-click its row to edit or delete it. Existing marks keep their original drawing.
- Custom shapes start without shortcuts. Assign one at the bottom of **Shortcuts**. Press Delete while recording to remove the binding.
- With Text selected, click where the text should start. Enter commits, Shift+Enter adds a line, and Esc cancels.
- Choose a fading-ink duration before drawing to make new marks disappear after 2, 5, 10, or 20 seconds. Choose Off for permanent ink.
- Use Cursor to interact with the underlying app while keeping ink visible. Highlighted cursor adds a halo. The eye hides the ink and collapses the rail. Click it again to restore both.
- In the pointer menu, choose **Select shapes**. Click a drawing to select it, or drag from empty space outside the current highlight to select all drawings fully inside the rectangle. Drag anywhere inside the dashed selection box to move the selection, including from a gap between shapes. Undo restores the entire group in one step. The pointer shortcut (default **Ctrl+Shift+2**) cycles through Cursor, Highlighted cursor, and Select shapes.
- Hover over Eraser and choose **Whole mark** (the default) to remove each mark you touch, or **Partial erase** to remove only the ink swept by the circle. Wordsmith remembers the mode. Undo restores one eraser drag at a time.
- Choose a whiteboard or blackboard for a solid drawing surface. Select the same board again, or choose Desktop, to return to the underlying screen.
- Click a quick color or open the larger color swatch for the 16-color palette and **Custom color** picker. The camera captures the desktop and visible annotations as a PNG. Settings can also enable copying the capture to the clipboard.
- Use the menu for Settings, Shortcuts, About, or Close toolbar. Ink is session-only. Wordsmith remembers toolbar position, color, width, fade settings, and preferences in `%LOCALAPPDATA%\Wordsmith\preferences.xml`.
- Right-click the nib at the top of the toolbar and choose **Hide toolbar** to tuck Wordsmith into the notification area. The toolbar and ink disappear together. Single-click the Wordsmith tray icon to bring them back, or right-click it and select **Exit Wordsmith** to quit.

## Shortcuts

Open **Shortcuts**, select a shortcut, and press the new key combination. Changes take effect immediately. Press Esc to cancel. The defaults are listed below.

Click the block icon beside a shortcut to disable it. Click it again to enable the same keys. The reset icon beside **Keyboard shortcuts** restores all default bindings and enables each shortcut.

| Shortcut | Action |
| --- | --- |
| Ctrl+Shift+1 | Hide or show ink |
| Ctrl+Shift+2 | Switch cursor mode |
| Ctrl+Shift+3 / 4 | Pen / Highlighter |
| Ctrl+Shift+5 | Whole mark eraser |
| Ctrl+Shift+6 | Partial erase |
| Ctrl+Shift+7 / 8 | Undo / Redo |
| Ctrl+Shift+C | Clear screen |
| Ctrl+Shift+F / T | Fading ink / Text |
| Ctrl+Shift+L / E / R / A | Line / Ellipse / Rectangle / Arrow |
| Ctrl+Shift+W / B | Whiteboard / Blackboard |
| Ctrl+Shift+Print Screen | Take screenshot |
| Alt+Shift+1 through 4 | Quick colors |

When ink is hidden, only the show/hide shortcut stays active. Turning off **Global shortcuts** releases that shortcut too. Unavailable global shortcuts appear in red in **Shortcuts**. Hover over one to see why.

## Verify

Run `.\build.ps1 -Test` to compile the executable and run the Windows integration checks. The capture check reads one pixel on the active display. The UI checks open real windows on a private desktop, exercise native input and rendering, and write verification images and a test preferences file under `build\`.

<details>
<summary>Custom app icon</summary>

The built-in image generator produced the artwork in `assets/Wordsmith.ico`. The icon contains nine sizes from 16 to 256 pixels. Generation prompt:

> Design a custom Windows application icon for Wordsmith, a dark desktop drawing and screen annotation tool. A single bold sculpted folded pen nib in frosted pale mint and vivid jade, one short curving ink stroke, on a rounded midnight graphite app tile. Elegant flat geometric silhouette, subtle depth, very high contrast at 16 pixels, centered and filling the square with minimal outer padding, no lettering. Transparent outside the tile.

</details>
