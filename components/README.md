# Components

Every `.xaml` file in this folder is a component. `task.xaml` is what `overnight show task` uses. To add one, put a file here, or give its path: `overnight show E:\my\ring.xaml value=42`. Try it without the dark screens with `overnight preview`.

A file holds the inside of a card, in [WPF XAML](https://learn.microsoft.com/dotnet/desktop/wpf/xaml/). You do not need `xmlns` lines or a background. Start it with a comment that says what it is, its fields and an example; `overnight help NAME` prints that, and `overnight cards` its first sentence.

```xml
<!-- A ring that gets thicker.
Fields: title, value
Example: overnight show ring "Load" 6 -->
<StackPanel>
  <Ellipse Width="80" Height="80" Stroke="{StaticResource Tone}" StrokeThickness="{{value|1}}"/>
  <TextBlock Style="{StaticResource Small}" Text="{{title}}"/>
</StackPanel>
```

## Filling in values

- `{{name}}`: the field, or nothing
- `{{name|text}}`: the field, or `text` if it is empty
- `{{#if name}}...{{/if}}`: this part only if the field is filled
- `{{#each items}}...{{/each}}`: this part once per item; items are separated by `|` or a new line

Values are escaped, so any text is safe. A `TextBlock` that stays empty takes no space.

These are made for you:

- `percent` and `rest`: `value` as a part of `max` (100 if not given), from 0 to 100. Good for the width of columns: `Width="{{percent}}*"`.
- `points`, `low`, `high`: every `value` so far. `points` fits a `Polyline` with `Stretch="Fill"`.
- `time`, `date`, `cpu`, `memory`, `gpu`: up to date by themselves.
- `image`: a safe copy of the picture in the field `file`, for `<Image Source="{{image}}"/>`.
- `toneColor`: the colour for the field `tone`.
- Inside `each`: `item`; `mark` and `itemColor` for `[x]`, `[>]`, `[ ]` and `[!]`; `label`, `number`, `share` and `shareRest` for `label=12`.

## Look

- Text styles: none (normal), `Big`, `Small`, `Mono`.
- Brushes: `Text`, `Quiet`, `Track` (dark line), `Tone`.
- Sizes are relative. The layout enlarges the whole card as far as there is room, so a small card with little text gets large. Normal text is 20.
- Text wraps at a width of 760, or 540 if that makes everything larger. Give a card a fixed `Width` only if it needs one, for example for a bar.
- The colours are soft because someone may sleep in the room. Avoid pure white, large bright areas and light backgrounds.
- A card is a still picture that is drawn again when its values change. Animations do not play.
