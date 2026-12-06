# VoiceAec

Windows 上的本地实时回声消除（AEC）桌面工具：音箱照常外放游戏和音乐，本机用 [LocalVQE](https://github.com/localai-org/LocalVQE) 神经网络把外放串音从麦克风里减掉，再经 [VB-CABLE](https://vb-audio.com/Cable/) 虚拟声卡输出给语音软件。同时提供一键安装的 OBS 音频滤镜。

[官网](https://voiceaec.lsjx.xyz/) · [图文手册](https://voiceaec.lsjx.xyz/manual.html) · [下载最新版](https://github.com/384615666/VoiceAec/releases/latest) · [更新记录](https://github.com/384615666/VoiceAec/releases) · [反馈问题](https://github.com/384615666/VoiceAec/issues) · [English](README.en.md)

![VoiceAec 主面板](docs/images/panel-main.jpg)

## 声音链路

```text
真实麦克风（人声 + 音箱串音） ──┐
                                ├──► VoiceAec（LocalVQE，本机 CPU 推理）──► CABLE Input ──► CABLE Output ──► 语音软件
播放设备回采（WASAPI loopback） ──┘
```

- 电脑的播放设备照常选你的音箱或耳机，游戏和音乐正常外放。
- 模型推理全在本机 CPU 上运行，每 16 ms 处理一帧（约 62.5 跳/秒），不联网、不上传音频。
- 记住这一句就行：**VoiceAec 输出写进 `CABLE Input`，语音软件麦克风选 `CABLE Output`。**

## 快速开始

运行要求：Windows 10 / 11 64 位（不支持 32 位、macOS、Linux），系统自带的 WebView2，以及一只麦克风和音箱/耳机。

### 1. 下载

到 [Releases](https://github.com/384615666/VoiceAec/releases/latest) 获取发布包（自包含，免 .NET 运行时，内置全部模型与 VB-CABLE）：

- `VoiceAec-v*-setup-x64.exe`（推荐）：当前用户目录安装，向导默认代装 VB-CABLE（仅装虚拟声卡或可选局域网规则时弹一次 UAC），可在「设置 → 应用」正常卸载。
- `VoiceAec-v*-win-x64.zip`（便携版）：解压即用，配置保存在 exe 同目录 `voiceaec.json`；首次打开面板顶部可一键安装 VB-CABLE。

> 两个版本功能完全一致，不要同时运行。安装完 VB-CABLE 后**必须重启电脑**，`CABLE Input` 与 `CABLE Output` 才会出现。

### 2. 核对设备

| 位置 | 选择 | 说明 |
| --- | --- | --- |
| Windows 播放设备 | 你的音箱或耳机 | 保持原样，游戏/音乐照常外放 |
| VoiceAec · 参考回采 | 同一个音箱或耳机 | 首次启动自动选择系统默认播放设备 |
| VoiceAec · 输出 | `CABLE Input` | 首次启动自动绑定 |
| 语音软件的麦克风（QQ / Oopz / Discord 等） | `CABLE Output` | 语音软件的扬声器仍选音箱或耳机 |

打开面板，确认顶栏显示「运行中」、模式为默认的「均衡模式」即可使用。找不到 `CABLE Input` 时程序会以暂停状态打开，不会把麦克风直出音箱产生啸叫；装好虚拟声卡并重启后点「重新检测」即可。

## 处理模式

| 模式 | 参数量 | 参考 CPU | 特点与适用场景 |
| --- | --- | --- | --- |
| **关闭（直通）** `off` | 无模型 | 最低 | 原声转发不做处理。戴耳机聊天或临时旁路时使用，外放串音会原样传给对方。 |
| **均衡模式** `v1.2`（默认） | 约 130 万 | 约 3% | 消除干净、人声自然，日常外放开黑和语音会议首选。 |
| **强力模式** `v1.3` | 约 480 万 | 约 7% | 消除与降噪力度最大，适合大音量外放、宿舍或网吧；偶尔可能轻微削弱人声。 |
| **纯回声消除** `v1.4` | 约 20 万 | 低 | 轻量模型，只针对回声尽量保留原声；适合近场麦克风或房间回音，远场效果有限。 |

CPU 数值仅统计 VoiceAec 单个进程并按整机 CPU 折算（与任务管理器口径一致，取自测试机，不同处理器差异较大，面板顶栏会实时显示）。模式可在面板或托盘随时热切换并自动记住。

## 主要功能

- **实时电平与运行统计**：麦克风 / 参考回采 / 输出三路电平（-60～0 dBFS + 峰值保持），底栏显示每秒推理（正常约 62.5 跳/秒）、参考静默跳数、输出补零与降级直通次数，方便定位卡顿或参考设备选错。
- **设备热切换与断线自愈**：面板下拉随时切换设备不重启引擎；设备拔出后自动回退系统默认且不覆盖原配置，插回自动恢复。
- **固定默认麦克风**：默认开启，把 Windows 三类默认输入角色钉在 `CABLE Output`。开机前约一分钟做 30 轮兜底检查，之后不轮询，仅在系统通知默认输入被其他软件改走时立即改回（暂停处理时不纠偏；重启后生效需同时打开「开机自启」）。
- **第二参考（进阶）**：宿舍或网吧环境可接第二只麦克风放旁人/噪声源附近（或选第二个播放设备），配合强力模式进一步压低周围声音；没必要时不要常开，以免削弱自己的人声。
- **托盘常驻与多语言**：无边框高 DPI 窗口，记住窗口位置与暂停状态；点关闭只收进系统托盘不中断音频，支持开机 `--tray` 静默自启；「关于」右上角一键切换中文 / English。
- **纯用户态本地服务**：不依赖 `HTTP.sys` 或 `netsh urlacl`，默认仅监听回环 `127.0.0.1:8765`（端口占用自动顺延至 `8774`），不触发 Windows 防火墙；需要同局域网手机/平板访问面板时，可在安装向导勾选允许局域网访问，或加 `--lan` / 在 `voiceaec.json` 写 `"lan": "1"`（仅私有网段、无登录密码，只适合可信家庭网络）。

## OBS 音频滤镜

如果录屏或直播只需要在 OBS 里消除回声，可以直接使用面板顶栏的「OBS 插件」一键安装：

1. **完全退出 OBS**（不是最小化），在面板点「OBS 插件 → 一键安装到 OBS」，按提示授予管理员权限。
2. 插件与模型会装到 `%ProgramData%\obs-studio\plugins\obs-localvqe`，已有版本会自动备份到 `%ProgramData%\VoiceAec\ObsPlugin\backups\<id>\previous`；卸载时会移除本程序安装的文件并恢复旧版备份。
3. 重启 OBS，在麦克风的「滤镜 → 音频滤镜」中添加 **VoiceAec**，并在 **Reference source** 中选择桌面音频或游戏音频源（不选则只做降噪/去混响，不做回声消除）。
4. 使用 OBS 滤镜时建议暂停桌面端，避免同一只麦克风被重复处理。

> 限制：仅支持 64 位标准安装版 OBS（便携版 OBS 不扫描标准插件目录）；OBS 运行时禁止安装/卸载。插件版本号与桌面端独立（当前插件为 `0.4.0`）。

## 常见问题与已知限制

详细排障见 [图文使用手册](https://voiceaec.lsjx.xyz/manual.html#faq)，这里列几条最常见的情况与已知边界：

- **还是听得到回声 / 游戏声**：先确认「参考回采」选的是实际出声的音箱/耳机，播放声音时参考电平在跳且显示「播放中」；同时确认语音软件的扬声器没有选成 `CABLE Input`。
- **声音变小、断续或发闷**：看底栏「每秒推理」是否掉到 55 以下（CPU 不足时换回均衡模式或关掉第二参考）；若「输出补零次数」持续上涨，检查 Windows 声音设置里 `CABLE Input` / `CABLE Output` 采样率是否统一为 `48000 Hz`。
- **QQ 提示 `CABLE Output` 加载失败**：QQ 侧对虚拟设备打开方式的偶发兼容问题，通常音频链路本身正常，可在 QQ 里重选设备或重启 QQ，也可先用 Oopz / Discord / 游戏语音验证。
- **麦克风独占**：同一只麦克风在独占模式下无法被桌面端和 OBS 同时打开。
- **延迟**：回声消除需要缓冲，几十毫秒延迟属于正常，语音开黑无感，但不适合专业实时乐器监听。
- **SmartScreen 提示**：安装包未购买商业代码签名，可能提示「未知发布者」，请先到 [Releases](https://github.com/384615666/VoiceAec/releases) 核对文件名与 SHA256。

## 进阶参考

<details>
<summary>命令行参数</summary>

| 参数 | 默认 | 说明 |
| --- | --- | --- |
| `--mic` | 系统默认通信麦克风 | 麦克风设备（不区分大小写子串匹配，优先级高于配置） |
| `--ref` | 系统默认播放设备 | 参考回采设备（也可填麦克风） |
| `--ref2` | `none` | 第二参考，找不到时降级为单参考 |
| `--out` | `CABLE Input` | 输出设备；缺 CABLE 时回退并进入暂停保护 |
| `--threads` | `2` | 推理线程数（`1..16`） |
| `--model` | 配置值，否则 `v1.2` | `off` / `v1.2` / `v1.3` / `v1.4`，仅本次启动生效，不写回配置 |
| `--port` | `8765` | HTTP 端口（占用时自动顺延至 `port+9`） |
| `--tray` | — | 静默托盘启动（开机自启用） |
| `--start-paused` | — | 启动即暂停（等同 `paused=1`） |
| `--lan` | — | 允许同局域网私有网段访问控制面板（等同 `lan=1`） |
| `--no-lan` | 默认仅本机 | 强制仅监听回环，覆盖 `--lan` 与配置中的 `lan=1` |
| `--console` | — | 调试用，保留日志控制台 |
| `--list` | — | 列出当前可用音频设备后退出 |

</details>

<details>
<summary>HTTP API</summary>

所有 `/api/*` 请求需要请求头 `X-VoiceAec-Token`（面板自动注入当前会话令牌）。默认地址 `http://127.0.0.1:8765`（占用自动 +1 至 `8774`）。回环始终允许；开启 `--lan` 后额外允许本机私有网段；拒绝跨站请求与 DNS rebinding，不返回 CORS 头。

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| GET | `/api/status` | 当前状态 JSON（版本、模式、CPU、电平、统计、设备、`autostart`、`cableMissing`、`lanUrl`、`lang` 等） |
| GET | `/api/devices` | 枚举可用设备、当前选择与 `ref2Choices` |
| POST | `/api/devices` | JSON `{mic\|ref\|ref2\|out: "设备名"}`，热切换并持久化 |
| POST | `/api/model` | 纯文本 `off` / `v1.2` / `v1.3` / `v1.4` |
| POST | `/api/autostart` | 纯文本 `true` / `1` / `on` 或 `false` / `0` / `off` |
| POST | `/api/pin-default` | 同上，控制并持久化 `pinDefaultMic` |
| POST | `/api/lang` | 纯文本 `zh` / `en`，切换界面语言并持久化 |
| POST | `/api/pause` | 纯文本 `true` 暂停并静音，`false` 恢复 |
| POST | `/api/recheck` | 按已保存的设备名重新检测并绑定 |
| POST | `/api/sound-settings` | 打开 Windows「设置 → 系统 → 声音」 |
| GET/POST | `/api/vbcable/install` | 查询或启动 VB-CABLE 异步安装（进行中返回 202） |
| GET | `/api/obs-plugin` | OBS 插件状态、OBS 运行状态与最近任务结果 |
| POST | `/api/obs-plugin/install` / `uninstall` | 异步安装 / 卸载 OBS 插件（返回 202） |
| POST | `/api/quit` | 退出进程（调试用） |

</details>

<details>
<summary>配置文件与日志路径</summary>

- **配置 `voiceaec.json`**：安装版在 `%LocalAppData%\Programs\VoiceAec\voiceaec.json`；便携版优先放在 exe 同目录（若 `%LocalAppData%\VoiceAec\voiceaec.json` 已存在或 exe 目录不可写，则使用该路径）。配置异常时退出程序后删掉即可恢复默认。
- **诊断日志**：`%LocalAppData%\VoiceAec\logs\voiceaec-YYYYMMDD.log`，记录启动、默认麦克风纠偏与设备自愈事件，单文件超过 1 MB 自动轮转。

</details>

## 从源码构建

需要 .NET 10 SDK（TFM `net10.0-windows`，x64，WinForms + WebView2；NuGet 依赖 NAudio 2.2.1 与 Microsoft.Web.WebView2 1.0.2903.40）：

```powershell
dotnet build -c Release
```

- 原生依赖需手动放入输出目录 `bin/Release/net10.0-windows/`：`liblocalvqe.dll`、`ggml*.dll`、MSYS2 ucrt64 运行库（`libgcc_s_seh-1.dll`、`libstdc++-6.dll`、`libwinpthread-1.dll`）。
- 模型查找顺序：exe 同目录 `models\` → `C:\ProgramData\obs-studio\plugins\obs-localvqe\data`。
- 前端 `wwwroot/index.html` 为单文件零依赖页面，构建时自动复制到输出目录。
- LocalVQE Windows 补丁与原生构建见 [native/LocalVQE-windows.patch](native/LocalVQE-windows.patch) 和 [native/README.md](native/README.md)；v1.4 数值修复记录见 [docs/V14-AEC-NUMERICS.md](docs/V14-AEC-NUMERICS.md)。

运行测试（不启动音频设备，前端测试需要 Node.js）：

```powershell
dotnet run --project tests/VoiceAec.Tests.csproj -c Release
node tests/frontend.test.cjs
```

<details>
<summary>制作整合发布包与项目结构</summary>

```powershell
./tools/Package-Windows.ps1 -OutputDirectory <发布目录> `
  -NativeBin <LocalVQE原生构建bin目录> -PluginDll <obs-localvqe.dll路径> `
  -ModelsDirectory <模型目录> -LocaleDirectory <插件locale目录> `
  -RuntimeDirectory <MinGW运行库目录>
```

脚本会生成 `obs-plugin/manifest.json`（含 SHA256）并复用桌面包内的模型与原生库。发布前另用 `tools/fetch_vbcable.py` 准备 `vendor\VBCABLE`。

```text
VoiceAec/
├─ Program.cs              # 主程序：音频链路、API 路由、设备与配置
├─ LocalHttpServer.cs      # 纯用户态 HTTP/1.1 本地服务
├─ WindowTheme.cs          # 无边框窗口、高 DPI 与边缘缩放
├─ LocalVqe.cs             # LocalVQE 原生推理封装
├─ TrayUi.cs               # 自绘系统托盘菜单
├─ DefaultMicPin.cs        # Windows 默认麦克风角色设置与校验
├─ StartupMicPin.cs        # 事件驱动默认麦克风守护状态机
├─ DeviceChangeWatcher.cs  # 音频设备插拔与默认设备变更监听
├─ AppLog.cs               # 按日轮转诊断日志
├─ UiText.cs               # 中英双语文案
├─ ObsPluginInstaller.cs   # OBS 插件安装、卸载与回滚
├─ ObsPluginManager.cs     # OBS 插件状态与进程检测
├─ RuntimeSupport.cs       # 单实例互斥、本地访问策略、采集与重采样
├─ SampleRing.cs           # 音频环形缓冲
├─ wwwroot/index.html      # 单文件响应式控制面板前端
├─ docs/                   # 官网、图文手册、发布说明与截图
├─ native/                 # LocalVQE Windows 补丁与构建说明
├─ tools/                  # 打包脚本与 Inno Setup 安装器资源
└─ tests/                  # C# 与前端自动化测试
```

</details>

## 许可与致谢

应用代码以 [MIT](LICENSE) 开源；发布包内附带的第三方组件许可见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

- [LocalVQE](https://github.com/localai-org/LocalVQE) — 回声消除神经网络模型与推理库（Apache-2.0）
- [ggml](https://github.com/ggml-org/ggml) — CPU 推理后端
- [VB-Audio Virtual Cable](https://vb-audio.com/Cable/) — 虚拟声卡驱动
- [Microsoft WebView2](https://learn.microsoft.com/microsoft-edge/webview2/) · [NAudio](https://github.com/naudio/NAudio) — 桌面窗口与 WASAPI 音频采集
