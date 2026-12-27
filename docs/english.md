# Light Video Editor

A local clip trimmer for short game recordings on Windows 10 and 11 x64 with .NET Framework 4.8.

Extract the entire portable ZIP and run `LightVideoEditor.exe`, or run the per-user installer. Choose **English** in the top bar.

1. Drop a recording into the window. MP4, MOV, MKV, AVI and WebM are covered by the test suite. Codec support depends on the bundled media libraries.
2. Drag across the thumbnails to select a range. Move either handle to trim or drag the middle to slide the range. Type seconds or minutes and seconds in the time fields.
3. To combine recordings, select **+ Clip**, add the second file and trim each tab. Tabs are exported from left to right. The first file sets the initial resolution.
4. Select **Export**. Choose **Original** to copy compatible streams, **Exact cut** for precise edits and joins, or **Limit file size** to target a verified byte ceiling. The default ceiling is 20 MB. **Open folder** selects the finished file in Explorer.

Stream copy depends on keyframes and may include extra frames. Use an encoded mode when exact boundaries matter. Only the first audio track is included. Volume changes only affect playback. Clips and pins are kept for the current editing session.

## Controls

| Shortcut | Action |
| --- | --- |
| Left / Right | Step one frame |
| Enter | Pin the current frame |
| Left / right click a pin | Jump to it / remove it |
| I / O | Set the first / last included frame |
| Space / Shift + Space | Play the source / selection |
| Ctrl + drag | Replace an existing selection |
| Shift while dragging | Temporarily disable snapping |
| Mouse wheel / double-click ruler | Zoom / fit |
| Ctrl + Z | Undo |
| Ctrl + O / Ctrl + E | Open / export |
| F11 / Esc | Expand / restore preview |

For a local build run `.\build.ps1 -Test` in Windows PowerShell. Use `.\build.ps1 -Package` to produce the portable ZIP and installer. The build downloads checksummed dependencies on first use.
