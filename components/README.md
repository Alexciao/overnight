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

| `shown` | Like `percent`, but not limited to 100 |

Inside `each`:

| Name | Value |
|---|---|
| `item` | The item's text |
| `state`, `percent` | `done`, `now` (with a percent), `doing`, `todo`, `fail` or `plain`, and the percent |
| `mark`, `itemColor` | A character and a colour for the state |
| `label`, `number` | The two sides of `label=12` |
| `share`, `shareRest` | The number as a share of the largest (or `max`), and the remainder |

`{{#each limits}}` goes through Claude's usage limits (T3 Code only) with `label`, `left`, `resets` and `color`. `limitsNote` says what is wrong or old.

## Ready-made parts

| Part | Draws |
|---|---|
| `<o:Mark State="ring" Percent="60" Width="80" Height="80"/>` | A ring, or another list mark with a different `State` |
| `<o:Steps Title="{{title}}" Items="{{items}}"/>` | A list, with columns and pages |
| `<o:Bars Title="{{title}}" Items="{{items}}" Max="{{max}}" Color="{StaticResource Tone}"/>` | Labelled bars |

## Design

- Text styles: the default (size 20), `Big`, `Small`, `Mono`.
- Brushes: `Text`, `Quiet`, `Track`, `Tone`.
- Sizes are relative: the whole card is scaled to fit the screen.
- Text wraps where it lets everything be larger. A card with a set `Width` of 100 or more keeps it.
- The fields decide the place: a card with `percent` stretches along the bottom, one with `unit` or with `text` and `note` is small, and most others get the main space.
- Someone may be asleep nearby. Use the brushes above, which are dim, and colour only for what matters. Avoid pure white, large bright areas and light backgrounds.
- Cards are still images, redrawn when values change. Animations do not play.
