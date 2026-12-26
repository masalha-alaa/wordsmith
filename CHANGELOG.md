# Wordsmith Pen changelog

## 1.0.0 – Initial release

- Draw over the Windows desktop with a floating toolbar, or switch to a whiteboard or blackboard. Use **Cursor** to interact with the app underneath while keeping your annotations visible.
- Draw with **Pen** or **Highlighter**, add text, or place lines, arrows, rectangles, and ellipses. Hold **Shift** for uniform scaling, or 15° angles.
- Create, edit, and reuse up to five custom shapes. Select and move drawings together, erase whole marks or parts of strokes, and undo or redo edits.
- Choose quick colors or a custom ink color, adjust the stroke width, and use fading ink for temporary marks.
- Save annotated screenshots as PNG files or copy them to the clipboard. Customize keyboard shortcuts and hide the toolbar in the Windows notification area.

## 1.1.0

- Resize and rotate selected drawings with on-canvas handles. Hold **Shift** to preserve proportions while resizing or rotate in 15° steps.
- Duplicate selected drawings nearby, or copy and paste them at a different spot.
- Hold **Ctrl** and drag to move shapes in the custom-shape editor. Use snapping and guides to match dimensions and lengths, align shapes and tips, or connect lines and arrows to outlines. Ellipses now have diagonal snap points.
- Drag a saved custom shape from a corner to scale it proportionally while keeping that corner anchored at the starting point.
- Fading ink now fades smoothly over one second after its timer ends.

## 1.1.1

- Capture the current monitor, all monitors, or a selected area. Turn off **Include background** to export just the ink as a transparent PNG. The screenshot button and shortcut repeat the last capture mode.
- Edit existing text in place. Recolor selected drawings, move them forward or backward in the stacking order, or remove them with **Delete**.
- Adjust the shared pen size with the mouse wheel while using shapes or **Partial erase**, or before opening a text box.
- Use the grid in the custom-shape editor to line up drawings. Enable **Snap to grid** and press **Ctrl+Z** to undo a stroke or move.
- Improved hit detection in **Select shapes** and fixed the selection menu’s scaling on mixed-DPI displays.

## 1.1.2

- Use **Number steps** to place numbered badges. Restart the sequence using the mouse right-click or using the drawing tools menu, and choose whether it starts at 0 or 1.
- Draw triangles on the desktop or in the custom-shape editor. The editor now shows all snap points on the target shape and highlights the nearest one.
- Group and ungroup drawings using the right-click context menu.
- Hold **Ctrl** while drawing to temporarily switch to **Select shapes**.
- Enable **Snap and attach lines and arrows** to join endpoints or attach them to shapes so they stay connected when moved.
- Undo with **Ctrl+Z** and redo with **Ctrl+Y** or **Ctrl+Shift+Z** while drawing.
- Search for actions in **Shortcuts** and see warnings about conflicting bindings.
- Save four **Quick colors** from the ink palette.
- The **Highlighter** cursor now shows the current stroke width.
- Open **Tips** for drawing guidance.
- Enable **Launch on Windows startup** in **Settings** to open Wordsmith when you sign in.
- Fixed Settings jumping back to the top when toggling an option and restricted **Click shape size** to numeric input.

## 1.1.5

- Lines and arrows now snap and attach to shapes by default. You can change this under **Settings → Ink**.
- Fixed menu items losing their hover highlight while holding **Ctrl**.
- Check for updates in the **About** tab.

## 1.1.6

- Fill built-in and custom shapes. Use **Fill…** on a selected shape to set its interior color independently of its outline.
- Adjust opacity for ink and fills. The custom ink and fill pickers preview changes on selected drawings before you apply them.
- Press **Ctrl+A** with **Select shapes** active to select every drawing. Hold **Alt** while dragging a selection to snap its edges and centerlines to nearby shapes, with on-canvas alignment guides.
- The Drawing surface button remembers your last whiteboard or blackboard across restarts. The board covers the toolbar's monitor, including in screenshots with the background enabled.
- The **Shapes** flyout shows tool icons, and custom shape actions open at the pointer. The custom shape editor opens full-size on the toolbar's monitor even when displays use different scaling.
- The **Shortcuts** header stays visible while you scroll. **Tips** explains the new selection and alignment shortcuts.
- The Microsoft Store edition checks for updates in **About** and offers to open the Store when one is available.

## 1.1.7

- Right-click the toolbar icon and choose **Export** to save an editable PNG without the desktop background. Choose **Import** to continue editing an exported PNG.
- Switch between **Horizontal toolbar** and **Vertical toolbar** from the toolbar icon menu. Wordsmith remembers your layout. Menus and dialogs open toward the center of the current monitor when space allows.
- Under **Settings → Screenshots**, choose **Save screenshot**, **Copy to clipboard**, or **Both**. A brief **Drawing copied** message confirms a successful copy.
- **Number steps** badges now support snap-alignment like regular shapes. Hold **Alt** while dragging **Number steps** badges to align them with shapes or other badges.
- Custom lines and arrows now snap at their ends. For recognized dashed paths, only the two outer ends act as snap points. The connection setting is now called **Attach shapes** under **Settings → Ink**.
- Search **Tips** by title.
- UI improvements, performance enhancement, and bug fixes.

## 1.1.8

- Fixed a startup issue that caused **Settings** to open too far from the vertical toolbar.

## 1.1.9

- Format text with fonts, bold, italic, underline, strikethrough, alignment, text direction, and lists. Highlight individual lines or fill the whole text box. Save up to five custom styles.
- Drag the mint handle to wrap text or double-click it to restore automatic width. Hold **Alt** while dragging to align text boxes with other drawings. Attached lines and arrows follow the text as it reflows.
- Turn on **Spell check** under **Settings → Ink** or for a single edit. Right-click an underlined word for suggestions from Windows, ignore it, or add it to your dictionary.
- Insert symbols, superscripts, and subscripts. Type a shortcut such as `\alpha` and press **Space** to get α. Search the full list under **Tips → Automatic replacement → See all**.
- Preview LaTeX equations as you type. Put inline equations between dollar signs or choose **∑ Math** for a standalone equation. Editable PNGs preserve the original equation source and text formatting.
- Adjust **Smoothness** under **Drawing tools** with **Pen** selected. Set it to 0% to keep strokes exactly as drawn.
- Click through unfilled or fully transparent shapes to select drawings behind them. Choose **No fill** to remove a fill without changing the outline.
- Font and symbol menus open faster. Fixed caret placement during font searches and a jump when opening **Tips** on different displays.

## 1.1.10

- Format selected words or characters with their own font, emphasis, color, opacity, or highlight. With just the caret, font, emphasis, and text color apply as you type. The toolbar follows the selection, and undo and redo include formatting changes.
- Set alignment, text direction, bullets, and numbering for individual paragraphs in the same text box. **Auto** direction follows the first letter in each paragraph.
- Apply superscript and subscript without changing the underlying characters. Select any part of an inline equation’s source to color or highlight the whole equation.
- Keep formatting when copying and pasting within Wordsmith. Paste supported rich text from other apps, with plain text as a fallback.
- Editable PNGs preserve mixed formatting. Wordsmith 1.1.10 opens drawings saved by earlier versions. Drawings with mixed formatting, styled scripts, or differing paragraph directions require 1.1.10 or later for editing.
- Fixed a brief wrap as a text box first grows. **Backspace** removes the marker and indent at the start of a list item, **Delete** clears an empty marker, and deleting a whole item keeps the next paragraph’s formatting. Spelling corrections preserve the formatting on unchanged letters.
