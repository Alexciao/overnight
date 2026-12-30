# Cards

`overnight cards` lists every kind, `overnight help KIND` its fields, `overnight help show` every option.

In JSON for `apply` and `patch`, a card has the same fields: `overnight show progress "Render" 420 max=1000 --screen 2` is `{"cards": {"progress": {"title": "Render", "value": 420, "max": 1000, "screen": 2}}}`. `items` can be a list of texts. `run`, `file`, `match` and `every` are keys too. `overnight help apply` has all of it.

## Pick the kind

- what you are doing: `overnight show task "Rendering" note="Scene 3 of 7"`
- how far something is: `overnight show progress "Render" 420 max=1000 note="about 40 minutes left"`. Do not guess a percent: for a list of jobs count the finished ones, `value=3 max=8 note="3 of 8 jobs done" hide=percent`, and mark what is going on with `[>]`
- one number: `overnight show stat "Tests passed" 55 unit="of 55" tone=good`
- a number over time: `overnight show chart "Loss" 0.42`, then `overnight show chart 0.40`
- amounts side by side: `overnight show bars "Minutes per scene" "Intro=12|Chase=31"`
- several jobs, each from 0 to 100: `overnight show bars "Scenes" "One=100%|Two=64%" max=100`
- all the jobs: `overnight show list "Release" "[x] Build|[60%] Test|[>] Check|[ ] Upload|[!] Sign"`
  - `[60%]` is going on and gets a large ring, `[>]` is going on without a number, `[ ]` to do, `[x]` done, `[!]` failed
  - give every item, however many: a long list turns its pages by itself. Do not shorten it, split it, or draw percents with characters
- what is left of Claude's limits: `overnight show usage`. It updates by itself. It needs T3 Code; without it, the command says so and shows nothing
- what a program prints: `overnight show log "Build" --file build.log`
- your own lines: `overnight show log add="Scene 3 done"`
- a plot or a finished frame, only if it is dark: `overnight show image plot.png`

Others: `text`, `clock`, `pc`. `tone=good`, `warn` or `bad` changes the colour.

Showing a card that is there changes only the fields you give. A new `--run` or `--file` clears the old fields except the title. `--id NAME` makes a second one of the same kind; use that name from then on. `overnight hide NAME` takes one away. Your cards also go away when you stop.

## Cards that update themselves

For anything that keeps changing. They cost you no turns and go on while you wait.

```
overnight show progress "Render" --file render.log --match "(\d+)%"
overnight show stat "Queue" --run "python status.py" --every 60
```

- `--match` takes the last match. `(...)` is the value, `(?<note>...)` fills the field `note`.
- `--run` runs as in `cmd`, in the folder you are in now. JSON such as `{"value": 42, "note": "ok"}` fills several fields; for anything complicated, write a small script that prints that.
- The command must be quick, safe to repeat, and change nothing. Make `--every` as slow as is still useful.

## Place and size

Automatic, from what each card is and how much is in it. Do not try to steer it: give the whole content in the card that fits it, and the tool picks sizes, columns and pages. It uses a screen that is lit. `--screen 2`, or `all`, only if the user wants it. For all cards and for good: `overnight settings size=1.5` (2 is the default, smaller numbers are smaller).

A note says so if a card has no room or its screen is off. Do not restart overnight for that.
