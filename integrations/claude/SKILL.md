---
name: taskbit
description: Manage the user's to-do list in Taskbit, the tray app on this Windows PC, through taskbit-cli in the background. Use whenever the user asks what tasks, to-dos or reminders they have (today, tomorrow, on a day, this week) or asks to add, record, schedule, finish, tick off, move, rename or delete a task or reminder, in any language, for example "what do I have today", "remind me Thursday at 3 to call Sam", "شو عندي اليوم", "سجّلي مهمة لبكرا".
---

# Taskbit

The user's tasks live in Taskbit, a small tray app. Work with it only through `taskbit-cli`, run in the shell, in the background.

- Never open the Taskbit window, and never use screenshots, computer use or the mouse for it. The app sees every change within two seconds by itself.
- If `taskbit-cli` is not on PATH (a shell opened before installing), use `%LOCALAPPDATA%\Programs\Taskbit\taskbit-cli.exe`.
- Tasks live in `%USERPROFILE%\.taskbit\tasks.json`. If `taskbit-cli path` prints a path under AppData, Taskbit is 1.4 or older: from the Claude desktop app, its tasks would land in a private copy the window never shows, so offer to update Taskbit first.
- If neither exists, Taskbit is not installed: offer `irm https://raw.githubusercontent.com/Obada7174/taskbit/main/install.ps1 | iex`.

## Commands

```text
taskbit-cli add "<title>" --date <D> [--time HH:mm] [--catch-up C]   # prints the new id
taskbit-cli today --json                              # due today plus overdue
taskbit-cli list [--date D] [--all] --json            # open tasks; --all includes finished ones
taskbit-cli done <id>        taskbit-cli undo <id>
taskbit-cli edit <id> [--title X] [--date D] [--time HH:mm|none] [--catch-up C|none]
taskbit-cli remove <id>
```

`D` is `yyyy-MM-dd`, `today`, `tomorrow`, `+N` or a weekday name. An id can be shortened to its first few characters. Exit codes: 0 ok, 1 bad input, 2 not found.

`C` is `day` or a number of hours (`6`, `6h`, 1 to 72), or `none`. It is off by default. If the computer was off or asleep at the reminder time, Taskbit normally skips a reminder missed by more than an hour; with `--catch-up day` it still shows it when the computer is back on later that day, and with `--catch-up 6` up to 6 hours late.

## How to do it well

- Resolve relative days yourself ("after tomorrow", "next Monday", "بكرا") and pass an explicit `--date yyyy-MM-dd`.
- Add `--time` only when the user gave a time. A time also makes Taskbit show a reminder then.
- Add `--catch-up` only when the user asks for a reminder that must not be missed even if the computer is off ("even if I open the laptop later", "طالما نحنا بنفس اليوم").
- Keep titles short, in the language the user wrote in, without the date or time inside the title.
- To finish, move or delete a task named in words, list first with `--json`, match the title, then act on its id. If several match, ask which one.
- Reply in a sentence or a short list (title, day, time). Don't paste JSON. For "what do I have", group by day and mention overdue tasks first.
