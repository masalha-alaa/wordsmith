# Wordsmith Pen regression checks

## Layout and scrolling

- Reserve scrollbar space so content stays put when filtering hides the scrollbar or clearing the filter brings it back.
- Keep the caret in step with each typed letter while filtering results. In font search it lagged during fast typing, stayed behind after Backspace or Ctrl+Backspace, and sometimes left the old highlight visible after Ctrl+A and typing.
- Check each keystroke as an automatically sized field reaches its initial width. A word briefly wrapped and jumped back up when the text box grew. Keep the text origin and line height stable as the field expands.
- Size shared columns for the widest value and editing prompt. Filtering out the longest shortcut or starting a recording must leave neighboring icons in place.
- Update toggles in place. Rebuilding Settings after a click used to scroll the page back to the top.
- Keep the edited row under the pointer. A longer instruction that wraps during shortcut recording can push the whole list down.
- Keep search and list actions visible while results scroll. The wheel over a pinned header should still scroll the list.
- Reserve room for changing status text. A count update used to move Apply, and a missing-delimiter hint shifted the equation preview when it appeared or cleared.
- Check that an animation starts before waiting for the UI to become idle. Under load the toolbar could finish folding before the check ran. Verify the final layout separately.
- Check fields at the widest valid value and at different display scales. Both color pickers must show all of `#RRGGBBAA`, including the opaque `FF`.
- Prefer the dark preview when text is legible against it. A brightness cutoff once gave readable magenta equations a white panel. Check contrast with the applied color and opacity.
- Align repeated icons to device pixels so identical glyphs stay equally sharp across rows at fractional scaling.
- Reserve space for list markers on each paragraph’s leading side. A right-to-left item once overlapped its bullet when the surrounding items read left to right.
- Backspace at the start of an item used to shrink the indent but leave the marker active. Remove the marker and indent together, preserve the text, and keep the following paragraph’s formatting when deleting a whole item.
- All context menus must use Wordsmith’s shared context menu styling, including backgrounds, borders, spacing, typography and hover states.

## Window placement and displays

- Restore position and size before showing a window. Tips briefly showed at the default bounds before moving beside the toolbar. Verify the first visible bounds on each monitor, including the saved toolbar position and the editor's full work area after a DPI change.
- Anchor menus and dialogs to the visible toolbar edge. Transparent window padding once left a large gap beside Settings on first launch.
- Open toolbar popups toward the current monitor's center when possible. Check both orientations near screen edges and keep the full panel inside the work area.
- Use the clicked monitor's DPI for canvas menus. Keep pointer input, ink and captures aligned in physical pixels across mixed-DPI displays.
- In UI checks, wait for the native Open or Save dialog and its filename field to become visible and enabled. Submitting a path during startup could make Windows use Pictures as the parent folder for an absolute path.

## Hover, menus and focus

- Check how quickly long menus open with many entries. Fonts and Ω used to pause on every open. The first rows should appear promptly and scrolling should still reach the last entry.
- When moving quickly between tools, cancel pending opens and keep the popup stationary. Old content must never flash at the next tool.
- Leave no gap between a button and its flyout. Allow time for the pointer to reach the panel before dismissing it.
- Dismiss hints on exit and restart the full hover delay on each visit. Moving directly from a visible hint to another control or menu entry used to show the next hint immediately. Suppress competing hints when hover already opens a flyout.
- Keep instructions inside flyouts available when toolbar tooltips are disabled. Turning off icon hints once hid the palette's pinning instructions too.
- Check context menu highlighting while Ctrl stays down. The highlight must follow the pointer in both canvas and toolbar menus.
- Wait for suggestions before opening a context menu. Replacing a loading row after opening used to move commands under the pointer. If lookup is slow, show the available actions without rearranging them later.
- Keep the source row highlighted while its context menu is open. Close child menus with their parent so stale menu state cannot block the next hover.
- Show controls for the active tool. Hovering over a group must not expose settings for a previously used tool.
- Choosing a configurable tool inside a flyout keeps it open without the canvas stealing focus. Mark dropdown buttons with an arrow. Clicking the same button again must close its menu without immediately reopening it.
- Deleting a saved item from a menu should refresh the list in place so the next action does not require reopening the menu.
- Applying or canceling a color picker should leave the palette closed. Preserve pending pin edits until the user reopens it.
- Keep keyboard focus visible with the themed highlight. Check boxes and option buttons should not also draw a second focus outline.

## Input and state

- Keep rendering shortcuts separate from edits. Math operators used to appear as separate characters in previews. Preserve the exact source through save and reopen, including spaces that trigger symbol replacement in surrounding prose.
- Apply text decorations once. A paragraph underline crossed an embedded fraction that already drew its own underline below the denominator.
- Test keyboard shortcuts through key events as well as direct text input. Space used to bypass symbol replacement because the editor handled the key before sending a character.
- Enforce digit and length limits on paste as well as typing. Allow replacement of selected digits and prevent spaces or drops from bypassing validation.
- A slider track press should jump to the nearest step and start dragging in one gesture. End the drag on release or lost capture.
- Changing text formatting must preserve validation marks. Underlining a word used to hide its spelling error until focus returned. When applying a correction, preserve formatting on unchanged letters.
- Test editing among repeated characters. Inserting a letter next to identical letters used to move formatting at the wrong end of the sequence. Keep the change at the caret or selection.
- Wait until the caret leaves a new word before flagging it. Recheck a marked word as it is corrected, keeping unrelated errors visible. Repeated occurrences in the same language should reuse suggestions.
- Keep validation local to the edited text. Typing used to rescan the entire draft. Shift later marks with their words and discard pending results for deleted occurrences.
- Let the focused editor handle the wheel. Scrolling inside a text box must leave the drawing width unchanged.
- Update cursors and drag previews on modifier press and release, even when the pointer stays still.
- Check Alt-drag alignment in both directions. Text boxes used to miss rectangle guides as both moving objects and targets. Include the full selection bounds even when the background is clear.
- Keep the pressed corner fixed during proportional scaling. Changing the dominant drag axis must not shift the shape away from the starting point.
- Distinguish a click from a drag inside a selection. A click can pick underlying ink, while dragging anywhere inside the box moves the selection.
- Keep toolbar swatches on the applied color while the canvas previews a pending choice. The text toolbar used to show unconfirmed colors before Apply.
- Open color pickers on the applied color and opacity. An empty background once previewed as opaque black and an unfilled shape showed its outline color. Select the clear swatch for absent fills.
- Keep mode controls in sync with the color picker. Switching from a line highlight to a full background used to require picking the color again. Preserve color and opacity across modes and show off when the user clears the fill.
- Keep clearing a fill distinct from setting its opacity to zero. Recoloring the outline must not bring back a removed fill.
- Click through unfilled or fully transparent interiors to reach ink behind them. Outlines and any visible fill intercept clicks. If nothing is behind the click, select the frontmost empty shape.
- Honor saved restart preferences on launch. Changing the Number steps starting value should affect the next sequence without interrupting the current one.
- Opening a native Save dialog must not delay or freeze the copy confirmation. Hide the previous notice before the next capture.
