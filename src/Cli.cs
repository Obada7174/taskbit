// taskbit-cli - add and manage Taskbit tasks from a terminal, a script, another program or an AI assistant.
// The open Taskbit window picks every change up within two seconds.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace Taskbit
{
    static class Cli
    {
        const string Usage = @"taskbit-cli - tasks for the Taskbit taskbar app

  taskbit-cli add <title> [--date D] [--time T] [--catch-up C]   add a task (date defaults to today)
  taskbit-cli list [--all] [--date D]             open tasks (overdue, today, upcoming)
  taskbit-cli today                               open tasks for today and overdue
  taskbit-cli done <id>                           mark done
  taskbit-cli undo <id>                           mark not done
  taskbit-cli edit <id> [--title X] [--date D] [--time T|none] [--catch-up C|none]
  taskbit-cli remove <id>                         delete a task
  taskbit-cli open                                show the Taskbit window
  taskbit-cli quit                                close Taskbit (removes its tray icon)
  taskbit-cli path                                print the data file location
  taskbit-cli config lang ar|en                   app language

  D: 2026-12-10 | today | tomorrow | +3 | thursday | thu | الخميس | بكرا
  T: 14:30 | 9 | 9:30pm
  C: day | 6 | 6h | none   (off by default) if the computer was off or asleep at the reminder time,
     still show it when it is back: for the rest of that day, or for up to that many hours.
     Without it, a reminder missed by more than an hour is skipped.
  <id> may be the first few characters of the id.
  Add --json to any command for machine-readable output.";

        static bool json;

        static int Main(string[] argv)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            List<string> args = argv.ToList();
            json = args.Remove("--json");

            if (args.Count == 0 || args[0] == "help" || args[0] == "--help" || args[0] == "-h" || args[0] == "/?")
            {
                Console.WriteLine(Usage);
                return args.Count == 0 ? 1 : 0;
            }
            if (args[0] == "--version" || args[0] == "version")
            {
                Console.WriteLine("taskbit-cli " + typeof(Cli).Assembly.GetName().Version.ToString(3));
                return 0;
            }

            string cmd = args[0].ToLowerInvariant();
            args.RemoveAt(0);
            try
            {
                switch (cmd)
                {
                    case "add": return Add(args);
                    case "list":
                    case "ls": return List(args, false);
                    case "today": return List(args, true);
                    case "done": return SetDone(args, true);
                    case "undo": return SetDone(args, false);
                    case "edit": return Edit(args);
                    case "remove":
                    case "rm":
                    case "delete": return Remove(args);
                    case "open": return Open();
                    case "quit": return Quit();
                    case "path": Console.WriteLine(Store.TasksPath); return 0;
                    case "config": return ConfigCmd(args);
                    default: return Fail("Unknown command: " + cmd + "\nRun 'taskbit-cli help'.", 1);
                }
            }
            catch (KeyNotFoundException ex) { return Fail("Error: " + ex.Message, 2); }
            catch (ArgumentException ex) { return Fail("Error: " + ex.Message, 1); }
            catch (Exception ex) { return Fail("Error: " + ex.Message, 3); }
        }

        static int Fail(string message, int code)
        {
            if (json) Console.WriteLine(Store.ToJson(new Dictionary<string, object> { { "error", message } }));
            else Console.Error.WriteLine(message);
            return code;
        }

        /// <summary>Removes "--name value" from args and returns value (null if absent).</summary>
        static string TakeOption(List<string> args, params string[] names)
        {
            for (int i = 0; i < args.Count; i++)
            {
                if (names.Contains(args[i]))
                {
                    if (i + 1 >= args.Count) throw new ArgumentException("Missing value after " + args[i]);
                    string v = args[i + 1];
                    args.RemoveRange(i, 2);
                    return v;
                }
            }
            return null;
        }

        static bool TakeFlag(List<string> args, string name) { return args.Remove(name); }

        static DateTime ParseDayOrThrow(string s)
        {
            DateTime d;
            if (!Dates.TryParseDay(s, out d)) throw new ArgumentException("Cannot read date '" + s + "'. Use 2026-12-10, today, tomorrow, +3 or a weekday.");
            return d;
        }

        static string ParseTimeOrThrow(string s)
        {
            string t;
            if (!Dates.TryParseTime(s, out t)) throw new ArgumentException("Cannot read time '" + s + "'. Use 14:30, 9 or 9:30pm.");
            return t;
        }

        static string ParseCatchUpOrThrow(string s)
        {
            string c;
            if (!Dates.TryParseCatchUp(s, out c)) throw new ArgumentException("Cannot read catch-up '" + s + "'. Use day, a number of hours from 1 to 72 (6 or 6h), or none.");
            return c;
        }

        static TaskItem FindOrThrow(TaskData d, string id)
        {
            bool ambiguous;
            TaskItem t = Store.Find(d, id, out ambiguous);
            if (t == null) throw new KeyNotFoundException(ambiguous ? "More than one task starts with '" + id + "'." : "No task with id '" + id + "'.");
            return t;
        }

        static void Print(TaskItem t, string verb)
        {
            if (json) { Console.WriteLine(Store.ToJson(t)); return; }
            Console.WriteLine(verb + " [" + t.id + "] " + t.title + "  - " + t.date + (t.HasTime() ? " " + t.time : "") + CatchUpNote(t));
        }

        static string CatchUpNote(TaskItem t)
        {
            if (string.IsNullOrEmpty(t.catchUp)) return "";
            return t.catchUp == "day" ? "  (catch up: rest of the day)" : "  (catch up: " + t.catchUp + ")";
        }

        static int Add(List<string> args)
        {
            string dateArg = TakeOption(args, "--date", "-d");
            string timeArg = TakeOption(args, "--time", "-t");
            string catchArg = TakeOption(args, "--catch-up");
            string title = string.Join(" ", args).Trim();
            if (title.Length == 0) return Fail("Usage: taskbit-cli add <title> [--date D] [--time T] [--catch-up C]", 1);
            DateTime day = dateArg == null ? DateTime.Today : ParseDayOrThrow(dateArg);
            string time = timeArg == null ? null : ParseTimeOrThrow(timeArg);
            string catchUp = catchArg == null ? null : ParseCatchUpOrThrow(catchArg);
            TaskItem task = Store.NewTask(title, day, time);
            task.catchUp = catchUp;
            Store.Update(d => d.tasks.Add(task));
            Print(task, "Added");
            return 0;
        }

        static int List(List<string> args, bool todayOnly)
        {
            bool all = TakeFlag(args, "--all");
            string dateArg = TakeOption(args, "--date", "-d");
            DateTime today = DateTime.Today;
            IEnumerable<TaskItem> q = Store.Load().tasks.OrderBy(t => t.SortKey(), StringComparer.Ordinal);
            if (!all) q = q.Where(t => !t.done);
            if (dateArg != null) { string iso = Dates.Iso(ParseDayOrThrow(dateArg)); q = q.Where(t => t.date == iso); }
            if (todayOnly) q = q.Where(t => t.GetDay() <= today);
            List<TaskItem> items = q.ToList();

            if (json) { Console.WriteLine(Store.ToJson(items)); return 0; }
            if (items.Count == 0) { Console.WriteLine("No tasks."); return 0; }
            foreach (TaskItem t in items)
            {
                string mark = t.done ? "[x]" : (t.GetDay() < today ? "[!]" : "[ ]");
                Console.WriteLine(mark + " " + t.id + "  " + t.date + (t.HasTime() ? " " + t.time : "      ") + "  " + t.title + CatchUpNote(t));
            }
            return 0;
        }

        static int SetDone(List<string> args, bool done)
        {
            if (args.Count != 1) return Fail("Usage: taskbit-cli " + (done ? "done" : "undo") + " <id>", 1);
            TaskItem task = Store.Update(d => { TaskItem t = FindOrThrow(d, args[0]); Store.SetDone(t, done); return t; });
            Print(task, done ? "Done" : "Reopened");
            return 0;
        }

        static int Edit(List<string> args)
        {
            string title = TakeOption(args, "--title");
            string dateArg = TakeOption(args, "--date", "-d");
            string timeArg = TakeOption(args, "--time", "-t");
            string catchArg = TakeOption(args, "--catch-up");
            if (args.Count != 1 || (title == null && dateArg == null && timeArg == null && catchArg == null))
                return Fail("Usage: taskbit-cli edit <id> [--title X] [--date D] [--time T|none] [--catch-up C|none]", 1);
            string newDate = dateArg == null ? null : Dates.Iso(ParseDayOrThrow(dateArg));
            bool clearTime = timeArg != null && (timeArg == "none" || timeArg == "-");
            string newTime = timeArg == null || clearTime ? null : ParseTimeOrThrow(timeArg);
            string newCatchUp = catchArg == null ? null : ParseCatchUpOrThrow(catchArg);

            TaskItem task = Store.Update(d =>
            {
                TaskItem t = FindOrThrow(d, args[0]);
                if (title != null && title.Trim().Length > 0) t.title = title.Trim();
                if (newDate != null) { t.date = newDate; t.notified = false; }
                if (clearTime) t.time = null;
                else if (newTime != null) { t.time = newTime; t.notified = false; }
                if (catchArg != null) t.catchUp = newCatchUp;
                return t;
            });
            Print(task, "Updated");
            return 0;
        }

        static int Remove(List<string> args)
        {
            if (args.Count != 1) return Fail("Usage: taskbit-cli remove <id>", 1);
            TaskItem task = Store.Update(d => { TaskItem t = FindOrThrow(d, args[0]); d.tasks.Remove(t); return t; });
            Print(task, "Removed");
            return 0;
        }

        static int Open()
        {
            string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Taskbit.exe");
            if (!File.Exists(exe)) return Fail("Taskbit.exe not found next to taskbit-cli.exe.", 2);
            Process.Start(exe);
            return 0;
        }

        static int Quit()
        {
            System.Threading.EventWaitHandle quit;
            if (!System.Threading.EventWaitHandle.TryOpenExisting("Taskbit.App.Quit", out quit))
            {
                Console.WriteLine("Taskbit is not running.");
                return 0;
            }
            quit.Set();
            Console.WriteLine("Asked Taskbit to close.");
            return 0;
        }

        static int ConfigCmd(List<string> args)
        {
            Config c = Store.LoadConfig();
            if (args.Count == 2 && args[0] == "lang" && (args[1] == "ar" || args[1] == "en"))
            {
                c.lang = args[1];
                Store.SaveConfig(c);
                Console.WriteLine("Language set to " + c.lang + ". Restart Taskbit or pick it from the tray menu.");
                return 0;
            }
            if (args.Count == 0) { Console.WriteLine(Store.ToJson(c)); return 0; }
            return Fail("Usage: taskbit-cli config lang ar|en", 1);
        }
    }
}
