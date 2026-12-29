# Matrix8x8 Plus

Matrix8x8 Plus is an independent Windows routing tool for Voicemeeter Potato. It is a modified implementation based on the [VB-Audio SDK Matrix 8×8 example](https://github.com/vburel2018/Voicemeeter-SDK/tree/63578cc576380f139bc08c541087a42d1c9ebe38/matrix8x8). It is not an official VB-Audio release.

**[中文操作说明、命令行和自动化示例](MatrixMulti.md)**

- Eight independent 8×8 BUS matrices run simultaneously. Each input can feed multiple outputs.
- Eight one-click presets, numeric gain entry, undo, XML import/export and legacy Matrix 8 preset migration.
- Optional automatic A3 bass fill or preset switching. Multichannel activity locks native playback until sustained silence. The core reads Voicemeeter directly and requires no external meter.
- A headless audio process with a PowerShell-friendly CLI and optional graphical client. No default keyboard shortcuts.
- A system tray menu and optional per-user sign-in startup with a visible window, tray only, or the headless core alone.

## Run

Keep Voicemeeter Potato running and exit other applications using its OUT insert. Extract the whole package. The executable names for automation remain unchanged. Start Matrix8x8Plus.exe to edit routes, or use the CLI directly.

```powershell
.\MatrixCLI.exe start --offline
.\MatrixCLI.exe list
.\MatrixCLI.exe get A3
.\MatrixCLI.exe connect
.\MatrixCLI.exe status
```

Closing the window hides it in the tray. Click the tray icon to restore the window. Right-click for startup and exit options. Use `MatrixCLI.exe startup tray` for tray-only startup with audio connection at sign-in, `startup core` for no UI, or `startup off` to remove the startup entry. Use `MatrixCLI.exe stop` to disconnect and exit the core. The storage directory remains Documents\Matrix8x8-Multi for compatibility. Do not run the old and new versions together.

## Build

Run `build.cmd` on Windows x64 with Visual Studio C++ x64 build tools, the Windows SDK, .NET Framework 4.8 and PowerShell 7. The build runs isolated DSP, UI and automation tests. Files for distribution are produced in `bin`. The Voicemeeter runtime must be installed separately.

## License and attribution

Read [LICENSE](LICENSE) and [NOTICE.md](NOTICE.md) before redistributing. This project uses the upstream **MIT License (with one restriction)**. The software must interact with the VoicemeeterRemote API. Retain the original copyright and permission notice. The SDK terms do not grant a license to redistribute the installed Voicemeeter application or its proprietary runtime as part of this package.
