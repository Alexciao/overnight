# overnight

**Leave your PC working all night, with the room dark and quiet.**

Turning a monitor off or letting the PC sleep can stall a render, a download or a coding agent. overnight leaves Windows awake and makes it *look* off: screens black, sound muted, supported lights out. When you come back, or when the work is done, your settings are restored.

![A black screen with a list of jobs, a ring showing how far each one is, two rings for usage limits, and a progress bar along the bottom](docs/cards.png)

*Optional [cards](docs/cards.md) show how the work is going, readable from across the room. You say what to show; the layout is automatic.*

## Install

You need:

- Windows 10 (version 2004 or newer) or Windows 11, 64-bit
- [PowerShell 7](https://aka.ms/powershell)
- [Git](https://git-scm.com/download/win)

```powershell
git clone https://github.com/Alexciao/overnight
cd overnight
.\install.ps1
```

Run these in PowerShell 7 (`pwsh`), then open a new terminal.

The installer builds the program with the C# compiler already in Windows, adds this folder to your user `PATH`, and, if you have [Claude Code](https://claude.com/claude-code), adds the `/overnight` skill. Skip either of the last two with `-NoPath` or `-NoSkill`. The program runs from this folder, so keep it.

## Try it

```powershell
overnight start
```

The screens go black and the sound is muted. Wait a few seconds, then move the mouse or press a key. Everything comes back.

That is the whole idea. Your apps keep running the entire time.

## Use it

**With a coding agent.** In Claude Code, type `/overnight` followed by the work, or say "run this overnight". The agent darkens the PC, works, and restores it when it has finished. `/overnight lock` and `/overnight shutdown` also lock or shut down the PC at the end. [More about agents](docs/agents.md).

**With your own script.** Put your job between `start` and `stop`, save the lines in one `.ps1` file, and run it:

```powershell
overnight start
.\my-long-job.ps1          # replace with your job
overnight stop --shutdown
```

A lock or shutdown still happens if you come back early. Stop your script, or press **Cancel** on the shutdown countdown. For an agent, see [coming back while agents work](docs/agents.md#coming-back-while-agents-work).

**By hand.** Run `overnight start` and go to bed.

| Command | What it does |
|---|---|
| `overnight start` | Darken and silence the PC |
| `overnight stop` | Put everything back |
| `overnight stop --lock` | Put everything back, then lock |
| `overnight stop --shutdown` | Put everything back, then shut down, with 60 seconds to cancel |
| `overnight status` | Show what is dark now and what it will go back to |
| `overnight apply state.json` | Set the time limit, the ending and all cards from [one JSON file](docs/cards.md#everything-at-once-from-json) |
| `overnight help` | Show all commands |

## Before you rely on it

- **It is not a lock screen.** Anyone who touches the mouse or keyboard gets your desktop. To protect it, lock the PC when the work ends with `stop --lock`.
- **It ends by itself after 10 hours.** Use `overnight start --hours 24` for longer, up to 48.
- **It stops Windows from going to sleep on its own.** Closing a laptop lid or choosing Sleep still works.
- **Not every device can be darkened.** Laptop screens are covered in black but their backlight stays on. Most mice keep their lights. See [what gets darkened](docs/how-it-works.md).

## Choose what goes dark

| Part | What it covers |
|---|---|
| `cover` | A black window on every screen, which also notices when you come back |
| `screens` | Monitor backlight: dimmed or turned off |
| `sound` | Muting |
| `lights` | Case and device lights |
| `keyboard` | Keyboard lights |
| `streamdeck` | Stream Deck brightness |

`--keep` leaves the listed parts alone. `--only` uses nothing else.

```powershell
overnight start --keep sound             # everything except muting
overnight start --only screens           # only dim or turn off the screens
overnight settings keep=keyboard         # never touch the keyboard lights
```

Without `cover` you can keep using the PC, and only `overnight stop` ends the mode.

## If something looks wrong

Run `overnight stop`. It is safe to run at any time, even twice. The old values are saved before anything changes, so they survive a crash or power cut and are restored at the next sign-in.

If a screen stays dark, press its power button. For everything else, see [troubleshooting](docs/troubleshooting.md).

## Documentation

- [How it works](docs/how-it-works.md): screens, lights, safety, resource use
- [Cards](docs/cards.md): show progress on the dark screens
- [Agents](docs/agents.md): Claude Code, other agents, several at once
- [Troubleshooting](docs/troubleshooting.md): common problems, updating, uninstalling
- [Contributing](CONTRIBUTING.md): report a bug or change the code

[MIT license](LICENSE)
