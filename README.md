<p align="center"><img src="docs/icon.png" width="88" alt=""></p>

<h1 align="center">Taskbit</h1>

<p align="center">A tiny task list that lives quietly in your Windows tray, next to the clock.<br>
Add tasks by hand, from a terminal, from your own programs, or by asking an AI assistant.</p>

<p align="center">
  <a href="https://github.com/Obada7174/taskbit/releases/latest"><b>Download</b></a> ·
  <a href="#install">Install</a> ·
  <a href="#add-tasks-from-anywhere">Add tasks from anywhere</a> ·
  <a href="#العربية">العربية</a>
</p>

<p align="center">
  <img src="docs/screenshot.png" width="340" alt="Taskbit in light mode: tasks grouped into overdue, today, tomorrow and later">
  &nbsp;
  <img src="docs/screenshot-dark.png" width="340" alt="Taskbit in dark mode">
</p>

## What it does

- One small window that opens on **today's tasks**. Step to the day before or after, pick any day from the calendar, or press **All** to see every open task grouped into **Overdue**, **Today**, **Tomorrow** and **Later**.
- Pick a day with one click (**Today**, **Tomorrow** or the calendar) and, if you want, a **reminder time**. A Windows notification pops up when it is due.
- It is a tray app: no taskbar button. Click the icon by the clock to open it; click anywhere else and it tucks itself away. Reminders keep coming in the background, and it starts with Windows.
- **Works with Claude Code out of the box:** if Claude Code is installed, the installer adds a `taskbit` skill, so "what do I have today?" or "add a meeting tomorrow at 5" just works, in the background.
- **Light and dark mode**, following Windows by default.
- **English and Arabic**, with a full right-to-left layout for Arabic.
- A command-line tool, `taskbit-cli`, so scripts, other apps and AI assistants can add tasks in the background. The window picks changes up within two seconds.
- Your tasks are one readable JSON file on your own computer. No account, no cloud, no tracking.
- About 150 KB, and nothing to install first: it runs on the .NET Framework that ships with Windows 10 and 11.

## Install

**One line** in PowerShell (no admin rights needed):

```powershell
irm https://raw.githubusercontent.com/Obada7174/taskbit/main/install.ps1 | iex
```

**Or by hand:** download `Taskbit-windows.zip` from the [latest release](https://github.com/Obada7174/taskbit/releases/latest), unzip it, right-click `install.ps1` and choose *Run with PowerShell*. You can also run `Taskbit.exe` straight from the unzipped folder without installing.

The installer puts Taskbit in `%LOCALAPPDATA%\Programs\Taskbit`, adds it to the Start menu and to Windows startup, puts `taskbit-cli` on your PATH, and (if you use Claude Code) adds the `taskbit` skill to `~/.claude/skills`. Taskbit then starts in the tray. On Windows 10 the icon may sit behind the **^** arrow; drag it next to the clock to keep it in view.

Options, set before running the installer: `$env:TASKBIT_LANG = 'ar'` for Arabic, `$env:TASKBIT_NO_STARTUP = '1'` to skip starting with Windows, `$env:TASKBIT_NO_CLAUDE = '1'` to skip the Claude Code skill.

Uninstall: `powershell -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\Taskbit\uninstall.ps1"` (add `-RemoveData` to delete your tasks too).

> Windows SmartScreen may warn about the `.exe` from the zip because it is not code-signed. The one-line installer avoids that prompt, and you can always build it yourself from source (see below).

## Using the window

| Do this | How |
|---|---|
| Add a task | Type it and press **Enter**. Pick **Today**, **Tomorrow** or a date first, and the clock for a reminder. |
| See another day | The arrows step a day back or forward; the day button opens a calendar. **All** shows every open task. The window always starts on today. |
| Finish a task | Click its circle, or select it and press **Space**. |
| Rename | Double-click it, or select it and press **F2**. |
| Move to today or tomorrow, delete | Right-click it. **Delete** also deletes. |
| Show finished tasks, switch language | The buttons at the bottom. |
| Keep it open while you work elsewhere | **On top** at the bottom (it then stays up instead of tucking away). |
| Open or hide | Click the tray icon. |
| Theme, quit | Right-click the tray icon. |

## Add tasks from anywhere

`taskbit-cli` is the way in for terminals, scripts, other programs and AI assistants. It works whether or not the window is open:

```text
taskbit-cli add "Call the bank" --date tomorrow --time 10:00
taskbit-cli add "Team meeting" --date thursday --time 9:30pm
taskbit-cli today               # what is due today, plus anything overdue
taskbit-cli list --date friday  # one day
taskbit-cli list --json         # machine-readable
taskbit-cli done 3b6            # an id, or the first few characters of one
taskbit-cli edit 3b6 --date +2 --time none
taskbit-cli add "Claim the free game" --time 19:00 --catch-up day   # still reminds later that day if the PC was off
taskbit-cli remove 3b6
taskbit-cli open                # bring the window up
```

Dates: `2026-12-10`, `today`, `tomorrow`, `+3`, a weekday (`thu`, `thursday`, `الخميس`), or `بكرا`.
Times: `14:30`, `9`, `9:30pm`. Catch-up (off by default): `--catch-up day` or `--catch-up 6` shows a reminder you missed because the computer was off or asleep, later the same day or up to 6 hours late; without it a reminder missed by more than an hour is skipped. Exit codes: `0` ok, `1` bad input, `2` task not found.

### With an AI assistant

**Claude Code:** the installer adds [`integrations/claude/SKILL.md`](integrations/claude/SKILL.md) as the `taskbit` skill in `~/.claude/skills`. Every Claude Code conversation then knows to use `taskbit-cli` whenever you ask about your tasks, in any language. It works in the background and never opens the window. "Add a task for Thursday: send the invoice at 3pm" becomes `taskbit-cli add "Send the invoice" --date 2026-12-10 --time 15:00`.

**Other assistants:** give them the same file as instructions, or tell them that `taskbit-cli` is installed and to run `taskbit-cli help`.

### From your own programs

Run `taskbit-cli ... --json` from any language. Or read and write the data file directly: `%USERPROFILE%\.taskbit\tasks.json` (`taskbit-cli path` prints it; set `TASKBIT_HOME` to keep it somewhere else).

The data lives in your user folder rather than in AppData on purpose. Windows gives packaged apps, such as the Claude desktop app, a private copy of AppData that also covers every program they start. A `taskbit-cli` run from inside such an app would then write tasks the Taskbit window never sees. Taskbit 1.4 and earlier used `%APPDATA%\Taskbit`; 1.5 copies that folder over the first time it runs and leaves the old one as a backup.

```json
{
  "version": 1,
  "tasks": [
    {
      "id": "434bb1",
      "title": "Call the bank",
      "date": "2026-12-08",
      "time": "10:00",
      "done": false,
      "notified": false,
      "catchUp": null,
      "createdAt": "2026-12-07T23:08:10",
      "doneAt": null
    }
  ]
}
```

`time` is `null` for a task with no reminder. If you write the file yourself, write a temporary file and rename it over `tasks.json`, so Taskbit never reads half a file.

### A download button for your website

```html
<a href="https://github.com/Obada7174/taskbit/releases/latest/download/Taskbit-windows.zip">
  Download Taskbit for Windows
</a>
```

The link always points to the newest release.

## Build from source

Windows only, and nothing to install: the build uses the C# compiler that comes with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1          # builds dist\Taskbit\ and dist\Taskbit-windows.zip
powershell -ExecutionPolicy Bypass -File tests\selftest.ps1 # clicks through the window by itself
```

The code is in `src/`: `Core.cs` holds storage, dates and texts, `App.cs` the window and reminders, `Cli.cs` the command line. Pushing a tag like `v1.2.0` builds and publishes a release through GitHub Actions.

Pull requests are welcome. Translations go in the `L` class in `Core.cs`.

## License

[MIT](LICENSE). Use it, change it, ship it in your own projects.

---

<div dir="rtl">

## العربية

**Taskbit** برنامج صغير لقائمة المهام، بيقعد بهدوء جنب الساعة بالويندوز، من دون أيقونة عالتاسك بار.

- بتضيف مهمة وبتختار يومها (اليوم، بكرا، أو من التقويم)، وإذا بدك بتحطلها وقت ليطلعلك تذكير.
- النافذة بتفتح على مهام اليوم بس. بالأسهم بتروح ليوم قبل أو بعد، ومن زر اليوم بتختار أي يوم من التقويم، وزر «الكل» بيعرض كل المهام مقسّمة: متأخرة، اليوم، بكرا، لاحقاً.
- بتفتحه من الأيقونة جنب الساعة، وبيختفي لحاله لما تكبس بمكان تاني. التذكيرات بتضل توصلك بالخلفية.
- إذا عندك Claude Code، المثبّت بيضيف مهارة (skill) اسمها taskbit، فبتقدر تقول لـ Claude «شو عندي اليوم؟» أو «ضيفلي اجتماع بكرا الساعة 5» وبيشتغل عالبرنامج بالخلفية.
- فيه وضع فاتح ووضع داكن، وبيدعم العربي من اليمين لليسار. اللغة الافتراضية إنكليزي، وبتبدّلها من زر اللغة تحت.
- فيك تضيف مهام من الترمنال أو من برامجك أو من مساعد ذكاء اصطناعي متل Claude، عن طريق الأداة `taskbit-cli`، وكل هاد بالخلفية.
- مهامك محفوظة بملف واحد على جهازك، من دون حساب ومن دون إنترنت.

**التثبيت** (من PowerShell، ما بدها صلاحيات مدير):

```powershell
$env:TASKBIT_LANG = 'ar'; irm https://raw.githubusercontent.com/Obada7174/taskbit/main/install.ps1 | iex
```

بعد التثبيت بيشتغل لحاله جنب الساعة. بويندوز 10 ممكن تكون الأيقونة مخبّاية ورا السهم ^، اسحبها لجنب الساعة لتضل ظاهرة.

البرنامج مفتوح المصدر برخصة MIT، يعني فيك تستعمله وتعدّل عليه وتحطه ضمن مشاريعك.

</div>
