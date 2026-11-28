# InkLayer

A **lightweight, always-on-top screen annotation tool for Windows**. Press one hotkey and a transparent ink layer floats above every window; draw on top of anything, press the hotkey again and your mouse goes back to normal while the strokes stay on screen.

Built as a single **~53 KB** `.exe` with no installer, no background services, and no registry writes.

![platform](https://img.shields.io/badge/platform-Windows%2010%2F11-blue)
![runtime](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)
![size](https://img.shields.io/badge/binary-53%20KB-brightgreen)
![license](https://img.shields.io/badge/license-MIT-green)

---

## Why

Most screen-pen tools either install a huge runtime, hijack the whole desktop, or freeze the screen into a screenshot. InkLayer is a **separate ink layer**: strokes live on their own canvas anchored to screen coordinates, so they stay exactly where you drew them while the content underneath keeps playing, scrolling or switching. Toggle it off and the layer becomes click-through — the ink is still visible, but every click goes to the app below.

## Features

- **Floating ink layer** above all windows; ink does not stick to any application window.
- **One-key mode switch** between *draw* (captures the mouse) and *pass-through* (clicks go through, ink stays).
- **Freehand drawing** with left-button drag.
- **Undo** with a right-click (repeatable).
- **Rectangular eraser**: hold the right button for 0.3 s, then sweep; the wheel resizes the eraser while erasing.
- **7 pen widths**: 1 / 2 / 3 / 5 / 7 / 9 / 12 px via the mouse wheel (a width ring appears next to the crosshair and disappears as soon as you move).
- **8 colors**: black, white, red, orange, yellow, green, blue, purple — cycle with the middle click, `Ctrl+Shift+C`, or the ▾ palette in the on-screen badge.
- **Draggable status badge** that shows the current color and width; the position is remembered.
- **One-key screenshot** that composites the desktop *and* your ink (without the badge/cursor) into a PNG on the Desktop and puts it on the clipboard.
- **Customizable global hotkeys** — press *Modify*, hit any combination (global hotkeys are suspended while recording, so you can even re-record the currently bound one), save when you are happy.
- **Non-modal settings window** that can be minimized to the taskbar; you can even draw over it.
- **Multi-monitor and DPI aware**, no taskbar button, no focus stealing, click-through while idle.
- **Portable**: single exe, config in `%APPDATA%\InkLayer\config.ini`, nothing else touched.

## Performance

| State | CPU | Memory |
|---|---|---|
| Idle (pass-through) | 0% | ~42 MB (incl. ~7 MB canvas bitmap) |
| Drawing | ~2 ms per frame | — |
| Erase step | ~1 ms | — |
| Full redraw (undo / clear, 200 strokes) | ~26 ms | — |

No polling, no permanent timers; the mouse hook exists only while in draw mode.

## Hotkeys (defaults)

| Action | Default |
|---|---|
| Toggle draw / pass-through | `F8` |
| Clear all ink | `Ctrl + Shift + X` |
| Cycle color | `Ctrl + Shift + C` |
| Undo last stroke | `Ctrl + Shift + Z` |
| Screenshot (background + ink) | `Ctrl + Shift + A` |
| Open settings | `Ctrl + Shift + O` |

All of them can be changed in *Settings*. Settings are saved to `%APPDATA%\InkLayer\config.ini`.

## Mouse controls (draw mode)

| Input | Action |
|---|---|
| Left drag | Draw |
| Right click | Undo last stroke |
| Right hold (>0.3 s) | Rectangular eraser (wheel resizes it) |
| Wheel | Pen width, in 7 steps |
| Middle click | Cycle color |

## Download & run

1. Download [`bin/InkLayer.exe`](bin/InkLayer.exe).
2. Double-click it. A small "已启动" card appears for 1.2 s, then the app lives in the notification area.
3. Press `F8` and start drawing.

No installation, no administrator rights (unless you want to annotate elevated windows).

## 中文快速上手

1. 下载 [`bin/InkLayer.exe`](bin/InkLayer.exe)，双击运行，托盘常驻。
2. 按 `F8` 进入绘制模式，按住左键在任意软件上画；再按 `F8` 退出，鼠标恢复操作而笔迹留在屏幕上。
3. 右键单击撤销一笔；按住右键 0.3 秒变矩形橡皮，滚轮调大小。
4. 滚轮调画笔粗细（1/2/3/5/7/9/12 px 七档），中键或右上角 ▾ 换色。
5. `Ctrl+Shift+A` 一键截图，背景和笔迹合成一张 PNG 存到桌面。
6. `Ctrl+Shift+O` 打开设置，所有快捷键都能改。

更详细的说明见仓库中的 [`docs/使用说明.txt`](docs/%E4%BD%BF%E7%94%A8%E8%AF%B4%E6%98%8E.txt)。

## Build from source

Only the C# compiler that ships with Windows is needed (C# 5, .NET Framework 4.8):

```bat
csc /target:winexe /optimize+ /codepage:65001 /out:InkLayer.exe ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\*.cs
```

The code is split into:

| File | Responsibility |
|---|---|
| `src/Program.cs` | entry point, single-instance guard, self-test/demo modes |
| `src/TrayContext.cs` | tray icon, menu, wiring |
| `src/OverlayForm.cs` | layered window, input, strokes, eraser, badge, palette |
| `src/Renderer.cs` | stroke model, cached bounds, clipping-based erase split |
| `src/LayeredSurface.cs` | 32-bit DIB + `UpdateLayeredWindow` |
| `src/SettingsForm.cs` | hotkey recording and pen defaults |
| `src/SplashForm.cs` | "started" card |
| `src/Config.cs` | INI settings |
| `src/Native.cs` | P/Invoke surface |

## Limitations

- Exclusive-fullscreen games and DRM-protected video (e.g. Netflix) cannot be annotated — Windows composition limitation.
- Windows running elevated (UAC prompts) are above the layer unless InkLayer is also elevated.
- Mouse buttons cannot be bound as global hotkeys (Windows limitation); the mouse layout is fixed.

## License

MIT — see [LICENSE](LICENSE).
