<p align="center"><img src="images/logo.svg" width="176" alt="Logotipo de NoFilterGPT Code: un candado abierto"></p>

<h1 align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="images/wordmark-dark.svg"><img src="images/wordmark-light.svg" width="560" alt="NoFilterGPT Code"></picture></h1>

<p align="center"><b>Un agente de programación con su propia ventana, para Windows y Mac.</b><br>
Úsalo con un modelo en tu propio ordenador, gratis y sin cuenta,<br>
o inicia sesión y usa modelos sin censura en la nube. Sin clave, sin <code>.env</code>, sin configuración.</p>

<p align="center">
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Windows"></a>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code.dmg"><img src="https://img.shields.io/badge/Download-Mac-ff3860?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Mac"></a>
</p>

<p align="center"><a href="../README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.zh-TW.md">繁體中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.fr.md">Français</a> · <b>Español</b> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a></p>

<p align="center"><a href="https://nofiltergpt.com">Sitio web</a> · <a href="#quick-start">Inicio rápido</a> · <a href="#what-it-does">Qué hace</a> · <a href="#models">Modelos</a> · <a href="#your-files-stay-yours">Tus archivos siguen siendo tuyos</a> · <a href="#what-it-connects-to">A qué se conecta</a> · <a href="https://nofiltergpt.com/changelog#code">Novedades</a> · <a href="../CONTRIBUTING.md">Contribuir</a></p>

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
> El agente ejecuta comandos reales en tu ordenador, con tus permisos. Pregunta antes de los que no se pueden deshacer, pero es una red de seguridad, no una garantía. Lee antes de permitir y guarda en Git el trabajo que te importa.

<p align="center"><img src="images/app-window.png" alt="NoFilterGPT Code: a la izquierda el chat con el agente, a la derecha la página que acaba de crear"></p>

Di lo que quieres con tus propias palabras. Lee tu proyecto, escribe y edita los archivos, ejecuta comandos, abre el resultado, lo mira y corrige lo que está mal. Ves cada paso y puedes deshacer sus cambios en los archivos.

La aplicación está en inglés, pero puedes escribirle al agente en español; lo bien que funcione depende del modelo.

<a id="quick-start"></a>
## Inicio rápido

No hay que conseguir ninguna clave, rellenar ningún `.env` ni editar ningún archivo de configuración.

**Windows**

1. Instala el [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) (x64).
2. `git clone https://github.com/uncensored-chatgpt/NoFilterCode.git`
3. Abre la carpeta y haz doble clic en **`build.cmd`**. La primera compilación descarga los paquetes y el motor de modelos, y después se abre la aplicación.

**Mac**

Necesitas un chip de Apple, macOS 15 o posterior, el [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) y las herramientas de línea de comandos de Xcode (`xcode-select --install`).

```bash
git clone https://github.com/uncensored-chatgpt/NoFilterCode.git
cd NoFilterCode/mac
./build.sh
open "out/NoFilterGPT Code.app"
```

**Después elige un modelo**

- **En tu ordenador:** abre la lista de modelos, pulsa **Run a model on your own PC** y descarga uno que encaje. No hace falta cuenta.
- **En la nube:** pulsa **Sign in**. Tu navegador abre [nofiltergpt.com](https://nofiltergpt.com), aceptas y listo.

<a id="what-it-does"></a>
## Qué hace

| | |
|---|---|
| **Crea y edita proyectos** | Lee, busca, escribe y edita archivos en la carpeta que elijas, con una lista de tareas que puedes seguir. |
| **Ejecuta comandos** | PowerShell en Windows y zsh en Mac, con la salida en directo en el chat. |
| **Mira su propio trabajo** | Abre tu página junto al chat, hace capturas de pantalla, lee los errores del navegador y los corrige. |
| **Deshacer** | Los cambios en archivos de cada ejecución se pueden deshacer. |
| **Sigue trabajando** | Escribe la siguiente petición mientras está ocupado y esperará su turno. Una notificación te avisa cuando termina o necesita una respuesta. |
| **Git sin terminal** | Mira los cambios, guarda versiones, cambia de rama y consulta el historial. |
| **Modo sin conexión** | Un interruptor, y solo se usan modelos y herramientas de este ordenador (o de tu propia red). |
| **Mini-herramientas** | Pequeñas herramientas que creas describiéndolas. Se convierten en botones en la aplicación. |
| **La web, cuando la necesita** | Busca, lee páginas y encuentra imágenes y vídeos gratuitos para los sitios que crea. |

<p align="center"><img src="images/browser.png" alt="Su propio navegador."><br><sub><b>Su propio navegador.</b> Abre sitios web junto al chat, hace clic, escribe y lee, mientras tú lo ves.</sub></p>

<a id="models"></a>
## Modelos

| Dónde se ejecuta | Qué necesitas | Precio |
|---|---|---|
| **Tu ordenador**, con el motor incluido ([llama.cpp](https://github.com/ggml-org/llama.cpp)) | Un archivo de modelo, que se descarga desde la aplicación | Gratis |
| **Tu ordenador**, con [Ollama](https://ollama.com) | Nada: sus modelos aparecen en la lista | Gratis |
| **Tu propio servidor** | Su dirección, en los ajustes. Sirve todo lo que hable el formato de chat de OpenAI | Gratis |
| **Nube de NoFilterGPT** | Iniciar sesión | Incluido en una suscripción a NoFilterGPT |
| **Alternative Cloud**: modelos de otras empresas | Una suscripción a NoFilterGPT | Se paga con tu saldo de NoFilterGPT |

<p align="center"><img src="images/models.png" width="640" alt="Una nota para tu ordenador."><br><sub><b>Una nota para tu ordenador.</b> Los modelos reciben una nota sobre 10 que dice lo bien que encajan en tu ordenador: velocidad, tamaño posible, herramientas de código, novedad y popularidad.</sub></p>

<a id="your-files-stay-yours"></a>
## Tus archivos siguen siendo tuyos

- **Lee antes de reemplazar.** Un modelo nunca sobrescribe un archivo existente cuyo contenido no ha visto.
- **No toca tus secretos.** Sus herramientas de archivos no abren ni cambian archivos `.env`, claves privadas y similares. Añade tus propios nombres en `.nofiltergpt-protected`.
- **Pregunta antes de los comandos que no se pueden deshacer**, como borrar carpetas, formatear discos o descargar un programa y ejecutarlo.
- **Deshacer devuelve los archivos** a como estaban antes de la ejecución y te avisa si alguien más cambió uno mientras tanto.

Es una red de seguridad, no una jaula: los comandos se ejecutan con tus permisos, y deshacer cubre los cambios del agente en los archivos, no lo que hizo un comando.

<a id="what-it-connects-to"></a>
## A qué se conecta

La aplicación descargada avisa a nuestro servidor de que está abierta y de si el agente está trabajando, para que tengamos suficientes servidores. Envía un número aleatorio que cambia cada día, el sistema y la versión. Nunca dice en qué trabajas, no está vinculado a tu cuenta y el modo sin conexión lo desactiva. Si has iniciado sesión, también registramos la versión de tu aplicación, el sistema, cuándo la usaste por última vez y cuánto usas nuestros modelos en la nube. Con un modelo local y el modo sin conexión, tus chats y archivos se quedan en tu ordenador. Todo a lo que puede conectarse está en el [README en inglés](../README.md#what-it-connects-to).

## Licencia

El código tiene [licencia MIT](../LICENSE). El nombre NoFilterGPT y el logotipo del candado no forman parte de ella. El [README en inglés](../README.md) es siempre el más actual.
