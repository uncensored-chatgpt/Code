<p align="center"><img src="images/logo.svg" width="176" alt="NoFilterGPT Code のロゴ：開いた南京錠"></p>

<h1 align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="images/wordmark-dark.svg"><img src="images/wordmark-light.svg" width="560" alt="NoFilterGPT Code"></picture></h1>

<p align="center"><b>専用ウィンドウで動くコーディングエージェント。Windows と Mac に対応。</b><br>
自分のパソコンのモデルなら、無料・アカウント不要。<br>
サインインすれば、クラウドの無検閲モデルも使えます。キーも <code>.env</code> も設定も不要です。</p>

<p align="center">
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Windows"></a>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code.dmg"><img src="https://img.shields.io/badge/Download-Mac-ff3860?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Mac"></a>
</p>

<p align="center"><a href="../README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.zh-TW.md">繁體中文</a> · <b>日本語</b> · <a href="README.ko.md">한국어</a> · <a href="README.fr.md">Français</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a></p>

<p align="center"><a href="https://nofiltergpt.com">公式サイト</a> · <a href="#quick-start">クイックスタート</a> · <a href="#what-it-does">できること</a> · <a href="#models">モデル</a> · <a href="#your-files-stay-yours">ファイルはあなたのもの</a> · <a href="#what-it-connects-to">接続先</a> · <a href="https://nofiltergpt.com/changelog#code">更新履歴</a> · <a href="../CONTRIBUTING.md">開発に参加</a></p>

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
> エージェントは、あなたの権限で、あなたのパソコン上で実際のコマンドを実行します。元に戻せないコマンドの前には確認しますが、これは安全網であり、保証ではありません。許可する前に内容を読み、大切な作業は Git で管理してください。

<p align="center"><img src="images/app-window.png" alt="NoFilterGPT Code：左がエージェントとのチャット、右が作成されたばかりのページ"></p>

作りたいものを自分の言葉で伝えてください。プロジェクトを読み、ファイルを書いて編集し、コマンドを実行し、結果を開いて確認し、おかしな点を直します。すべての手順を見ることができ、ファイルへの変更は取り消せます。

アプリの画面は英語ですが、エージェントには日本語で話しかけられます。どれだけうまく通じるかはモデルによります。

<a id="quick-start"></a>
## クイックスタート

キーの取得も、`.env` の記入も、設定ファイルの編集も必要ありません。

**Windows**

1. [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（x64）をインストールします。
2. `git clone https://github.com/uncensored-chatgpt/NoFilterCode.git`
3. フォルダーを開き、**`build.cmd`** をダブルクリックします。初回のビルドでは必要なパッケージとモデル用エンジンがダウンロードされ、その後アプリが開きます。

**Mac**

Apple シリコン、macOS 15 以降、[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)、Xcode のコマンドラインツール（`xcode-select --install`）が必要です。

```bash
git clone https://github.com/uncensored-chatgpt/NoFilterCode.git
cd NoFilterCode/mac
./build.sh
open "out/NoFilterGPT Code.app"
```

**次にモデルを選びます**

- **自分のパソコンで：** モデル一覧を開き、**Run a model on your own PC** を押して、合うものをダウンロードします。アカウントは不要です。
- **クラウドで：** **Sign in** を押します。ブラウザーで [nofiltergpt.com](https://nofiltergpt.com) が開くので、承認すれば完了です。

<a id="what-it-does"></a>
## できること

| | |
|---|---|
| **プロジェクトの作成と編集** | 選んだフォルダーの中でファイルを読み、検索し、書き、編集します。進み具合がわかるタスク一覧も表示します。 |
| **コマンドの実行** | Windows では PowerShell、Mac では zsh。出力はチャットにリアルタイムで表示されます。 |
| **自分の成果を確認** | チャットの横でページを開き、スクリーンショットを撮り、ブラウザーのエラーを読んで直します。 |
| **取り消し** | 実行ごとのファイルの変更は、すべて元に戻せます。 |
| **作業を続ける** | 作業中でも次の依頼を入力でき、順番に処理されます。終わったときや返事が必要なときは通知します。 |
| **ターミナルなしで Git** | 変更の確認、バージョンの保存、ブランチの切り替え、履歴の閲覧ができます。 |
| **オフラインモード** | スイッチひとつで、このパソコン（または自分のネットワーク）のモデルとツールだけを使います。 |
| **ミニツール** | 説明するだけで小さなツールを作れます。アプリのボタンとして使えます。 |
| **必要なときはウェブも** | 検索し、ページを読み、作っているサイト用の無料の画像や動画を探します。 |

<p align="center"><img src="images/browser.png" alt="専用ブラウザー。"><br><sub><b>専用ブラウザー。</b> チャットの横でウェブサイトを開き、クリックし、入力し、読みます。その様子はすべて見られます。</sub></p>

<a id="models"></a>
## モデル

| 実行する場所 | 必要なもの | 料金 |
|---|---|---|
| **自分のパソコン**：アプリ付属のエンジン（[llama.cpp](https://github.com/ggml-org/llama.cpp)） | モデルファイル（アプリ内でダウンロード） | 無料 |
| **自分のパソコン**：[Ollama](https://ollama.com) | なし。モデルは一覧に表示されます | 無料 |
| **自分のサーバー** | 設定でアドレスを入力。OpenAI のチャット形式に対応していれば使えます | 無料 |
| **NoFilterGPT クラウド** | サインイン | NoFilterGPT のサブスクリプションに含まれます |
| **Alternative Cloud**：他社のモデル | NoFilterGPT のサブスクリプション | NoFilterGPT の残高から支払い |

<p align="center"><img src="images/models.png" width="640" alt="あなたのパソコンとの相性スコア。"><br><sub><b>あなたのパソコンとの相性スコア。</b> モデルがあなたのパソコンにどれだけ合うかを 10 点満点で示します。速さ、使えるサイズ、コーディングツール、新しさ、人気をもとにしています。</sub></p>

<a id="your-files-stay-yours"></a>
## ファイルはあなたのもの

- **置き換える前に読みます。** 中身を見ていない既存のファイルをモデルが上書きすることはありません。
- **秘密の情報には触れません。** ファイル用のツールは `.env` や秘密鍵などを開いたり変更したりしません。`.nofiltergpt-protected` に自分のファイル名を追加できます。
- **元に戻せないコマンドの前に確認します。** フォルダーの削除、ドライブのフォーマット、プログラムをダウンロードして実行する場合などです。
- **取り消すと、ファイルは実行前の状態に戻ります。** その間に誰かがファイルを変更していれば、お知らせします。

これは安全網であって、檻ではありません。コマンドはあなたの権限で実行され、取り消せるのはエージェントによるファイルの変更だけです。コマンドが行ったことは対象外です。

<a id="what-it-connects-to"></a>
## 接続先

ダウンロード版のアプリは、必要なサーバーの数を把握するため、アプリが開いていることとエージェントが作業中かどうかを当社のサーバーに知らせます。送るのは毎日変わるランダムな番号、OS の種類、バージョンだけです。何の作業をしているかは送らず、アカウントとも結び付けません。オフラインモードで止められます。サインインしている場合は、アプリのバージョン、OS の種類、最後に使った日時、クラウドモデルの使用量もアカウントに記録します。ローカルモデルとオフラインモードを使えば、チャットもファイルもパソコンの中に残ります。接続する可能性のある相手はすべて[英語の README](../README.md#what-it-connects-to) に記載しています。

## ライセンス

コードは [MIT ライセンス](../LICENSE)です。NoFilterGPT の名前と南京錠のロゴは含まれません。最新の内容は英語の [README](../README.md) にあります。
