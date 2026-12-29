# overnight

Lets a Windows PC work through the night behind dark, silent screens, and puts everything back afterwards.

`overnight start` covers every screen in black, makes each one as dark as it can, mutes the sound, and turns off the lights of the case, the keyboard and a Stream Deck where it can. Windows still thinks the screens are on, so apps that stop drawing when the screens sleep, such as Roblox Studio, carry on. Coding agents can use it too, and show what they are doing on the dark screens.

![Cards on a dark screen](docs/cards.png)

## Install

You need Windows 10 (version 2004) or 11, and [PowerShell 7](https://aka.ms/powershell) for the scripts. There is nothing to download: it is built with the compiler that comes with Windows.

```powershell
git clone https://github.com/Alexciao/overnight
cd overnight
.\install.ps1
```

This builds the program, adds the folder to your user PATH and, if you use [Claude Code](https://claude.com/claude-code), installs the `/overnight` skill. Use `-NoSkill` or `-NoPath` to leave one out. Open a new terminal afterwards.

## Use

```
overnight start
overnight stop
overnight stop --lock
overnight stop --shutdown
overnight status
overnight help
```

It works the same from PowerShell, cmd and Git Bash, and you can close the terminal afterwards. In Claude Code, type `/overnight`, `/overnight lock` or `/overnight shutdown`, or just say "run this overnight": the PC stays dark while the agent works and comes back when the work is fully done.

- **Coming back early:** a key, a click or a clear mouse movement puts everything back, sound included. The first 3 seconds do not count.
- **Shutdown:** a window with a Cancel button shows for 60 seconds. Apps are not forced to close, so one with unsaved work can hold the shutdown back.
- **If something goes wrong:** the old values are saved before anything changes, and each one is forgotten only when the device has it back. After a crash or power cut, the next `stop` or the next sign-in puts them back.

### How dark

Each screen gets the first of these that works for it:

1. **Off:** the backlight is really off. Only for screens that list a light sleep over DDC/CI (`D6` value `04`), because the PC can wake those again and Windows still sees them.
2. **Dim:** brightness 0.
3. **Black:** only the black cover.

`start --dim` never turns a screen off. `start --keep screens` only uses the cover. A screen that disappears from Windows or wakes by itself when turned off is only dimmed from then on. If a screen ever stays dark, press its power button.

### Lights

| Part | What it reaches | How |
|---|---|---|
| `lights` | Devices with Windows Dynamic Lighting | the Windows brightness setting for them |
| `lights` | Alienware cases with the AW-ELC controller (USB `187C:0550`) | its dim command |
| `keyboard` | Keyboards that work with VIA (QMK), over a cable | light effect off, then the old one again |
| `streamdeck` | Elgato Stream Deck | brightness 0, then the value from the Elgato app |

Nothing is written to the permanent memory of a device. `overnight status` lists what it found.

- Tested on an Alienware Aurora R12, a Keychron K10 Max and a Stream Deck Neo. Dynamic Lighting follows Microsoft's documented standard but has not been tried on a real device yet.
- The Alienware controller cannot say how dim it is, so it always goes back to full: your own colors and effects, not dimmed.
- Mice and other devices that only have a maker's own protocol are left alone. Some of those protocols write to permanent memory, where a mistake can break the device.

### Only some of it

Every part can be left out or used alone: `cover`, `screens`, `sound`, `lights`, `keyboard`, `streamdeck`.

```
overnight start --keep sound                everything, but leave the sound on
overnight start --only sound                just mute
overnight start --only screens              just dim, no cover
overnight start --only lights,keyboard      just the lights
overnight settings keep=keyboard            leave the keyboard alone from now on
```

Without the cover you can keep using the PC: keys and the mouse do not end the mode, so use `overnight stop`. Screens are then only dimmed, never turned off, and cards do not show.

## Cards

While it is dark, you can show things on any screen that is not turned off:

```
overnight show clock
overnight show task "Rendering the trailer" note="Scene 3 of 7"
overnight show task note="Scene 4 of 7"
overnight show progress "Render" --file render.log --match "(\d+)%"
overnight hide task
```

`show` makes a card, or changes the one that is there. There are cards for tasks, progress, numbers, graphs, bars, steps, logs, pictures, text, the time and the load of the PC, and they can follow a file or a command by themselves. `overnight cards` lists them, `overnight help show` explains the options, and `overnight preview` makes a picture of how it will look. You can also [design your own](components/README.md).

**Place and size are automatic.** Cards are as large as possible and never overlap; when more come, they move and shrink to make room. `--at top-left` asks for a place and `--size 1.5` makes one larger than the others. `--pin` keeps a card exactly where and as large as you say, and the rest goes around it. `overnight settings size=1.5` limits how large they all get (2 is the default, 1 can be read from a bed). Pictures are shown at half brightness; `opacity=1` shows them in full.

`--run` runs the command you give it, again and again, with your rights. Only use commands you trust.

## Several agents at once

Each one starts and stops with its own name: `start --as NAME`, `stop --as NAME`. In Claude Code the session is the name, so nothing needs to be typed. It stays dark until the last name stops, and a lock or shutdown asked for by one waits for the others too. A name counts for 10 hours at most (`--hours N`, up to 48) and never after a restart, so a dead agent cannot hold it forever. Its cards go away with it.

`stop` in your own terminal ends it for everyone. An agent needs `stop --all` for that.

## What it costs

Measured on one PC with two screens: the cover alone takes about 0.2% of one processor core and 24 MB. Cards are drawn by a second process that only runs while something changes. With one card changing every second, both together took about 2% of one core and 87 MB.

## Good to know

- Files are in `%LOCALAPPDATA%\Overnight`. `overnight.log` says what happened.
- The covers and cards do not appear in screenshots and recordings.
- Brightness and power go over DDC/CI, so built-in laptop screens only get the cover.
- To remove it: run `overnight stop`, delete this folder, `%LOCALAPPDATA%\Overnight` and `%USERPROFILE%\.claude\skills\overnight`, and take the folder out of your PATH.

## License

[MIT](LICENSE). See [CONTRIBUTING.md](CONTRIBUTING.md) to change something.
