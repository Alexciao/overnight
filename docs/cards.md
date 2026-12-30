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
| `progress` | A bar with a percentage, as wide as the screen. `hide=percent` leaves out the number | `overnight show progress "Render" 420 max=1000` |
| `stat` | One large number | `overnight show stat "Tests passed" 55 unit="of 55" tone=good` |
| `chart` | A number over time | `overnight show chart "Loss" 0.42` |
| `bars` | Amounts side by side | `overnight show bars "Minutes" "Intro=12\|Chase=31"` |
| `list` | Steps and their state | `overnight show list "Release" "[x] Build\|[60%] Test\|[ ] Upload"` |
| `log` | The last lines of text | `overnight show log "Build" --file build.log` |
| `text` | A title and any text | `overnight show text title="Note" "Report is ready"` |
| `image` | A picture file | `overnight show image plot.png` |
| `usage` | What is left of Claude's usage limits. Needs [T3 Code](#usage-limits) | `overnight show usage` |
| `pc` | Processor, memory and graphics load (graphics: NVIDIA only) | `overnight show pc` |

### Lists

| Write | Meaning | Looks like |
|---|---|---|
| `[60%] Test` or `Test (60%)` | In progress, this far | Large, with a ring |
| `[>] Test` | In progress | Large, with an arrow |
| `[!] Test` | Failed | Large, with a red cross |
| `[ ] Test` | To do | Smaller |
| `[x] Test` | Done | Only counted: "9 done" |

Give the whole list, however long. If it does not fit at a readable size, the items still to do take turns: a new page every 15 seconds, marked "2 of 4".

### Usage limits

`usage` shows how much is **left** of Claude's 5-hour and weekly limits, and when each one starts again. It works only with T3 Code, which keeps these numbers in a file on your PC (`.t3\caches\claudeAgent.json` in your user folder). overnight reads only the limits, and sends nothing. If the numbers are over 30 minutes old, the card says when they were checked.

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

Giving a card a new file or command clears its old values, except the title. If a value is larger than `max`, the card shows more than 100% and `show` warns you.

> **Only use commands you trust.** They run repeatedly, with your permissions. Pick commands that change nothing.

## Everything at once, from JSON

Instead of many commands, describe how things should be in a file:

```json
{
  "hours": 10,
  "atEnd": "nothing",
  "cards": {
    "list": { "title": "To do", "items": ["[x] Build", "[60%] Test", "[ ] Upload"] },
    "progress": { "title": "Render", "run": "python status.py", "every": 60 },
    "clock": { "screen": 2 }
  }
}
```

```powershell
overnight apply state.json
```

- **`apply` sets.** A part you name becomes exactly that: these cards and no others, with no old fields. A part you leave out stays as it is. It starts the dark mode if you have not started yet.
- **`patch` changes.** Only the fields you name change: `{"cards": {"progress": {"value": 40}}}`. `null` removes a field or a card.
- **`atEnd`** is `nothing`, `lock` or `shutdown`. It happens at your next `overnight stop`.
- A card is known by its name. If the name is not a kind of card, add `"kind": "list"`.
- Everything is checked first. If anything is wrong, nothing changes, and the message names the place.

`overnight status --json` prints how things are now, in the same shape. Use `-` instead of a file for standard input, and `--dry-run` to see what would change. The dark-mode options `dim`, `keep` and `only` work too, but count only when the mode begins. All keys: `overnight help apply`.

## Size and position

This is automatic. overnight looks at what each card is and how much is in it:

- A list, a text, a chart or a picture gets most of the screen.
- Progress and bars go along the bottom, from side to side. Small cards such as `usage` or `stat` stand beside them.
- The clock takes a corner, or the middle when it is alone.
- A new value or a ticked item does not move the other cards.

You can show up to 8 cards, and so can each agent. Fewer cards are larger.

- `--screen 2` puts a card on another screen, and `--screen all` on every screen. `overnight cards` lists the screen numbers.
- `overnight settings size=1.5` sets the largest card size, from 0.2 to 5. The default is 2, and 1 is still readable from a bed.

## Keep it dim and private

Cards are dim grey on black, so you can sleep next to them. Colour is only for bars, failures and limits that run low. Pictures are shown at half brightness; `opacity=1` shows them in full.

Anyone in the room can read a card, so keep passwords, keys and private messages off them.
