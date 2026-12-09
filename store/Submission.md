# Publish Wordsmith in Microsoft Store

## Build the release

Open the existing **Wordsmith Pen** app in Partner Center and choose **Start update**. Under **Product management → Product identity**, find the values for **Package/Identity/Name**, **Package/Identity/Publisher**, and **Package/Properties/PublisherDisplayName**.

From the repository root, run the following in 64-bit PowerShell on Windows with the Windows 10 or 11 SDK installed. Paste the identity values when prompted.

```powershell
.\store\package.ps1 -DisplayName 'Wordsmith Pen'
```

The script builds a fresh executable and writes `<IdentityName>_1.1.2.0_x64.msix` under `build\store`. The package defaults to the executable's version. Keep the executable version and package version in sync, and use a higher version for each release. Microsoft signs the distributed package after certification.

## Provide the matching GPLv3 source

Build from a clean, committed release checkout. From the same checkout, run this command to get the GitHub source ZIP URL for the MSIX you built.

```powershell
$releaseCommit = git rev-parse HEAD
"https://codeload.github.com/masalha-alaa/wordsmith/zip/$releaseCommit"
```

Once the release commit is on GitHub, open the URL while signed out to verify the download. Add it to the Store description with the wording “Download the source code for Wordsmith Pen 1.1.2.0 (GPLv3)” alongside the earlier release links. The MSIX includes the full license.

The [1.1.1.0 source ZIP](https://codeload.github.com/masalha-alaa/wordsmith/zip/5e11a6139237c9bfdefa30bb39adb8a410cbc641) is for the previous package.

## Store listing copy

**Suggested category** Productivity

**Supported devices** Windows desktop PCs, x64, Windows 10 version 1903 or later, including Windows 11. The app uses .NET Framework 4.8.

**Short description** Draw, highlight, and move annotations over your Windows desktop with a floating toolbar.

**Description**

Mark up a presentation, guide someone through an app, or sketch an idea on a blank board. Wordsmith keeps your tools beside your work. Switch back to the pointer to use the app underneath while your annotations stay visible.

- Draw with a pen or highlighter. Roll the mouse wheel to change the stroke width.
- Add and edit text, or place numbered badges to walk through a process. Draw lines, arrows, rectangles, ellipses, and triangles, or build up to five reusable custom shapes.
- Group drawings and move, recolor, resize, rotate, reorder, or delete them together. Snap lines and arrows to shapes or join their ends. Erase part of a stroke or undo and redo edits.
- Choose a whiteboard, blackboard, or transparent desktop overlay. Use fading ink for temporary callouts.
- Save the current monitor, all monitors, or a selected area as a PNG. Include the background or export just the ink on a transparent background. You can also copy captures to the clipboard.
- Customize keyboard shortcuts and Quick colors. Hide the toolbar in the notification area or choose to launch Wordsmith when you sign in to Windows.

**Desktop screenshot** Upload `store/listing/blackboard.png`. Suggested caption: “Plan a release on the blackboard with text, shapes, and arrows.”

### What's new in 1.1.2

- Use **Number steps** to add numbered badges. Right-click the canvas to restart the sequence.
- Draw triangles on the desktop or in the custom-shape editor. Hold **Shift** to draw an equilateral triangle.
- Group drawings or hold **Ctrl** while drawing to select ink temporarily. Enable **Snap and attach lines and arrows** to keep connections in place as you move drawings.
- Undo with **Ctrl+Z** and redo with **Ctrl+Y** or **Ctrl+Shift+Z** while drawing. Search for actions in **Shortcuts**. The default shortcut for Text is now **Ctrl+Shift+X**.
- Save four Quick colors, explore the new **Tips** tab, and choose whether Wordsmith opens when you sign in to Windows.

## Certification notes

Wordsmith uses `runFullTrust` to run its WPF desktop executable as the signed-in user. Its drawing surface is a transparent, topmost window over other applications. It registers user-configurable Windows hotkeys, provides a notification-area icon, and captures desktop pixels when the user chooses the camera. The package declares a Windows startup task that is disabled by default. The user can turn it on or off under **Settings → Toolbar → Launch on Windows startup**.

To test, start Wordsmith from Start, choose Pen, draw over another window, and change stroke width with the mouse wheel. Choose **Number steps** from Drawing tools and click twice to place badges. Right-click the canvas and place another badge to verify that the sequence restarted. Switch to Cursor to interact with the underlying window. Hover over the camera, turn off **Include background**, and choose **Select an area**. Drag around a drawing and save the transparent PNG. Right-click the nib and choose **Hide toolbar**, then click the tray icon to restore it. Choose **… → Exit** to quit. No app sign-in is required.

## Finish in Partner Center

1. Upload the MSIX under **Packages**. Supply the capability explanation above if asked.
2. Review pricing, availability, and any product declarations for the update. Use a public privacy policy URL that serves the current text in [PRIVACY.md](../PRIVACY.md).
3. Update the English listing, including **What's new** and the source link. Paste the test instructions into **Notes for certification**.
4. Preview the listing. Test installation and launch from Start on an x64 Windows PC, including persistence of preferences and custom shapes across an update. A private Store flight is one way to test the Store-signed build. Submit the release for certification when ready.
