# Contributing

Bug reports and pull requests are welcome.

## Report a bug

[Open an issue](https://github.com/Alexciao/overnight/issues). For a screen problem, include the monitor model, how it is connected, and the last lines of `%LOCALAPPDATA%\Overnight\overnight.log`. Check the log before posting: it can contain file paths and card text.

## Build and test

If overnight is running from this same folder, run `overnight stop` first. A copy in another folder can be built at any time.

```powershell
.\build.ps1
.\test.ps1
```

The build uses the compiler included with Windows, which supports C# 5 and nothing newer.

The tests run the real commands against a simulated PC. They do not touch your screens or sound, and never lock or shut down.

## Code map

| File | Contents |
|---|---|
| `program.cs` | `start`, `stop`, `status`, the black cover, the shutdown countdown |
| `core.cs` | Saved values, who is working, when everything is restored |
| `hardware.cs` | Screens, sound, sign-in, lock, shutdown, and the simulated PC |
| `lights.cs` | Case, keyboard and Stream Deck lights |
| `commands.cs` | `show`, `hide`, `preview`, `cards`, `settings` |
| `apply.cs` | `apply`, `patch`, `status --json` |
| `help.cs` | Command-line parsing and help text |
| `cards.cs` | Card storage, live updates, templates |
| `layout.cs` | Card position and size |
| `parts.cs` | Rings, lists and bars, for the templates |
| `draw.cs` | Card drawing, in its own process |
| `components/` | One template per [kind of card](components/README.md) |
| `skill/` | The Claude Code skill |

`overnight.exe` is for terminals. `overnightw.exe` is the same program without a console window, used for background processes.

## Rules every change must keep

- Save a value before changing it. A second `start` never overwrites it.
- Forget a saved value only after the device confirms it has it back.
- Never write to a device's permanent memory.
- Restoring comes first. Cards must never delay or break it.
- `stop` is always safe: twice, after a crash, after a restart.
- Cards never overlap.
- Cost next to nothing while idle. Add no work to the cover's timer.
