<p align="center"><img src="images/logo.svg" width="176" alt="Логотип NoFilterGPT Code: відкритий навісний замок"></p>

<h1 align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="images/wordmark-dark.svg"><img src="images/wordmark-light.svg" width="560" alt="NoFilterGPT Code"></picture></h1>

<p align="center"><b>ШІ-агент для програмування у власному вікні, для Windows і Mac.</b><br>
Працює з моделлю на вашому комп'ютері, безкоштовно й без облікового запису,<br>
а після входу — з моделями без цензури у хмарі. Без ключів, без <code>.env</code>, без налаштувань.</p>

<p align="center">
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Windows"></a>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code.dmg"><img src="https://img.shields.io/badge/Download-Mac-ff3860?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Mac"></a>
</p>

<p align="center"><a href="../README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.zh-TW.md">繁體中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.fr.md">Français</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <b>Українська</b></p>

<p align="center"><a href="https://nofiltergpt.com">Сайт</a> · <a href="#quick-start">Швидкий старт</a> · <a href="#what-it-does">Що він уміє</a> · <a href="#models">Моделі</a> · <a href="#your-files-stay-yours">Ваші файли лишаються вашими</a> · <a href="#what-it-connects-to">До чого він під'єднується</a> · <a href="https://nofiltergpt.com/changelog#code">Що нового</a> · <a href="../CONTRIBUTING.md">Долучитися</a></p>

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
> Агент виконує справжні команди на вашому комп'ютері з вашими правами. Перед незворотними командами він питає дозволу, але це страховка, а не гарантія. Читайте, перш ніж дозволити, і зберігайте важливу роботу в Git.

<p align="center"><img src="images/app-window.png" alt="NoFilterGPT Code: ліворуч чат з агентом, праворуч щойно створена ним сторінка"></p>

Скажіть своїми словами, що вам потрібно. Він читає проєкт, пише й редагує файли, виконує команди, відкриває результат, дивиться на нього та виправляє помилки. Ви бачите кожен крок і можете скасувати його зміни у файлах.

Інтерфейс застосунку англійською, але писати агентові можна українською; наскільки добре він зрозуміє, залежить від моделі.

<a id="quick-start"></a>
## Швидкий старт

Не потрібно отримувати ключ, заповнювати `.env` чи редагувати файл налаштувань.

**Windows**

1. Встановіть [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (x64).
2. `git clone https://github.com/uncensored-chatgpt/NoFilterCode.git`
3. Відкрийте папку та двічі клацніть **`build.cmd`**. Перша збірка завантажить пакети й рушій для моделей, після чого застосунок відкриється.

**Mac**

Потрібні процесор Apple, macOS 15 або новіша, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) та інструменти командного рядка Xcode (`xcode-select --install`).

```bash
git clone https://github.com/uncensored-chatgpt/NoFilterCode.git
cd NoFilterCode/mac
./build.sh
open "out/NoFilterGPT Code.app"
```

**Потім виберіть модель**

- **На своєму комп'ютері:** відкрийте список моделей, натисніть **Run a model on your own PC** і завантажте відповідну. Обліковий запис не потрібен.
- **У хмарі:** натисніть **Sign in**. У браузері відкриється [nofiltergpt.com](https://nofiltergpt.com), підтвердьте вхід — і все.

<a id="what-it-does"></a>
## Що він уміє

| | |
|---|---|
| **Створює та редагує проєкти** | Читає, шукає, пише й редагує файли у вибраній вами папці та веде список завдань, за яким можна стежити. |
| **Виконує команди** | PowerShell у Windows, zsh на Mac; вивід одразу видно в чаті. |
| **Дивиться на свою роботу** | Відкриває сторінку поруч із чатом, робить знімки екрана, читає помилки браузера та виправляє їх. |
| **Скасування** | Зміни файлів після кожного запуску можна скасувати. |
| **Продовжує працювати** | Напишіть наступний запит, поки він зайнятий, і запит дочекається своєї черги. Сповіщення повідомить, коли все готово або потрібна відповідь. |
| **Git без термінала** | Переглядайте зміни, зберігайте версії, перемикайте гілки, гортайте історію. |
| **Автономний режим** | Один перемикач, і використовуються лише моделі та інструменти на цьому комп'ютері (або у вашій мережі). |
| **Міні-інструменти** | Невеликі інструменти, які ви створюєте описом. Вони стають кнопками в застосунку. |
| **Інтернет, коли потрібен** | Шукає, читає сторінки та знаходить безкоштовні зображення й відео для сайтів, які створює. |

<p align="center"><img src="images/browser.png" alt="Власний браузер."><br><sub><b>Власний браузер.</b> Він відкриває сайти поруч із чатом, натискає, друкує та читає, а ви все бачите.</sub></p>

<a id="models"></a>
## Моделі

| Де працює | Що потрібно | Ціна |
|---|---|---|
| **Ваш комп'ютер**, із вбудованим рушієм ([llama.cpp](https://github.com/ggml-org/llama.cpp)) | Файл моделі, завантажується просто в застосунку | Безкоштовно |
| **Ваш комп'ютер**, з [Ollama](https://ollama.com) | Нічого: її моделі самі з'являться у списку | Безкоштовно |
| **Ваш власний сервер** | Його адреса в налаштуваннях. Підійде все, що розуміє формат чату OpenAI | Безкоштовно |
| **Хмара NoFilterGPT** | Увійти | Входить до підписки NoFilterGPT |
| **Alternative Cloud**: моделі інших компаній | Підписка NoFilterGPT | Оплата з балансу NoFilterGPT |

<p align="center"><img src="images/models.png" width="640" alt="Оцінка для вашого комп'ютера."><br><sub><b>Оцінка для вашого комп'ютера.</b> Моделі отримують оцінку до 10 балів: наскільки вони підходять вашому комп'ютеру. Враховуються швидкість, можливий розмір, інструменти для коду, новизна та популярність.</sub></p>

<a id="your-files-stay-yours"></a>
## Ваші файли лишаються вашими

- **Спершу читає, потім замінює.** Модель ніколи не перезапише наявний файл, вмісту якого не бачила.
- **Не чіпає секретів.** Файлові інструменти не відкривають і не змінюють файли `.env`, закриті ключі тощо. Власні імена можна додати в `.nofiltergpt-protected`.
- **Питає перед незворотними командами**: видалення папок, форматування дисків, завантаження й запуск програм.
- **Скасування повертає файли** до стану перед запуском і попереджає, якщо за цей час їх змінив хтось інший.

Це страховка, а не клітка: команди виконуються з вашими правами, а скасування стосується змін файлів, зроблених агентом, але не того, що зробила команда.

<a id="what-it-connects-to"></a>
## До чого він під'єднується

Завантажений застосунок повідомляє нашому серверу, що він відкритий і чи працює агент, щоб нам вистачало серверів. Він надсилає випадковий номер, який змінюється щодня, систему та версію. Над чим ви працюєте, він не повідомляє, з вашим обліковим записом це не пов'язано, а автономний режим це вимикає. Якщо ви увійшли в обліковий запис, ми також записуємо версію застосунку, систему, час останнього використання та обсяг використання наших хмарних моделей. З локальною моделлю й автономним режимом ваші чати та файли лишаються на комп'ютері. Усе, до чого застосунок може під'єднуватися, перелічено в [англійському README](../README.md#what-it-connects-to).

## Ліцензія

Код поширюється за [ліцензією MIT](../LICENSE). Назва NoFilterGPT і логотип із замком до неї не входять. Найсвіжіша версія тексту — [англійський README](../README.md).
