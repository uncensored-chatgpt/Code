# Contributing

Thanks for wanting to help. Small, focused changes are the easiest to look at and the quickest to be merged.

## Build it

| | Windows | Mac |
|---|---|---|
| Needs | .NET 10 SDK | .NET 10 SDK, Xcode command line tools |
| Build | `build.cmd`, or `scripts\build.ps1` | `mac/build.sh` |
| Result | `winui\publish\NoFilterGPT Code.exe` | `mac/out/NoFilterGPT Code.app` |

Close the app before you build again. To try a change without touching your own chats and settings, point the app at an empty folder first:

```powershell
$env:NOFILTERGPT_DATA = "$env:TEMP\nofiltergpt-try"
& ".\winui\publish\NoFilterGPT Code.exe"
```

## Test it

Two sets need no model and finish in seconds:

```powershell
.\scripts\run-tests.ps1 read_first
.\scripts\run-tests.ps1 rewind
```

The others give a real model small tasks and check the files it leaves behind. They need a `config.json` in the main folder (copy `config.example.json`) with a model you can reach.

## Where things are

- **The agent** is `winui/Services/LocalAgent.cs`: the loop, the tools, and what the model is told.
- **The Mac app** takes its code from `winui/`. Change it there, then run `python3 mac/sync.py`. Only what is different on a Mac lives in `mac/App/Mac` and `mac/Core/Mac`. If `sync.py` stops with a message, the text it adapts has changed: update the rule in `sync.py` or `sync_screens.py`.
- **Edit `winui/`, never a `Generated` folder.** Those are written over.

## Send it

1. One change per pull request.
2. Say what was wrong or missing, and how you tried it out.
3. For anything you can see, add a picture.
4. Text in the app is short and plain, without technical words.

A new feature? Open an issue first, so nobody builds something that doesn't fit.
