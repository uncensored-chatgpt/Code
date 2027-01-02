<p align="center"><img src="images/logo.svg" width="176" alt="NoFilterGPT Code 标志：一把打开的挂锁"></p>

<h1 align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="images/wordmark-dark.svg"><img src="images/wordmark-light.svg" width="560" alt="NoFilterGPT Code"></picture></h1>

<p align="center"><b>拥有独立窗口的编程智能体，支持 Windows 和 Mac。</b><br>
用自己电脑上的模型运行，免费且无需账号；<br>
也可以登录，使用云端的无审查模型。无需密钥、无需 <code>.env</code>、无需配置。</p>

<p align="center">
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Windows"></a>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code.dmg"><img src="https://img.shields.io/badge/Download-Mac-ff3860?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Mac"></a>
</p>

<p align="center"><a href="../README.md">English</a> · <b>简体中文</b> · <a href="README.zh-TW.md">繁體中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.fr.md">Français</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a></p>

<p align="center"><a href="https://nofiltergpt.com">官网</a> · <a href="#quick-start">快速开始</a> · <a href="#what-it-does">功能</a> · <a href="#models">模型</a> · <a href="#your-files-stay-yours">你的文件由你做主</a> · <a href="#what-it-connects-to">它会连接哪里</a> · <a href="https://nofiltergpt.com/changelog#code">更新日志</a> · <a href="../CONTRIBUTING.md">参与贡献</a></p>

<p align="center">
<img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078d4?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white" alt="platform: Windows 10 | 11 x64">
<img src="https://img.shields.io/badge/macOS-15%2B%20Apple%20silicon-0078d4?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white" alt="macOS: 15+ Apple silicon">
<a href="#models"><img src="https://img.shields.io/badge/models-on%20your%20PC%2C%20free-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTkgMnYzSDdhMiAyIDAgMCAwLTIgMnYySDJ2MmgzdjJIMnYyaDN2MmEyIDIgMCAwIDAgMiAyaDJ2M2gydi0zaDJ2M2gydi0zaDJhMiAyIDAgMCAwIDItMnYtMmgzdi0yaC0zdi0yaDNWOWgtM1Y3YTIgMiAwIDAgMC0yLTJoLTJWMmgtMnYzaC0yVjJ6bTAgN2g2djZIOXoiLz48L3N2Zz4%3D&amp;logoColor=white" alt="models: on your PC, free"></a>
<a href="#models"><img src="https://img.shields.io/badge/cloud-just%20sign%20in-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTcgMTlhNSA1IDAgMCAxLS42LTkuOTZBNiA2IDAgMCAxIDE4IDEwLjUgNC4zIDQuMyAwIDAgMSAxNy43IDE5eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white" alt="cloud: just sign in"></a><br>
<a href="#models"><img src="https://img.shields.io/badge/works%20with-llama.cpp%20%C2%B7%20Ollama%20%C2%B7%20any%20OpenAI--format%20server-0f8a74?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTggMnY1SDZ2NGE2IDYgMCAwIDAgNSA1LjlWMjJoMnYtNS4xQTYgNiAwIDAgMCAxOCAxMVY3aC0yVjJoLTJ2NWgtNFYyeiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white" alt="works with: llama.cpp · Ollama · any OpenAI-format server"></a>
<a href="#quick-start"><img src="https://img.shields.io/badge/setup-no%20.env%20%C2%B7%20no%20key-0f8a74?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTggNmE2IDYgMCAxIDAgNS43IDhIMTZ2M2g0di0zaDJ2LTRoLTguMzAwQTYgNiAwIDAgMCA4IDZ6bTAgNGEyIDIgMCAxIDEgMCA0IDIgMiAwIDAgMSAwLTR6Ii8%2BPC9zdmc%2B&amp;logoColor=white" alt="setup: no .env · no key"></a><br>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/actions/workflows/build.yml"><img src="https://img.shields.io/github/actions/workflow/status/uncensored-chatgpt/NoFilterCode/build.yml?branch=main&amp;label=build&amp;labelColor=1d1d20&amp;logo=github&amp;logoColor=white" alt="Build"></a>
<a href="../LICENSE"><img src="https://img.shields.io/badge/license-MIT-6d5ce8?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTExIDN2Mi4yMDBMNSA2LjUwMFY4bC0zIDZhNCA0IDAgMCAwIDggMEw3LjMwMCA4LjMwMCAxMSA3LjUwMFYxOUg3djJoMTB2LTJoLTRWNy4xMDBsMy43MDAtLjhMMTQgMTJhNCA0IDAgMCAwIDggMGwtMy02VjMuNzAwbC02IDEuMzAwVjN6Ii8%2BPC9zdmc%2B&amp;logoColor=white" alt="license: MIT"></a>
<a href="https://dotnet.microsoft.com/download/dotnet/10.0"><img src="https://img.shields.io/badge/built%20with-.NET%2010-6d5ce8?labelColor=1d1d20&amp;logo=dotnet&amp;logoColor=white" alt="built with: .NET 10"></a>
<a href="https://nofiltergpt.com"><img src="https://img.shields.io/badge/website-nofiltergpt.com-6d5ce8?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZmlsbC1ydWxlPSJldmVub2RkIiBkPSJNMTIgMmExMCAxMCAwIDEgMCAwIDIwIDEwIDEwIDAgMCAwIDAtMjB6bS0xIDN2Nkg3LjYwMEE5LjUwMCA5LjUwMCAwIDAgMSAxMSA1em0yIDBhOS41MDAgOS41MDAgMCAwIDEgMy40MDAgNkgxM3pNNy42MDAgMTNIMTF2NmE5LjUwMCA5LjUwMCAwIDAgMS0zLjQwMC02em01LjQwMCAwaDMuNDAwYTkuNTAwIDkuNTAwIDAgMCAxLTMuNDAwIDZ6Ii8%2BPC9zdmc%2B&amp;logoColor=white" alt="website: nofiltergpt.com"></a>
</p>

> [!CAUTION]
> 智能体会以你的权限在你的电脑上执行真实命令。对于无法撤销的命令，它会先征求你的同意，但这只是一张安全网，并不是绝对保证。允许之前请先看清楚，重要的工作请用 Git 管理。

<p align="center"><img src="images/app-window.png" alt="NoFilterGPT Code：左侧是与智能体的对话，右侧是它刚刚做好的网页"></p>

用自己的话说出你想要什么。它会阅读你的项目，编写和修改文件，运行命令，打开结果查看，并修复问题。每一步你都看得见，它对文件的改动也可以撤回。

应用界面目前是英文，但你可以用中文与智能体交流；效果取决于所用的模型。

<a id="quick-start"></a>
## 快速开始

不需要申请密钥，不需要填写 `.env`，也不需要修改配置文件。

**Windows**

1. 安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（x64）。
2. `git clone https://github.com/uncensored-chatgpt/NoFilterCode.git`
3. 打开文件夹，双击 **`build.cmd`**。首次构建会下载所需的包和模型引擎，然后自动打开应用。

**Mac**

需要 Apple 芯片、macOS 15 或更高版本、[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) 以及 Xcode 命令行工具（`xcode-select --install`）。

```bash
git clone https://github.com/uncensored-chatgpt/NoFilterCode.git
cd NoFilterCode/mac
./build.sh
open "out/NoFilterGPT Code.app"
```

**然后选择模型**

- **在自己的电脑上：** 打开模型列表，点击 **Run a model on your own PC**，下载一个适合的模型。无需账号。
- **在云端：** 点击 **Sign in**。浏览器会打开 [nofiltergpt.com](https://nofiltergpt.com)，确认即可。

<a id="what-it-does"></a>
## 功能

| | |
|---|---|
| **构建和修改项目** | 在你选择的文件夹中读取、搜索、编写和修改文件，并维护一份你可以随时查看的任务清单。 |
| **运行命令** | Windows 上使用 PowerShell，Mac 上使用 zsh，输出实时显示在对话中。 |
| **检查自己的成果** | 在对话旁边打开网页，截图，读取浏览器报错并修复。 |
| **撤销** | 每次运行所做的文件改动都可以撤回。 |
| **持续工作** | 它忙的时候也可以输入下一个请求，会自动排队。完成或需要你回答时会通知你。 |
| **不用终端也能用 Git** | 查看改动、保存版本、切换分支、浏览历史。 |
| **离线模式** | 一个开关，只使用这台电脑（或你自己网络）上的模型和工具。 |
| **小工具** | 用文字描述就能做出小工具，它们会变成应用里的按钮。 |
| **需要时上网** | 搜索、阅读网页，并为它制作的网站寻找免费的图片和视频。 |

<p align="center"><img src="images/browser.png" alt="自带浏览器。"><br><sub><b>自带浏览器。</b> 它会在对话旁边打开网站，点击、输入、阅读，你可以全程看着。</sub></p>

<a id="models"></a>
## 模型

| 在哪里运行 | 需要什么 | 费用 |
|---|---|---|
| **你的电脑**，使用应用自带的引擎（[llama.cpp](https://github.com/ggml-org/llama.cpp)） | 一个模型文件，可在应用内下载 | 免费 |
| **你的电脑**，使用 [Ollama](https://ollama.com) | 什么都不需要，模型会自动出现在列表中 | 免费 |
| **你自己的服务器** | 在设置中填写地址；支持 OpenAI 对话格式即可 | 免费 |
| **NoFilterGPT 云端** | 登录 | 包含在 NoFilterGPT 订阅中 |
| **Alternative Cloud**：其他公司的模型 | NoFilterGPT 订阅 | 从你的 NoFilterGPT 余额中扣除 |

<p align="center"><img src="images/models.png" width="640" alt="为你的电脑打分。"><br><sub><b>为你的电脑打分。</b> 模型按 10 分制评分，表示它有多适合你的电脑：运行速度、能用多大的模型、编程工具、新旧和受欢迎程度。</sub></p>

<a id="your-files-stay-yours"></a>
## 你的文件由你做主

- **先读后改。** 模型没有看过内容的现有文件，绝不会被它覆盖。
- **不碰你的机密。** 它的文件工具不会打开或修改 `.env` 文件、私钥等。你可以在 `.nofiltergpt-protected` 中添加自己的文件名。
- **无法撤销的命令会先问你**，例如删除文件夹、格式化磁盘，或下载程序并运行。
- **撤销会把文件恢复**到运行之前的样子；如果期间有别人改过文件，它会告诉你。

这是安全网，不是牢笼：命令以你的权限运行，撤销只涵盖智能体对文件的改动，不涵盖命令造成的结果。

<a id="what-it-connects-to"></a>
## 它会连接哪里

下载版应用会告诉我们的服务器它正在打开，以及智能体是否在工作，以便我们准备足够的服务器。它发送一个每天更换的随机编号、系统类型和版本号。它绝不会说明你在做什么，也不与你的账号关联，离线模式会将其关闭。登录后，我们还会记录你的应用版本、系统类型、上次使用时间以及云端模型的用量。使用本地模型并打开离线模式时，你的对话和文件都留在自己的电脑上。它可能连接的所有地址列在[英文 README](../README.md#what-it-connects-to) 中。

## 许可证

代码采用 [MIT 许可证](../LICENSE)。NoFilterGPT 的名称和挂锁标志不包含在内。英文版 [README](../README.md) 始终是最新的。
