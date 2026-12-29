# Cards

All commands take `--for ${CLAUDE_SESSION_ID}`, left out below. `overnight components` lists every component with its fields. `overnight help cards` lists every option.

## Pick the component

- what you are doing: `show task "Rendering" note="Scene 3 of 7"`
- how far something is, or how much of a limit is used: `show progress title="Render" value=420 max=1000 note="about 40 minutes left"`
- one number: `show stat title="Tests passed" value=55 unit="of 55" tone=good`
- a number over time: `show chart title="Loss" value=0.42`, then `set chart value=0.40`; or all at once with `values="9 7 5"`
- amounts side by side: `show bars title="Minutes per scene" items="Intro=12|Chase=31"`
- steps: `show list items="[x] Build|[>] Test|[ ] Upload|[!] Failed"`
- output of a program: `show log title="Build" --file build.log`
- lines of your own: `show log --id notes add="Scene 3 done"`, then `set notes add="..."`
- a plot or a finished frame: `show image file="E:\work\plot.png"`, only if it is dark or the user asked for it (it is shown at half brightness; `opacity=1` is full)
- other: `show text`, `show clock`, `show pc`

`show` makes a card or replaces it. `set ID field=value` changes only those fields. `hide ID` removes it. `tone=good`, `warn` or `bad` changes the colour. A card's id is the component's name unless you give `--id`.

Usage limits: show one only if you can read the real number.

## Cards that update themselves

Use these for anything that keeps changing. They cost you no turns, and they go on while you wait.

```
overnight show progress title="Render" --file render.log --match "(\d+)%"
overnight show stat --run "python status.py" --every 60
```

- `--file` reads the end of a file, `--run` runs a command as in `cmd`, in the folder you are in now.
- `--match` takes the last match. `(...)` is the value, `(?<note>...)` fills the field `note`.
- A command that prints JSON such as `{"value": 42, "note": "ok"}` fills several fields. For anything complicated, write a small script that does this.
- The command must be quick, safe to repeat, and change nothing. Choose `--every` as slow as is still useful.

## Place

`--at bottom` is the default. Others: `top`, `center`, `left`, `right`, `top-left`, `top-right`, `bottom-left`, `bottom-right`, or a point such as `30%,70%`. `--screen` takes `primary`, `1`, `2` or `all`. Cards in the same place are stacked. Stay with the default unless the user asks for something else. `--scale 1.5` makes one card larger. If the user wants all text larger or smaller from now on, run `overnight settings scale=2.5` (2 is the default). Cards are wide, so on a small screen use `center`, `top` and `bottom` rather than two corners; `overnight preview` says if cards overlap.

A screen that is turned off shows nothing; the output tells you. Do not restart the mode for that.

## Your own design

Only if no component fits. Write a `.xaml` file with the inside of the card, then show it like a component:

```xml
<!-- Two teams and the score. Fields: a, b, score -->
<StackPanel>
  <TextBlock Style="{StaticResource Big}" Text="{{score|0 - 0}}"/>
  <TextBlock Style="{StaticResource Small}" Text="{{a}} against {{b}}"/>
</StackPanel>
```

```
overnight preview score.xaml a=Red b=Blue score="2 - 1"
overnight show score.xaml a=Red b=Blue score="2 - 1"
```

`preview` prints the path of a picture. Look at it before you show your own design, and check that it is dark: the covers do not appear in screenshots. The rules for templates are in `components\README.md` next to the program.
