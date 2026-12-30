# Agents

[Back to the README](../README.md)

A coding agent can darken the PC when you leave, work, and restore it when everything is done.

## Claude Code

The installer adds the `/overnight` skill.

| You type | What happens at the end |
|---|---|
| `/overnight fix the failing tests` | Everything is restored |
| `/overnight lock fix the failing tests` | Restored, then locked |
| `/overnight shutdown fix the failing tests` | Restored, then shut down |

Phrases such as "run this overnight" or "keep going while I sleep" work too. With no task given, the agent carries on with the current one.

The agent still has only the permissions you gave it. If it would need your approval for something, set that up before you leave, or that step waits for you.

## Other agents

Any agent that can run commands can use overnight. Give each one a name, with `--as` or the `OVERNIGHT_AS` environment variable:

```powershell
overnight start --as builder
overnight show task "Running tests" --as builder
overnight stop --as builder
```

Claude Code sessions are named automatically.

An agent can also set its time limit, ending and cards [from one JSON file](cards.md#everything-at-once-from-json). It changes only its own part.

## Several agents at once

- The PC stays dark until the last agent stops.
- A lock or shutdown requested by one agent waits for the others.
- Each agent's cards disappear when it stops.
- Each agent is counted for at most 10 hours, and never after a restart, so a crashed agent cannot keep the PC dark forever. For longer, use `overnight start --as builder --hours 24` (up to 48).

## Coming back while agents work

Touching the mouse or keyboard restores the PC. The agents keep working.

A requested lock or shutdown **still happens** when the last one finishes. To call it off, run this in your own terminal:

```powershell
overnight stop
```

A command without an agent name counts as yours, so `stop` from your own terminal ends the mode for every agent. A named agent has to use `stop --all` to do that.
