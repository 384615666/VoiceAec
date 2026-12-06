# VoiceAec

Real-time local acoustic echo cancellation (AEC) for Windows. Keep your game and voice audio playing on speakers; VoiceAec runs [LocalVQE](https://github.com/localai-org/LocalVQE) on your CPU to subtract speaker bleed from your microphone, then routes the cleaned voice through [VB-CABLE](https://vb-audio.com/Cable/) to your voice app. Also includes a one-click installer for the OBS audio filter.

[Website (zh-CN)](https://voiceaec.lsjx.xyz/) · [Manual (zh-CN)](https://voiceaec.lsjx.xyz/manual.html) · [Releases](https://github.com/384615666/VoiceAec/releases/latest) · [Issues](https://github.com/384615666/VoiceAec/issues) · [简体中文](README.md)

![VoiceAec control panel](docs/images/panel-main.jpg)

> The desktop UI supports both Chinese and English — open **About** from the top-left header and click **EN** next to Close.

## Signal Flow

```text
Microphone (your voice + speaker bleed) ──┐
                                          ├──► VoiceAec (LocalVQE on CPU) ──► CABLE Input ──► CABLE Output ──► Voice app
Speaker loopback (WASAPI loopback)      ──┘
```

- Your speakers or headphones stay the Windows playback device as usual.
- Inference runs locally on CPU in 16 ms frames (~62.5 hops/s) — no cloud, no account, no audio upload.
- Rule of thumb: **VoiceAec writes to `CABLE Input`; your voice app reads from `CABLE Output`.**

## Quick Start

Requirements: Windows 10 / 11 (64-bit; 32-bit, macOS and Linux are not supported), WebView2 runtime (usually preinstalled), a microphone, and speakers or headphones.

1. **Download** from [Releases](https://github.com/384615666/VoiceAec/releases/latest) (self-contained, .NET runtime and all models bundled):
   - `VoiceAec-v*-setup-x64.exe` (recommended): per-user installer with optional VB-CABLE setup (requests UAC once only when installing VB-CABLE or enabling the opt-in LAN firewall rule) and standard uninstall.
   - `VoiceAec-v*-win-x64.zip` (portable): extract and run; stores `voiceaec.json` next to `VoiceAec.exe` and offers one-click VB-CABLE install from a top banner.
2. **Install VB-CABLE and reboot.** After rebooting, `CABLE Input` appears under playback devices and `CABLE Output` under recording devices.
3. **Check device mapping:**

   | Place | Device |
   | --- | --- |
   | Windows playback (game / music) | Your speakers or headphones |
   | VoiceAec · reference loopback | The same speakers or headphones (auto-selected) |
   | VoiceAec · output | `CABLE Input` (auto-selected) |
   | Voice app microphone (Discord / QQ / Oopz / in-game) | `CABLE Output` |

4. Launch VoiceAec and keep the default **Balanced (`v1.2`)** mode. If `CABLE Input` is missing, VoiceAec starts paused instead of sending your microphone to speakers; install VB-CABLE, reboot, and click **Re-detect**.

## Processing Modes

| Mode | Parameters | Reference CPU | Notes |
| --- | --- | --- | --- |
| **OFF (passthrough)** `off` | None | Lowest | Forwards raw mic audio untouched. Use with headphones or to bypass AEC. |
| **Balanced** `v1.2` (default) | ~1.3M | ~3% | Best everyday balance of echo removal and natural voice quality. |
| **Aggressive** `v1.3` | ~4.8M | ~7% | Strongest cancellation for loud speakers or noisy rooms; may slightly thin voice. |
| **Echo-only** `v1.4` | ~200K | Low | Lightweight model focused on echo while leaving other audio mostly intact; works best close-mic. |

CPU figures measure the VoiceAec process relative to total system CPU on the original test machine and vary by processor (live usage is shown in the top bar). Modes hot-switch from the panel or tray menu and persist across launches.

## Key Features

- **Live meters & runtime stats**: -60 to 0 dBFS meters with peak hold for mic, reference loopback, and output, plus hops/s (~62.5 normal), silent reference hops, output underruns, and passthrough fallbacks.
- **Hot-swap & device self-healing**: Switch devices without restarting the engine; unplugged devices fall back to system default without overwriting your saved choice and recover automatically when reconnected.
- **Pin default mic**: Enabled by default; keeps all three Windows default capture roles pinned to `CABLE Output` (up to 30 startup retries over ~1 minute, then event-driven with zero idle polling; inactive while paused).
- **Second reference (optional)**: Place a second mic near nearby speakers/chatter (or pick a second playback device) to suppress background voices alongside Aggressive mode.
- **Tray-first desktop app**: Frameless high-DPI window with saved geometry; closing hides to tray while audio keeps running; `--tray` silent autostart; Chinese / English toggle in **About**.
- **User-mode local HTTP server**: Loopback-only (`127.0.0.1:8765`, auto-shifting up to `8774`) by default — no `HTTP.sys`, no URL ACL, and no Windows Firewall prompt. Opt into private-LAN access via the installer checkbox, `--lan`, or `"lan": "1"` in `voiceaec.json` (no login password; trusted home networks only; `--no-lan` forces loopback-only).

## OBS Audio Filter

Click **OBS Plugin** in the panel top bar to install the filter into `%ProgramData%\obs-studio\plugins\obs-localvqe` (existing installs are backed up and restored on uninstall):

1. Quit OBS completely (standard 64-bit OBS installer only; portable and 32-bit OBS are unsupported).
2. Run the one-click installer from VoiceAec and approve UAC.
3. Reopen OBS, add the **VoiceAec** audio filter to your microphone, and set **Reference source** to your desktop or game audio source (without a reference source it only denoises).
4. Pause the desktop app while using the OBS filter so the same mic isn't processed twice. The plugin uses its own version number (currently `0.4.0`).

## Known Limitations

- **Latency**: Buffering introduces tens of milliseconds of latency — fine for voice chat, not suitable for live instrument monitoring.
- **Exclusive mic capture**: VoiceAec and OBS cannot capture the same microphone exclusively at the same time.
- **Second reference trade-off**: Needs a mic physically close to the noise source; leaving it on unnecessarily can thin your own voice.
- **Unsigned binaries**: Releases are not commercially code-signed, so SmartScreen may show an unknown publisher warning. Check filenames and SHA256 hashes in the release notes before running.

## Build from Source

Requires .NET 10 SDK (`net10.0-windows`, x64) and Node.js for the frontend test:

```powershell
dotnet build -c Release
dotnet run --project tests/VoiceAec.Tests.csproj -c Release
node tests/frontend.test.cjs
```

Copy native binaries (`liblocalvqe.dll`, `ggml*.dll`, and MSYS2 ucrt64 runtimes `libgcc_s_seh-1.dll`, `libstdc++-6.dll`, `libwinpthread-1.dll`) into `bin/Release/net10.0-windows/` and place `.gguf` models under `models\`. See the [Chinese README](README.md) for full CLI flags, HTTP API endpoints, and packaging commands, and [native/README.md](native/README.md) for building the native library.

## License & Credits

Application code is licensed under the [MIT License](LICENSE). Bundled third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

- [LocalVQE](https://github.com/localai-org/LocalVQE) (Apache-2.0) · [ggml](https://github.com/ggml-org/ggml) · [VB-Audio Virtual Cable](https://vb-audio.com/Cable/) · [Microsoft WebView2](https://learn.microsoft.com/microsoft-edge/webview2/) · [NAudio](https://github.com/naudio/NAudio)
