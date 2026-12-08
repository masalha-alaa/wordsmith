# Publish Wordsmith in Microsoft Store

## Build the release

Open the existing **Wordsmith Pen** app in Partner Center and choose **Start update**. Under **Product management → Product identity**, find the values for **Package/Identity/Name**, **Package/Identity/Publisher**, and **Package/Properties/PublisherDisplayName**.

From the repository root, run the following in 64-bit PowerShell on Windows with the Windows 10 or 11 SDK installed. Paste the identity values when prompted.

```powershell
.\store\package.ps1 -DisplayName 'Wordsmith Pen'
```

The script builds a fresh executable and writes the uploadable x64 MSIX under `build\store`. The package defaults to the executable's version. Keep the executable version and package version in sync, and use a higher version for each release. Microsoft signs the distributed package after certification.

## Provide the matching GPLv3 source

Build from a clean, committed release checkout. Use the GitHub source ZIP for the exact commit used to build the MSIX, and verify that it is available without signing in. Add the version and link to the Store description alongside the earlier release links. The MSIX includes the full license.

Download the source code for Wordsmith Pen 1.1.1.0 (GPLv3) from the [release source ZIP](https://codeload.github.com/masalha-alaa/wordsmith/zip/5e11a6139237c9bfdefa30bb39adb8a410cbc641).

## Store listing copy

**Suggested category** Productivity

**Supported devices** Windows desktop PCs, x64, Windows 10 version 1903 or later, including Windows 11. The app uses .NET Framework 4.8.

**Short description** Draw, highlight, and move annotations over your Windows desktop with a floating toolbar.

**Description**

Mark up a presentation, guide someone through an app, or sketch an idea on a blank board. Wordsmith keeps your tools beside your work. Switch back to the pointer to use the app underneath while your annotations stay visible.

- Draw with a pen or highlighter. Roll the mouse wheel to change the stroke width.
- Add and edit text annotations. Draw arrows, rectangles, and ellipses, or build up to five reusable custom shapes.
- Select drawings to move, recolor, resize, rotate, reorder, or delete them together. Erase part of a stroke or undo and redo edits.
- Choose a whiteboard, blackboard, or transparent desktop overlay. Use fading ink for temporary callouts.
- Save the current monitor, all monitors, or a selected area as a PNG. Include the background or export just the ink on a transparent background. You can also copy captures to the clipboard.
- Customize keyboard shortcuts and hide the toolbar in the notification area.

**Desktop screenshot** Upload `store/listing/blackboard.png`. Suggested caption: “Plan a release on the blackboard with text, shapes, and arrows.”

### What's new in 1.1.1

- Capture the current monitor, all monitors, or a selected area. Export annotations as a transparent PNG by turning off **Include background**.
- Edit text in place. Recolor or reorder selected drawings, or press **Delete** to remove them.
- Adjust the shared pen size with the mouse wheel for shapes, the partial eraser, and the Text tool before opening a text box.
- Draw on a faint grid in the custom-shape editor, turn on **Snap to grid**, and press **Ctrl+Z** to undo a stroke or move.
- The selection menu now follows the display scaling of the monitor you click.

## Certification notes

Wordsmith uses `runFullTrust` to run its WPF desktop executable as the signed-in user. Its drawing surface is a transparent, topmost window over other applications. It registers user-configurable Windows hotkeys, provides a notification-area icon, and captures desktop pixels when the user chooses the camera.

To test, start Wordsmith from Start, choose Pen, draw over another window, and change stroke width with the mouse wheel. Switch to Cursor to interact with the underlying window. Hover over the camera, turn off **Include background**, and choose **Select an area**. Drag around a drawing and save the transparent PNG. Right-click the nib and choose **Hide toolbar**, then click the tray icon to restore it. Choose **… → Exit** to quit. No sign-in is required.

## Finish in Partner Center

1. Upload the MSIX under **Packages**. Supply the capability explanation above if asked.
2. Review pricing, availability, and any product declarations for the update. Use a public privacy policy URL that serves the current text in [PRIVACY.md](../PRIVACY.md).
3. Update the English listing, including **What's new** and the source link. Paste the test instructions into **Notes for certification**.
4. Preview the listing. Test installation and launch from Start on an x64 Windows PC, including persistence of preferences and custom shapes across an update. A private Store flight is one way to test the Store-signed build. Submit the release for certification when ready.
