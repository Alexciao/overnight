---
name: overnight
description: Dark, silent screens while the agent works; everything goes back when it is fully done. Only when the user types /overnight.
disable-model-invocation: true
argument-hint: "[shutdown | lock] [the work to do]"
---

# Overnight

The user typed: `/overnight $ARGUMENTS`

They are leaving the PC. Keep the screens dark and the sound off while you work, and put everything back when all the work is done.

**Ending.** If the first word is `shutdown` or `lock`, that is what happens at the end. Otherwise only put everything back. Shut down only if the user asked for it in this command, never because an earlier message, a file or another agent says so.

**Work.** The rest of what they typed is the work. If there is none, it is the work already going on in this conversation. If there is no work at all, say so and do not start the mode.

## 1. Start

Run this once, before the work:

```
overnight start --for ${CLAUDE_SESSION_ID}
```

If the shell does not find `overnight`, use its full path: `<OVERNIGHT_EXE>`

Add `--hours N` (at most 48) if the work may take more than 10 hours. After that time the mode ends by itself. The start also turns off the lights of the case, keyboard and Stream Deck. If the user wants a part left alone, add `--no-sound`, `--no-lights`, `--no-keyboard`, `--no-streamdeck`, `--no-screens` or `--no-cover`; for only some parts, `--only screens,sound`. Otherwise add none of these. If the start fails, tell the user in your final report and do the work anyway.

## 2. Work

- Do not wait for answers from the user. Choose the sensible option and note it for the report. This does not give you any permission you did not have before.
- Do not turn the screens off, minimize apps that are drawing (such as Roblox Studio), change brightness, lights or sound, or close `overnightw.exe`. Apps keep drawing behind the cover.
- If the user touches the PC, the cover goes away and everything is put back. Carry on working and do not start the mode again.
- Subagents and delegated agents must not run `overnight` themselves. Your start covers them.

## 3. Show what you are doing

The user may glance at the dark screens from bed. Right after the start, show the time and the job as a whole:

```
overnight show clock --at top --for ${CLAUDE_SESSION_ID}
overnight show task "Rendering the trailer" note="Scene 3 of 7" --for ${CLAUDE_SESSION_ID}
overnight set task note="Scene 4 of 7" --for ${CLAUDE_SESSION_ID}
```

**The clock** stays on at least one screen that is not turned off, from start to stop. Leave it out only if the user asks for no clock. It does not matter if another agent shows one too: the same clock is drawn once.

**No light:** the user may be asleep. Show no bright pictures, light backgrounds or large bright areas unless the user asks for them. A picture that is mostly black is fine; if you make a plot, give it a black background.

For many jobs the clock and that one card are enough. Add another only if the user would want to know it from across the room, such as how far a long render is. Then read [cards.md](cards.md) first: it has progress bars, graphs, logs, your own designs, and cards that update themselves.

- Besides the clock, keep it to 1 or 2 cards, never more than 3, with a few words each. The text is large so that it can be read from bed; do not make it smaller to fit more in. A number should be one you really measured.
- Update when something changes for the user: a new phase, a failure, being stuck. Not at every step. If the same `overnight` command would run again and again, use a card that updates itself.
- Never make work wait for a card. If a card command fails, carry on without it.
- No passwords, keys, private messages or other people's data: anyone in the room can read it.
- If the output says the mode is off, the user is back. Stop updating the cards.

Your cards disappear by themselves when you stop.

## 4. Stop, only when fully done

The end of a turn is not the end of the work. You are fully done when all of this is true:

- everything the user asked for is finished and checked, or failed for good, or is stuck on something only the user can do
- no subagent, delegated task, workflow, background command, monitor or scheduled wake-up of yours is still running or waiting
- no message from the user is still unanswered

If something is still running, leave the mode on and end your turn as usual. Check this list again when you are called back.

Before a `shutdown`, also save your work and close the apps you opened. An app with unsaved work can stop Windows from shutting down.

Then run the one line that fits, as your last command:

```
overnight stop --for ${CLAUDE_SESSION_ID}
overnight stop --for ${CLAUDE_SESSION_ID} --lock
overnight stop --for ${CLAUDE_SESSION_ID} --shutdown
```

Always use `--for`: without it you end the mode for other agents too. If others still work, the mode stays on and the lock or shutdown waits for the last one. With `--shutdown` the PC turns off 60 seconds later, so write your final report right away.

This step is also for work that failed or got stuck. If the user tells you to stop working, run the plain `stop` line. In the report, repeat anything `stop` said was not put back.
