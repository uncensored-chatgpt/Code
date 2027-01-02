<p align="center"><img src="images/logo.svg" width="176" alt="NoFilterGPT Code 標誌：一把打開的掛鎖"></p>

<h1 align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="images/wordmark-dark.svg"><img src="images/wordmark-light.svg" width="560" alt="NoFilterGPT Code"></picture></h1>

<p align="center"><b>擁有獨立視窗的程式開發代理，支援 Windows 與 Mac。</b><br>
用自己電腦上的模型執行，免費且不需帳號；<br>
也可以登入，使用雲端的無審查模型。不需金鑰、不需 <code>.env</code>、不需設定。</p>

<p align="center">
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Windows"></a>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code.dmg"><img src="https://img.shields.io/badge/Download-Mac-ff3860?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Mac"></a>
</p>

<p align="center"><a href="../README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <b>繁體中文</b> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.fr.md">Français</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a></p>

<p align="center"><a href="https://nofiltergpt.com">官方網站</a> · <a href="#quick-start">快速開始</a> · <a href="#what-it-does">功能</a> · <a href="#models">模型</a> · <a href="#your-files-stay-yours">你的檔案由你作主</a> · <a href="#what-it-connects-to">它會連線到哪裡</a> · <a href="https://nofiltergpt.com/changelog#code">更新紀錄</a> · <a href="../CONTRIBUTING.md">參與貢獻</a></p>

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
> 代理會以你的權限在你的電腦上執行真實的指令。遇到無法復原的指令，它會先徵求你的同意，但這只是一張安全網，並非絕對保證。允許之前請先看清楚，重要的工作請用 Git 管理。

<p align="center"><img src="images/app-window.png" alt="NoFilterGPT Code：左側是與代理的對話，右側是它剛做好的網頁"></p>

用自己的話說出你想要什麼。它會閱讀你的專案，撰寫和修改檔案，執行指令，開啟結果查看，並修正問題。每一步你都看得到，它對檔案的更動也可以收回。

應用程式介面目前是英文，但你可以用中文與代理溝通；效果取決於所用的模型。

<a id="quick-start"></a>
## 快速開始

不需要申請金鑰，不需要填寫 `.env`，也不需要修改設定檔。

**Windows**

1. 安裝 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（x64）。
2. `git clone https://github.com/uncensored-chatgpt/NoFilterCode.git`
3. 打開資料夾，按兩下 **`build.cmd`**。第一次建置會下載所需的套件和模型引擎，然後自動開啟應用程式。

**Mac**

需要 Apple 晶片、macOS 15 或更新版本、[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) 以及 Xcode 命令列工具（`xcode-select --install`）。

```bash
git clone https://github.com/uncensored-chatgpt/NoFilterCode.git
cd NoFilterCode/mac
./build.sh
open "out/NoFilterGPT Code.app"
```

**接著選擇模型**

- **在自己的電腦上：** 打開模型清單，按 **Run a model on your own PC**，下載一個適合的模型。不需帳號。
- **在雲端：** 按 **Sign in**。瀏覽器會開啟 [nofiltergpt.com](https://nofiltergpt.com)，確認即可。

<a id="what-it-does"></a>
## 功能

| | |
|---|---|
| **建立和修改專案** | 在你選擇的資料夾中讀取、搜尋、撰寫和修改檔案，並維護一份你可以隨時查看的工作清單。 |
| **執行指令** | Windows 上使用 PowerShell，Mac 上使用 zsh，輸出即時顯示在對話中。 |
| **檢查自己的成果** | 在對話旁邊開啟網頁，擷取畫面，讀取瀏覽器錯誤並修正。 |
| **復原** | 每次執行所做的檔案更動都可以收回。 |
| **持續工作** | 它忙碌時也可以輸入下一個要求，會自動排隊。完成或需要你回答時會通知你。 |
| **不用終端機也能用 Git** | 查看更動、儲存版本、切換分支、瀏覽歷史。 |
| **離線模式** | 一個開關，只使用這台電腦（或你自己網路）上的模型和工具。 |
| **小工具** | 用文字描述就能做出小工具，它們會變成應用程式裡的按鈕。 |
| **需要時上網** | 搜尋、閱讀網頁，並為它製作的網站尋找免費的圖片和影片。 |

<p align="center"><img src="images/browser.png" alt="自帶瀏覽器。"><br><sub><b>自帶瀏覽器。</b> 它會在對話旁邊打開網站，點擊、輸入、閱讀，你可以全程看著。</sub></p>

<a id="models"></a>
## 模型

| 在哪裡執行 | 需要什麼 | 費用 |
|---|---|---|
| **你的電腦**，使用應用程式內建的引擎（[llama.cpp](https://github.com/ggml-org/llama.cpp)） | 一個模型檔，可在應用程式內下載 | 免費 |
| **你的電腦**，使用 [Ollama](https://ollama.com) | 什麼都不需要，模型會自動出現在清單中 | 免費 |
| **你自己的伺服器** | 在設定中填寫位址；支援 OpenAI 對話格式即可 | 免費 |
| **NoFilterGPT 雲端** | 登入 | 包含在 NoFilterGPT 訂閱中 |
| **Alternative Cloud**：其他公司的模型 | NoFilterGPT 訂閱 | 從你的 NoFilterGPT 餘額中扣除 |

<p align="center"><img src="images/models.png" width="640" alt="為你的電腦評分。"><br><sub><b>為你的電腦評分。</b> 模型以 10 分制評分，表示它有多適合你的電腦：執行速度、能用多大的模型、程式開發工具、新舊和受歡迎程度。</sub></p>

<a id="your-files-stay-yours"></a>
## 你的檔案由你作主

- **先讀後改。** 模型沒有看過內容的現有檔案，絕不會被它覆寫。
- **不碰你的機密。** 它的檔案工具不會開啟或修改 `.env` 檔、私密金鑰等。你可以在 `.nofiltergpt-protected` 中加入自己的檔名。
- **無法復原的指令會先問你**，例如刪除資料夾、格式化磁碟，或下載程式並執行。
- **復原會把檔案還原**到執行之前的樣子；如果期間有別人改過檔案，它會告訴你。

這是安全網，不是牢籠：指令以你的權限執行，復原只涵蓋代理對檔案的更動，不涵蓋指令造成的結果。

<a id="what-it-connects-to"></a>
## 它會連線到哪裡

下載版應用程式會告訴我們的伺服器它正在開啟，以及代理是否在工作，以便我們準備足夠的伺服器。它傳送一個每天更換的隨機編號、系統類型和版本號。它絕不會說明你在做什麼，也不與你的帳號連結，離線模式會將其關閉。登入後，我們還會記錄你的應用程式版本、系統類型、上次使用時間以及雲端模型的用量。使用本機模型並開啟離線模式時，你的對話和檔案都留在自己的電腦上。它可能連線的所有位址列在[英文 README](../README.md#what-it-connects-to) 中。

## 授權條款

程式碼採用 [MIT 授權](../LICENSE)。NoFilterGPT 的名稱和掛鎖標誌不包含在內。英文版 [README](../README.md) 一律是最新的。
