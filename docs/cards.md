# Cards

[Back to the README](../README.md)

A card is a small panel on a dark screen: a clock, a progress bar, a chart, the end of a log. Glance at it from bed to see how the work is going.

## Try one

`preview` draws a card into a picture, without darkening anything, and prints where the picture is:

```powershell
overnight preview progress "Render" 42 note="about 40 minutes left"
```

## Show cards

Cards exist only while the mode is on. Once the screens are dark, typing ends the mode, so you cannot type `show` afterwards. Put it on the same line as `start`, or in a script.

Some monitors are turned off completely and cannot show cards. Add `--dim` to keep them on:

```powershell
overnight start --dim; overnight show clock; overnight show task "Rendering the trailer"
```

(In cmd, use `&` instead of `;`.) Agents can add cards at any time, because their commands are not keypresses.

`show` adds a card, or updates it if it is already there. Only the fields you give change:

```powershell
overnight show task "Rendering the trailer" note="Scene 3 of 7"
overnight show task note="Scene 4 of 7"      # the title stays
overnight hide task
overnight hide --all
```

## Kinds of cards

| Kind | Shows | Example |
|---|---|---|
| `clock` | Time and date | `overnight show clock` |
| `task` | What is happening now | `overnight show task "Exporting" note="Part 2"` |
| `progress` | A bar with a percentage | `overnight show progress "Render" 420 max=1000` |
| `stat` | One large number | `overnight show stat "Tests passed" 55 unit="of 55" tone=good` |
| `chart` | A number over time | `overnight show chart "Loss" 0.42` |
| `bars` | Amounts side by side | `overnight show bars "Minutes" "Intro=12\|Chase=31"` |
| `list` | Steps and their state | `overnight show list "Release" "[x] Build\|[>] Test\|[ ] Upload"` |
| `log` | The last lines of text | `overnight show log "Build" --file build.log` |
| `text` | A title and any text | `overnight show text title="Note" "Report is ready"` |
| `image` | A picture file | `overnight show image plot.png` |
| `pc` | Processor, memory and graphics load (graphics: NVIDIA only) | `overnight show pc` |

In a list, `[x]` is done, `[>]` is in progress, `[ ]` is to do and `[!]` failed.

`overnight help KIND` lists the fields of one kind. `tone=good`, `warn` or `bad` changes the colour.

To have two cards of the same kind, give the second one a name with `--id`, then use that name to update or hide it.

## Cards that update themselves

A card can follow a file or run a command, so nothing else has to update it.

**Follow a file.** This takes the last percentage in a log:

```powershell
overnight show progress "Render" --file render.log --match "(\d+)%"
```

**Run a command.** This checks every minute:

```powershell
overnight show stat "Queue" --run "python status.py" --every 60
```

| Option | Meaning |
|---|---|
| `--file FILE` | Read the end of this file |
| `--run COMMAND` | Run this command in cmd, from the current folder, and show its output |
| `--match REGEX` | Use the last match. `(...)` is the value, `(?<note>...)` fills the `note` field |
| `--every N` | Seconds between updates, at least 2. Default: 5 for files, 15 for commands |

A command that prints JSON, such as `{"value": 42, "note": "ok"}`, fills several fields at once. It must finish within 20 seconds.

> **Only use commands you trust.** They run repeatedly, with your permissions. Pick commands that change nothing.

## Size and position

Cards are arranged automatically: as large as they fit, never overlapping. Fewer cards means larger cards. You can show up to 8, and so can each agent.

- `--screen 2` puts a card on another screen, and `--screen all` on every screen. `overnight cards` lists the screen numbers.
- `overnight settings size=1.5` sets the largest card size, from 0.2 to 5. The default is 2, and 1 is still readable from a bed.

## Keep it dim and private

Cards use soft colours on black. Pictures are shown at half brightness; `opacity=1` shows them in full.

Anyone in the room can read a card, so keep passwords, keys and private messages off them.
