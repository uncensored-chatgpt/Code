<p align="center"><img src="images/logo.svg" width="176" alt="Логотип NoFilterGPT Code: открытый навесной замок"></p>

<h1 align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="images/wordmark-dark.svg"><img src="images/wordmark-light.svg" width="560" alt="NoFilterGPT Code"></picture></h1>

<p align="center"><b>ИИ-агент для программирования в собственном окне, для Windows и Mac.</b><br>
Работает с моделью на вашем компьютере, бесплатно и без аккаунта,<br>
а после входа — с моделями без цензуры в облаке. Без ключей, без <code>.env</code>, без настройки.</p>

<p align="center">
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Windows"></a>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code.dmg"><img src="https://img.shields.io/badge/Download-Mac-ff3860?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Mac"></a>
</p>

<p align="center"><a href="../README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.zh-TW.md">繁體中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.fr.md">Français</a> · <a href="README.es.md">Español</a> · <b>Русский</b> · <a href="README.uk.md">Українська</a></p>

<p align="center"><a href="https://nofiltergpt.com">Сайт</a> · <a href="#quick-start">Быстрый старт</a> · <a href="#what-it-does">Что он умеет</a> · <a href="#models">Модели</a> · <a href="#your-files-stay-yours">Ваши файлы остаются вашими</a> · <a href="#what-it-connects-to">К чему он подключается</a> · <a href="https://nofiltergpt.com/changelog#code">Что нового</a> · <a href="../CONTRIBUTING.md">Участие в разработке</a></p>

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
> Агент выполняет настоящие команды на вашем компьютере с вашими правами. Перед необратимыми командами он спрашивает разрешение, но это страховка, а не гарантия. Читайте, прежде чем разрешить, и храните важную работу в Git.

<p align="center"><img src="images/app-window.png" alt="NoFilterGPT Code: слева чат с агентом, справа только что созданная им страница"></p>

Скажите своими словами, что вам нужно. Он читает проект, пишет и правит файлы, выполняет команды, открывает результат, смотрит на него и исправляет ошибки. Вы видите каждый шаг и можете отменить его изменения в файлах.

Интерфейс приложения на английском, но писать агенту можно по-русски; насколько хорошо он поймёт, зависит от модели.

<a id="quick-start"></a>
## Быстрый старт

Не нужно получать ключ, заполнять `.env` или править файл настроек.

**Windows**

1. Установите [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (x64).
2. `git clone https://github.com/uncensored-chatgpt/NoFilterCode.git`
3. Откройте папку и дважды щёлкните **`build.cmd`**. Первая сборка скачает пакеты и движок для моделей, после чего приложение откроется.

**Mac**

Нужны процессор Apple, macOS 15 или новее, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) и инструменты командной строки Xcode (`xcode-select --install`).

```bash
git clone https://github.com/uncensored-chatgpt/NoFilterCode.git
cd NoFilterCode/mac
./build.sh
open "out/NoFilterGPT Code.app"
```

**Затем выберите модель**

- **На своём компьютере:** откройте список моделей, нажмите **Run a model on your own PC** и скачайте подходящую. Аккаунт не нужен.
- **В облаке:** нажмите **Sign in**. В браузере откроется [nofiltergpt.com](https://nofiltergpt.com), подтвердите вход — и всё.

<a id="what-it-does"></a>
## Что он умеет

| | |
|---|---|
| **Создаёт и правит проекты** | Читает, ищет, пишет и правит файлы в выбранной вами папке и ведёт список задач, за которым можно следить. |
| **Выполняет команды** | PowerShell в Windows, zsh на Mac; вывод сразу виден в чате. |
| **Смотрит на свою работу** | Открывает страницу рядом с чатом, делает снимки экрана, читает ошибки браузера и исправляет их. |
| **Отмена** | Изменения файлов после каждого запуска можно отменить. |
| **Продолжает работать** | Напишите следующий запрос, пока он занят, и запрос дождётся своей очереди. Уведомление сообщит, когда всё готово или нужен ответ. |
| **Git без терминала** | Смотрите изменения, сохраняйте версии, переключайте ветки, листайте историю. |
| **Автономный режим** | Один переключатель, и используются только модели и инструменты на этом компьютере (или в вашей сети). |
| **Мини-инструменты** | Небольшие инструменты, которые вы создаёте описанием. Они становятся кнопками в приложении. |
| **Интернет, когда нужен** | Ищет, читает страницы и находит бесплатные картинки и видео для сайтов, которые создаёт. |

<p align="center"><img src="images/browser.png" alt="Собственный браузер."><br><sub><b>Собственный браузер.</b> Он открывает сайты рядом с чатом, нажимает, печатает и читает, а вы всё видите.</sub></p>

<a id="models"></a>
## Модели

| Где работает | Что нужно | Цена |
|---|---|---|
| **Ваш компьютер**, со встроенным движком ([llama.cpp](https://github.com/ggml-org/llama.cpp)) | Файл модели, скачивается прямо в приложении | Бесплатно |
| **Ваш компьютер**, с [Ollama](https://ollama.com) | Ничего: её модели сами появятся в списке | Бесплатно |
| **Ваш собственный сервер** | Его адрес в настройках. Подойдёт всё, что понимает формат чата OpenAI | Бесплатно |
| **Облако NoFilterGPT** | Войти | Входит в подписку NoFilterGPT |
| **Alternative Cloud**: модели других компаний | Подписка NoFilterGPT | Оплата с баланса NoFilterGPT |

<p align="center"><img src="images/models.png" width="640" alt="Оценка для вашего компьютера."><br><sub><b>Оценка для вашего компьютера.</b> Модели получают оценку до 10 баллов: насколько они подходят вашему компьютеру. Учитываются скорость, возможный размер, инструменты для кода, новизна и популярность.</sub></p>

<a id="your-files-stay-yours"></a>
## Ваши файлы остаются вашими

- **Сначала читает, потом заменяет.** Модель никогда не перезапишет существующий файл, содержимое которого не видела.
- **Не трогает секреты.** Файловые инструменты не открывают и не меняют файлы `.env`, закрытые ключи и подобное. Свои имена можно добавить в `.nofiltergpt-protected`.
- **Спрашивает перед необратимыми командами**: удаление папок, форматирование дисков, скачивание и запуск программ.
- **Отмена возвращает файлы** в состояние до запуска и предупреждает, если за это время их изменил кто-то другой.

Это страховка, а не клетка: команды выполняются с вашими правами, а отмена касается изменений файлов, сделанных агентом, но не того, что сделала команда.

<a id="what-it-connects-to"></a>
## К чему он подключается

Скачанное приложение сообщает нашему серверу, что оно открыто и работает ли агент, чтобы нам хватало серверов. Оно отправляет случайный номер, который меняется каждый день, систему и версию. Над чем вы работаете, оно не сообщает, с вашим аккаунтом это не связано, а автономный режим это отключает. Если вы вошли в аккаунт, мы также записываем версию приложения, систему, время последнего использования и объём использования наших облачных моделей. С локальной моделью и автономным режимом ваши чаты и файлы остаются на компьютере. Всё, к чему приложение может подключаться, перечислено в [английском README](../README.md#what-it-connects-to).

## Лицензия

Код распространяется по [лицензии MIT](../LICENSE). Название NoFilterGPT и логотип с замком в неё не входят. Самая свежая версия текста — [английский README](../README.md).
