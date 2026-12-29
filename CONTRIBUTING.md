# Contributing

Bug reports and pull requests are welcome. For a screen that behaves oddly, include its model, how it is connected, and `%LOCALAPPDATA%\Overnight\overnight.log`.

## Where things are

| File | What it does |
|---|---|
| `core.cs` | The rules: what is saved, who is still working, when everything goes back |
| `hardware.cs` | Screens, sound, sign-in, shutdown, lock, and a pretend PC for the tests |
| `lights.cs` | Lights of the case, keyboard and Stream Deck. Open standards first |
| `program.cs` | `start`, `stop`, `status`, the cover, the shutdown warning |
| `cards.cs` | Cards: storing, updating from files and commands, filling in templates |
| `layout.cs` | Cards: where they go and how large they are |
| `draw.cs` | Cards: drawing them, in a separate process |
| `help.cs` | Every command and option, the help texts, reading the command line |
| `commands.cs` | `show`, `hide`, `preview`, `cards`, `settings` |
| `components/` | The kinds of cards; see its [README](components/README.md) |
| `skill/` | The Claude Code skill |

`overnightw.exe` is the same program as `overnight.exe`, without a console window, for the parts that keep running.

## Build and test

```powershell
.\build.ps1
.\test.ps1
```

The compiler that comes with Windows knows C# up to version 5, so newer syntax does not work. `test.ps1` runs the real commands against a pretend PC. It touches no real screen, sound, shutdown or lock.

## Rules that must hold

- Save first, then change. A second start never overwrites saved values.
- A saved value is forgotten only when the device confirms it has it back.
- Never write to the permanent memory of a device.
- Restoring comes before everything. Nothing about cards may delay or break it.
- Cards never overlap.
- `stop` is safe at any time: twice, after a crash, after a restart.
- The mode costs next to nothing while nothing changes. Do not add work to the cover's timer.
