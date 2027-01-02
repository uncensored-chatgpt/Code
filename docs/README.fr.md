<p align="center"><img src="images/logo.svg" width="176" alt="Logo de NoFilterGPT Code : un cadenas ouvert"></p>

<h1 align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="images/wordmark-dark.svg"><img src="images/wordmark-light.svg" width="560" alt="NoFilterGPT Code"></picture></h1>

<p align="center"><b>Un agent de programmation avec sa propre fenêtre, pour Windows et Mac.</b><br>
Utilisez-le avec un modèle sur votre ordinateur, gratuitement et sans compte,<br>
ou connectez-vous pour utiliser des modèles non censurés dans le cloud. Ni clé, ni <code>.env</code>, ni configuration.</p>

<p align="center">
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code-Setup.exe"><img src="https://img.shields.io/badge/Download-Windows-ff3860?labelColor=1d1d20&amp;logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCIgZmlsbD0iI2ZmZiI%2BPHBhdGggZD0iTTMgNS42IDEwLjQgNC41djdIM3pNMTEuNCA0LjQgMjEgM3Y4LjVoLTkuNnpNMyAxMi41aDcuNHY3TDMgMTguNHpNMTEuNCAxMi41SDIxVjIxbC05LjYtMS40eiIvPjwvc3ZnPg%3D%3D&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Windows"></a>
<a href="https://github.com/uncensored-chatgpt/NoFilterCode/releases/latest/download/NoFilterGPT-Code.dmg"><img src="https://img.shields.io/badge/Download-Mac-ff3860?labelColor=1d1d20&amp;logo=apple&amp;logoColor=white&amp;style=for-the-badge" alt="Download for Mac"></a>
</p>

<p align="center"><a href="../README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.zh-TW.md">繁體中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <b>Français</b> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a></p>

<p align="center"><a href="https://nofiltergpt.com">Site web</a> · <a href="#quick-start">Démarrage rapide</a> · <a href="#what-it-does">Ce qu'il fait</a> · <a href="#models">Modèles</a> · <a href="#your-files-stay-yours">Vos fichiers restent à vous</a> · <a href="#what-it-connects-to">À quoi il se connecte</a> · <a href="https://nofiltergpt.com/changelog#code">Nouveautés</a> · <a href="../CONTRIBUTING.md">Contribuer</a></p>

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
> L'agent exécute de vraies commandes sur votre ordinateur, avec vos droits. Il demande avant celles qu'on ne peut pas annuler, mais c'est un filet de sécurité, pas une garantie. Lisez avant d'autoriser, et gardez votre travail important dans Git.

<p align="center"><img src="images/app-window.png" alt="NoFilterGPT Code : à gauche la discussion avec l'agent, à droite la page qu'il vient de créer"></p>

Dites ce que vous voulez avec vos propres mots. Il lit votre projet, écrit et modifie les fichiers, lance des commandes, ouvre le résultat, le regarde et corrige ce qui ne va pas. Vous voyez chaque étape et pouvez annuler ses modifications de fichiers.

L'application est en anglais, mais vous pouvez écrire à l'agent en français ; la qualité dépend du modèle.

<a id="quick-start"></a>
## Démarrage rapide

Aucune clé à obtenir, aucun `.env` à remplir, aucun fichier de configuration à modifier.

**Windows**

1. Installez le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) (x64).
2. `git clone https://github.com/uncensored-chatgpt/NoFilterCode.git`
3. Ouvrez le dossier et double-cliquez sur **`build.cmd`**. La première compilation télécharge les paquets et le moteur de modèles, puis l'application s'ouvre.

**Mac**

Il faut une puce Apple, macOS 15 ou plus récent, le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) et les outils en ligne de commande de Xcode (`xcode-select --install`).

```bash
git clone https://github.com/uncensored-chatgpt/NoFilterCode.git
cd NoFilterCode/mac
./build.sh
open "out/NoFilterGPT Code.app"
```

**Ensuite, choisissez un modèle**

- **Sur votre ordinateur :** ouvrez la liste des modèles, cliquez sur **Run a model on your own PC** et téléchargez celui qui convient. Aucun compte nécessaire.
- **Dans le cloud :** cliquez sur **Sign in**. Votre navigateur ouvre [nofiltergpt.com](https://nofiltergpt.com), vous acceptez, c'est fait.

<a id="what-it-does"></a>
## Ce qu'il fait

| | |
|---|---|
| **Crée et modifie des projets** | Lit, cherche, écrit et modifie des fichiers dans le dossier de votre choix, avec une liste de tâches que vous pouvez suivre. |
| **Lance des commandes** | PowerShell sous Windows, zsh sur Mac, avec la sortie en direct dans la discussion. |
| **Regarde son propre travail** | Ouvre votre page à côté de la discussion, prend des captures d'écran, lit les erreurs du navigateur et les corrige. |
| **Annuler** | Les modifications de fichiers de chaque exécution peuvent être annulées. |
| **Continue de travailler** | Écrivez la demande suivante pendant qu'il travaille, elle attend son tour. Une notification vous prévient quand il a fini ou a besoin d'une réponse. |
| **Git sans terminal** | Voir les changements, enregistrer des versions, changer de branche, parcourir l'historique. |
| **Mode hors ligne** | Un seul bouton, et seuls les modèles et outils de cet ordinateur (ou de votre réseau) sont utilisés. |
| **Mini-outils** | De petits outils que vous créez en les décrivant. Ils deviennent des boutons dans l'application. |
| **Le web, au besoin** | Cherche, lit des pages et trouve des images et vidéos gratuites pour les sites qu'il crée. |

<p align="center"><img src="images/browser.png" alt="Son propre navigateur."><br><sub><b>Son propre navigateur.</b> Il ouvre des sites à côté de la discussion, clique, écrit et lit, sous vos yeux.</sub></p>

<a id="models"></a>
## Modèles

| Où il tourne | Ce qu'il faut | Prix |
|---|---|---|
| **Votre ordinateur**, avec le moteur fourni ([llama.cpp](https://github.com/ggml-org/llama.cpp)) | Un fichier de modèle, à télécharger dans l'application | Gratuit |
| **Votre ordinateur**, avec [Ollama](https://ollama.com) | Rien : ses modèles apparaissent dans la liste | Gratuit |
| **Votre propre serveur** | Son adresse, dans les réglages. Tout ce qui parle le format de discussion d'OpenAI fonctionne | Gratuit |
| **Cloud NoFilterGPT** | Se connecter | Inclus dans un abonnement NoFilterGPT |
| **Alternative Cloud** : modèles d'autres entreprises | Un abonnement NoFilterGPT | Payé avec votre solde NoFilterGPT |

<p align="center"><img src="images/models.png" width="640" alt="Une note pour votre ordinateur."><br><sub><b>Une note pour votre ordinateur.</b> Les modèles reçoivent une note sur 10 qui dit à quel point ils conviennent à votre ordinateur : vitesse, taille possible, outils de code, nouveauté et popularité.</sub></p>

<a id="your-files-stay-yours"></a>
## Vos fichiers restent à vous

- **Il lit avant de remplacer.** Un modèle n'écrase jamais un fichier existant dont il n'a pas vu le contenu.
- **Il ne touche pas à vos secrets.** Ses outils de fichiers n'ouvrent ni ne modifient les fichiers `.env`, les clés privées, etc. Ajoutez vos propres noms dans `.nofiltergpt-protected`.
- **Il demande avant les commandes irréversibles**, comme supprimer des dossiers, formater un disque ou télécharger un programme et le lancer.
- **Annuler remet les fichiers** comme ils étaient avant l'exécution, et vous prévient si quelqu'un d'autre en a modifié un entre-temps.

C'est un filet de sécurité, pas une cage : les commandes s'exécutent avec vos droits, et l'annulation couvre les modifications de fichiers de l'agent, pas ce qu'une commande a fait.

<a id="what-it-connects-to"></a>
## À quoi il se connecte

L'application téléchargée signale à notre serveur qu'elle est ouverte et si l'agent travaille, pour que nous ayons assez de serveurs. Elle envoie un nombre aléatoire qui change chaque jour, le système et la version. Elle ne dit jamais sur quoi vous travaillez, ce n'est pas lié à votre compte, et le mode hors ligne le désactive. Si vous êtes connecté, nous enregistrons aussi la version de votre application, le système, sa dernière utilisation et votre usage de nos modèles cloud. Avec un modèle local et le mode hors ligne, vos discussions et fichiers restent sur votre ordinateur. Tout ce à quoi elle peut se connecter est listé dans le [README anglais](../README.md#what-it-connects-to).

## Licence

Le code est sous [licence MIT](../LICENSE). Le nom NoFilterGPT et le logo au cadenas n'en font pas partie. Le [README anglais](../README.md) est toujours le plus à jour.
