# Wordsmith

Wordsmith is a portable Windows screen annotation app. Its floating charcoal toolbar stays above other apps while you draw, highlight, type, or switch back to the cursor.

## Run

Open `build\Wordsmith.exe`. To build it from a fresh checkout, run this in PowerShell from the repository root:

```powershell
.\build.ps1
.\build\Wordsmith.exe
```

The build uses the C# compiler included with .NET Framework 4.8 or later on Windows 10 and 11. The executable includes its icon and runs as a standard user. No NuGet packages are required.

## Annotate

- Right-click the toolbar icon and choose **Horizontal toolbar** to arrange the tools in a row or **Vertical toolbar** to stack them in a column. Wordsmith remembers your choice across restarts.
- With **Pen**, **Highlighter**, any shape, or **Partial erase** selected, roll the mouse wheel to change the shared pen size from 1 to 64 px.
- Hover over a grouped tool to open its choices. The drawing tools include Pen, Highlighter, Text, and Number steps. Selecting Pen or Number steps from the flyout keeps it open and shows that tool's controls. The Shapes flyout lists Line, Arrow, Rectangle, Ellipse, and Triangle.
- With **Pen** selected, adjust **Smoothness** in **Drawing tools** from 0% to 100% in 5% steps (default 50%). Wordsmith smooths each new stroke when you lift the pen or release the mouse. Set it to 0% to keep your stroke as drawn.
- Click to place a shape centered at the pointer, or drag to draw it at any size. Change the default shape size of 32 px under **Settings → Ink → Click shape size**.
- Check **Fill** in **Shapes** to fill new rectangles, ellipses, triangles, and closed parts of placed custom shapes with the current ink color.
- To draw a triangle, press where you want its tip and drag toward a base corner. The tip stays where you pressed on the desktop and in the custom-shape editor.
- Hold **Shift** during a drag on the desktop or in the custom-shape editor to draw a square, circle, or equilateral triangle, or to angle a line or arrow in 15° steps. Release Shift to resume free sizing and rotation.
- Choose **… → Create custom shape** to create a new custom shape from scratch. Use **Line**, **Arrow**, **Pen**, **Rectangle**, **Ellipse**, or **Triangle** inside the frame, then name the shape and select **Save**. You can keep up to five shapes, each with up to 64 strokes. Names can be up to 18 characters long.
- In the **Create custom shape** editor, hold **Ctrl** to see the move cursor over a shape, then drag. Grab a rectangle, ellipse, triangle, or closed pen loop anywhere inside or on its edge. Grab a line, arrow, or open pen stroke on the ink itself. **Undo stroke** also undoes a move.
- Press **Ctrl+Z** to undo a stroke or move in the editor. Enable **Snap to grid** to align new shapes, pen endpoints, and moved shapes to grid intersections.
- In the custom-shape editor, mint rings show the available snap points on the target shape and highlight the nearest one. Ellipses offer their top, bottom, left, and right points plus four diagonal points on the curve. Rectangles and triangles offer their corners and edge midpoints. Lines, arrows, and pen strokes offer their endpoints. When Wordsmith recognizes a series of dashes as one path, only the two outer ends are snap points in the editor and in the saved shape.
- **Snap to matching sizes and show alignment guides** helps you align shapes and match their dimensions. Mint size marks show matches, and dashed guides show horizontal and vertical alignment.
- A line or arrow can start or end anywhere on a rectangle, ellipse, or triangle outline. Nearby snap points take priority. Matching mint ticks show when a line or arrow matches another line, arrow shaft, rectangle edge, or triangle edge in length. A dashed horizontal guide shows level tips. Hold **Shift** for 15° angles. Turning off the checkbox keeps the original snap points available.
- **Ctrl-drag** also snaps to nearby anchors. With alignment guides enabled, you can align rectangles, ellipses, and triangles, level line and arrow tips, or join a line end to an outline by dragging either shape. Each move preserves the shape’s size and angle.
- Saved shapes appear in the main toolbar below the divider in **Shapes**. Click to center one at the pointer using the configured size, or drag from a corner to scale it proportionally. That corner stays at the point where you pressed. The shape uses the current ink color and stroke width. Right-click its row to edit or delete it.
- Custom shapes start without shortcuts. Assign one at the bottom of **Shortcuts**.
- With **Text** selected, roll the mouse wheel before opening a text box to adjust the shared pen size and set the size of the next annotation. Click where the text should start. Enter commits, Shift+Enter adds a line, and Esc cancels.
  - Select text to change its font, color, opacity, bold (**Ctrl+B**), italic (**Ctrl+I**), underline (**Ctrl+U**) or strikethrough (**Ctrl+S**). With just a caret, these changes apply as you type. Press **Ctrl+A** to format the entire annotation. Type in the font menu to filter by name and press **Enter** to apply the first match.
  - The toolbar follows the caret or selection. When only some selected letters are bold, for example, click **B** once to make them all bold and again to turn bold off. **Ctrl+Z** and **Ctrl+Y** undo and redo formatting as well as typing.
  - Alignment, text direction, bullets and numbering apply to the current paragraph or the paragraphs you select. **Auto** follows the first letter in each paragraph. Press **Shift+Enter** to add a paragraph or another list item.
  - Copy and paste within Wordsmith to preserve formatting. When pasting from other apps, Wordsmith imports supported rich text (RTF) or uses plain text in the current style. The pen size still controls text size.
  - Use **Ω**, **x²**, **x₂**, `$…$` and **∑ Math** for [symbols, scripts, inline equations and standalone equations](#mathematical-annotations).
  - Turn on **Spell check** under **Settings → Ink** to check annotations as you edit them. It starts off. The **ABC ✓** button toggles checking for the current edit only. Windows spelling support depends on installed languages. Wordsmith follows your keyboard language and recognizes Arabic, Hebrew and English in mixed text.
  - Wordsmith checks a new word when you leave it and rechecks a marked word as you edit it. Right-click a red underline to choose a suggestion. **Ignore** skips that occurrence and **Ignore all** skips the word for the rest of the edit. **Add to dictionary** saves a word for future edits in Wordsmith. Spelling marks disappear when you finish editing and stay out of screenshots and exported drawings.
  - Select words to highlight them with **H** or the background color picker. With no selection, set a background for the entire box. Click **H** to cycle through line highlight, full background and off. The stripe behind **H** fills the square in background mode and fades when off. Both modes share a color and opacity. Turning highlighting back on reuses the last color in this session, initially yellow. Choose the top-left swatch with a diagonal slash and click **Apply** to clear the background.
  - Drag the mint handle on the right while editing to wrap text at a fixed width. Double-click the handle to restore automatic width. Resizing a finished annotation with **Select shapes** still scales the text.
  - **Styles** offers Plain, Label, Subtitle, Highlight, Code and Warning. Apply a style to a selection to change just those characters, or clear the selection to style the whole box. Save up to five custom styles. To edit one, apply it, change the formatting and choose **Update** beside its name. Use **×** to remove it.
  - Attach lines and arrows to the corners and side midpoints of a text box, even with a transparent background. Attached endpoints follow the box when its text changes.
- Choose **Number steps** in **Drawing tools**, then click to place numbered badges. The preview shows the next number in the selected ink color, and the mouse wheel changes its size. Right-click the canvas or use the **Restart** button in Drawing tools to start a new sequence. Sequences start at 1 by default. Enable **Restart Number steps at 0** under **Settings → Ink** to start at 0 when Wordsmith opens or when you restart the sequence. Press Enter to return to the canvas. Undoing a placement in the current sequence makes that number available again.
- With **Select shapes** active, double-click a text annotation or select it and choose **Edit text** from the right-click menu. Enter or a click elsewhere in Wordsmith saves the edit. Shift+Enter adds a line, and Esc cancels. The text keeps its original anchor, color, size, and rotation.
- With **Select shapes** active, right-click a closed shape and choose **Fill…** to color its interior independently of its outline. Choose the top-left swatch with a diagonal slash and click **Apply** to remove the fill. A 0% fill stays transparent until recolored. Choosing a regular ink color for a selected shape changes its outline and any existing fill together. The custom ink and fill pickers preview changes on selected drawings before you choose **Apply**.
- Choose a fading-ink duration before drawing. New marks stay visible for 2, 5, 10, or 20 seconds, then fade out over one second. Choose Off for permanent ink.
- Use Cursor to interact with the underlying app while keeping ink visible. Highlighted cursor adds a halo. The eye hides the ink and collapses the rail. Click it again to restore both.
- In the pointer menu, choose **Select shapes**. Click a drawing, drag from empty space outside the current selection box to select drawings fully inside the rectangle, or press **Ctrl+A** to select every drawing. Drag anywhere inside the dashed selection box to move the selection. Undo restores the entire group in one step. The pointer shortcut (default **Ctrl+Shift+2**) cycles through Cursor, Highlighted cursor, and Select shapes.
- Click through a shape with no fill or 0% fill opacity to select a drawing behind it. Click the outline or an empty part of the interior to select the shape itself. Any fill above 0% blocks clicks through it.
- While a drawing or shape tool is active, hold **Ctrl** to use **Select shapes** temporarily. Release **Ctrl** to resume drawing. The toolbar keeps your current tool selected.
- Hold **Alt** while dragging selected shapes, text boxes, or **Number steps** badges to align their edges or centerlines with one another. Dashed mint guides show the alignment.
- Drag a corner handle to resize in both directions or an edge handle to change the width or height. Hold **Shift** while resizing to keep the original proportions. Drag the curved arrow to rotate around the selection's center, or hold **Shift** to snap to 15° steps. Each drag is one undo step.
- **Attach shapes** is on by default under **Settings → Ink**. Nearby anchors appear as you draw or move shapes. Line and arrow endpoints can attach to shapes or join another line or arrow endpoint. Joined ends move together and follow their shape when attached to one. Select a line or arrow and drag an endpoint to change its attachment. Turning the setting off stops new snapping and keeps existing attachments.
- Right-click inside the selection box and choose **Duplicate** to place a copy nearby. To place it elsewhere, choose **Copy**, then right-click the destination with **Select shapes** active and choose **Paste**.
- Choose **Bring forward** or **Bring backward** in the selection menu to move drawings one step in the stacking order. The selected drawings keep their order relative to each other.
- Select multiple drawings, right-click inside the selection, and choose **Group**. Clicking any member selects the whole group. Choose **Ungroup** to select and move the members separately again. Both commands can be undone.
- Press **Delete** while the overlay has keyboard focus, or choose **Delete** in the selection menu, to remove all selected drawings in one undoable step.
- Hover over Eraser and choose **Whole mark** (the default) to remove each mark you touch, or **Partial erase** to remove only the ink swept by the circle. Undo restores one eraser action at a time.
- Choose a whiteboard or blackboard for a solid drawing surface on the toolbar's monitor. Select the same board again, or choose Desktop, to return to the underlying screen. The Drawing surface button remembers your last board across restarts.
- Click a quick color or open the larger color swatch for the 16-color palette and **Custom color** picker.
- Use **Alpha** in either color picker to adjust opacity from its default of 100%. The Hex field displays `#RRGGBBAA`, with `FF` for full opacity. You can also enter `#RRGGBB` for an opaque color.
- Right-click a palette swatch to toggle its pin. Hover over the pinned color count for instructions. Use **Custom color…** to put a custom swatch beside the picker. Click **Apply** when four swatches are pinned to save your Quick colors.
- Click **Take screenshot** to capture the monitor containing the toolbar by default. Hover over the camera to choose **Current monitor**, **All monitors**, or **Select an area**. The menu highlights the last-used mode, and clicking the camera or pressing **Ctrl+Shift+Print Screen** repeats it. For an area capture, drag to select a region or press **Esc** to cancel. Clear **Include background** in the camera menu to capture just the visible ink on a transparent background. Wordsmith remembers this setting for all screenshot modes. Under **Settings → Screenshots**, choose **Save screenshot**, **Both**, or **Copy to clipboard**. **Both** copies the image before opening the PNG save dialog.
- Use the menu for Settings, Shortcuts, Tips, About, or Exit. Search **Tips** by title to find instructions. Enable **Settings → Toolbar → Launch on Windows startup** to open Wordsmith when you sign in.
- Right-click the toolbar icon and choose **Export** to save the drawing across all monitors as an editable, transparent PNG. Choose **Import** to restore it. If the canvas already has ink, choose **Replace** or **Cancel**. You can undo a replacement in one step. Keep the original export because image editors can remove the drawing data. Camera screenshots and ordinary PNGs cannot be restored.
  - Wordsmith 1.1.10 opens drawings from previous versions. Drawings with mixed formatting, styled scripts or different paragraph directions need 1.1.10 or later for editing. Simpler drawings keep their earlier formats. Any image viewer can display the PNG.
- Wordsmith keeps ink in memory until you exit unless you export it. It remembers toolbar position, color, width, fade settings, and preferences.
- Right-click the toolbar icon and choose **Hide toolbar** to tuck Wordsmith into the notification area. The toolbar and ink disappear together. Single-click the Wordsmith tray icon to bring them back, or right-click it and select **Exit Wordsmith** to quit.

## Mathematical annotations

Open **Text** and click **Ω** to insert a symbol at the caret or replace a selection. Hover over a symbol to see its command. In ordinary text, type a command or operator and press **Space** to replace it. For example, `\alpha`, `\theta`, `\infty`, `\sqrt`, `\sum` and `\int` become α, θ, ∞, √, ∑ and ∫. The shortcuts `->`, `>=`, `!=` and `+-` become →, ≥, ≠ and ±. Press **Ctrl+Z** to restore the literal shortcut.

Use **x²** or **x₂** to raise or lower selected characters or the next characters you type. Press Space or click the same button to return to normal typing. The characters stay unchanged when copied as plain text. Inside an equation, these buttons insert script groups.

For **inline equations**, stay in regular text and type a sentence like `The solution is $x=\frac{-b\pm\sqrt{b^2-4ac}}{2a}$.` The toolbar previews the sentence while you edit the source. Press **Enter** to place it. Double-click with **Select shapes** to reopen the original text. Each equation stays together when the sentence wraps. Select any part of its source to apply a color or highlight to the whole equation. Use one pair of dollar signs per equation on the same line, and type `\$` for a literal dollar sign.

Click **∑ Math** to turn the whole annotation into an equation. Type the source directly without dollar signs. Use the fraction, root, sum and integral buttons to insert a template or wrap selected text. **x²** and **x₂** insert script groups. The toolbar previews the result as you type. Press **Shift+Enter** to start another line and **Enter** to place it. Double-click with **Select shapes** to reopen the source.

In inline and standalone equations, `>=`, `<=`, `!=`, `->` and `+-` render as ≥, ≤, ≠, → and ± as you type, without pressing Space. `-+`, `<-`, `=>`, `<->` and `<=>` also work. The editable source stays unchanged. Use `\text{...}` to display a literal operator.

| Example | Source |
| --- | --- |
| Powers | `x^2 + y^2 = r^2` |
| Indexed root | `\sqrt[3]{x_{i}+1}` |
| Summation | `\sum_{i=1}^{n} i` |
| Integral | `\int_0^1 x^2\,dx` |
| Quadratic formula | `x=\frac{-b\pm\sqrt{b^2-4ac}}{2a}` |

Wordsmith renders a basic LaTeX subset offline. Ordinary spaces in equations are ignored. Use `\,` or `\quad` for spacing and `\text{...}` for words. Spell checking skips equations and checks surrounding prose. Unsupported commands, incomplete expressions and equations longer than 4,096 characters remain literal if committed. Packages and user macros are outside this subset.

Editable PNGs preserve the original source of both inline and standalone equations.

## Shortcuts

Open **Shortcuts**, select a shortcut, and press the new key combination. Changes take effect immediately. Press Esc to cancel. The defaults are listed below.

Click the block icon beside a shortcut to disable it. Click it again to enable the same keys. The reset icon beside **Keyboard shortcuts** restores all default bindings and enables each shortcut.

While a drawing, shape, or eraser tool is active, press **Ctrl+Z** to undo and **Ctrl+Y** or **Ctrl+Shift+Z** to redo. These keys work when the drawing overlay or toolbar has focus. The inline text editor uses its own undo and redo history while you type.

| Shortcut                 | Action                             |
| ------------------------ | ---------------------------------- |
| Ctrl+Shift+1             | Hide or show ink                   |
| Ctrl+Shift+2             | Switch cursor mode                 |
| Ctrl+Shift+3 / 4         | Pen / Highlighter                  |
| Ctrl+Shift+5             | Whole mark eraser                  |
| Ctrl+Shift+6             | Partial erase                      |
| Ctrl+Shift+7 / 8         | Undo / Redo                        |
| Ctrl+Shift+C             | Clear screen                       |
| Ctrl+Shift+F / X         | Fading ink / Text                  |
| Ctrl+Shift+N             | Number steps                       |
| Ctrl+Shift+L / E / R / A | Line / Ellipse / Rectangle / Arrow |
| Ctrl+Shift+T             | Triangle                           |
| Ctrl+Shift+W / B         | Whiteboard / Blackboard            |
| Ctrl+Shift+Print Screen  | Take screenshot in last-used mode  |
| Alt+Shift+1 through 4    | Quick colors                       |

When ink is hidden, only the show/hide shortcut stays active. Turning off **Global shortcuts** releases that shortcut too. In **Shortcuts**, yellow warns that a global assignment can override a built-in drawing shortcut, and red indicates that the global shortcut is unavailable. Hover over either color for details.

## Verify

Run `.\build.ps1 -Test` to compile the executable and run the Windows integration checks. The capture check reads one pixel on the active display. The UI checks open real windows on a private desktop, exercise native input and rendering, and write verification images and a test preferences file under `build\`.

## Microsoft Store

In the [Microsoft Store edition](https://apps.microsoft.com/detail/9NT8B4PZNN0X), choose **Check for updates** under **About**. When an update is available, choose **Open Microsoft Store** to open the Wordsmith Pen listing.

To build the x64 MSIX on Windows, install the Windows SDK with MakeAppx and run the following from the repository root. Enter the package name, publisher, and publisher display name from **Product identity** in Partner Center when prompted.

```powershell
.\store\package.ps1 -DisplayName 'Wordsmith Pen'
```

The package appears under `build\store` and uses the executable's version by default. See the [privacy policy](PRIVACY.md) for how Wordsmith handles drawings and captures.

## License

Copyright 2026 Wordsmith contributors. Wordsmith is licensed under the [GNU General Public License, version 3 only](LICENSE) (SPDX `GPL-3.0-only`).
