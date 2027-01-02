<p align="center"><img src="docs/images/logo.svg" width="176" alt="NoFilterGPT Code logo: an open padlock"></p>

<h1 align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/wordmark-dark.svg"><img src="docs/images/wordmark-light.svg" width="560" alt="NoFilterGPT Code"></picture></h1>

<p align="center"><b>A coding agent with its own window, for Windows and Mac.</b><br>
Run it on a model on your own computer, free and without an account,<br>
or sign in and use uncensored models in the cloud. No key, no <code>.env</code>, no setup.</p>

<p align="center">
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Windows"></a>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code.dmg"><img src="https://img.shields.io/badge/Download-Mac-ff3860?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Mac"></a>
</p>

<p align="center"><b>English</b> · <a href="docs/README.zh-CN.md">简体中文</a> · <a href="docs/README.zh-TW.md">繁體中文</a> · <a href="docs/README.ja.md">日本語</a> · <a href="docs/README.ko.md">한국어</a> · <a href="docs/README.fr.md">Français</a> · <a href="docs/README.es.md">Español</a> · <a href="docs/README.ru.md">Русский</a> · <a href="docs/README.uk.md">Українська</a></p>

<p align="center"><a href="https://nofiltergpt.com">Website</a> · <a href="#quick-start">Quick start</a> · <a href="#what-it-does">What it does</a> · <a href="#models">Models</a> · <a href="#your-files-stay-yours">Your files stay yours</a> · <a href="#what-it-connects-to">What it connects to</a> · <a href="https://nofiltergpt.com/changelog#code">Changelog</a> · <a href="CONTRIBUTING.md">Contributing</a></p>

<p align="center">
<img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078d4?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white" alt="platform: Windows 10 | 11 x64">
<img src="https://img.shields.io/badge/macOS-15%2B%20Apple%20silicon-0078d4?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white" alt="macOS: 15+ Apple silicon">
<a href="#models"><img src="https://img.shields.io/badge/models-on%20your%20PC%2C%20free-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTkgMnYzSDdhMiAyIDAgMCAwLTIgMnYySDJ2MmgzdjJIMnYyaDN2MmEyIDIgMCAwIDAgMiAyaDJ2M2gydi0zaDJ2M2gydi0zaDJhMiAyIDAgMCAwIDItMnYtMmgzdi0yaC0zdi0yaDNWOWgtM1Y3YTIgMiAwIDAgMC0yLTJoLTJWMmgtMnYzaC0yVjJ6bTAgN2g2djZIOXoiLz48L3N2Zz4%3D&amp;logoColor=white" alt="models: on your PC, free"></a>
<a href="#models"><img src="https://img.shields.io/badge/cloud-just%20sign%20in-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTcgMTlhNSA1IDAgMCAxLS42LTkuOTZBNiA2IDAgMCAxIDE4IDEwLjUgNC4zIDQuMyAwIDAgMSAxNy43IDE5eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white" alt="cloud: just sign in"></a><br>
<a href="#models"><img src="https://img.shields.io/badge/works%20with-llama.cpp%20%C2%B7%20Ollama%20%C2%B7%20any%20OpenAI--format%20server-0f8a74?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTggMnY1SDZ2NGE2IDYgMCAwIDAgNSA1LjlWMjJoMnYtNS4xQTYgNiAwIDAgMCAxOCAxMVY3aC0yVjJoLTJ2NWgtNFYyeiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white" alt="works with: llama.cpp · Ollama · any OpenAI-format server"></a>
<a href="#quick-start"><img src="https://img.shields.io/badge/setup-no%20.env%20%C2%B7%20no%20key-0f8a74?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTggNmE2IDYgMCAxIDAgNS43IDhIMTZ2M2g0di0zaDJ2LTRoLTguMzAwQTYgNiAwIDAgMCA4IDZ6bTAgNGEyIDIgMCAxIDEgMCA0IDIgMiAwIDAgMSAwLTR6Ii8%2BPC9zdmc%2B&amp;logoColor=white" alt="setup: no .env · no key"></a><br>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/actions/workflows/build.yml"><img src="https://img.shields.io/github/actions/workflow/status/uncensored-chatgpt/NoFilterCode/build.yml?branch=main&amp;label=build&amp;labelColor=1d1d20&amp;logo=github&amp;logoColor=white" alt="Build"></a>
<a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-6d5ce8?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTExIDN2Mi4yMDBMNSA2LjUwMFY4bC0zIDZhNCA0IDAgMCAwIDggMEw3LjMwMCA4LjMwMCAxMSA3LjUwMFYxOUg3djJoMTB2LTJoLTRWNy4xMDBsMy43MDAtLjhMMTQgMTJhNCA0IDAgMCAwIDggMGwtMy02VjMuNzAwbC02IDEuMzAwVjN6Ii8%2BPC9zdmc%2B&amp;logoColor=white" alt="license: MIT"></a>
<a href="https://dotnet.microsoft.com/download/dotnet/10.0"><img src="https://img.shields.io/badge/built%20with-.NET%2010-6d5ce8?labelColor=1d1d20&amp;logo=dotnet&amp;logoColor=white" alt="built with: .NET 10"></a>
<a href="https://nofiltergpt.com"><img src="https://img.shields.io/badge/website-nofiltergpt.com-6d5ce8?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZmlsbC1ydWxlPSJldmVub2RkIiBkPSJNMTIgMmExMCAxMCAwIDEgMCAwIDIwIDEwIDEwIDAgMCAwIDAtMjB6bS0xIDN2Nkg3LjYwMEE5LjUwMCA5LjUwMCAwIDAgMSAxMSA1em0yIDBhOS41MDAgOS41MDAgMCAwIDEgMy40MDAgNkgxM3pNNy42MDAgMTNIMTF2NmE5LjUwMCA5LjUwMCAwIDAgMS0zLjQwMC02em01LjQwMCAwaDMuNDAwYTkuNTAwIDkuNTAwIDAgMCAxLTMuNDAwIDZ6Ii8%2BPC9zdmc%2B&amp;logoColor=white" alt="website: nofiltergpt.com"></a>
</p>

> [!CAUTION]
> The agent runs real commands on your computer, with your rights. It asks before the ones that can't be undone, but that is a safety net, not a guarantee. Read before you allow, and keep work that matters in Git.

<p align="center"><img src="docs/images/app-window.png" alt="NoFilterGPT Code: the chat with the agent on the left, the page it just built running on the right"></p>

Tell it what you want in your own words. It reads your project, writes and edits the files, runs commands, opens the result, looks at it, and fixes what is wrong. You watch every step, and can take its file changes back.

## Quick start

There is no key to get, no `.env` to fill in and no config file to edit.

### Download the app

| Your computer | File | Size |
|---|---|---|
| Windows 10 or 11, 64-bit | [NoFilterGPT-Code-Setup.exe](https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code-Setup.exe) | 144 MB |
| Mac with Apple silicon, macOS 15 or newer | [NoFilterGPT-Code.dmg](https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code.dmg) | 85 MB |

**Windows** shows a blue warning, because the installer isn't signed yet. Click **More info**, then **Run anyway**. Its SHA-256 fingerprint is in the [release](https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest), so you can check that you got the right file. **On the Mac**, open the file and drag the app to Applications. Apple has checked it.

### Or build it on Windows

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (x64).
2. Get the code:
   ```powershell
   git clone https://github.com/uncensored-chatgpt/NoFilterCode.git
   ```
3. Open the folder and double-click **`build.cmd`**. The first build downloads its packages and the model engine, then the app opens.

### Or build it on the Mac

Needs Apple silicon, macOS 15 or newer, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Xcode's command line tools (`xcode-select --install`).

```bash
git clone https://github.com/uncensored-chatgpt/NoFilterCode.git
cd NoFilterCode/mac
./build.sh
open "out/NoFilterGPT Code.app"
```

### Then pick a model

- **On your own computer:** open the model list, press **Run a model on your own PC**, and download one that fits. No account needed.
- **In the cloud:** press **Sign in**. Your browser opens [nofiltergpt.com](https://nofiltergpt.com), you say yes, done.

## What it does

| | |
|---|---|
| **Builds and edits projects** | Reads, searches, writes and edits files in the folder you choose, and keeps a task list you can follow. |
| **Runs commands** | PowerShell on Windows, zsh on the Mac, with the output live in the chat. |
| **Looks at its own work** | Opens your page beside the chat, takes screenshots, reads the browser's errors and fixes them. It can also start a desktop program and look at its window. |
| **Undo** | Every run can be taken back. Edit an old message and send it again, and the files go back to where they were then. |
| **Keeps working** | Type the next request while it is busy and it waits its turn. A notification tells you when it is finished or needs an answer. |
| **Knows your project** | Notes in `NOFILTERGPT.md` are read in every chat of that folder. Type `@` to point at a file. |
| **Git without the terminal** | See what changed, save versions, switch branches and look back at the history. |
| **Offline mode** | One switch, and only models and tools on this computer (or your own network) are used. |
| **Mini-tools** | Small tools you make by describing them. They become buttons in the app, and you can let the agent use them too. |
| **Its own browser** | Opens websites beside the chat, clicks, types and reads. You can watch it work. |
| **The web, when it needs it** | Searches, reads pages, and finds free pictures and videos for the sites it builds. |

<div align="center">
<table>
<tr>
<td colspan="2"><img src="docs/images/browser.png" alt="The agent reads a slang dictionary from 1811 in its own browser and lists insults for a lazy boss"><br><sub><b>Its own browser.</b> It opens websites beside the chat, clicks, types and reads, while you watch.</sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/images/ask-first.png" alt="The app asks before a command that deletes files"><br><sub><b>Asks first.</b> Commands that can't be undone wait for your OK.</sub></td>
<td width="50%"><img src="docs/images/mini-tools.png" alt="The mini-tools page"><br><sub><b>Mini-tools.</b> Describe a tool, and it becomes a button.</sub></td>
</tr>
</table>
</div>

## Models

| Where it runs | What you need | Cost |
|---|---|---|
| **Your computer**, with the engine that comes with the app ([llama.cpp](https://github.com/ggml-org/llama.cpp)) | A model file, downloaded from inside the app | Free |
| **Your computer**, with [Ollama](https://ollama.com) | Nothing: its models show up in the list | Free |
| **Your own server** on your computer or network | Its address, in Settings. Anything that speaks the OpenAI chat format works | Free |
| **NoFilterGPT cloud** | Sign in | Part of a NoFilterGPT subscription |
| **Alternative Cloud**: models of other companies | A NoFilterGPT subscription | Paid from your NoFilterGPT balance |

The built-in engine uses your graphics card (NVIDIA, AMD or Intel through Vulkan, Apple silicon through Metal) and works without one too, only slower. A coding agent needs a model that can use tools; the app marks the ones that can.

**Which one should I download?** The app looks at your memory and graphics card and gives models a score out of 10. It says how well a model fits *your* computer: how fast it runs, how big it can be, whether it has coding tools, how new it is and how many people like it. **Best for this PC** shows the top picks, and each one tells you why.

<p align="center"><img src="docs/images/models.png" width="640" alt="The best free models for this PC, each with a score out of 10 and the reasons for it"></p>

## Your files stay yours

Models make mistakes. The app does a lot to keep them from costing you your work:

- **It reads before it replaces.** An existing file is never overwritten by a model that hasn't seen what is in it.
- **It leaves your secrets alone.** Its file tools don't open or change `.env` files, private keys and the like. Add your own names in `.nofiltergpt-protected`.
- **It asks before commands that can't be undone**, such as deleting folders, formatting drives, or downloading a program and running it.
- **Undo puts files back** the way they were before the run, and tells you when somebody else changed a file in between.

This is a safety net, not a cage: commands run with your own rights, and undo covers the agent's file changes, not what a command did. For work that matters, keep the project in Git. The app helps with that.

## What it connects to

The downloaded app tells our server that it's open, so we know how many people use it and can run enough servers. That signal has four things in it: a random number that changes every day, Windows or Mac, the app's version, and whether the agent did something in the last five minutes. It never says what you're working on: no code, chats, files or names. It isn't linked to your account. Offline mode turns it off, and copies you build yourself don't send it. All of it is in [`OpenCount.cs`](winui/Services/OpenCount.cs). There is no other analytics or tracking code in this app.

We don't keep your code, your chats, your files or anything you make with the app. If you use our online models and tools, what you send goes through our servers to get you an answer, and we don't keep it. When you are signed in, we record which version of the app you have, on Windows or Mac, and when you last used it. When you also use our cloud models, we record which model you used, when, how many tokens, and what it cost, so we can run your limits and payments and answer payment disputes. We never record what you wrote or got back, and we delete those numbers after 18 months. For our online tools we record that you used them, not what you made, for your limits, payments and security.

What you choose to share, such as a mini-tool, a message in the community chat or feedback, is kept so we can show it or answer it.

With a local model and offline mode on, your chats and files stay on your computer. Otherwise it talks to:

| To | When |
|---|---|
| `api.nofiltergpt.com` | You are signed in, or you send feedback: cloud models, voice typing, NoFilterGPT's own mini-tools. And the signal above, while the downloaded app is open |
| `api.nofiltercode.com` | Only when your network blocks `api.nofiltergpt.com`: the app then tries this second address of ours for your sign-in check and cloud model requests. It isn't switched on yet |
| `huggingface.co` | You open the free models window, search there, or download a model |
| DuckDuckGo, Bing | The agent searches the web |
| Openverse, Wikimedia Commons, Mixkit | The agent looks for free pictures or videos |
| Public proxy lists, `ipify`, `ip-api`, Cloudflare | While the app is open. It keeps some working public proxies ready for websites that refuse your address. The agent only uses them if you let it, and offline mode stops this |
| `flagcdn.com` | You open the Proxies page: the little flags |
| Any page | You or the agent open it |
| NoFilterGPT's own servers | Only the downloaded app: for the community chat, a tested list of public proxies, and to look for new versions |

Chats and settings are kept in `%LOCALAPPDATA%\NoFilterGPT Code` on Windows and `~/Library/Application Support/NoFilterGPT Code` on the Mac.

<p align="center"><img src="docs/images/offline.png" width="640" alt="The app in offline mode"><br><sub><b>Offline mode.</b> Only models and tools on your computer or your own network.</sub></p>

## How it works

```mermaid
flowchart LR
    You([You]) --> App[App window]
    App --> Loop[Agent loop]
    Loop <--> Model{{"Model<br/>on your PC or in the cloud"}}
    Loop --> Tools["Tools<br/>files · commands · browser · web"]
    Tools --> Check[Looks at the result]
    Check --> Loop
    Tools -.-> Undo[(Copies for undo)]
```

| Folder | What is in it |
|---|---|
| `winui/` | The Windows app (C#, WinUI 3). The agent loop is `Services/LocalAgent.cs`, the main page `Views/AgentPage.xaml.cs` |
| `mac/` | The Mac app ([Uno Platform](https://platform.uno)). Most of its code is made from `winui/` by `sync.py`, so a change is made once |
| `scripts/` | Build, tests, and the engine download |
| `tests/` | Tests of the agent, with and without a model |

## Questions

<details>
<summary><b>Is it really free?</b></summary>

The app is, and so is every model you run on your own computer. NoFilterGPT's cloud models run on servers that cost money, so those need a subscription.
</details>

<details>
<summary><b>Do I need a strong PC?</b></summary>

For cloud models, no. For local ones, the app scores how well a model fits your PC before you download anything. More graphics memory means a better and faster model.
</details>

<details>
<summary><b>Are there ready-made downloads?</b></summary>

Yes, for [Windows and Mac](#download-the-app). The downloaded app also has the community chat, which a build from this source leaves out.
</details>

<details>
<summary><b>How do I update?</b></summary>

Download the new version and open it, like the first time. If you build it yourself: `git pull`, then `build.cmd` again (or `./build.sh` on the Mac). Your chats and settings stay.
</details>

<details>
<summary><b>Can I use my own build next to the downloaded app?</b></summary>

Yes. They share your chats and settings, so only one of them is open at a time.
</details>

<details>
<summary><b>What is missing compared to the app from nofiltergpt.com?</b></summary>

The community chat, automatic updates, and features that are still being tested. The agent is the same.
</details>

## Contributing

Bug reports and pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) says how to build, test and send a change. Found a security problem? Please use [SECURITY.md](SECURITY.md) instead of a public issue.

## License

The code is under the [MIT license](LICENSE). The name NoFilterGPT and the padlock logo are not part of it: please give your own version its own name and logo. What the app is built with is listed in [THIRD-PARTY.md](THIRD-PARTY.md).
