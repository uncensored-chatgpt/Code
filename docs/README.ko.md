<p align="center"><img src="images/logo.svg" width="176" alt="NoFilterGPT Code 로고: 열린 자물쇠"></p>

<h1 align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="images/wordmark-dark.svg"><img src="images/wordmark-light.svg" width="560" alt="NoFilterGPT Code"></picture></h1>

<p align="center"><b>자체 창에서 실행되는 코딩 에이전트. Windows와 Mac 지원.</b><br>
내 컴퓨터의 모델로 계정 없이 무료로 실행하거나,<br>
로그인해서 클라우드의 무검열 모델을 사용하세요. 키도, <code>.env</code>도, 설정도 필요 없습니다.</p>

<p align="center">
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Windows"></a>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code.dmg"><img src="https://img.shields.io/badge/Download-Mac-ff3860?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Mac"></a>
</p>

<p align="center"><a href="../README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.zh-TW.md">繁體中文</a> · <a href="README.ja.md">日本語</a> · <b>한국어</b> · <a href="README.fr.md">Français</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a></p>

<p align="center"><a href="https://nofiltergpt.com">웹사이트</a> · <a href="#quick-start">빠른 시작</a> · <a href="#what-it-does">할 수 있는 일</a> · <a href="#models">모델</a> · <a href="#your-files-stay-yours">파일은 당신의 것</a> · <a href="#what-it-connects-to">연결하는 곳</a> · <a href="https://nofiltergpt.com/changelog#code">변경 기록</a> · <a href="../CONTRIBUTING.md">기여하기</a></p>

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
> 에이전트는 사용자의 권한으로 컴퓨터에서 실제 명령을 실행합니다. 되돌릴 수 없는 명령은 먼저 물어보지만, 이는 안전망일 뿐 보장은 아닙니다. 허용하기 전에 내용을 읽고, 중요한 작업은 Git으로 관리하세요.

<p align="center"><img src="images/app-window.png" alt="NoFilterGPT Code: 왼쪽은 에이전트와의 대화, 오른쪽은 방금 만든 페이지"></p>

원하는 것을 평소 말로 설명하세요. 프로젝트를 읽고, 파일을 쓰고 고치고, 명령을 실행하고, 결과를 열어 확인한 뒤 잘못된 부분을 고칩니다. 모든 단계를 볼 수 있고, 파일 변경은 되돌릴 수 있습니다.

앱 화면은 영어이지만 에이전트에게는 한국어로 말할 수 있습니다. 얼마나 잘 통하는지는 모델에 따라 다릅니다.

<a id="quick-start"></a>
## 빠른 시작

발급받을 키도, 채워 넣을 `.env`도, 수정할 설정 파일도 없습니다.

**Windows**

1. [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)(x64)를 설치합니다.
2. `git clone https://github.com/uncensored-chatgpt/NoFilterCode.git`
3. 폴더를 열고 **`build.cmd`** 를 더블클릭합니다. 첫 빌드에서는 필요한 패키지와 모델 엔진을 내려받은 다음 앱이 열립니다.

**Mac**

Apple 실리콘, macOS 15 이상, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), Xcode 명령줄 도구(`xcode-select --install`)가 필요합니다.

```bash
git clone https://github.com/uncensored-chatgpt/NoFilterCode.git
cd NoFilterCode/mac
./build.sh
open "out/NoFilterGPT Code.app"
```

**그다음 모델을 고릅니다**

- **내 컴퓨터에서:** 모델 목록을 열고 **Run a model on your own PC** 를 누른 뒤 맞는 모델을 내려받습니다. 계정은 필요 없습니다.
- **클라우드에서:** **Sign in** 을 누릅니다. 브라우저에서 [nofiltergpt.com](https://nofiltergpt.com)이 열리면 승인하면 끝입니다.

<a id="what-it-does"></a>
## 할 수 있는 일

| | |
|---|---|
| **프로젝트 만들기와 수정** | 선택한 폴더에서 파일을 읽고, 찾고, 쓰고, 고치며, 진행 상황을 볼 수 있는 작업 목록을 유지합니다. |
| **명령 실행** | Windows에서는 PowerShell, Mac에서는 zsh를 사용하며 출력이 대화에 실시간으로 표시됩니다. |
| **스스로 결과 확인** | 대화 옆에 페이지를 열고, 스크린샷을 찍고, 브라우저 오류를 읽어 고칩니다. |
| **실행 취소** | 실행할 때마다 생긴 파일 변경을 모두 되돌릴 수 있습니다. |
| **계속 작업** | 작업 중에도 다음 요청을 입력하면 차례를 기다립니다. 끝나거나 답이 필요하면 알려 줍니다. |
| **터미널 없이 Git** | 변경 내용 보기, 버전 저장, 브랜치 전환, 기록 보기가 가능합니다. |
| **오프라인 모드** | 스위치 하나로 이 컴퓨터(또는 내 네트워크)의 모델과 도구만 사용합니다. |
| **미니 도구** | 설명만 하면 작은 도구가 만들어지고, 앱 안의 버튼이 됩니다. |
| **필요할 때는 웹도** | 검색하고, 페이지를 읽고, 만드는 사이트에 쓸 무료 사진과 동영상을 찾습니다. |

<p align="center"><img src="images/browser.png" alt="전용 브라우저."><br><sub><b>전용 브라우저.</b> 채팅 옆에서 웹사이트를 열고, 클릭하고, 입력하고, 읽습니다. 그 과정을 지켜볼 수 있습니다.</sub></p>

<a id="models"></a>
## 모델

| 실행 위치 | 필요한 것 | 비용 |
|---|---|---|
| **내 컴퓨터**, 앱에 포함된 엔진([llama.cpp](https://github.com/ggml-org/llama.cpp)) 사용 | 앱 안에서 내려받는 모델 파일 | 무료 |
| **내 컴퓨터**, [Ollama](https://ollama.com) 사용 | 없음. 모델이 목록에 표시됩니다 | 무료 |
| **내 서버** | 설정에 주소 입력. OpenAI 채팅 형식을 지원하면 됩니다 | 무료 |
| **NoFilterGPT 클라우드** | 로그인 | NoFilterGPT 구독에 포함 |
| **Alternative Cloud**: 다른 회사의 모델 | NoFilterGPT 구독 | NoFilterGPT 잔액에서 결제 |

<p align="center"><img src="images/models.png" width="640" alt="내 컴퓨터에 맞는 점수."><br><sub><b>내 컴퓨터에 맞는 점수.</b> 모델이 내 컴퓨터에 얼마나 잘 맞는지 10점 만점으로 보여 줍니다. 속도, 쓸 수 있는 크기, 코딩 도구, 최신 여부, 인기를 반영합니다.</sub></p>

<a id="your-files-stay-yours"></a>
## 파일은 당신의 것

- **바꾸기 전에 읽습니다.** 모델이 내용을 보지 않은 기존 파일은 절대 덮어쓰지 않습니다.
- **비밀 정보는 건드리지 않습니다.** 파일 도구는 `.env` 파일이나 개인 키 등을 열거나 바꾸지 않습니다. `.nofiltergpt-protected`에 직접 이름을 추가할 수 있습니다.
- **되돌릴 수 없는 명령은 먼저 물어봅니다.** 폴더 삭제, 드라이브 포맷, 프로그램을 내려받아 실행하는 경우 등입니다.
- **실행 취소는 파일을** 실행 전 상태로 돌려놓고, 그사이 다른 누군가가 파일을 바꿨다면 알려 줍니다.

이것은 안전망이지 울타리가 아닙니다. 명령은 사용자의 권한으로 실행되며, 실행 취소는 에이전트의 파일 변경에만 적용되고 명령이 한 일에는 적용되지 않습니다.

<a id="what-it-connects-to"></a>
## 연결하는 곳

다운로드한 앱은 서버를 충분히 운영할 수 있도록 앱이 열려 있다는 것과 에이전트가 작업 중인지를 저희 서버에 알립니다. 매일 바뀌는 임의의 번호, 운영 체제, 버전을 함께 보냅니다. 무슨 작업을 하는지는 보내지 않고, 계정과도 연결하지 않습니다. 오프라인 모드에서는 보내지 않습니다. 로그인하면 앱 버전, 운영 체제, 마지막 사용 시각, 클라우드 모델 사용량도 계정에 기록합니다. 로컬 모델과 오프라인 모드를 사용하면 대화와 파일이 컴퓨터 안에만 남습니다. 연결할 수 있는 모든 주소는 [영어 README](../README.md#what-it-connects-to)에 있습니다.

## 라이선스

코드는 [MIT 라이선스](../LICENSE)를 따릅니다. NoFilterGPT 이름과 자물쇠 로고는 포함되지 않습니다. 가장 최신 내용은 영어 [README](../README.md)에 있습니다.
