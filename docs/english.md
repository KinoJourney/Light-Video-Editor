# Light Video Editor

A local clip trimmer for short game recordings on Windows 10 and 11 x64 with .NET Framework 4.8.

Choose **English** in the top bar. Before upgrading from 0.2.0, export any unfinished edits and close the editor. Pins and clip selections live only in the current session.

- For an installed copy, run the new 0.3.0 `LightVideoEditor-Setup.exe`. It updates the existing installation.
- For a portable copy, extract the entire new `LightVideoEditor-Portable.zip` into a fresh folder and run `LightVideoEditor.exe` from there.

The shared timeline and clip replacement are part of the application. Updating only the plugins will leave the old interface in place.

1. Drop a recording into the window. MP4, MOV, MKV, AVI and WebM are covered by the test suite. Codec support depends on the bundled media libraries.
2. Drag across the thumbnails to select a range. Move either handle to trim or drag the middle to slide the range. Type seconds or minutes and seconds in the time fields.
3. Select **Add** or drop more recordings into the window. To reuse a source, choose **+ Clip → From this video**. Trim each tab. Tabs are exported from left to right. The first file sets the initial resolution.
4. Select **Export**. Choose **Original** to copy compatible streams, **Exact cut** for precise edits and joins, or **Limit file size** to target a verified byte ceiling. The default ceiling is 20 MB. **Open folder** selects the finished file in Explorer.

Stream copy depends on keyframes and may include extra frames. Use an encoded mode when exact boundaries matter. Only the first audio track is included. Volume changes only affect playback. Clips and pins are kept for the current editing session.

## Shared timeline and transition preview

With two or more clips, the **Edit** track below the player always shows the entire edit in export order, including speed changes and transition overlaps. A click before the midpoint of a transition picks the outgoing source. At the midpoint and beyond, it picks the incoming source. Use the mouse wheel to zoom the lower source timeline.

- Click a thumbnail on the upper **Edit** track to select a clip and frame. Choose **Play edit** or press **Ctrl + Space** to preview from that point. Double-click to start immediately.
- Switching tabs, choosing another frame on the lower timeline or changing edit settings such as speed or transitions clears the start point. Without a start point, playback begins at the start of the edit.
- In the preview window, **Home** jumps to the beginning and **Page Up / Page Down** navigate between cuts. **Esc** closes the preview window.
- Drag a clip title to reorder the edit. Drag either blue handle to trim the selected clip. Use the lower timeline and arrow keys for frame-level changes.
- Click the marker above a clip boundary or **Preview cut** to loop a short section around the cut. In the numbered transition menu, click **▶** next to a preset to try it. Choose **Apply** to keep it or **Esc** to close without changes. Clicking the preset name applies it immediately.

## Replace a single clip

Select the tab and choose **Replace clip…** or **Ctrl + R**. Use the mouse wheel to scroll a long row of tabs. With one clip, open the arrow next to **Add** to find this command. Only the selected slot changes, even when other tabs use the same source. **Ctrl + Z** restores the previous clip.

Speed, effect and transition settings stay with the slot. An entire recording is replaced by the entire new recording. Existing trim times are carried over and clamped to the new duration. If the selection starts past the end, the editor selects the full file and displays a notice. Pins stay with their original source.

**Ctrl + O** appends files to the edit. Press **Esc** while files are loading to cancel. **Ctrl + N** opens an independent window.

## Black clips and plugins

Choose **+ Clip → Black screen** to insert a silent three-second clip after the selected tab. Set **Duration** in seconds, up to 600, and use the tab arrows to move it. **Black screen** on the start screen creates a standalone video with no audio stream. It defaults to 1920 × 1080 at 30 FPS.

Use **Plugins** to show or hide tools. Existing edits remain applied until reset. Slow Motion and Fast Motion give each clip its own speed from 0.25× to 4×. Effects offers eight looks with one active effect per clip. For a transition, choose the numbered cut above the timeline and select a duration. The three basic transitions support nine more presets from the optional More Transitions pack. The base plugin must be enabled.

Transitions overlap adjacent clips by at most half the shorter clip. The time fields refer to the source selection. **Total** reflects speed and overlap. The editor renders a temporary preview of the edit or a single cut at up to 960 × 540. Closing the window cancels the render or removes the copy. Effects, speed changes, black clips and transitions require re-encoding.

All five plugins ship with the ZIP and installer. To update the plugins separately, close the app and extract `LightVideoEditor-Plugins.zip` into the app directory. Only use trusted DLLs.

## Controls

| Shortcut | Action |
| --- | --- |
| Left / Right | Step one frame |
| Enter | Pin the current frame |
| Left / right click a pin | Jump to it / remove it |
| I / O | Set the first / last included frame |
| Space / Shift + Space | Play the source / selection |
| Ctrl + Space | Preview the edit |
| Ctrl + Shift + Space | Loop the selected cut |
| Home, Page Up and Page Down in the preview | Go to start, previous cut or next cut |
| Ctrl + drag | Replace an existing selection |
| Shift while dragging | Temporarily disable snapping |
| Mouse wheel / double-click source ruler | Zoom / fit |
| Ctrl + Z | Undo |
| Ctrl + O | Append videos |
| Ctrl + R | Replace the selected clip |
| Ctrl + N | Open a new window |
| Ctrl + E | Export |
| F11 / Esc in the editor | Enter / exit full screen in the main player |
| Esc in the preview window | Close the preview window |

For a local build run `.\build.ps1 -Test` in Windows PowerShell. Use `.\build.ps1 -Package` to produce the portable ZIP and installer. The build downloads checksummed dependencies on first use.
