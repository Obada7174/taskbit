// Taskbit - a tiny task list for the Windows taskbar.
// Shared core: data model, storage, date parsing, strings.
// Written for the C# 5 compiler that ships with Windows (.NET Framework 4.x).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

[assembly: AssemblyTitle("Taskbit")]
[assembly: AssemblyProduct("Taskbit")]
[assembly: AssemblyDescription("A tiny task list for the Windows taskbar")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.5.0.0")]

namespace Taskbit
{
    public class TaskItem
    {
        public string id { get; set; }
        public string title { get; set; }
        /// <summary>yyyy-MM-dd</summary>
        public string date { get; set; }
        /// <summary>HH:mm, or null for an all-day task</summary>
        public string time { get; set; }
        public bool done { get; set; }
        /// <summary>true once the reminder for this task was shown</summary>
        public bool notified { get; set; }
        /// <summary>
        /// Off (null) by default. If the reminder was missed because the computer was off or asleep,
        /// "day" still shows it later the same day, and "6h" shows it up to 6 hours after its time.
        /// Without it, a reminder missed by more than an hour is skipped.
        /// </summary>
        public string catchUp { get; set; }
        public string createdAt { get; set; }
        public string doneAt { get; set; }

        public DateTime GetDay()
        {
            DateTime d;
            if (DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                return d;
            return DateTime.Today;
        }

        public bool HasTime() { return !string.IsNullOrEmpty(time); }

        public DateTime? GetDueAt()
        {
            if (!HasTime()) return null;
            TimeSpan t;
            if (!TimeSpan.TryParseExact(time, "hh\\:mm", CultureInfo.InvariantCulture, out t)) return null;
            return GetDay().Add(t);
        }

        /// <summary>The last moment a due reminder is still shown: one hour after it, or later with catchUp.</summary>
        public DateTime? ShowUntil()
        {
            DateTime? due = GetDueAt();
            if (!due.HasValue) return null;
            DateTime normal = due.Value.AddHours(1);
            if (catchUp == "day") { DateTime end = due.Value.Date.AddDays(1); return end > normal ? end : normal; }
            int hours;
            if (Dates.TryParseCatchUpHours(catchUp, out hours)) { DateTime end = due.Value.AddHours(hours); return end > normal ? end : normal; }
            return normal;
        }

        /// <summary>Sort key: date, then timed tasks by time, then all-day tasks, then creation.</summary>
        public string SortKey()
        {
            return (date ?? "") + " " + (HasTime() ? time : "99:99") + " " + (createdAt ?? "");
        }
    }

    public class TaskData
    {
        public int version { get; set; }
        public List<TaskItem> tasks { get; set; }
        public TaskData() { version = 1; tasks = new List<TaskItem>(); }
    }

    public class Config
    {
        public string lang { get; set; }
        public bool onTop { get; set; }
        public bool showDone { get; set; }
        /// <summary>system, light or dark</summary>
        public string theme { get; set; }
    }

    public static class Store
    {
        static readonly Mutex DataLock = new Mutex(false, "Taskbit.DataLock");

        static bool migrated;

        /// <summary>
        /// %USERPROFILE%\.taskbit, or TASKBIT_HOME if set.
        /// Not under AppData: Windows gives packaged apps (the Claude desktop app, for one) and every
        /// program they start a private copy of AppData, so a taskbit-cli run from there would write
        /// tasks the Taskbit window never sees. The user profile folder itself is shared by everyone.
        /// </summary>
        public static string Dir
        {
            get
            {
                string env = Environment.GetEnvironmentVariable("TASKBIT_HOME");
                if (!string.IsNullOrEmpty(env)) return env;
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".taskbit");
                if (!migrated) { migrated = true; MigrateFrom(OldDir, dir); }
                return dir;
            }
        }

        /// <summary>Where Taskbit 1.4 and earlier kept their data.</summary>
        public static string OldDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Taskbit"); }
        }

        /// <summary>The first time the new folder is used, copies the old tasks and settings into it.
        /// The old folder is left as it was, as a backup.</summary>
        static void MigrateFrom(string oldDir, string newDir)
        {
            try
            {
                if (File.Exists(Path.Combine(newDir, "tasks.json"))) return;
                Directory.CreateDirectory(newDir);
                foreach (string name in new[] { "tasks.json", "config.json" })
                {
                    string from = Path.Combine(oldDir, name), to = Path.Combine(newDir, name);
                    if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to);
                }
            }
            catch { }
        }

        public static string TasksPath { get { return Path.Combine(Dir, "tasks.json"); } }
        public static string ConfigPath { get { return Path.Combine(Dir, "config.json"); } }

        static JavaScriptSerializer NewSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            return s;
        }

        static T WithLock<T>(Func<T> f)
        {
            bool got = false;
            try
            {
                try { got = DataLock.WaitOne(5000); }
                catch (AbandonedMutexException) { got = true; }
                return f();
            }
            finally
            {
                if (got) DataLock.ReleaseMutex();
            }
        }

        public static TaskData Load()
        {
            return WithLock(() => LoadUnlocked());
        }

        static TaskData LoadUnlocked()
        {
            string path = TasksPath;
            if (!File.Exists(path)) return new TaskData();
            string text = ReadShared(path);
            if (string.IsNullOrWhiteSpace(text)) return new TaskData();
            try
            {
                TaskData data = NewSerializer().Deserialize<TaskData>(text);
                if (data == null) data = new TaskData();
                if (data.tasks == null) data.tasks = new List<TaskItem>();
                data.tasks.RemoveAll(t => t == null || string.IsNullOrEmpty(t.id));
                return data;
            }
            catch (Exception)
            {
                // Never throw away a file we cannot read: keep a copy and start fresh.
                string backup = Path.Combine(Dir, "tasks.broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                try { File.Copy(path, backup, true); } catch { }
                return new TaskData();
            }
        }

        static string ReadShared(string path)
        {
            for (int i = 0; ; i++)
            {
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (StreamReader r = new StreamReader(fs, Encoding.UTF8, true))
                        return r.ReadToEnd();
                }
                catch (IOException)
                {
                    if (i >= 10) throw;
                    Thread.Sleep(50);
                }
            }
        }

        static void SaveUnlocked(TaskData data)
        {
            Directory.CreateDirectory(Dir);
            data.tasks = data.tasks.OrderBy(t => t.SortKey(), StringComparer.Ordinal).ToList();
            string json = Json.Pretty(NewSerializer().Serialize(data));
            WriteAtomic(TasksPath, json);
        }

        static void WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            for (int i = 0; ; i++)
            {
                try
                {
                    if (File.Exists(path)) File.Replace(tmp, path, null);
                    else File.Move(tmp, path);
                    return;
                }
                catch (IOException)
                {
                    if (i >= 10) throw;
                    Thread.Sleep(50);
                }
            }
        }

        /// <summary>Load, change and save in one locked step, so the app and the CLI never overwrite each other.</summary>
        public static T Update<T>(Func<TaskData, T> change)
        {
            return WithLock(() =>
            {
                TaskData data = LoadUnlocked();
                T result = change(data);
                SaveUnlocked(data);
                return result;
            });
        }

        public static void Update(Action<TaskData> change)
        {
            Update<bool>(d => { change(d); return true; });
        }

        public static TaskItem NewTask(string title, DateTime day, string time)
        {
            return new TaskItem
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 6),
                title = title.Trim(),
                date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                time = string.IsNullOrEmpty(time) ? null : time,
                done = false,
                notified = false,
                createdAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)
            };
        }

        public static void SetDone(TaskItem t, bool done)
        {
            t.done = done;
            t.doneAt = done ? DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) : null;
        }

        /// <summary>Find by full id or a unique prefix. Returns null if none or ambiguous.</summary>
        public static TaskItem Find(TaskData data, string idOrPrefix, out bool ambiguous)
        {
            ambiguous = false;
            if (string.IsNullOrEmpty(idOrPrefix)) return null;
            TaskItem exact = data.tasks.FirstOrDefault(t => string.Equals(t.id, idOrPrefix, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
            List<TaskItem> matches = data.tasks.Where(t => t.id.StartsWith(idOrPrefix, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count > 1) ambiguous = true;
            return matches.Count == 1 ? matches[0] : null;
        }

        public static Config LoadConfig()
        {
            Config c = null;
            try
            {
                if (File.Exists(ConfigPath))
                    c = NewSerializer().Deserialize<Config>(ReadShared(ConfigPath));
            }
            catch { }
            if (c == null) c = new Config();
            if (c.lang != "ar" && c.lang != "en") c.lang = "en";
            if (c.theme != "light" && c.theme != "dark") c.theme = "system";
            return c;
        }

        public static void SaveConfig(Config c)
        {
            Directory.CreateDirectory(Dir);
            WriteAtomic(ConfigPath, Json.Pretty(NewSerializer().Serialize(c)));
        }

        public static string ToJson(object o)
        {
            return Json.Pretty(NewSerializer().Serialize(o));
        }
    }

    public static class Dates
    {
        static readonly string[] ArabicDays = { "الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت" };

        static string NormalizeArabic(string s)
        {
            return s.Replace("أ", "ا").Replace("إ", "ا").Replace("آ", "ا").Replace("ة", "ه").Replace("ى", "ي").Replace("ً", "");
        }

        /// <summary>
        /// Accepts: yyyy-MM-dd, today, tomorrow, +N (days), a weekday name in English or Arabic
        /// (the next one, today included), and the Arabic words for today/tomorrow.
        /// </summary>
        public static bool TryParseDay(string s, out DateTime day)
        {
            day = DateTime.Today;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim();
            string lower = s.ToLowerInvariant();

            if (DateTime.TryParseExact(s, new[] { "yyyy-MM-dd", "yyyy-M-d", "yyyy/MM/dd", "yyyy/M/d" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) return true;

            string ar = NormalizeArabic(s);
            if (lower == "today" || ar == "اليوم") { day = DateTime.Today; return true; }
            if (lower == "tomorrow" || ar == "بكرا" || ar == "بكره" || ar == "غدا" || ar == "بكرى") { day = DateTime.Today.AddDays(1); return true; }

            int n;
            if (lower.StartsWith("+") && int.TryParse(lower.Substring(1), out n)) { day = DateTime.Today.AddDays(n); return true; }

            for (int i = 0; i < 7; i++)
            {
                DayOfWeek dow = (DayOfWeek)i;
                string en = dow.ToString().ToLowerInvariant();
                string arDay = NormalizeArabic(ArabicDays[i]);
                string arNoAl = arDay.StartsWith("ال") ? arDay.Substring(2) : arDay;
                if (lower == en || lower == en.Substring(0, 3) || ar == arDay || ar == arNoAl || ar == "يوم " + arDay)
                {
                    int diff = ((int)dow - (int)DateTime.Today.DayOfWeek + 7) % 7;
                    day = DateTime.Today.AddDays(diff);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Accepts 9, 9:30, 09:30, 21:05, 9pm, 9:30am. Returns HH:mm.</summary>
        public static bool TryParseTime(string s, out string hhmm)
        {
            hhmm = null;
            if (string.IsNullOrWhiteSpace(s)) return false;
            string t = s.Trim().ToLowerInvariant().Replace(" ", "");
            bool pm = false, am = false;
            if (t.EndsWith("pm")) { pm = true; t = t.Substring(0, t.Length - 2); }
            else if (t.EndsWith("am")) { am = true; t = t.Substring(0, t.Length - 2); }
            string[] parts = t.Split(':', '.');
            int h, m = 0;
            if (parts.Length < 1 || parts.Length > 2 || !int.TryParse(parts[0], out h)) return false;
            if (parts.Length == 2 && !int.TryParse(parts[1], out m)) return false;
            if (pm && h < 12) h += 12;
            if (am && h == 12) h = 0;
            if (h < 0 || h > 23 || m < 0 || m > 59) return false;
            hhmm = h.ToString("00") + ":" + m.ToString("00");
            return true;
        }

        /// <summary>Reads a stored catch-up window in hours: "6h" (or "6" from the command line).</summary>
        public static bool TryParseCatchUpHours(string s, out int hours)
        {
            hours = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            string t = s.Trim().ToLowerInvariant();
            if (t.EndsWith("h")) t = t.Substring(0, t.Length - 1);
            return int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out hours) && hours >= 1 && hours <= 72;
        }

        /// <summary>Accepts day, today, اليوم, 6, 6h, or none/off. Returns the stored form ("day", "6h") or null for off.</summary>
        public static bool TryParseCatchUp(string s, out string value)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(s)) return false;
            string t = s.Trim().ToLowerInvariant();
            if (t == "none" || t == "off" || t == "-") return true;
            if (t == "day" || t == "today" || t == "اليوم") { value = "day"; return true; }
            int h;
            if (TryParseCatchUpHours(t, out h)) { value = h + "h"; return true; }
            return false;
        }

        public static string Iso(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
    }

    /// <summary>Indents compact JSON so the data file stays readable by people (and by Claude).</summary>
    public static class Json
    {
        public static string Pretty(string json)
        {
            StringBuilder sb = new StringBuilder();
            int indent = 0;
            bool inString = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < json.Length) { sb.Append(json[++i]); }
                    else if (c == '"') inString = false;
                    continue;
                }
                switch (c)
                {
                    case '"': inString = true; sb.Append(c); break;
                    case '{':
                    case '[':
                        sb.Append(c);
                        if (i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']')) { sb.Append(json[++i]); break; }
                        indent++; NewLine(sb, indent); break;
                    case '}':
                    case ']':
                        indent--; NewLine(sb, indent); sb.Append(c); break;
                    case ',': sb.Append(c); NewLine(sb, indent); break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(c); break;
                }
            }
            sb.Append('\n');
            return sb.ToString();
        }

        static void NewLine(StringBuilder sb, int indent)
        {
            sb.Append('\n');
            sb.Append(' ', indent * 2);
        }
    }

    public static class L
    {
        public static string Lang = "en";

        static readonly Dictionary<string, string[]> S = new Dictionary<string, string[]>
        {
            // key                 English                                  Arabic
            { "AppTitle",        new[] { "Taskbit",                          "Taskbit" } },
            { "AddPlaceholder",  new[] { "Add a task, then press Enter",     "اكتب مهمة واضغط Enter" } },
            { "Add",             new[] { "Add",                              "إضافة" } },
            { "PickDate",        new[] { "Pick a date",                      "اختر تاريخ" } },
            { "TimeTip",         new[] { "Reminder time",                    "وقت التذكير" } },
            { "SetTime",         new[] { "Set reminder",                     "تعيين التذكير" } },
            { "NoTime",         new[] { "No reminder",                      "بدون تذكير" } },
            { "Overdue",         new[] { "Overdue",                          "متأخرة" } },
            { "Today",           new[] { "Today",                            "اليوم" } },
            { "Tomorrow",        new[] { "Tomorrow",                         "بكرا" } },
            { "Upcoming",        new[] { "Later",                            "لاحقاً" } },
            { "Yesterday",       new[] { "Yesterday",                        "مبارح" } },
            { "ViewAll",         new[] { "All",                              "الكل" } },
            { "PrevDay",         new[] { "Previous day",                     "اليوم اللي قبل" } },
            { "NextDay",         new[] { "Next day",                         "اليوم اللي بعد" } },
            { "ViewDayTip",      new[] { "Show another day",                 "اعرض يوم تاني" } },
            { "Done",            new[] { "Completed",                        "المنجزة" } },
            { "ShowDone",        new[] { "Completed",                        "المنجزة" } },
            { "OnTop",           new[] { "On top",                           "فوق النوافذ" } },
            { "LangSwitch",      new[] { "العربية",                          "English" } },
            { "Theme",           new[] { "Theme",                            "المظهر" } },
            { "ThemeSystem",     new[] { "Match Windows",                    "حسب الويندوز" } },
            { "ThemeLight",      new[] { "Light",                            "فاتح" } },
            { "ThemeDark",       new[] { "Dark",                             "داكن" } },
            { "MarkDone",        new[] { "Mark as done",                     "تم" } },
            { "MarkUndone",      new[] { "Mark as not done",                 "لم تنجز بعد" } },
            { "MoveToday",       new[] { "Move to today",                    "انقلها لليوم" } },
            { "MoveTomorrow",    new[] { "Move to tomorrow",                 "انقلها لبكرا" } },
            { "Edit",            new[] { "Rename",                           "تعديل الاسم" } },
            { "Delete",          new[] { "Delete",                           "حذف" } },
            { "Open",            new[] { "Open Taskbit",                     "افتح Taskbit" } },
            { "Language",        new[] { "Language",                         "اللغة" } },
            { "Exit",            new[] { "Exit",                             "خروج" } },
            { "StillRunning",    new[] { "Still running here, so reminders keep working.", "البرنامج شغّال هون، والتذكيرات رح تضل توصلك." } },
            { "Welcome",         new[] { "Taskbit is running here, next to the clock. Click the icon to open it.", "Taskbit شغّال هون جنب الساعة. اكبس عالأيقونة لتفتحه." } },
            { "Reminder",       new[] { "Reminder",                         "تذكير" } },
            { "Missed",         new[] { "missed",                           "فاتك" } },
            { "LeftToday",       new[] { "{0} left today",                   "باقي {0} لليوم" } },
            { "AllClear",        new[] { "All clear",                        "خلصت مهام اليوم" } },
            { "EmptyTitle",      new[] { "Nothing to do",                    "ما في مهام" } },
            { "EmptyHint",       new[] { "Type a task above and press Enter.", "اكتب مهمة فوق واضغط Enter." } },
        };

        public static string T(string key)
        {
            string[] v;
            if (!S.TryGetValue(key, out v)) return key;
            return Lang == "ar" ? v[1] : v[0];
        }

        public static bool Rtl { get { return Lang == "ar"; } }
    }
}
