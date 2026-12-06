# Publish Wordsmith in Microsoft Store

## Build the release

In your existing Partner Center account, create a new Windows **MSIX** app and reserve the listing name. Open **Product management → Product identity** for that new app. Copy the values for **Package/Identity/Name**, **Package/Identity/Publisher**, and **Package/Properties/PublisherDisplayName**. Each app has its own package name, even when the publisher is the same.

From the repository root, run the following in 64-bit PowerShell on Windows with the Windows 10 or 11 SDK installed. Paste the identity values when prompted.

```powershell
.\store\package.ps1
```

The script builds a fresh executable and writes the uploadable x64 MSIX under `build\store`. The first release defaults to the executable's version. For later submissions, use a higher version, for example `.\store\package.ps1 -Version 1.0.1.0`. If you reserved a different display name, pass it with `-DisplayName` and use it consistently in the listing. Microsoft signs the distributed package after certification.

## Provide the matching GPLv3 source

Build from a clean, committed release checkout. From that same checkout, create the source download (adjust the filename for each version):

```powershell
git archive --format=zip --prefix=wordsmith/ -o build/store/Wordsmith-1.0.0.0-source.zip HEAD
```

Host that archive at a stable URL accessible without signing in. A public download on your own website works even if the development repository is private. A public GitHub release with the corresponding source also works. Add the URL and version to the Store description next to the download information, identify the license as GNU GPL version 3, and keep the matching source available for each distributed version. The MSIX includes the full license.

## Store listing copy

**Suggested category** Productivity

**Supported devices** Windows desktop PCs, x64, Windows 10 version 1903 or later, including Windows 11. The app uses .NET Framework 4.8.

**Short description** Draw, highlight, and move annotations over your Windows desktop with a floating toolbar.

**Description**

Mark up a presentation, guide someone through an app, or sketch an idea on a blank board. Wordsmith keeps your tools beside your work. Switch back to the pointer to use the app underneath while your annotations stay visible.

- Draw with a pen or highlighter. Roll the mouse wheel to change the stroke width.
- Add text, arrows, rectangles, and ellipses. Build up to five reusable custom shapes.
- Select and move drawings together, erase part of a stroke, or undo and redo edits.
- Choose a whiteboard, blackboard, or transparent desktop overlay. Use fading ink for temporary callouts.
- Save annotated screenshots as PNG files or copy them to the clipboard. Customize keyboard shortcuts and hide the toolbar in the notification area.

**Desktop screenshot** Upload `store/listing/blackboard.png`. Suggested caption: “Plan a release on the blackboard with text, shapes, and arrows.”

## Certification notes

Wordsmith uses `runFullTrust` to run its WPF desktop executable as the signed-in user. Its drawing surface is a transparent, topmost window over other applications. It registers user-configurable Windows hotkeys, provides a notification-area icon, and captures desktop pixels when the user chooses the camera.

To test, start Wordsmith from Start, choose Pen, draw over another window, and change stroke width with the mouse wheel. Switch to Cursor to interact with the underlying window. Use the camera to save a PNG. Right-click the nib and choose **Hide toolbar**, then click the tray icon to restore it. Choose **… → Exit** to quit. No sign-in is required.

## Finish in Partner Center

1. Upload the MSIX under **Packages**. Supply the capability explanation above if asked.
2. Choose price, markets, and release timing. Complete the age-rating and product declarations. Add your support contact and a publicly accessible privacy policy URL. Use the text in `PRIVACY.md` on a public page you control.
3. Add the English listing copy and screenshot. Paste the test instructions into **Notes for certification**.
4. Preview the listing. Test installation and launch from Start on an x64 Windows PC, including persistence of preferences and custom shapes across an update. A private Store flight is one way to test the Store-signed build. Submit the release for certification when ready.
