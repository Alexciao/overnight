# Cards

`overnight cards` lists every kind, `overnight help KIND` its fields, `overnight help show` every option.

## Pick the kind

- what you are doing: `overnight show task "Rendering" note="Scene 3 of 7"`
- how far something is, or how much of a limit is used: `overnight show progress "Render" 420 max=1000 note="about 40 minutes left"`
- one number: `overnight show stat "Tests passed" 55 unit="of 55" tone=good`
- a number over time: `overnight show chart "Loss" 0.42`, then `overnight show chart 0.40`
- amounts side by side: `overnight show bars "Minutes per scene" "Intro=12|Chase=31"`
- steps: `overnight show list "Release" "[x] Build|[>] Test|[ ] Upload|[!] Failed"`
- what a program prints: `overnight show log "Build" --file build.log`
- your own lines: `overnight show log add="Scene 3 done"`
- a plot or a finished frame, only if it is dark: `overnight show image plot.png`

Others: `text`, `clock`, `pc`. `tone=good`, `warn` or `bad` changes the colour.

Showing a card that is there changes only the fields you give. `--id NAME` makes a second one of the same kind; use that name from then on. `overnight hide NAME` takes one away. Your cards also go away when you stop.

Show a usage limit only if you can read the real number.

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

Automatic: as large as possible, never overlapping, on a screen that is lit. Only when the user wants something else:

- `--at top-left` asks for a place. The card still moves if that makes the cards clearly larger.
- `--size 1.5` makes a card larger than the others.
- `--pin` keeps exactly that place and size, and the other cards go around it. Two pinned cards can overlap; the answer says so.
- `--screen 2`, or `all`.
- For good, all cards: `overnight settings size=1.5` (2 is the default).

A note says so if a card has no room or its screen is off. Do not restart overnight for that.

## Your own kind

Only if none fits. Write a `.xaml` file with the inside of the card:

```xml
<!-- Two teams and the score. Fields: a, b, score -->
<StackPanel>
  <TextBlock Style="{StaticResource Big}" Text="{{score|0 - 0}}"/>
  <TextBlock Style="{StaticResource Small}" Text="{{a}} against {{b}}"/>
</StackPanel>
```

Run `overnight preview score.xaml a=Red b=Blue score="2 - 1"` and look at the picture it names: is it dark, and does it look right? Screenshots do not show the cards. Then use `show` instead of `preview`. The template rules are in `components\README.md` next to the program.
