# Card templates

This page is for changing how cards look, or adding a new kind. To use cards, see [Cards](../docs/cards.md).

Each `.xaml` file here is one kind of card: `task.xaml` defines `overnight show task`. Check a change with `overnight preview`.

## Write a template

A template is the content of a card in [WPF XAML](https://learn.microsoft.com/dotnet/desktop/wpf/xaml/), without `xmlns` attributes or a background. It starts with a comment giving a description, the fields and an example. `overnight help KIND` prints that comment.

For example, `ring.xaml`:

```xml
<!-- A ring that gets thicker.
Fields: title, value
Example: overnight show ring "Load" 6 -->
<StackPanel>
  <Ellipse Width="80" Height="80" Stroke="{StaticResource Tone}" StrokeThickness="{{value|1}}"/>
  <TextBlock Style="{StaticResource Small}" Text="{{title}}"/>
</StackPanel>
```

## Placeholders

| Syntax | Result |
|---|---|
| `{{name}}` | The field's value, or nothing |
| `{{name\|fallback}}` | The value, or `fallback` if empty |
| `{{#if name}}...{{/if}}` | Included only if the field has a value |
| `{{#each items}}...{{/each}}` | Repeated for each item, separated by `\|` or new lines |

Values are escaped, so any text is safe. An empty `TextBlock` takes no space.

## Built-in values

| Name | Value |
|---|---|
| `percent`, `rest` | `value` as a share of `max` (default 100), and the remainder. Use as column widths: `Width="{{percent}}*"` |
| `points` | Every `value` so far, for a `Polyline` with `Stretch="Fill"` |
| `low`, `high` | Smallest and largest `value` so far |
| `time`, `date`, `cpu`, `memory`, `gpu` | Updated automatically |
| `image` | A safe copy of the picture in `file`, for `<Image Source="{{image}}"/>` |
| `toneColor` | The colour for `tone` |

Inside `each`:

| Name | Value |
|---|---|
| `item` | The item's text |
| `mark`, `itemColor` | Symbol and colour for `[x]`, `[>]`, `[ ]`, `[!]` |
| `label`, `number` | The two sides of `label=12` |
| `share`, `shareRest` | The number as a share of the largest (or `max`), and the remainder |

## Design

- Text styles: the default (size 20), `Big`, `Small`, `Mono`.
- Brushes: `Text`, `Quiet`, `Track`, `Tone`.
- Sizes are relative: the whole card is scaled to fit the screen.
- Text wraps at 760, or 540 if that lets everything be larger. Set a fixed `Width` only where needed, such as for a bar.
- Someone may be asleep nearby. Avoid pure white, large bright areas and light backgrounds.
- Cards are still images, redrawn when values change. Animations do not play.
