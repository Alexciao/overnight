# Troubleshooting

[Back to the README](../README.md)

Start with these two:

```powershell
overnight stop       # put everything back; safe at any time
overnight status     # what is dark, and what it will go back to
```

The log is at `%LOCALAPPDATA%\Overnight\overnight.log`.

## Common problems

**`overnight` is not recognized.**
Open a new terminal after installing.

**A screen stays dark.**
Run `overnight stop`, then press the monitor's power button.

**A screen is black but still glows.**
Its backlight could not be turned down. Enable DDC/CI in the monitor's menu. Laptop screens do not support it.

**The screens came back right away.**
A key or mouse movement more than 3 seconds after starting ends the mode. A bumped desk can do it.

**The screens came back during the night.**
The time limit is 10 hours. Start with `--hours`, up to 48. The log says why it ended.

**The mouse and keyboard do not end it.**
It was started without the `cover` part. Run `overnight stop`.

**A light or device did not go dark.**
See [which devices are supported](how-it-works.md#lights).

**"... has not started overnight" when showing a card.**
The mode ended, possibly because you typed the command. See [showing cards](cards.md#show-cards).

**A card is not visible.**
Its screen may be turned off, or there may be no room. Run the `show` command again while the mode is on. The messages it prints say why. You can also choose another screen with `--screen`, or keep screens on with `start --dim`. Screenshots never include cards.

**The PC did not shut down.**
The countdown may have been cancelled, an app may have unsaved work, or another agent may still be working. Check `overnight status` and the log.

## Update

```powershell
overnight stop
git pull
.\install.ps1
```

Run the last two in the overnight folder.

## Uninstall

1. Run `overnight stop` and check that everything was restored.
2. Delete the overnight folder.
3. Delete `%LOCALAPPDATA%\Overnight`.
4. If you use Claude Code, delete `%USERPROFILE%\.claude\skills\overnight`.
5. Remove the overnight folder from your user `PATH`.

## Still stuck?

[Open an issue](https://github.com/Alexciao/overnight/issues). Include your monitor model, how it is connected, and the last lines of the log. **Check the log first:** it can contain file paths and card text.
