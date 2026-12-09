using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;

[assembly: System.Reflection.AssemblyTitle("Nexus Board")]
[assembly: System.Reflection.AssemblyProduct("Nexus Board")]
[assembly: System.Reflection.AssemblyCompany("Nexus x AutSquad")]
[assembly: System.Reflection.AssemblyFileVersion("2.2.18")]
[assembly: System.Reflection.AssemblyVersion("2.2.18")]
[assembly: System.Reflection.AssemblyInformationalVersion("2.2.18")]

namespace NexusBoard
{
    static class Program
    {
        static bool BackupOldExe(string target)
        {
            if (string.IsNullOrEmpty(target) || !File.Exists(target)) return true;
            string dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NexusBoard", "backup");
            Directory.CreateDirectory(dir);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            bool copied = false;
            for (int n = 1; n <= 100 && !copied; n++)
            {
                string candidate = System.IO.Path.Combine(dir, "NexusBoard-" + stamp + (n > 1 ? "-" + n : "") + ".exe");
                if (File.Exists(candidate)) continue;
                try { File.Copy(target, candidate, false); copied = true; }
                catch (System.IO.IOException) { }
            }
            if (!copied) return false;
            var stale = Directory.GetFiles(dir, "NexusBoard-*.exe")
                .OrderByDescending(f => File.GetLastWriteTimeUtc(f))
                .Skip(3);
            foreach (var f in stale)
            {
                try { File.Delete(f); } catch { }
            }
            return true;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);

        public const string Version = "2.2.18";
        // 2.2.7 = 23, 2.2.8 = 24 (server/app/pc/latest.json объявляет код рядом с версией).
        public const int VersionCode = 33;
        public static bool OpenKeyOnStart = false;
        public const string UpdateArg = "/update";

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool AttachConsole(int pid);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        public const int WM_SETREDRAW = 0x0B;

        [STAThread]
        static void Main(string[] args)
        {
            if (NexusBoard.Cli.Cli.ShouldRunAsCli(args))
            {
                AttachConsole(-1);
                try
                {
                    int code = NexusBoard.Cli.Cli.Run(args);
                    Environment.ExitCode = code;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("ERR " + ex.Message);
                    Environment.ExitCode = 1;
                }
                return;
            }

            // неизвестный флаг раньше поднимал окно и висел — печатаем справку
            if (args.Length >= 1 && args[0].StartsWith("--") &&
                args[0] != "--shot" && args[0] != "--shotkey" && args[0] != "--theme" &&
                args[0] != "--lang" && args[0] != "--view" && args[0] != "--open-key" &&
                args[0] != "--fps-test")
            {
                AttachConsole(-1);
                Console.WriteLine(NexusBoard.Cli.Cli.HelpText());
                Environment.ExitCode = 1;
                return;
            }

            if (args.Length >= 2 && args[0] == UpdateArg)
            {
                try
                {
                    string target = args[1];
                    string self = Application.ExecutablePath;
                    // Без резервной копии старого exe целевой файл не трогаем:
                    // прерванное копирование не должно оставлять пользователя без рабочей программы.
                    if (!BackupOldExe(target))
                    {
                        System.Windows.Forms.MessageBox.Show(
                            "Не удалось создать резервную копию " + target +
                            " — обновление отменено, установленная версия не тронута.",
                            "Nexus Board", System.Windows.Forms.MessageBoxButtons.OK,
                            System.Windows.Forms.MessageBoxIcon.Warning);
                        return;
                    }
                    bool copied = false;
                    for (int i = 0; i < 40; i++)
                    {
                        try
                        {
                            File.Copy(self, target, true);
                            copied = true;
                            break;
                        }
                        catch
                        {
                            Thread.Sleep(500);
                        }
                    }
                    if (!copied)
                    {
                        System.Windows.Forms.MessageBox.Show(
                            "Не удалось заменить " + target + ", обновление не установлено." +
                            (File.Exists(target) ? "" : " Резервная копия сохранена в " +
                             System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NexusBoard", "backup") + "."),
                            "Nexus Board", System.Windows.Forms.MessageBoxButtons.OK,
                            System.Windows.Forms.MessageBoxIcon.Warning);
                        return;
                    }
                    System.Diagnostics.Process.Start(target);
                    // временный exe обновления больше не нужен; удаляем его
                    // после выхода текущего процесса
                    try
                    {
                        var psi = new System.Diagnostics.ProcessStartInfo(
                            "cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & del /f /q \"" + self + "\"");
                        psi.UseShellExecute = false;
                        psi.CreateNoWindow = true;
                        System.Diagnostics.Process.Start(psi);
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    System.Windows.Forms.MessageBox.Show(ex.Message, "Nexus Board",
                        System.Windows.Forms.MessageBoxButtons.OK,
                        System.Windows.Forms.MessageBoxIcon.Warning);
                }
                return;
            }

            ServicePointManager.DefaultConnectionLimit = 8;
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            }
            catch
            {
                try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; } catch { }
            }

            if (Array.IndexOf(args, "--fps-test") >= 0) MainForm.FpsTest = true;

            if (args.Length >= 1 && args[0] == "/selftest")
            {
                try
                {
                    var f = new MainForm();
                    f.SelfCheck();
                    Console.WriteLine("SELFTEST OK");
                }
                catch (Exception ex)
                {
                    try
                    {
                        System.IO.File.WriteAllText(
                            System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nexusboard-selftest.txt"),
                            "SELFTEST FAIL " + ex);
                    }
                    catch { }
                }
                return;
            }

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try
                {
                    System.IO.File.AppendAllText(
                        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nexusboard-crash.log"),
                        DateTime.Now.ToString("s") + " UNHANDLED " + e.ExceptionObject + Environment.NewLine);
                }
                catch { }
            };
            Application.ThreadException += (s, e) =>
            {
                try
                {
                    System.IO.File.AppendAllText(
                        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nexusboard-crash.log"),
                        DateTime.Now.ToString("s") + " THREAD " + e.Exception + Environment.NewLine);
                }
                catch { }
                MessageBox.Show(e.Exception.ToString(), "Nexus Board");
                Application.Exit();
            };
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string shot = null, shotTheme = null, shotLang = null, shotView = null;
            bool openKey = args.Length > 0 && args[0] == "--open-key";
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--shot" && i + 1 < args.Length) shot = args[++i];
                else if (args[i] == "--theme" && i + 1 < args.Length) shotTheme = args[++i];
                else if (args[i] == "--lang" && i + 1 < args.Length) shotLang = args[++i];
                else if (args[i] == "--view" && i + 1 < args.Length) shotView = args[++i];
            }
            OpenKeyOnStart = openKey;
            string shotKey = null;
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--shotkey") shotKey = args[i + 1];
            if (shotKey != null)
            {
                string thName = "midnight";
                for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--theme") thName = args[i + 1];
                L.Lang = Array.IndexOf(args, "en") >= 0 ? "en" : "ru";
                var dlg = new KeyDialog(Theme.Get(thName), "0123456789abcdef");
                dlg.Shown += (s2, e2) =>
                {
                    var tmr = new System.Windows.Forms.Timer { Interval = 900 };
                    tmr.Tick += (s3, e3) =>
                    {
                        tmr.Stop();
                        try
                        {
                            var r = dlg.Bounds;
                            using (var bmp = new Bitmap(r.Width, r.Height))
                            {
                                using (var g = Graphics.FromImage(bmp))
                                {
                                    IntPtr hdc = g.GetHdc();
                                    bool ok = PrintWindow(dlg.Handle, hdc, 2);
                                    g.ReleaseHdc(hdc);
                                }
                                bmp.Save(shotKey, System.Drawing.Imaging.ImageFormat.Png);
                            }
                            System.IO.File.WriteAllText(shotKey + ".ok", "ok");
                        }
                        catch (Exception ex) { try { System.IO.File.WriteAllText(shotKey + ".err", ex.Message); } catch { } }
                        dlg.Close();
                    };
                    tmr.Start();
                };
                Application.Run(dlg);
                return;
            }
            if (shot != null)
            {
                var f = new MainForm();
                f.ShotLook(shotTheme, shotLang, shotView);
                try { Cursor.Position = new Point(0, 0); } catch { }
                var worker = new System.Threading.Thread(() =>
                {
                    System.Threading.Thread.Sleep(3000);
                    try
                    {
                        f.BeginInvoke(new Action(() =>
                        {
                            try
                            {
                                try { f.Activate(); SetForegroundWindow(f.Handle); } catch { }
                                System.Threading.Thread.Sleep(400);
                                var r = f.Bounds;
                                using (var bmp = new Bitmap(r.Width, r.Height))
                                {
                                    bool ok = false;
                                    try
                                    {
                                        using (var g = Graphics.FromImage(bmp))
                                        {
                                            IntPtr hdc = g.GetHdc();
                                            ok = PrintWindow(f.Handle, hdc, 2);
                                            g.ReleaseHdc(hdc);
                                        }
                                    }
                                    catch { ok = false; }
                                    bool blank = true;
                                    if (ok)
                                    {
                                        Color first = bmp.GetPixel(4, 4);
                                        for (int x = 4; x < bmp.Width - 4 && blank; x += 37)
                                            for (int y = 4; y < bmp.Height - 4 && blank; y += 29)
                                                if (bmp.GetPixel(x, y) != first) blank = false;
                                    }
                                    if (!ok || blank)
                                    {
                                        using (var g = Graphics.FromImage(bmp))
                                            g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(r.Width, r.Height));
                                    }
                                    var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(shot));
                                    if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
                                    bmp.Save(shot, System.Drawing.Imaging.ImageFormat.Png);
                                }
                                System.IO.File.WriteAllText(shot + ".ok", "ok");
                            }
                            catch (Exception ex) { try { System.IO.File.WriteAllText(shot + ".err", ex.Message); } catch { } }
                            f.Close();
                        }));
                    }
                    catch { try { f.Close(); } catch { } }
                });
                worker.IsBackground = true;
                worker.Start();
                Application.Run(f);
                Environment.Exit(0);
                return;
            }

            var instance = NexusBoard.Cli.Ui.Acquire();
            if (instance == null)
            {
                NexusBoard.Cli.Ui.SignalShow();
                return;
            }
            Application.Run(new MainForm());
            GC.KeepAlive(instance);
        }
    }


    class CodeDialog : Form
    {
        readonly Api api;
        readonly string board;
        readonly string id;
        readonly Theme th;
        TextBox box;
        Label meta;
        Button pullBtn;
        int version = 1;

        public CodeDialog(Api api, string board, Theme th, string id, string title)
        {
            this.api = api;
            this.board = board;
            this.th = th;
            this.id = id;
            Text = string.IsNullOrEmpty(title) ? "Nexus · код" : "Nexus · " + title;
            Width = 980;
            Height = 720;
            MinimumSize = new Size(640, 460);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = th.Back;
            ForeColor = th.Text;
            Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular);

            box = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                AcceptsTab = true,
                BorderStyle = BorderStyle.None,
                BackColor = th.Canvas,
                ForeColor = th.Text,
                Font = FontCache.Get("Consolas", 10f, FontStyle.Regular),
                Dock = DockStyle.Fill
            };
            var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 8), BackColor = th.Back };
            host.Controls.Add(box);

            var bar = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = th.Back };
            meta = new Label
            {
                AutoSize = false,
                Width = 420,
                Height = 40,
                Location = new Point(18, 16),
                ForeColor = th.Dim,
                BackColor = Color.Transparent,
                Font = FontCache.Get("Consolas", 9f, FontStyle.Regular),
                Text = "…"
            };
            bar.Controls.Add(meta);
            pullBtn = MkButton("забрать", 470, (s2, e2) => Pull());
            bar.Controls.Add(pullBtn);
            bar.Controls.Add(MkButton("сохранить", 610, (s2, e2) => Save()));
            bar.Controls.Add(MkButton("закрыть", 750, (s2, e2) => Close()));

            Controls.Add(host);
            Controls.Add(bar);
            Shown += (s2, e2) => Pull();
        }

        Button MkButton(string text, int x, EventHandler click)
        {
            var b = new Button
            {
                Text = text,
                Size = new Size(130, 36),
                Location = new Point(x, 14),
                FlatStyle = FlatStyle.Flat,
                BackColor = th.Card,
                ForeColor = th.Text,
                Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = th.Line;
            b.Click += click;
            return b;
        }

        bool UiAlive { get { return !IsDisposed && IsHandleCreated; } }

        void Ui(Action action)
        {
            try
            {
                if (!UiAlive) return;
                BeginInvoke(action);
            }
            catch { }
        }

        void Pull()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var o = api.CodeGet(board, id);
                    var code = o != null && o.ContainsKey("code") ? o["code"] as Dictionary<string, object> : null;
                    if (code == null) return;
                    string content = Convert.ToString(code["content"]);
                    int ver = Convert.ToInt32(code["version"]);
                    string sha = Convert.ToString(code["sha"]);
                    Ui(() =>
                    {
                        version = ver;
                        box.Text = content;
                        meta.Text = "v" + ver + "  sha=" + sha;
                        pullBtn.Text = "забрать v" + ver;
                    });
                }
                catch (Exception ex)
                {
                    Ui(() => meta.Text = "ERR " + ex.Message);
                }
            });
        }

        void Save()
        {
            string content = box.Text;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string raw;
                try { raw = api.CodeSave(board, id, content, version); }
                catch (Exception ex)
                {
                    Ui(() => meta.Text = "ERR " + ex.Message);
                    return;
                }
                var o = new JavaScriptSerializer().DeserializeObject(raw) as Dictionary<string, object>;
                bool ok = o != null && o.ContainsKey("ok") && Convert.ToBoolean(o["ok"]);
                if (ok)
                {
                    int ver = Convert.ToInt32(o["version"]);
                    string sha = Convert.ToString(o["sha"]);
                    Ui(() =>
                    {
                        version = ver;
                        meta.Text = "сохранено: v" + ver + "  sha=" + sha;
                        pullBtn.Text = "забрать v" + ver;
                    });
                    return;
                }
                string err = o != null && o.ContainsKey("error") ? Convert.ToString(o["error"]) : raw;
                if (err == "conflict")
                {
                    string fresh = o.ContainsKey("content") ? Convert.ToString(o["content"]) : "";
                    int ver = o.ContainsKey("version") ? Convert.ToInt32(o["version"]) : version;
                    Ui(() =>
                    {
                        MessageBox.Show(this,
                            "На сервере уже более новая версия (v" + ver + ").\nСейчас подтяну её, свою правку скопируй заранее.",
                            "Nexus · конфликт версий", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        version = ver;
                        if (!string.IsNullOrEmpty(fresh)) box.Text = fresh;
                        meta.Text = "конфликт: подтянул v" + ver;
                        pullBtn.Text = "забрать v" + ver;
                    });
                    return;
                }
                Ui(() => meta.Text = "ERR " + err);
            });
        }
    }

    static class FontCache
    {
        static readonly System.Collections.Generic.Dictionary<string, Font> map =
            new System.Collections.Generic.Dictionary<string, Font>();

        public static Font Get(string name, float size, FontStyle style)
        {
            string key = name + "|" + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)style;
            Font f;
            if (!map.TryGetValue(key, out f))
            {
                f = new Font(name, size, style);
                map[key] = f;
            }
            return f;
        }
    }

    /// <summary>Токены Nexus Design System v2 (departments/tokens.json). Имена тем
    /// прежние (midnight/frost/graphite), значения — v2: тёмные почти-чёрные,
    /// светлая тёплая, акцент янтарный вместо фиолетового.</summary>
    class Theme
    {
        public string Name;
        public bool IsDark;
        public Color Canvas, Surface, Raised, Overlay, Skeleton;
        public Color BorderSubtle, BorderDefault, BorderStrong;
        public Color TextPrimary, TextSecondary, TextTertiary, TextDisabled, TextOnAccent;
        public Color AccentBase, AccentHover, AccentPressed, AccentSubtle, AccentFocus;
        public Color Success, Danger, DangerSubtle, Info;
        public Color TintHover, TintPressed;

        public Color Back { get { return Canvas; } }
        public Color Back2 { get { return Canvas; } }
        public Color Panel { get { return Canvas; } }
        public Color Card { get { return Surface; } }
        public Color Line { get { return BorderSubtle; } }
        public Color Text { get { return TextPrimary; } }
        public Color Dim { get { return TextSecondary; } }
        public Color Accent { get { return AccentBase; } }
        public Color AccentText { get { return TextOnAccent; } }
        public Color Chip { get { return Raised; } }

        static Theme Dark(string name, Color canvas, Color surface, Color raised, Color overlay,
            Color skeleton, Color borderSubtle, Color borderDefault, Color borderStrong)
        {
            return new Theme
            {
                Name = name,
                IsDark = true,
                Canvas = canvas, Surface = surface, Raised = raised, Overlay = overlay, Skeleton = skeleton,
                BorderSubtle = borderSubtle, BorderDefault = borderDefault, BorderStrong = borderStrong,
                TextPrimary = FromHex("#EDEEF0"), TextSecondary = FromHex("#A0A7B0"),
                TextTertiary = FromHex("#6E7681"), TextDisabled = FromHex("#495059"),
                TextOnAccent = FromHex("#17130A"),
                AccentBase = FromHex("#E8A33D"), AccentHover = FromHex("#F2B14E"),
                AccentPressed = FromHex("#CE8E2C"), AccentSubtle = FromHex("#2B2214"),
                AccentFocus = FromHex("#F2B14E"),
                Success = FromHex("#40A85B"),
                Danger = FromHex("#E5534B"), DangerSubtle = FromHex("#2B1514"),
                Info = FromHex("#548AF7"),
                TintHover = FromHex("#16191D"), TintPressed = FromHex("#1B1E23")
            };
        }

        public static readonly Theme[] All =
        {
            // тёмная v2: почти-чёрный #0B0C0E и 5 ступеней серого из спеки
            Dark("midnight",
                FromHex("#0B0C0E"), FromHex("#121417"), FromHex("#191C20"), FromHex("#20242A"), FromHex("#1A1D21"),
                FromHex("#1F2328"), FromHex("#2A2F36"), FromHex("#3A414B")),
            // светлая v2: тёплый светлый Things, канва #F6F4EF
            new Theme
            {
                Name = "frost",
                IsDark = false,
                Canvas = FromHex("#F6F4EF"), Surface = FromHex("#FCFAF6"), Raised = FromHex("#FFFFFF"),
                Overlay = FromHex("#FFFFFF"), Skeleton = FromHex("#ECE7DD"),
                BorderSubtle = FromHex("#E8E3D8"), BorderDefault = FromHex("#D9D3C6"), BorderStrong = FromHex("#BFB8A8"),
                TextPrimary = FromHex("#201E19"), TextSecondary = FromHex("#5C584E"),
                TextTertiary = FromHex("#8A8578"), TextDisabled = FromHex("#B9B3A5"),
                TextOnAccent = FromHex("#FFFFFF"),
                AccentBase = FromHex("#9A650D"), AccentHover = FromHex("#845509"),
                AccentPressed = FromHex("#6F4607"), AccentSubtle = FromHex("#F3E8CF"),
                AccentFocus = FromHex("#9A650D"),
                Success = FromHex("#2E8A44"),
                Danger = FromHex("#C43D36"), DangerSubtle = FromHex("#F7E4E2"),
                Info = FromHex("#2E6FBE"),
                TintHover = FromHex("#EFEDE7"), TintPressed = FromHex("#EAE7DF")
            },
            // вторая тёмная: та же серая шкала v2 на ступень светлее, тот же янтарь
            Dark("graphite",
                FromHex("#14161A"), FromHex("#1B1E23"), FromHex("#23262C"), FromHex("#2C3038"), FromHex("#1F2226"),
                FromHex("#262B31"), FromHex("#333941"), FromHex("#454D58"))
        };

        public static Color FromHex(string hex)
        {
            return Color.FromArgb(
                Convert.ToInt32(hex.Substring(1, 2), 16),
                Convert.ToInt32(hex.Substring(3, 2), 16),
                Convert.ToInt32(hex.Substring(5, 2), 16));
        }

        public static Theme Get(string name)
        {
            for (int i = 0; i < All.Length; i++)
                if (All[i].Name == name) return All[i];
            return All[0];
        }
    }

    class Settings
    {
        public string Base = "https://board.nexus-your-heper.ru";
        public string Board = "";
        public string Key = "";
        public string Theme = "midnight";
        public string Lang = "ru";
        public string AutoUpdatedTo = "";
        public bool Fps = false;
        public int DownloadTimeoutSec = 180;
        public int DownloadReadTimeoutSec = 60;

        static string File_
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NexusBoard");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.json");
            }
        }

        public static Settings Load()
        {
            try
            {
                string raw = File.ReadAllText(File_, Encoding.UTF8);
                var s = new JavaScriptSerializer().Deserialize<Settings>(raw);
                if (s != null) return s;
            }
            catch { }
            return new Settings();
        }

        public void Save()
        {
            try
            {
                File.WriteAllText(File_, new JavaScriptSerializer().Serialize(this), Encoding.UTF8);
            }
            catch { }
        }
    }

    static class L
    {
        static readonly Dictionary<string, string[]> D = new Dictionary<string, string[]>
        {
            { "app", new[] { "Nexus Board", "Nexus Board" } },
            { "all", new[] { "Всё", "All" } },
            { "today", new[] { "сегодня", "today" } },
            { "refresh", new[] { "Обновить", "Refresh" } },
            { "add", new[] { "+ Задача", "+ Task" } },
            { "theme", new[] { "Тема", "Theme" } },
            { "settings", new[] { "Настройки", "Settings" } },
            { "loading", new[] { "Загрузка…", "Loading…" } },
            { "empty", new[] { "Пока пусто. Добавь задачу или подключи ИИ по ключу.", "Nothing yet. Add a task or connect an AI with the key." } },
            { "key", new[] { "ключ", "key" } },
            { "server", new[] { "Адрес сервера", "Server URL" } },
            { "sync", new[] { "Ключ синхронизации доски", "Board sync key" } },
            { "sync_hint", new[] { "Один и тот же ключ на ПК и телефоне даёт одну доску. Можно набирать группами: 7140-A973-CFE1-946D.", "Same key on PC and phone means one shared board. You can type it in groups: 7140-A973-CFE1-946D." } },
            { "newboard", new[] { "Новый ключ доски", "New board key" } },
            { "copied", new[] { "Ключ скопирован", "Key copied" } },
            { "save", new[] { "Сохранить", "Save" } },
            { "save_task", new[] { "Сохранить задачу", "Save task" } },
            { "save_settings", new[] { "Сохранить настройки", "Save settings" } },
            { "cancel", new[] { "Отмена", "Cancel" } },
            { "title", new[] { "Заголовок", "Title" } },
            { "note", new[] { "Заметка", "Note" } },
            { "section", new[] { "Раздел", "Section" } },
            { "status", new[] { "Статус", "Status" } },
            { "progress", new[] { "Готово, %", "Progress, %" } },
            { "delete", new[] { "Удалить", "Delete" } },
            { "newsect", new[] { "Новый раздел", "New section" } },
            { "sectname", new[] { "Название раздела", "Section name" } },
            { "update", new[] { "Доступна версия", "Version available" } },
            { "doupdate", new[] { "Обновить", "Update" } },
            { "later", new[] { "Позже", "Later" } },
            { "offline", new[] { "нет связи с сервером", "server unreachable" } },
            { "about", new[] { "Доска задач, которую заполняет твой ИИ. Ключ общий с телефоном.", "A task board your own AI fills in. The key is shared with the phone." } },
            { "todo", new[] { "дальше", "next" } },
            { "doing", new[] { "сейчас", "now" } },
            { "blocked", new[] { "ждёт", "waiting" } },
            { "done", new[] { "готово", "done" } },
            { "copy", new[] { "Копировать", "Copy" } },
            { "err", new[] { "Ошибка", "Error" } },
            { "tab_board", new[] { "Доска", "Board" } },
            { "tab_train", new[] { "Обучение", "Training" } },
            { "tab_views", new[] { "Разделы", "Sections" } },
            { "tab_chat", new[] { "Чат", "Chat" } },
            { "chat_hint", new[] { "Написать ИИ…", "Message the AI…" } },
            { "chat_send", new[] { "Отправить", "Send" } },
            { "chat_empty", new[] { "Пока пусто. Напиши первым, я отвечу здесь.", "Nothing yet. Say hi, I will answer here." } },
            { "chat_me", new[] { "ты", "you" } },
            { "chat_ai", new[] { "ИИ", "AI" } },
            { "tr_running", new[] { "идёт обучение", "training in progress" } },
            { "tr_dead", new[] { "обучение остановлено", "training is not running" } },
            { "tr_loss", new[] { "loss", "loss" } },
            { "tr_eta", new[] { "осталось", "eta" } },
            { "tr_rate", new[] { "скорость", "rate" } },
            { "tr_step", new[] { "шаг", "step" } },
            { "tr_chain", new[] { "Цепочка", "Chain" } },
            { "tr_log", new[] { "Хвост лога", "Log tail" } },
            { "tr_nokey", new[] { "Добавь ключ Nexus в настройках, чтобы видеть обучение.", "Add a Nexus key in settings to see training." } },
            { "connect", new[] { "Как подключить", "How to connect" } },
            { "nexus_key", new[] { "Ключ Nexus (включает вкладку «Обучение»)", "Nexus key (unlocks the Training tab)" } },
            { "nexus_hint", new[] { "необязательно", "optional" } },
            { "connect_body", new[] { "1. Это личная доска, ключ ниже.\n2. Тот же ключ на телефоне (долгое нажатие по заголовку) даёт одну доску на двух устройствах.\n3. ИИ заполняет её запросами POST /api/b/add?b=КЛЮЧ (title, note, status, progress).\n4. Вкладки-разделы: POST /api/b/section/add?b=КЛЮЧ.\n5. Данные идут через сайт, поэтому работает в любой сети.", "1. This is a personal board; its key is below.\n2. The same key on the phone (long-press the title) gives one board on both devices.\n3. An AI fills it with POST /api/b/add?b=KEY (title, note, status, progress).\n4. Tabs: POST /api/b/section/add?b=KEY.\n5. Data goes through the website, so it works on any network." } },
            { "key_btn", new[] { "Ключ доски", "Board key" } },
            { "add_task", new[] { "Новая задача", "New task" } },
            { "create_task", new[] { "Создать задачу", "Create task" } },
            { "more", new[] { "Ещё", "More" } },
            { "retry", new[] { "Повторить", "Retry" } },
            { "offline_msg", new[] { "Нет связи с сервером. Показаны данные последней синхронизации.", "No connection to the server. Showing the last synced data." } },
            { "empty_board", new[] { "ДОСКА · 0 ЗАПИСЕЙ", "BOARD · 0 ENTRIES" } },
            { "copy_sync", new[] { "Скопировать ключ доски", "Copy board key" } },
            { "copy_nexus", new[] { "Скопировать ключ Nexus", "Copy Nexus key" } },
            { "st_todo", new[] { "ПЛАН", "PLAN" } },
            { "st_doing", new[] { "В РАБОТЕ", "IN PROGRESS" } },
            { "st_blocked", new[] { "БЛОК", "BLOCKED" } },
            { "st_done", new[] { "ГОТОВО", "DONE" } },
            { "st_dropped", new[] { "СНЯТО", "DROPPED" } },
        };

        public static string Lang = "ru";

        public static string T(string key)
        {
            if (!D.ContainsKey(key)) return key;
            return Lang == "en" ? D[key][1] : D[key][0];
        }
    }

    class TimeoutWebClient : WebClient
    {
        public int TimeoutMs = 8000;

        protected override WebRequest GetWebRequest(Uri address)
        {
            WebRequest r = base.GetWebRequest(address);
            if (r != null) r.Timeout = TimeoutMs;
            return r;
        }
    }

    class Api
    {
        public string Base;
        public string Key = "";
        public int DownloadTimeoutMs = 180000;
        public int DownloadReadWriteTimeoutMs = 60000;

        public Api(string baseUrl)
        {
            Base = baseUrl.TrimEnd('/');
        }

        string WithKey(string path)
        {
            if (string.IsNullOrEmpty(Key)) return path;
            if (path.Contains("k=")) return path;
            if (!path.StartsWith("/api/b/") && !path.StartsWith("/api/c/")) return path;
            return path + (path.Contains("?") ? "&" : "?") + "k=" + Uri.EscapeDataString(Key);
        }

        string Get(string path)
        {
            using (var wc = new TimeoutWebClient())
            {
                wc.Encoding = Encoding.UTF8;
                wc.Headers.Add("User-Agent", "NexusBoardPC/" + Program.Version);
                return wc.DownloadString(Base + WithKey(path));
            }
        }

        string Post(string path, string json)
        {
            using (var wc = new TimeoutWebClient { TimeoutMs = 15000 })
            {
                wc.Encoding = Encoding.UTF8;
                wc.Headers.Add("Content-Type", "application/json");
                wc.Headers.Add("User-Agent", "NexusBoardPC/" + Program.Version);
                return wc.UploadString(Base + WithKey(path), json);
            }
        }

        public string NewBoard()
        {
            var o = new JavaScriptSerializer().DeserializeObject(Post("/api/b/new", "{}")) as Dictionary<string, object>;
            return o != null && o.ContainsKey("id") ? Convert.ToString(o["id"]) : "";
        }

        public Dictionary<string, object> Train()
        {
            string path = "/api/train" + (string.IsNullOrEmpty(Key) ? "" : "?k=" + Key);
            return new JavaScriptSerializer().DeserializeObject(Get(path)) as Dictionary<string, object>;
        }

        public Dictionary<string, object> Snapshot(string board)
        {
            return new JavaScriptSerializer().DeserializeObject(Get("/api/b/tasks?b=" + board)) as Dictionary<string, object>;
        }

        public void AddTask(string board, string title, string note, string section, string status, int progress)
        {
            var d = new Dictionary<string, object>
            {
                { "title", title }, { "note", note }, { "section", section },
                { "status", status }, { "progress", progress }, { "mode", "task" }
            };
            Post("/api/b/add?b=" + board, new JavaScriptSerializer().Serialize(d));
        }

        public void UpdateTask(string board, string id, Dictionary<string, object> fields)
        {
            fields["id"] = id;
            Post("/api/b/update?b=" + board, new JavaScriptSerializer().Serialize(fields));
        }

        public void AddSection(string board, string name)
        {
            Post("/api/b/section/add?b=" + board, new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "name", name } }));
        }

        /// <summary>Возвращает id созданного раздела (сервер сам его выдаёт) или "".</summary>
        public string AddSectionEx(string board, string name)
        {
            try
            {
                string raw = Post("/api/b/section/add?b=" + board,
                    new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "name", name } }));
                var o = new JavaScriptSerializer().DeserializeObject(raw) as Dictionary<string, object>;
                var sec = o != null && o.ContainsKey("section") ? o["section"] as Dictionary<string, object> : null;
                if (sec != null && sec.ContainsKey("id")) return Convert.ToString(sec["id"]);
            }
            catch { }
            return "";
        }

        int PostStatus(string path, string json)
        {
            try
            {
                Post(path, json);
                return 200;
            }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                return r == null ? 0 : (int)r.StatusCode;
            }
            catch { return 0; }
        }

        /// <summary>POST /api/b/delete — настоящие удаление задачи. 200 ок, 404 — старый сервер.</summary>
        public int DeleteTask(string board, string id)
        {
            return PostStatus("/api/b/delete?b=" + board,
                new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "id", id } }));
        }

        /// <summary>POST /api/b/section/set — переименование раздела. 404 — маршрута нет.</summary>
        public int SectionSave(string board, string id, string name)
        {
            return PostStatus("/api/b/section/set?b=" + board,
                new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "id", id }, { "name", name } }));
        }

        public int SectionDel(string board, string id)
        {
            return PostStatus("/api/b/section/del?b=" + board,
                new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "id", id } }));
        }

        public Dictionary<string, object> ChatList(string board, long since)
        {
            return new JavaScriptSerializer().DeserializeObject(
                Get("/api/c/list?board=" + board + "&since=" + since + "&limit=200")) as Dictionary<string, object>;
        }

        public void ChatSend(string board, string from, string text)
        {
            var d = new Dictionary<string, object> { { "board", board }, { "from", from }, { "text", text } };
            Post("/api/c/send", new JavaScriptSerializer().Serialize(d));
        }

        public Dictionary<string, object> Views(string board)
        {
            return new JavaScriptSerializer().DeserializeObject(Get("/api/b/views?b=" + board)) as Dictionary<string, object>;
        }

        public Dictionary<string, object> Activity(string board)
        {
            try { return new JavaScriptSerializer().DeserializeObject(Get("/api/b/activity?b=" + board)) as Dictionary<string, object>; }
            catch { return null; }
        }

        public Dictionary<string, object> CodeGet(string board, string id)
        {
            return new JavaScriptSerializer().DeserializeObject(Get("/api/b/code?b=" + board + "&id=" + id)) as Dictionary<string, object>;
        }

        public string CodeSave(string board, string id, string content, int ifVersion)
        {
            var d = new Dictionary<string, object> { { "id", id }, { "content", content }, { "ifVersion", ifVersion } };
            string body = new JavaScriptSerializer().Serialize(d);
            using (var wc = new TimeoutWebClient { TimeoutMs = 15000 })
            {
                wc.Encoding = Encoding.UTF8;
                wc.Headers.Add("Content-Type", "application/json");
                wc.Headers.Add("User-Agent", "NexusBoardPC/" + Program.Version);
                try
                {
                    return wc.UploadString(Base + WithKey("/api/b/code/save?b=" + board), body);
                }
                catch (WebException e)
                {
                    var resp = e.Response as HttpWebResponse;
                    if (resp != null)
                    {
                        using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) return sr.ReadToEnd();
                    }
                    throw;
                }
            }
        }

        public string CheckUpdate()
        {
            try
            {
                return Get("/api/app/pc");
            }
            catch
            {
                return "";
            }
        }

        /// <summary>Потоковое скачивание обновления — для показа процентов.
        /// Таймауты раздельные и настраиваемые: до ответа (включая соединение)
        /// и на одну операцию чтения — медленный сервер не рвёт загрузку.</summary>
        public System.Net.HttpWebResponse Download(string url)
        {
            var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
            req.UserAgent = "NexusBoardPC/" + Program.Version;
            req.Timeout = Math.Max(10000, DownloadTimeoutMs);
            req.ReadWriteTimeout = Math.Max(10000, DownloadReadWriteTimeoutMs);
            return (System.Net.HttpWebResponse)req.GetResponse();
        }
    }

    class TaskItem
    {
        public string Id, Title, Note, Mode, Status, Section, Updated;
        public int Progress;
    }

    class SectionItem
    {
        public string Id, Name;
    }

    class ChatMsg
    {
        public string Id, From, Text;
        public long Ts;
    }

    class BufFlow : FlowLayoutPanel
    {
        public BufFlow()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();
        }
    }

    class Round : Panel
    {
        public int Radius = 8;
        public Color Fill = Color.White;
        public Color BorderColor = Color.Gray;
        /// <summary>Состояния v2 (спека §6): hover/pressed — тинт поверх обычной заливки
        /// и рамка border.strong. Пустой FillHover = интерактива нет, ховеры не рисуются.</summary>
        public Color FillHover = Color.Empty, FillPressed = Color.Empty, BorderHover = Color.Empty;
        bool hover, pressed;
        /// <summary>Дорисовка содержимого прямо в карточке (текст, полоса прогресса) —
        /// вместо дочерних Label/Panel: на каждый контрол приходится свой HWND,
        /// и создание ~350 HWND при rebuild'е списка — основной остаточный тормоз.</summary>
        public Action<Graphics> DrawHook;

        public Round()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            // BackColor=Transparent здесь был главным тормозом: GDI-симуляция прозрачности
            // перерисовывает родителя под каждым контролом. Задаётся конкретный цвет
            // подложки (th.Panel у карточек в списках, th.Card у детей карточки) в местах создания.
        }

        void ResetState()
        {
            hover = pressed = false;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!FillHover.IsEmpty) { hover = true; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover || pressed) ResetState();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!FillPressed.IsEmpty && e.Button == MouseButtons.Left) { pressed = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (pressed) { pressed = false; Invalidate(); }
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            ResetState();
        }

        /// <summary>
        /// Прозрачные дети поверх Round — главный тормоз: Label с BackColor=Transparent
        /// заставляет GDI перерисовывать родителя (заливка+антиалиасная рамка) для каждого
        /// лейбла на каждый кадр. Opaque-дети убирают этот каскад.
        /// </summary>
        public void OpaqueChildren()
        {
            foreach (Control c in Controls)
                if (c.BackColor == Color.Transparent) c.BackColor = Fill;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = pressed && !FillPressed.IsEmpty ? FillPressed : hover && !FillHover.IsEmpty ? FillHover : Fill;
            Color border = hover && !BorderHover.IsEmpty ? BorderHover : BorderColor;
            using (var path = Path_(rect, Radius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(border)) g.DrawPath(p, path);
            }
            if (DrawHook != null) DrawHook(g);
        }

        
        public static GraphicsPath Path_(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    class FlatButton : Button
    {
        public Color HoverColor = Color.Empty;

        public FlatButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
    }

    /// <summary>Кнопка дизайн-системы v2 (спека §8.1): высота 32, радиус 6, текст
    /// bodyStrong. Варианты: 0 primary, 1 secondary, 2 ghost.</summary>
    class DsButton : Control
    {
        public int Variant;
        public Theme th;
        bool hover, down;

        public DsButton(Theme theme)
        {
            th = theme;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Height = 32;
            Font = FontCache.Get("Segoe UI Semibold", 10.5f, FontStyle.Regular);
        }

        public void SizeToText()
        {
            Width = Math.Max(56, TextRenderer.MeasureText(Text, Font).Width + 24);
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { if (down) { down = false; Invalidate(); } }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var t = th ?? Theme.Get("midnight");
            Color fill = Color.Transparent, border = Color.Transparent, text;
            if (!Enabled)
            {
                fill = Variant == 0 ? Color.FromArgb(102, t.AccentBase) : Color.FromArgb(102, t.Skeleton);
                text = Variant == 0 ? Color.FromArgb(102, t.TextOnAccent) : Color.FromArgb(102, t.TextDisabled);
                border = Variant == 1 ? Color.FromArgb(102, t.BorderDefault) : Color.Transparent;
            }
            else if (Variant == 0)
            {
                fill = down ? t.AccentPressed : hover ? t.AccentHover : t.AccentBase;
                text = t.TextOnAccent;
            }
            else if (Variant == 1)
            {
                fill = down ? t.TintPressed : hover ? t.Raised : Color.Transparent;
                border = hover ? t.BorderStrong : t.BorderDefault;
                text = t.TextPrimary;
            }
            else
            {
                fill = down ? t.TintPressed : hover ? t.TintHover : Color.Transparent;
                text = hover ? t.TextPrimary : t.TextSecondary;
            }
            using (var path = Round.Path_(new Rectangle(0, 0, Width - 1, Height - 1), 6))
            {
                if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (border.A > 0) using (var p = new Pen(border)) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), text,
                TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Focused)
                using (var p = new Pen(t.AccentFocus, 2))
                    g.DrawRectangle(p, new Rectangle(2, 2, Width - 5, Height - 5));
        }
    }

    /// <summary>Чип v2 (спека §8.4): высота 22, радиус 4, selected-стиль —
    /// фон accent.subtle, текст/рамка accent.base.</summary>
    class DsChip : Control
    {
        public Theme th;

        public DsChip(Theme theme)
        {
            th = theme;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Height = 22;
            Font = FontCache.Get("Segoe UI", 9f, FontStyle.Regular);
        }

        public void SizeToText()
        {
            Width = TextRenderer.MeasureText(Text, Font).Width + 16;
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var t = th ?? Theme.Get("midnight");
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Round.Path_(rect, 4))
            {
                using (var b = new SolidBrush(t.AccentSubtle)) g.FillPath(b, path);
                using (var p = new Pen(t.AccentBase)) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), t.AccentBase,
                TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>Вкладка v2 (спека §8.5): высота 32, активная — text.primary + линия
    /// 2px accent снизу, счётчик monoValue справа, hover — тинт.</summary>
    class TabItem : Control
    {
        public string Count = "";
        public bool Active;
        public Theme th;
        bool hover;

        public TabItem(Theme theme)
        {
            th = theme;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Height = 32;
        }

        public void SizeToText()
        {
            var fText = FontCache.Get("Segoe UI", 10.5f, FontStyle.Regular);
            int w = TextRenderer.MeasureText(Text, fText).Width + 24;
            if (Count.Length > 0)
                w += 8 + TextRenderer.MeasureText(Count, FontCache.Get("Cascadia Mono", 9f, FontStyle.Regular)).Width;
            Width = w;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var t = th ?? Theme.Get("midnight");
            var fText = FontCache.Get("Segoe UI", 10.5f, FontStyle.Regular);
            var fCnt = FontCache.Get("Cascadia Mono", 9f, FontStyle.Regular);
            if (hover && !Active)
                using (var path = Round.Path_(new Rectangle(0, 0, Width - 1, Height - 1), 6))
                    using (var b = new SolidBrush(t.TintHover)) g.FillPath(b, path);
            int tw = TextRenderer.MeasureText(Text, fText).Width;
            TextRenderer.DrawText(g, Text, fText, new Rectangle(12, 0, tw + 4, Height),
                Active ? t.TextPrimary : t.TextSecondary,
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Count.Length > 0)
                TextRenderer.DrawText(g, Count, fCnt, new Rectangle(12 + tw + 8, 0, Width - 12 - tw - 8, Height),
                    t.TextTertiary, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            if (Active)
                using (var b = new SolidBrush(t.AccentBase)) g.FillRectangle(b, 0, Height - 2, Width, 2);
        }
    }

    class MainForm : Form
    {
        readonly Settings settings;
        Theme th;
        Api api;
        string boardId = "";
        List<TaskItem> tasks = new List<TaskItem>();
        List<SectionItem> sections = new List<SectionItem>();
        string activeSection = "";
        DateTime lastSync = DateTime.MinValue;
        bool owner = false;
        bool trainView = false;
        bool chatView = false;
        bool viewsView = false;
        List<Dictionary<string, object>> blocks = new List<Dictionary<string, object>>();
        List<Dictionary<string, object>> feed = new List<Dictionary<string, object>>();
        int listCardWidth = 680;
        string blocksVersion = "";
        // Сигнатуры последнего отрисованного состояния: если данные не менялись,
        // список/вкладки не пересобираются и не инвалидируются (раньше — полный rebuild каждые 10 с).
        string listSig = "";
        string tabsSig = "";
        public static bool FpsTest;
        System.Diagnostics.Stopwatch fpsWatch;

        void FpsLog(string s)
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nexusboard-fps.txt"),
                    DateTime.Now.ToString("HH:mm:ss.fff ") + s + Environment.NewLine);
            }
            catch { }
        }
        List<ChatMsg> chatMsgs = new List<ChatMsg>();
        long chatLast = 0;
        Dictionary<string, object> train;

        Label lblTitle, lblSub;
        FlowLayoutPanel tabs, list;
        DsButton btnRefresh, btnMenu, btnUpdate, btnKey, btnAdd;
        DsChip chipTheme;
        Panel headerPanel, statusbar;
        string sbRight = "";
        // состояния главного экрана (спека §6): скелетон до первого синка,
        // оффлайн-плашка поверх сохранённых данных
        bool firstLoad = true;
        bool offline;
        DateTime skeletonShownAt = DateTime.MinValue;
        System.Windows.Forms.Timer skeletonTimer;
        List<Round> skeletonCards;
        Panel chatBar;
        TextBox chatInput;
        FlatButton chatSend;
        string updateVersion = "", updateFile = "", updateSha = "";
        int updateCode;
        System.Windows.Forms.Timer timer, resizeTimer;
        ContextMenuStrip menu, sectionMenu;
        ToolTip tipUpdate;
        EventWaitHandle showWaitEvent;
        RegisteredWaitHandle showWaitRegistered;
        int renderedWidth;
        bool chatReloadPending;
        bool closing;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // WS_EX_COMPOSITED убран: он превращал каждый скролл в перерисовку всего окна
                // (двойная буферизация уже есть на списках и карточках — расслоения нет и без него).
                return cp;
            }
        }

        public MainForm()
        {
            settings = Settings.Load();
            L.Lang = settings.Lang == "en" ? "en" : "ru";
            th = Theme.Get(settings.Theme);
            api = new Api(settings.Base);
            api.Key = settings.Key;
            api.DownloadTimeoutMs = Math.Max(10, settings.DownloadTimeoutSec) * 1000;
            api.DownloadReadWriteTimeoutMs = Math.Max(10, settings.DownloadReadTimeoutSec) * 1000;
            boardId = settings.Board;
            FpsTest = settings.Fps || Array.IndexOf(Environment.GetCommandLineArgs(), "--fps-test") >= 0;

            Text = "Nexus Board";
            ShowIcon = true;
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Width = 1120;
            Height = 780;
            MinimumSize = new Size(880, 600);
            StartPosition = FormStartPosition.CenterScreen;
            Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular);
            DoubleBuffered = true;
            KeyPreview = true;

            BuildUi();

            try
            {
                bool created;
                showWaitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, NexusBoard.Cli.Ui.ShowEventName, out created);
                showWaitRegistered = ThreadPool.RegisterWaitForSingleObject(showWaitEvent, (s, timedOut) =>
                {
                    Ui(() =>
                    {
                        if (!Visible) Show();
                        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                        Activate();
                        Program.SetForegroundWindow(Handle);
                    });
                }, null, Timeout.Infinite, false);
            }
            catch { }

            Shown += (s, e) =>
            {
                ApplyTheme();
                bool brokenKey = false;
                if (!string.IsNullOrEmpty(boardId) && !IsBoardKey(boardId))
                {
                    // ключ из старых настроек не hex — молча в «нет связи» не сидим
                    lblSub.Text = L.Lang == "en" ? "board key is broken, reconnect" : "ключ доски битый, подключи заново";
                    boardId = "";
                    settings.Board = "";
                    settings.Save();
                    brokenKey = true;
                }
                if (brokenKey)
                {
                    // панель ключа открывается только по клику: показываем подсказку в статусе
                    if (string.IsNullOrEmpty(boardId)) CreateBoard();
                }
                else if (string.IsNullOrEmpty(boardId)) CreateBoard();
                else LoadBoard();
                CheckUpdate();
            };

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.F5) { RefreshActive(); e.SuppressKeyPress = true; }
                if (e.Control && e.KeyCode == Keys.N && CanAddTask()) { EditTask(null); e.SuppressKeyPress = true; }
                if (e.Control && e.Alt && e.KeyCode == Keys.S) OpenSettings();
            };

            timer = new System.Windows.Forms.Timer { Interval = WindowState == FormWindowState.Minimized ? 60000 : 10000 };
            timer.Tick += (s, e) =>
            {
                if (chatView) LoadChat(false);
                else if (trainView) LoadTrain();
                else if (viewsView) LoadViews();
                else LoadBoard();
            };
            timer.Start();
            Resize += (s, e) => ApplyPollInterval();
        }

        // Свёрнутое окно не должно дёргать сервер каждые 10 секунд:
        // в фоне опрос раз в минуту, при активном окне — как было.
        void ApplyPollInterval()
        {
            if (timer == null) return;
            int want = WindowState == FormWindowState.Minimized ? 60000 : 10000;
            if (timer.Interval != want) timer.Interval = want;
        }

        int boardBusy, chatBusy, trainBusy;

        bool UiAlive
        {
            get { return !closing && !IsDisposed && !Disposing && IsHandleCreated; }
        }

        /// <summary>Единственная точка возврата в UI-поток: при закрытом окне просто молчит.</summary>
        void Ui(Action action)
        {
            if (action == null) return;
            try
            {
                if (!UiAlive) return;
                BeginInvoke(action);
            }
            catch { }
        }

        bool HasNexusKey()
        {
            return settings != null && !string.IsNullOrEmpty((settings.Key ?? "").Trim());
        }

        bool CanAddTask()
        {
            return !chatView && !trainView && !viewsView && !string.IsNullOrEmpty(boardId);
        }

        void RefreshActive()
        {
            if (chatView) LoadChat(false);
            else if (trainView) LoadTrain();
            else if (viewsView) LoadViews();
            else LoadBoard();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            closing = true;
            try { if (timer != null) timer.Stop(); } catch { }
            try { if (resizeTimer != null) resizeTimer.Stop(); } catch { }
            try
            {
                if (showWaitRegistered != null)
                {
                    showWaitRegistered.Unregister(null);
                    showWaitRegistered = null;
                }
            }
            catch { }
            try
            {
                if (showWaitEvent != null)
                {
                    showWaitEvent.Close();
                    showWaitEvent.Dispose();
                    showWaitEvent = null;
                }
            }
            catch { }
            try { if (tipUpdate != null) { tipUpdate.Dispose(); tipUpdate = null; } } catch { }
            try { if (sectionMenu != null) { sectionMenu.Dispose(); sectionMenu = null; } } catch { }
            try { if (menu != null) { menu.Dispose(); menu = null; } } catch { }
            base.OnFormClosing(e);
        }

        void BuildUi()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

            headerPanel = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Color.Transparent };
            Controls.Add(headerPanel);

            lblTitle = new Label
            {
                Text = "Nexus Board",
                AutoSize = true,
                Font = FontCache.Get("Segoe UI Semibold", 21f, FontStyle.Regular),
                Location = new Point(24, 18),
                BackColor = Color.Transparent
            };
            headerPanel.Controls.Add(lblTitle);

            lblSub = new Label
            {
                AutoSize = true,
                Font = FontCache.Get("Cascadia Mono", 9f, FontStyle.Regular),
                Location = new Point(24 + TextRenderer.MeasureText("Nexus Board", FontCache.Get("Segoe UI Semibold", 21f, FontStyle.Regular)).Width + 12, 30),
                BackColor = Color.Transparent
            };
            headerPanel.Controls.Add(lblSub);

            btnUpdate = new DsButton(th) { Variant = 1, Visible = false };
            btnUpdate.Click += Click_Update;
            tipUpdate = new ToolTip();
            headerPanel.Controls.Add(btnUpdate);

            btnMenu = new DsButton(th) { Variant = 2 };
            btnMenu.Click += (s, e) => ShowMenu();
            headerPanel.Controls.Add(btnMenu);

            chipTheme = new DsChip(th);
            chipTheme.Click += (s, e) => Click_Theme(s, e);
            headerPanel.Controls.Add(chipTheme);

            btnKey = new DsButton(th) { Variant = 1 };
            btnKey.Click += (s, e) => ShowConnect();
            headerPanel.Controls.Add(btnKey);

            btnRefresh = new DsButton(th) { Variant = 2 };
            btnRefresh.Click += (s, e) => RefreshActive();
            headerPanel.Controls.Add(btnRefresh);

            btnAdd = new DsButton(th) { Variant = 0 };
            btnAdd.Click += (s, e) => { if (CanAddTask()) EditTask(null); };
            headerPanel.Controls.Add(btnAdd);

            var bar = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Color.Transparent, Padding = new Padding(24, 0, 24, 0) };
            Controls.Add(bar);
            tabs = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                AutoScroll = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 0, 0)
            };
            tabs.MouseWheel += (s, e) => ScrollTabs(-e.Delta);
            tabs.Paint += (s, e) =>
            {
                using (var p = new Pen(th.BorderSubtle))
                    e.Graphics.DrawLine(p, 0, tabs.Height - 1, tabs.Width, tabs.Height - 1);
            };
            bar.Controls.Add(tabs);

            statusbar = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = Color.Transparent };
            statusbar.Paint += StatusbarPaint;
            Controls.Add(statusbar);

            chatBar = new Panel { Dock = DockStyle.Bottom, Height = 72, BackColor = Color.Transparent, Visible = false };
            Controls.Add(chatBar);

            chatInput = new TextBox
            {
                Location = new Point(30, 16),
                Height = 38,
                BorderStyle = BorderStyle.FixedSingle,
                Font = FontCache.Get("Segoe UI", 10f, FontStyle.Regular)
            };
            chatInput.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    SendChat();
                }
            };
            chatBar.Controls.Add(chatInput);

            chatSend = new FlatButton { Text = L.T("chat_send"), Font = FontCache.Get("Segoe UI Semibold", 9.5f, FontStyle.Bold), Size = new Size(122, 38), Location = new Point(0, 16) };
            chatSend.Click += (s, e) => SendChat();
            chatBar.Controls.Add(chatSend);

            list = new BufFlow
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(24, 8, 24, 20),
                // сплошной canvas вместо прозрачности: симуляция — тормоз скролла
                BackColor = th.Canvas
            };
            Controls.Add(list);
            // докинг обрабатывается с конца коллекции: шапка должна оказаться
            // самой внешней сверху, статус-бар — самой внешней снизу, список — Fill
            list.BringToFront();
            chatBar.SendToBack();
            statusbar.SendToBack();
            bar.SendToBack();
            headerPanel.SendToBack();

            BuildMenu();

            resizeTimer = new System.Windows.Forms.Timer { Interval = 150 };
            resizeTimer.Tick += (s, e) =>
            {
                resizeTimer.Stop();
                LayoutHeader();
                if (list != null && renderedWidth != list.ClientSize.Width) Render();
            };
            Resize += (s, e) =>
            {
                LayoutHeader();
                if (resizeTimer != null)
                {
                    resizeTimer.Stop();
                    resizeTimer.Start();
                }
            };
            Shown += (s, e) => LayoutHeader();
        }

        static string Mb(long b)
        {
            double v = b / 1048576.0;
            return v < 10 ? v.ToString("0.0") : v.ToString("0");
        }

        void StatusbarPaint(object s, PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(th.Canvas)) g.FillRectangle(b, statusbar.ClientRectangle);
            using (var p = new Pen(th.BorderSubtle)) g.DrawLine(p, 0, 0, statusbar.Width, 0);
            var f = FontCache.Get("Cascadia Mono", 8.25f, FontStyle.Regular);
            TextRenderer.DrawText(g, "NEXUS BOARD " + Program.Version, f, new Rectangle(24, 0, 300, 28),
                th.TextTertiary, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, sbRight, f, new Rectangle(statusbar.Width - 324, 0, 300, 28),
                th.TextTertiary, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }

        void UpdateStatusbar()
        {
            string sync = lastSync == DateTime.MinValue ? "-" : lastSync.ToString("HH:mm:ss");
            if (firstLoad) sbRight = L.Lang == "en" ? "LOADING" : "ЗАГРУЗКА";
            else if (offline) sbRight = (L.Lang == "en" ? "OFFLINE · LAST SYNC " : "ОФФЛАЙН · ПОСЛЕДНИЙ СИНК ") + sync;
            else sbRight = (L.Lang == "en" ? "SERVER · SYNC " : "СЕРВЕР · СИНК ") + sync;
            if (statusbar != null) statusbar.Invalidate();
        }

        static void Trace(string s)
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nexusboard-trace.txt"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + Environment.NewLine);
            }
            catch { }
        }

        static List<Dictionary<string, object>> SelfCheckBlocks()
        {
            var list = new List<Dictionary<string, object>>();
            foreach (var kind in new[] { "metric", "progress", "status", "text", "log", "links", "code", "tasks", "activity", "unknown_kind" })
            {
                var body = new Dictionary<string, object>();
                if (kind == "metric") { body["value"] = "1"; body["unit"] = "шт"; body["sub"] = "sub"; }
                if (kind == "progress") { body["value"] = 42; body["label"] = "label"; body["eta"] = "eta"; }
                if (kind == "status")
                {
                    body["items"] = new object[]
                    {
                        new Dictionary<string, object> { { "label", "a" }, { "state", "ok" }, { "note", "n" } },
                        new Dictionary<string, object> { { "label", "b" }, { "state", "warn" }, { "note", "n" } }
                    };
                }
                if (kind == "text") body["text"] = "текст\r\nвторая строка";
                if (kind == "links")
                {
                    body["items"] = new object[]
                    {
                        new Dictionary<string, object> { { "label", "l" }, { "url", "https://example.com" }, { "note", "note" } }
                    };
                }
                if (kind == "code") { body["filename"] = "a.diff"; body["content"] = "x"; body["version"] = 1; body["sha"] = "abc"; }
                list.Add(new Dictionary<string, object>
                {
                    { "id", "sc_" + kind }, { "kind", kind }, { "title", kind }, { "order", 0 }, { "size", "sm" }, { "body", body },
                    { "tail", new Dictionary<string, object> { { "lines", new object[] { "log line 1", "log line 2" } } } }
                });
            }
            return list;
        }

        public void SelfCheck()
        {
            Trace("selfcheck start");
            if (timer != null) timer.Stop();
            var savedKey = settings.Key;
            settings.Key = "selftest";
            train = new Dictionary<string, object>
            {
                { "alive", true }, { "run", "ada-v6" }, { "stage", "training" }, { "unit", "шагов" },
                { "pct", 44.7 }, { "step", 3073 }, { "total", 6875 }, { "loss", 0.522 },
                { "remain", "9:35:27" }, { "rate", "9.08 с/шаг" },
                { "chainLines", new object[] { "цепочка: этап 1 завершён", "next_v6s: старт ada-v6", "этап 1/1" } }
            };
            foreach (var lang in new[] { "ru", "en" })
            {
                L.Lang = lang;
                trainView = true;
                ApplyTheme();
                Render();
                trainView = false;
            }
            Trace("langs ok");
            settings.Key = savedKey;
            train = null;
            ApplyTheme();
            Render();
            Trace("reset ok");
            foreach (var th2 in Theme.All)
            {
                th = th2;
                ApplyTheme();
                Render();
            }
            L.Lang = L.Lang == "en" ? "ru" : "en";
            ApplyTheme();
            Render();
            L.Lang = L.Lang == "en" ? "ru" : "en";
            ApplyTheme();
            try
            {
                blocks = SelfCheckBlocks();
                feed = new List<Dictionary<string, object>>
                {
                    new Dictionary<string, object> { { "ts", "2026-11-25T21:58:31" }, { "kind", "add" }, { "text", "selfcheck" } }
                };
                viewsView = true;
                foreach (var th3 in Theme.All)
                {
                    th = th3;
                    ApplyTheme();
                    RenderViews();
                }
                viewsView = false;
                th = Theme.Get(settings.Theme);
                ApplyTheme();
                using (var dlg = new CodeDialog(api, boardId, th, "selftest", "selftest")) { }
                Trace("views+code dialog ok");
            }
            catch (Exception ex)
            {
                Trace("views/code FAIL " + ex.Message);
            }
            try
            {
                // карточки всех статусов + состояния экрана (скелетон/пустая/оффлайн) по темам
                var sample = new List<TaskItem>();
                string[] sts = { "doing", "todo", "blocked", "done", "dropped" };
                for (int i = 0; i < sts.Length; i++)
                    sample.Add(new TaskItem
                    {
                        Id = "sc" + i,
                        Title = "Задача самопроверки " + i,
                        Note = i % 2 == 0 ? "заметка со скриншота" : "",
                        Status = sts[i],
                        Updated = DateTime.Now.ToString("yyyy-MM-dd'T'HH:mm:ss")
                    });
                tasks = sample;
                sections = new List<SectionItem> { new SectionItem { Id = "sc_s1", Name = "Раздел" } };
                foreach (var th4 in Theme.All)
                {
                    th = th4;
                    ApplyTheme();
                    Render();
                    offline = true;
                    Render();
                    offline = false;
                }
                tasks = new List<TaskItem>();
                sections = new List<SectionItem>();
                foreach (var th5 in Theme.All)
                {
                    th = th5;
                    ApplyTheme();
                    Render();
                }
                firstLoad = true;
                foreach (var th6 in Theme.All)
                {
                    th = th6;
                    ApplyTheme();
                    Render();
                }
                firstLoad = false;
                StopSkeleton();
                th = Theme.Get(settings.Theme);
                ApplyTheme();
                Trace("task cards + states ok");
            }
            catch (Exception ex)
            {
                Trace("task states FAIL " + ex.Message);
            }
            try
            {
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nexusboard-selftest.txt"),
                    "SELFTEST OK themes=" + Theme.All.Length + " lang=" + L.Lang);
            }
            catch { }
        }

        void BuildMenu()
        {
            if (menu != null)
            {
                try { menu.Dispose(); } catch { }
                menu = null;
            }
            menu = new ContextMenuStrip { Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular), ShowImageMargin = false };
            menu.Opening += (s, e) => StyleMenu();
            menu.Items.Add(new ToolStripMenuItem(L.Lang == "en" ? "New task" : "Новая задача", null, (s, e) => EditTask(null)));
            menu.Items.Add(new ToolStripMenuItem(L.Lang == "en" ? "New section" : "Новый раздел", null, (s, e) => NewSection()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(L.T("refresh"), null, (s, e) => LoadBoard()));
            menu.Items.Add(new ToolStripMenuItem(L.T("theme"), null, Click_Theme));
            menu.Items.Add(new ToolStripMenuItem(L.Lang == "en" ? "Русский" : "English", null, Click_Lang));
            menu.Items.Add(new ToolStripMenuItem(L.T("settings"), null, (s, e) => OpenSettings()));
            menu.Items.Add(new ToolStripMenuItem(L.T("connect"), null, (s, e) => ShowConnect()));
            if (boardId.Length > 0)
            {
                menu.Items.Add(new ToolStripMenuItem(L.T("copy_sync"), null, (s, e) =>
                {
                    try { Clipboard.SetText(boardId); } catch { }
                }));
            }
            if (!string.IsNullOrEmpty(settings.Key))
            {
                menu.Items.Add(new ToolStripMenuItem(L.T("copy_nexus"), null, (s, e) =>
                {
                    try { Clipboard.SetText(settings.Key); } catch { }
                }));
            }
        }

        void ShowMenu()
        {
            BuildMenu();
            menu.Show(btnMenu, new Point(0, btnMenu.Height + 4));
        }

        void StyleMenu()
        {
            StyleMenuStrip(menu);
        }

        void StyleMenuStrip(ContextMenuStrip ms)
        {
            if (ms == null) return;
            ms.BackColor = th.Panel;
            ms.ForeColor = th.Text;
            ms.Renderer = new ToolStripProfessionalRenderer(new MenuColors(th));
            foreach (ToolStripItem it in ms.Items)
            {
                it.ForeColor = th.Text;
                it.BackColor = th.Panel;
            }
        }

        void ScrollTabs(int delta)
        {
            if (tabs == null) return;
            try
            {
                var hs = tabs.HorizontalScroll;
                int max = Math.Max(0, hs.Maximum - hs.LargeChange + 1);
                int next = Math.Max(0, Math.Min(max, hs.Value + delta));
                if (next != hs.Value)
                {
                    tabs.HorizontalScroll.Value = next;
                    tabs.PerformLayout();
                }
            }
            catch { }
        }

        void LayoutHeader()
        {
            if (chatBar != null)
            {
                int w = Math.Max(200, chatBar.ClientSize.Width - 30 - 132);
                chatInput.Width = w;
                chatSend.Left = 30 + w + 12;
            }
            if (headerPanel == null) return;
            btnKey.Text = L.T("key_btn");
            btnKey.SizeToText();
            btnAdd.Text = L.T("add_task");
            btnAdd.SizeToText();
            btnRefresh.Text = L.T("refresh");
            btnRefresh.SizeToText();
            btnMenu.Text = L.T("more");
            btnMenu.SizeToText();
            if (chipTheme != null)
            {
                chipTheme.Text = ThemeChipText();
                chipTheme.SizeToText();
            }
            int right = headerPanel.ClientSize.Width - 24;
            int y = 20;
            btnAdd.Location = new Point(right - btnAdd.Width, y); right -= btnAdd.Width + 8;
            btnRefresh.Location = new Point(right - btnRefresh.Width, y); right -= btnRefresh.Width + 8;
            btnKey.Location = new Point(right - btnKey.Width, y); right -= btnKey.Width + 8;
            if (chipTheme != null)
            {
                chipTheme.Location = new Point(right - chipTheme.Width, y + 5); right -= chipTheme.Width + 8;
            }
            btnMenu.Location = new Point(right - btnMenu.Width, y);
            btnUpdate.Location = new Point(Math.Max(24, btnMenu.Left - btnUpdate.Width - 8), y);
        }

        string ThemeChipText()
        {
            string[] ru = { "НОЧЬ", "СВЕТЛАЯ", "ГРАФИТ" };
            string[] en = { "MIDNIGHT", "FROST", "GRAPHITE" };
            for (int i = 0; i < Theme.All.Length; i++)
                if (Theme.All[i].Name == th.Name)
                    return (L.Lang == "en" ? "THEME · " : "ТЕМА · ") + (L.Lang == "en" ? en[i] : ru[i]);
            return th.Name.ToUpperInvariant();
        }

        void StyleDs(DsButton b)
        {
            b.th = th;
            b.Invalidate();
        }

        void StyleButton(FlatButton b)
        {
            b.BackColor = th.Surface;
            b.ForeColor = th.TextPrimary;
            b.FlatAppearance.MouseOverBackColor = th.Raised;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // v2: ровный canvas, без градиента и цветных «свечений»
            using (var b = new SolidBrush(th.Canvas))
                e.Graphics.FillRectangle(b, ClientRectangle);
        }

        void ApplyTheme()
        {
            BackColor = th.Canvas;
            Invalidate();
            foreach (Control c in Controls) PaintCtl(c);
            lblTitle.ForeColor = th.TextPrimary;
            lblSub.ForeColor = th.TextTertiary;
            StyleDs(btnMenu);
            StyleDs(btnRefresh);
            StyleDs(btnUpdate);
            StyleDs(btnKey);
            StyleDs(btnAdd);
            if (chipTheme != null) { chipTheme.th = th; chipTheme.Invalidate(); }
            if (chatBar != null)
            {
                chatBar.BackColor = Color.Transparent;
                chatInput.BackColor = th.Canvas;
                chatInput.ForeColor = th.TextPrimary;
                chatSend.BackColor = th.AccentBase;
                chatSend.ForeColor = th.TextOnAccent;
            }
            if (statusbar != null) statusbar.Invalidate();
            BuildMenu();
            Render();
            LayoutHeader();
        }

        void PaintCtl(Control c)
        {
            if (c is Round || c is FlatButton || c is DsButton || c is DsChip || c is TabItem || c is Bar) return;
            if (c is Label) c.ForeColor = th.Text;
            if (c is BufFlow) { c.BackColor = th.Canvas; return; } // список — сплошная подложка, не прозрачность
            if (c is Panel || c is FlowLayoutPanel) c.BackColor = Color.Transparent;
            if (c is ContextMenuStrip) { c.BackColor = th.Overlay; c.ForeColor = th.Text; }
            foreach (Control k in c.Controls) PaintCtl(k);
        }

        /// <summary>Clear() не освобождает детей — за сутки копились тысячи контролов и шрифтов.</summary>
        static void ClearControls(Control parent)
        {
            while (parent.Controls.Count > 0)
            {
                var c = parent.Controls[0];
                parent.Controls.RemoveAt(0);
                try { c.Dispose(); } catch { }
            }
        }

        /// <summary>
        /// WM_SETREDRAW off на время массовой пересборки списка: без него каждый Add
        /// вызывает немедленную перерисовку видимого списка. On + Invalidate — один кадр.
        /// </summary>
        void ListRedraw(bool on)
        {
            try { Program.SendMessage(list.Handle, Program.WM_SETREDRAW, (IntPtr)(on ? 1 : 0), IntPtr.Zero); }
            catch { }
            if (on) list.Invalidate(true);
        }

        void Render()
        {
            if (trainView && !HasNexusKey()) trainView = false;
            if (list != null) renderedWidth = list.ClientSize.Width;
            if (FpsTest && fpsWatch == null) fpsWatch = System.Diagnostics.Stopwatch.StartNew();
            var sw = FpsTest ? System.Diagnostics.Stopwatch.StartNew() : null;
            string view = chatView ? "chat" : trainView ? "train" : viewsView ? "views" : "tasks";
            RenderTabs();
            if (chatView) RenderChat();
            else if (trainView) RenderTraining();
            else if (viewsView) RenderViews();
            else RenderTasks();
            if (chatBar != null) chatBar.Visible = chatView;
            if (!chatView)
            {
                lblSub.Text = lastSync == DateTime.MinValue
                    ? (L.Lang == "en" ? "updated -" : "обновлено -")
                    : (L.Lang == "en" ? "updated " : "обновлено ") + lastSync.ToString("HH:mm:ss");
            }
            UpdateStatusbar();
            // Полный Invalidate() формы здесь был причиной «10 Гц»: каждый тик опроса
            // перерисовывал всё окно, включая статичный градиент. Дети инвалидируются сами.
            if (sw != null) FpsLog("render[" + view + "] " + sw.ElapsedMilliseconds + "ms controls=" + (list != null ? list.Controls.Count : 0)
                + " sig=" + (listSig == null ? 0 : listSig.Length) + "#" + (listSig == null ? 0 : listSig.GetHashCode()));
        }

        void RenderTabs()
        {
            var sb = new System.Text.StringBuilder("tabs2|")
                .Append(activeSection).Append('|').Append(trainView).Append(chatView).Append(viewsView)
                .Append('|').Append(HasNexusKey()).Append('|').Append(th.Name).Append('|').Append(L.Lang)
                .Append('|').Append(tasks.Count).Append('|').Append(ActiveCount())
                .Append('|').Append(sections.Count).Append('|').Append(chatMsgs.Count);
            foreach (var s in sections) sb.Append(s.Id).Append(':').Append(s.Name).Append(';');
            string sig = sb.ToString();
            if (sig == tabsSig) return;
            tabsSig = sig;
            ClearControls(tabs);
            bool boardActive = !trainView && !chatView && !viewsView;
            tabs.Controls.Add(TabChip(L.T("tab_board"), "__board", boardActive, ActiveCount().ToString()));
            tabs.Controls.Add(TabChip(L.T("tab_views"), "__views", viewsView,
                sections.Count > 0 ? sections.Count.ToString() : ""));
            if (HasNexusKey()) tabs.Controls.Add(TabChip(L.T("tab_train"), "__train", trainView, ""));
            tabs.Controls.Add(TabChip(L.T("tab_chat"), "__chat", chatView,
                chatMsgs.Count > 0 ? chatMsgs.Count.ToString() : ""));
            if (trainView || chatView || viewsView) return;
            // «Все» — сброс фильтра по разделу; выделение несёт вкладка «Доска»
            // или сам раздел (как в макете: линия только у «Доска»)
            tabs.Controls.Add(TabChip(L.T("all"), "", false, tasks.Count.ToString()));
            foreach (var s in sections) tabs.Controls.Add(SectionChip(s));
        }

        int ActiveCount()
        {
            int n = 0;
            foreach (var t in tasks)
                if (t.Status == "todo" || t.Status == "doing" || t.Status == "blocked") n++;
            return n;
        }

        /// <summary>Вкладка раздела с контекстным меню «переименовать / удалить».</summary>
        Control SectionChip(SectionItem sec)
        {
            var chip = TabChip(sec.Name, sec.Id, activeSection == sec.Id, "");
            chip.Tag = sec;
            if (sectionMenu == null) InitSectionMenu();
            if (sectionMenu != null)
            {
                if (sectionMenu.Items.Count > 1)
                {
                    sectionMenu.Items[0].Text = L.Lang == "en" ? "Rename" : "Переименовать";
                    sectionMenu.Items[1].Text = L.T("delete");
                }
                chip.ContextMenuStrip = sectionMenu;
            }
            return chip;
        }

        void InitSectionMenu()
        {
            sectionMenu = new ContextMenuStrip { Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular), ShowImageMargin = false };
            sectionMenu.Items.Add(new ToolStripMenuItem(L.Lang == "en" ? "Rename" : "Переименовать", null,
                (s, e) => { var sec = SectionFromMenu(); if (sec != null) RenameSection(sec); }));
            sectionMenu.Items.Add(new ToolStripMenuItem(L.T("delete"), null,
                (s, e) => { var sec = SectionFromMenu(); if (sec != null) DeleteSection(sec); }));
            sectionMenu.Opening += (s, e) => StyleMenuStrip(sectionMenu);
        }

        SectionItem SectionFromMenu()
        {
            if (sectionMenu == null) return null;
            var c = sectionMenu.SourceControl;
            while (c != null)
            {
                if (c.Tag is SectionItem) return (SectionItem)c.Tag;
                c = c.Parent;
            }
            return null;
        }

        void RenameSection(SectionItem sec)
        {
            if (sec == null || string.IsNullOrEmpty(boardId)) return;
            string name = Prompt.Show(this, L.Lang == "en" ? "Rename section" : "Переименовать раздел", L.T("sectname"), th);
            name = (name ?? "").Trim();
            if (name.Length == 0 || name == sec.Name) return;
            var moveIds = tasks.Where(t => t.Section == sec.Id).Select(t => t.Id).ToList();
            string b = boardId;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int code;
                try { code = api.SectionSave(b, sec.Id, name); }
                catch { code = 0; }
                if (code == 404)
                {
                    // старый сервер: переименовать можно только через новый раздел
                    string newId = "";
                    try { newId = api.AddSectionEx(b, name); } catch { }
                    if (!string.IsNullOrEmpty(newId))
                    {
                        foreach (var id in moveIds)
                        {
                            try { api.UpdateTask(b, id, new Dictionary<string, object> { { "section", newId } }); } catch { }
                        }
                        try { api.SectionDel(b, sec.Id); } catch { }
                        code = 200;
                    }
                }
                if (code == 200)
                {
                    Ui(() => LoadBoard());
                    return;
                }
                Ui(() => MessageBox.Show(this,
                    L.Lang == "en" ? "Server refused to rename the section." : "Сервер не дал переименовать раздел.",
                    "Nexus Board"));
            });
        }

        void DeleteSection(SectionItem sec)
        {
            if (sec == null || string.IsNullOrEmpty(boardId)) return;
            string q = L.Lang == "en"
                ? "Delete section \"" + sec.Name + "\"? Tasks stay on the board, they just lose the section."
                : "Удалить раздел «" + sec.Name + "»? Задачи останутся на доске, просто без раздела.";
            if (MessageBox.Show(this, q, "Nexus Board", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string b = boardId;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int code;
                try { code = api.SectionDel(b, sec.Id); }
                catch { code = 0; }
                Ui(() =>
                {
                    if (code == 404)
                        MessageBox.Show(this,
                            L.Lang == "en" ? "Server does not support section delete, update the server." : "Сервер не поддерживает удаление раздела, обнови сервер.",
                            "Nexus Board");
                    if (activeSection == sec.Id) activeSection = "";
                    LoadBoard();
                });
            });
        }

        Control TabChip(string text, string id, bool active, string count = "")
        {
            var tab = new TabItem(th) { Text = text, Active = active, Count = count ?? "" };
            tab.SizeToText();
            tab.Margin = new Padding(0, 4, 4, 0);
            EventHandler pick = (s, e) =>
            {
                if (id == "__views") { viewsView = true; trainView = false; chatView = false; Render(); LoadViews(); return; }
                if (id == "__train") { viewsView = false; trainView = true; chatView = false; Render(); LoadTrain(); return; }
                if (id == "__chat") { viewsView = false; chatView = true; trainView = false; Render(); LoadChat(true); return; }
                if (id == "__board") { viewsView = false; trainView = false; chatView = false; Render(); LoadBoard(); return; }
                activeSection = id;
                Render();
            };
            tab.Click += pick;
            return tab;
        }


        void LoadViews()
        {
            if (string.IsNullOrEmpty(boardId)) return;
            if (Interlocked.CompareExchange(ref boardBusy, 1, 0) == 1) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var snap = api.Views(boardId);
                    var act = api.Activity(boardId);
                    var parsedFeed = new List<Dictionary<string, object>>();
                    if (act != null && act.ContainsKey("items") && act["items"] is object[])
                    {
                        foreach (var o in (object[])act["items"])
                        {
                            var d = o as Dictionary<string, object>;
                            if (d != null) parsedFeed.Add(d);
                        }
                    }
                    var parsed = new List<Dictionary<string, object>>();
                    string ver = "";
                    if (snap != null)
                    {
                        if (snap.ContainsKey("version")) ver = Convert.ToString(snap["version"]);
                        if (snap.ContainsKey("blocks") && snap["blocks"] is object[])
                        {
                            foreach (var o in (object[])snap["blocks"])
                            {
                                var d = o as Dictionary<string, object>;
                                if (d != null) parsed.Add(d);
                            }
                        }
                    }
                    Ui(() =>
                    {
                        blocks = parsed;
                        feed = parsedFeed;
                        blocksVersion = ver;
                        lastSync = DateTime.Now;
                        offline = false;
                        firstLoad = false;
                        Render();
                    });
                }
                catch
                {
                    Ui(() =>
                    {
                        offline = true;
                        firstLoad = false;
                        Render();
                    });
                }
                finally { Interlocked.Exchange(ref boardBusy, 0); }
            });
        }

        static Dictionary<string, object> Sub(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as Dictionary<string, object>;
        }

        static object Val(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key];
        }

        static string S(Dictionary<string, object> d, string key)
        {
            object v = Val(d, key);
            return v == null ? "" : Convert.ToString(v);
        }

        static double N(Dictionary<string, object> d, string key)
        {
            object v = Val(d, key);
            if (v == null) return 0;
            double r;
            return double.TryParse(Convert.ToString(v), NumberStyles.Any, CultureInfo.InvariantCulture, out r) ? r : 0;
        }

        Control ViewCard(Dictionary<string, object> b)
        {
            string kind = S(b, "kind");
            string title = S(b, "title");
            var body = Sub(b, "body");
            if (body == null) body = new Dictionary<string, object>();
            int width = listCardWidth;
            int h = 96;
            if (kind == "text") h = 44 + TextHeight(S(body, "text"), width - 60);
            else if (kind == "log") h = 92 + 16 * 8;
            else if (kind == "status") h = 62 + 26 * CountItems(body, "items");
            else if (kind == "links") h = 58 + 28 * CountItems(body, "items");
            else if (kind == "progress" || kind == "metric") h = 118;
            else if (kind == "code") h = 108;
            else if (kind == "activity") h = 56 + 22 * Math.Max(1, Math.Min(8, feed.Count));

            var card = new Round
            {
                Radius = 8,
                Fill = th.Card,
                BackColor = th.Panel,
                BorderColor = th.Line,
                Width = width,
                Height = h,
                Margin = new Padding(0, 0, 0, 12)
            };
            card.Controls.Add(new Label
            {
                Text = title,
                AutoSize = false,
                Width = width - 130,
                Height = 24,
                Location = new Point(24, 16),
                Font = FontCache.Get("Segoe UI Semibold", 11.5f, FontStyle.Regular),
                ForeColor = th.Text,
                BackColor = Color.Transparent
            });
            card.Controls.Add(new Label
            {
                Text = kind.ToUpper(),
                AutoSize = false,
                Width = 100,
                Height = 20,
                Location = new Point(width - 124, 18),
                TextAlign = ContentAlignment.MiddleRight,
                Font = FontCache.Get("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = th.Dim,
                BackColor = Color.Transparent
            });

            if (kind == "metric")
            {
                card.Controls.Add(new Label
                {
                    Text = S(body, "value") + " " + S(body, "unit"),
                    AutoSize = false,
                    Width = width - 60,
                    Height = 40,
                    Location = new Point(24, 42),
                    Font = FontCache.Get("Segoe UI Semibold", 20f, FontStyle.Bold),
                    ForeColor = th.Accent,
                    BackColor = Color.Transparent
                });
                card.Controls.Add(new Label
                {
                    Text = S(body, "sub"),
                    AutoSize = false,
                    Width = width - 60,
                    Height = 22,
                    Location = new Point(24, 84),
                    ForeColor = th.Dim,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular)
                });
            }
            else if (kind == "progress")
            {
                int pct = (int)Math.Max(0, Math.Min(100, N(body, "value")));
                string label = S(body, "label");
                if (!string.IsNullOrEmpty(label))
                {
                    card.Controls.Add(new Label
                    {
                        Text = label,
                        AutoSize = false,
                        Width = width - 160,
                        Height = 20,
                        Location = new Point(24, 44),
                        ForeColor = th.Dim,
                        BackColor = Color.Transparent,
                        Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular)
                    });
                }
                card.Controls.Add(new Round { Radius = 6, Fill = th.Line, BackColor = th.Card, BorderColor = th.Line, Location = new Point(24, 70), Size = new Size(width - 150, 10) });
                var fillBar = new Round
                {
                    Radius = 6,
                    Fill = th.Accent,
                    BackColor = th.Card,
                    BorderColor = th.Accent,
                    Location = new Point(24, 70),
                    Size = new Size(Math.Max(6, (width - 150) * pct / 100), 10)
                };
                card.Controls.Add(fillBar);
                fillBar.BringToFront();
                card.Controls.Add(new Label
                {
                    Text = pct + "%" + (string.IsNullOrEmpty(S(body, "eta")) ? "" : "  ·  " + S(body, "eta")),
                    AutoSize = false,
                    Width = 120,
                    Height = 22,
                    Location = new Point(width - 138, 64),
                    TextAlign = ContentAlignment.MiddleRight,
                    ForeColor = th.Text,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI Semibold", 10.5f, FontStyle.Bold)
                });
            }
            else if (kind == "status")
            {
                int y = 46;
                var items = Val(body, "items") as object[];
                if (items != null)
                {
                    foreach (var it in items)
                    {
                        var row = it as Dictionary<string, object>;
                        if (row == null) continue;
                        string state = S(row, "state");
                        Color col = state == "ok" ? Color.FromArgb(84, 214, 168)
                            : state == "warn" ? Color.FromArgb(224, 158, 62)
                            : state == "err" ? Color.FromArgb(226, 100, 100) : th.Dim;
                        card.Controls.Add(new Panel { BackColor = col, Location = new Point(26, y + 7), Size = new Size(8, 8) });
                        card.Controls.Add(new Label
                        {
                            Text = S(row, "label"),
                            AutoSize = false,
                            Width = width / 2,
                            Height = 22,
                            Location = new Point(44, y),
                            ForeColor = th.Text,
                            BackColor = Color.Transparent,
                            Font = FontCache.Get("Segoe UI", 10f, FontStyle.Regular)
                        });
                        card.Controls.Add(new Label
                        {
                            Text = S(row, "note"),
                            AutoSize = false,
                            Width = width / 2 - 70,
                            Height = 22,
                            Location = new Point(width / 2 + 10, y),
                            TextAlign = ContentAlignment.MiddleRight,
                            ForeColor = th.Dim,
                            BackColor = Color.Transparent,
                            AutoEllipsis = true,
                            Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular)
                        });
                        y += 26;
                    }
                }
            }
            else if (kind == "text")
            {
                card.Controls.Add(new Label
                {
                    Text = S(body, "text"),
                    AutoSize = false,
                    Width = width - 52,
                    Height = h - 52,
                    Location = new Point(24, 44),
                    ForeColor = th.Dim,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI", 10f, FontStyle.Regular)
                });
            }
            else if (kind == "log")
            {
                var tail = Sub(b, "tail");
                string text = "";
                if (tail != null && Val(tail, "lines") is object[])
                {
                    var lines = (object[])Val(tail, "lines");
                    var keep = lines.Skip(Math.Max(0, lines.Length - 10)).Select(x => Convert.ToString(x));
                    text = string.Join(Environment.NewLine, keep);
                }
                else if (tail != null && S(tail, "error") != "")
                {
                    text = S(tail, "error");
                }
                card.Controls.Add(new TextBox
                {
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    BorderStyle = BorderStyle.None,
                    BackColor = th.Canvas,
                    ForeColor = th.TextSecondary,
                    Font = FontCache.Get("Consolas", 9f, FontStyle.Regular),
                    Location = new Point(24, 46),
                    Size = new Size(width - 52, h - 66),
                    Text = text
                });
            }
            else if (kind == "links")
            {
                int y = 44;
                var items = Val(body, "items") as object[];
                if (items != null)
                {
                    foreach (var it in items)
                    {
                        var row = it as Dictionary<string, object>;
                        if (row == null) continue;
                        string url = S(row, "url");
                        var link = new LinkLabel
                        {
                            Text = S(row, "label") + (string.IsNullOrEmpty(S(row, "note")) ? "" : "  ·  " + S(row, "note")),
                            AutoSize = false,
                            Width = width - 52,
                            Height = 24,
                            Location = new Point(24, y),
                            LinkColor = th.Accent,
                            ActiveLinkColor = th.Accent,
                            BackColor = Color.Transparent,
                            Font = FontCache.Get("Segoe UI", 10f, FontStyle.Regular)
                        };
                        link.LinkClicked += (s2, e2) =>
                        {
                            try
                            {
                                Uri parsed;
                                if (Uri.TryCreate(url, UriKind.Absolute, out parsed) &&
                                    (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
                                    System.Diagnostics.Process.Start(parsed.AbsoluteUri);
                            }
                            catch { }
                        };
                        card.Controls.Add(link);
                        y += 28;
                    }
                }
            }
            else if (kind == "code")
            {
                card.Controls.Add(new Label
                {
                    Text = S(body, "filename") + "   v" + S(body, "version") + "   " + S(body, "sha"),
                    AutoSize = false,
                    Width = width - 220,
                    Height = 20,
                    Location = new Point(24, 46),
                    ForeColor = th.Dim,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Consolas", 9f, FontStyle.Regular)
                });
                var open = new FlatButton { Text = "открыть", Size = new Size(120, 34), Location = new Point(width - 148, 44) };
                StyleButton(open);
                open.Click += (s2, e2) => OpenCodeBlock(S(b, "id"), S(b, "title"));
                card.Controls.Add(open);
                card.Controls.Add(new Label
                {
                    Text = L.Lang == "en" ? "code from the PC, the phone pulls changes" : "код с ПК, телефон подтягивает изменения",
                    AutoSize = false,
                    Width = width - 52,
                    Height = 20,
                    Location = new Point(24, 74),
                    ForeColor = th.Dim,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI", 9f, FontStyle.Regular)
                });
            }
            else if (kind == "tasks")
            {
                int doing = tasks.Count(t => t.Status == "doing");
                int done = tasks.Count(t => t.Status == "done");
                card.Controls.Add(new Label
                {
                    Text = (L.Lang == "en" ? "in progress " : "в работе ") + doing + "   ·   " +
                        (L.Lang == "en" ? "closed " : "закрыто ") + done + "   ·   " +
                        (L.Lang == "en" ? "total " : "всего ") + tasks.Count,
                    AutoSize = false,
                    Width = width - 52,
                    Height = 46,
                    Location = new Point(24, 44),
                    ForeColor = th.Dim,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI", 10.5f, FontStyle.Regular)
                });
            }
            else if (kind == "activity")
            {
                int y = 44;
                int n = 0;
                foreach (var item in feed)
                {
                    if (n >= 8) break;
                    string ts = S(item, "ts");
                    string when = ts.Length >= 16 ? ts.Substring(11, 5) : ts;
                    string kindName = S(item, "kind");
                    card.Controls.Add(new Label
                    {
                        Text = when + "   " + kindName,
                        AutoSize = false,
                        Width = 120,
                        Height = 20,
                        Location = new Point(24, y),
                        ForeColor = th.Dim,
                        BackColor = Color.Transparent,
                        Font = FontCache.Get("Consolas", 9f, FontStyle.Regular)
                    });
                    card.Controls.Add(new Label
                    {
                        Text = S(item, "text"),
                        AutoSize = false,
                        Width = width - 200,
                        Height = 20,
                        Location = new Point(150, y),
                        ForeColor = th.Text,
                        BackColor = Color.Transparent,
                        AutoEllipsis = true,
                        Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular)
                    });
                    y += 22;
                    n++;
                }
                if (n == 0)
                {
                    card.Controls.Add(new Label
                    {
                        Text = L.Lang == "en" ? "no events yet" : "событий пока нет",
                        AutoSize = false,
                        Width = width - 52,
                        Height = 24,
                        Location = new Point(24, 44),
                        ForeColor = th.Dim,
                        BackColor = Color.Transparent,
                        Font = FontCache.Get("Segoe UI", 10f, FontStyle.Regular)
                    });
                }
            }
            else
            {
                card.Controls.Add(new Label
                {
                    Text = (L.Lang == "en" ? "kind not supported by this client: " : "клиент не знает такой раздел: ") + kind,
                    AutoSize = false,
                    Width = width - 52,
                    Height = 40,
                    Location = new Point(24, 44),
                    ForeColor = th.Dim,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI", 10f, FontStyle.Regular)
                });
            }
            card.OpaqueChildren();
            return card;
        }

        static int CountItems(Dictionary<string, object> body, string key)
        {
            var items = Val(body, key) as object[];
            if (items == null) return 1;
            return Math.Max(1, Math.Min(10, items.Length));
        }

        int TextHeight(string text, int width)
        {
            if (string.IsNullOrEmpty(text)) return 24;
            var size = TextRenderer.MeasureText(text, FontCache.Get("Segoe UI", 10f, FontStyle.Regular), new Size(width, 0), TextFormatFlags.WordBreak);
            return Math.Max(24, Math.Min(320, size.Height));
        }

        void RenderViews()
        {
            var sb = new System.Text.StringBuilder("views|")
                .Append(blocksVersion).Append('|').Append(feed.Count).Append('|')
                .Append(listCardWidth).Append('|').Append(th.Name).Append('|').Append(L.Lang);
            if (feed.Count > 0)
            {
                var last = feed[feed.Count - 1];
                sb.Append('|').Append(S(last, "id")).Append(':').Append(S(last, "ts"));
            }
            foreach (var b in blocks)
            {
                sb.Append('|').Append(S(b, "id")).Append(S(b, "kind")).Append(S(b, "title"));
                var body = Sub(b, "body");
                if (body != null) sb.Append(S(body, "text")).Append(S(body, "value"));
            }
            string sig = sb.ToString();
            if (sig == listSig) return;
            listSig = sig;
            list.SuspendLayout();
            var swC = FpsTest ? System.Diagnostics.Stopwatch.StartNew() : null;
            ListRedraw(false);
            ClearControls(list);
            if (swC != null) FpsLog("clear " + swC.ElapsedMilliseconds + "ms");
            listCardWidth = Math.Max(420, list.ClientSize.Width - 58);
            if (blocks.Count == 0)
            {
                var empty = new Round
                {
                    Radius = 8,
                    Fill = th.Card,
                    BackColor = th.Panel,
                    BorderColor = th.Line,
                    Width = listCardWidth,
                    Height = 150,
                    Margin = new Padding(0, 0, 0, 12)
                };
                empty.Controls.Add(new Label
                {
                    Text = L.Lang == "en" ? "The AI has not created sections yet" : "ИИ ещё не создал разделы",
                    AutoSize = false,
                    Width = empty.Width - 60,
                    Height = 28,
                    Location = new Point(26, 34),
                    ForeColor = th.Text,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI Semibold", 11f, FontStyle.Regular)
                });
                empty.Controls.Add(new Label
                {
                    Text = L.Lang == "en"
                        ? "Ask in chat: \"add a section\" and it appears here on its own, on the PC and the phone."
                        : "Напиши в чате «сделай раздел», и он появится здесь сам, и на ПК, и на телефоне.",
                    AutoSize = false,
                    Width = empty.Width - 60,
                    Height = 52,
                    Location = new Point(26, 64),
                    ForeColor = th.Dim,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI", 10f, FontStyle.Regular)
                });
                empty.OpaqueChildren();
                list.Controls.Add(empty);
                list.ResumeLayout();
                ListRedraw(true);
                return;
            }
            var cards = new Control[blocks.Count];
            for (int i = 0; i < blocks.Count; i++) cards[i] = ViewCard(blocks[i]);
            list.Controls.AddRange(cards);
            list.ResumeLayout();
            ListRedraw(true);
        }

        void OpenCodeBlock(string id, string title)
        {
            if (string.IsNullOrEmpty(id)) return;
            using (var dlg = new CodeDialog(api, boardId, th, id, title))
            {
                dlg.ShowDialog(this);
            }
            LoadViews();
        }

        void RenderTasks()
        {
            listCardWidth = Math.Max(420, list.ClientSize.Width - 48);
            var shown = tasks.Where(t => activeSection == "" || t.Section == activeSection).ToList();
            shown.Sort((a, b) =>
            {
                int ra = Rank(a.Status), rb = Rank(b.Status);
                if (ra != rb) return ra.CompareTo(rb);
                return b.Progress.CompareTo(a.Progress);
            });
            bool skeleton = firstLoad && tasks.Count == 0;
            string sectionLabel = activeSection == ""
                ? (L.Lang == "en" ? "BOARD" : "ДОСКА")
                : SectionName(activeSection).ToUpperInvariant();
            var sb = new System.Text.StringBuilder("tasks2|")
                .Append(activeSection).Append('|').Append(listCardWidth).Append('|')
                .Append(th.Name).Append('|').Append(L.Lang).Append('|')
                .Append(skeleton).Append('|').Append(offline).Append('|').Append(shown.Count).Append('|').Append(sectionLabel);
            foreach (var t in shown)
                sb.Append('|').Append(t.Id).Append('\x1').Append(t.Title).Append('\x1').Append(t.Note)
                    .Append('\x1').Append(t.Status).Append('\x1').Append(t.Progress).Append('\x1').Append(t.Updated);
            string sig = sb.ToString();
            if (sig == listSig) return;
            listSig = sig;
            list.SuspendLayout();
            var swA = FpsTest ? System.Diagnostics.Stopwatch.StartNew() : null;
            ListRedraw(false);
            ClearControls(list);

            if (skeleton)
            {
                RenderSkeleton();
                return;
            }
            StopSkeleton();

            int activeN = shown.Count(t => t.Status == "todo" || t.Status == "doing" || t.Status == "blocked");
            list.Controls.Add(SectionHead(sectionLabel, shown.Count, activeN));
            if (offline) list.Controls.Add(OfflineBanner());

            if (shown.Count == 0)
            {
                list.Controls.Add(EmptyBoardCard());
            }
            else
            {
                var cards = new Control[shown.Count];
                for (int i = 0; i < shown.Count; i++) cards[i] = TaskCard(shown[i]);
                if (swA != null) FpsLog("build " + swA.ElapsedMilliseconds + "ms");
                list.Controls.AddRange(cards);
            }
            list.ResumeLayout();
            ListRedraw(true);
            if (swA != null) FpsLog("adds " + swA.ElapsedMilliseconds + "ms");
        }

        string SectionName(string id)
        {
            foreach (var s in sections)
                if (s.Id == id) return s.Name;
            return id;
        }

        Control SectionHead(string label, int total, int active)
        {
            string counter = (L.Lang == "en" ? "entries " : "записей ") + total
                + " · " + (L.Lang == "en" ? "active " : "активных ") + active;
            var head = new Panel
            {
                Width = listCardWidth,
                Height = 24,
                Margin = new Padding(0, 0, 0, 8),
                BackColor = th.Canvas
            };
            var fL = FontCache.Get("Cascadia Mono", 8.25f, FontStyle.Regular);
            var fC = FontCache.Get("Cascadia Mono", 9f, FontStyle.Regular);
            head.Paint += (s, e) =>
            {
                TextRenderer.DrawText(e.Graphics, label, fL, new Rectangle(0, 0, head.Width - 220, 24),
                    th.TextTertiary, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(e.Graphics, counter, fC, new Rectangle(head.Width - 320, 0, 320, 24),
                    th.TextTertiary, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            };
            return head;
        }

        void RenderSkeleton()
        {
            skeletonCards = new List<Round>();
            int[] first = { 180, 150, 200 };
            for (int i = 0; i < 3; i++)
            {
                var card = new Round
                {
                    Radius = 8,
                    Fill = th.Surface,
                    BackColor = th.Canvas,
                    BorderColor = th.BorderSubtle,
                    Width = listCardWidth,
                    Height = 96,
                    Margin = new Padding(0, 0, 0, 8)
                };
                int fr = first[i];
                card.DrawHook = g =>
                {
                    long ms = (long)(DateTime.UtcNow - skeletonShownAt).TotalMilliseconds;
                    double phase = (ms % 1200) / 1200.0;
                    double a = 0.75 - 0.25 * Math.Cos(phase * 2 * Math.PI); // 0.5..1, период 1.2 с
                    int alpha = Math.Max(128, Math.Min(255, (int)(255 * a)));
                    var c = Color.FromArgb(alpha, th.Skeleton);
                    int w = card.Width - 24;
                    int y = 12;
                    int[] rows = { fr, w, w * 80 / 100, w * 45 / 100 };
                    foreach (int rw in rows)
                    {
                        var st = g.Save();
                        g.TranslateTransform(12, y);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var path = Round.Path_(new Rectangle(0, 0, Math.Max(8, rw), 12), 4))
                        using (var b = new SolidBrush(c))
                            g.FillPath(b, path);
                        g.Restore(st);
                        y += 20;
                    }
                };
                skeletonCards.Add(card);
                list.Controls.Add(card);
            }
            list.ResumeLayout();
            ListRedraw(true);
            skeletonShownAt = DateTime.UtcNow;
            if (skeletonTimer == null)
            {
                skeletonTimer = new System.Windows.Forms.Timer { Interval = 100 };
                skeletonTimer.Tick += (s, e) =>
                {
                    if (skeletonCards == null) { skeletonTimer.Stop(); return; }
                    foreach (var c in skeletonCards)
                        if (!c.IsDisposed) c.Invalidate();
                };
            }
            skeletonTimer.Start();
        }

        void StopSkeleton()
        {
            if (skeletonTimer != null) skeletonTimer.Stop();
            skeletonCards = null;
        }

        /// <summary>Первые данные после скелетона: держим его минимум 300 мс (спека §6.1),
        /// чтобы не мигать на быстром ответе.</summary>
        void DataReady()
        {
            firstLoad = false;
            if (skeletonShownAt != DateTime.MinValue && skeletonCards != null)
            {
                double left = 300 - (DateTime.UtcNow - skeletonShownAt).TotalMilliseconds;
                if (left > 0)
                {
                    var t = new System.Windows.Forms.Timer { Interval = (int)Math.Ceiling(left) };
                    t.Tick += (s, e) => { t.Stop(); t.Dispose(); Render(); };
                    t.Start();
                    return;
                }
            }
            Render();
        }

        Control OfflineBanner()
        {
            var banner = new Round
            {
                Radius = 6,
                Fill = th.DangerSubtle,
                BackColor = th.Canvas,
                BorderColor = th.DangerSubtle,
                Width = listCardWidth,
                Height = 46,
                Margin = new Padding(0, 0, 0, 12)
            };
            var retry = new DsButton(th) { Text = L.T("retry"), Variant = 1 };
            retry.SizeToText();
            retry.Location = new Point(banner.Width - retry.Width - 16, 7);
            retry.Click += (s, e) => RefreshActive();
            banner.Controls.Add(retry);
            banner.DrawHook = g =>
            {
                TextRenderer.DrawText(g, L.T("offline_msg"), FontCache.Get("Segoe UI", 10.5f, FontStyle.Regular),
                    new Rectangle(16, 0, banner.Width - retry.Width - 160, 46), th.Danger,
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, "ERR_OFFLINE", FontCache.Get("Cascadia Mono", 9f, FontStyle.Regular),
                    new Rectangle(banner.Width - retry.Width - 24 - 110, 0, 110, 46), th.Danger,
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            };
            return banner;
        }

        Control EmptyBoardCard()
        {
            var card = new Round
            {
                Radius = 8,
                Fill = th.Surface,
                BackColor = th.Canvas,
                BorderColor = th.BorderSubtle,
                Width = listCardWidth,
                Height = 132,
                Margin = new Padding(0, 0, 0, 12)
            };
            var label = new Label
            {
                Text = L.T("empty_board"),
                AutoSize = false,
                Width = card.Width - 24,
                Height = 16,
                Location = new Point(12, 32),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = th.TextTertiary,
                BackColor = th.Surface,
                Font = FontCache.Get("Cascadia Mono", 8.25f, FontStyle.Regular)
            };
            var btn = new DsButton(th) { Text = L.T("create_task"), Variant = 1 };
            btn.SizeToText();
            btn.Location = new Point((card.Width - btn.Width) / 2, 64);
            btn.Click += (s, e) => EditTask(null);
            card.Controls.Add(label);
            card.Controls.Add(btn);
            return card;
        }

        static int Rank(string status)
        {
            switch (status)
            {
                case "doing": return 0;
                case "todo": return 1;
                case "blocked": return 2;
                case "done": return 3;
                case "dropped": return 4;
                default: return 1;
            }
        }

        Color StatusColor(string status)
        {
            // семантика статусов из r2-D02-06: doing=accent, todo=tertiary,
            // blocked=danger, done=success, dropped=disabled
            if (status == "doing") return th.AccentBase;
            if (status == "blocked") return th.Danger;
            if (status == "done") return th.Success;
            if (status == "dropped") return th.TextDisabled;
            return th.TextTertiary;
        }

        Color StatusFill(string status)
        {
            if (status == "doing") return th.AccentBase;
            if (status == "blocked") return th.Danger;
            if (status == "done") return th.Success;
            return th.BorderStrong;
        }

        string StatusLabel(string status)
        {
            switch (status)
            {
                case "doing": return L.T("st_doing");
                case "blocked": return L.T("st_blocked");
                case "done": return L.T("st_done");
                case "dropped": return L.T("st_dropped");
                default: return L.T("st_todo");
            }
        }

        static string TimeLabel(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return "";
            DateTime dt;
            if (!DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) return "";
            return dt.Date == DateTime.Today
                ? dt.ToString("HH:mm", CultureInfo.InvariantCulture)
                : dt.ToString("dd.MM", CultureInfo.InvariantCulture);
        }

        Control TaskCard(TaskItem t)
        {
            bool hasNote = !string.IsNullOrEmpty(t.Note);
            int h = hasNote ? 92 : 72;
            var card = new Round
            {
                Radius = 8,
                Fill = th.Surface,
                BackColor = th.Canvas,
                BorderColor = th.BorderSubtle,
                FillHover = th.TintHover,
                FillPressed = th.TintPressed,
                BorderHover = th.BorderStrong,
                Width = listCardWidth,
                Height = h,
                Margin = new Padding(0, 0, 0, 8),
                Cursor = Cursors.Hand
            };
            // Всё содержимое рисуется в самой карточке: у Label/Panel на каждый — свой HWND,
            // и создание ~300 HWND на 53 карточки стоило дороже самой отрисовки.
            Color sc = StatusColor(t.Status);
            Color fc = StatusFill(t.Status);
            string title = t.Title, note = t.Note, state = StatusLabel(t.Status).ToUpperInvariant(), pct = t.Progress + "%";
            string time = TimeLabel(t.Updated);
            int prog = Math.Max(0, Math.Min(100, t.Progress));
            int w = card.Width;
            var fTitle = FontCache.Get("Segoe UI Semibold", 12f, FontStyle.Regular);
            var fState = FontCache.Get("Cascadia Mono", 8.25f, FontStyle.Regular);
            var fNote = FontCache.Get("Segoe UI", 9f, FontStyle.Regular);
            var fMono = FontCache.Get("Cascadia Mono", 9f, FontStyle.Regular);
            card.DrawHook = g =>
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // статус-полоса слева 3px во всю высоту, скруглена как карточка
                using (var path = Round.Path_(new Rectangle(0, 0, 3, h - 1), 2))
                using (var b = new SolidBrush(sc))
                    g.FillPath(b, path);
                using (var b = new SolidBrush(sc)) g.FillEllipse(b, 15, 21, 6, 6);
                int statusW = Math.Min(140, TextRenderer.MeasureText(state, fState).Width + 8);
                TextRenderer.DrawText(g, title, fTitle,
                    new Rectangle(29, 12, w - 29 - 76 - 16 - statusW - 8, 24), th.TextPrimary,
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, state, fState,
                    new Rectangle(w - 76 - 16 - statusW, 12, statusW, 24), sc,
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
                if (time.Length > 0)
                    TextRenderer.DrawText(g, time, fMono, new Rectangle(w - 76 - 12, 12, 76, 24), th.TextTertiary,
                        TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                if (hasNote)
                    TextRenderer.DrawText(g, note, fNote, new Rectangle(29, 40, w - 29 - 60, 16), th.TextSecondary,
                        TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                int by = h - 28, bw = w - 29 - 12 - 40 - 8;
                using (var path = Round.Path_(new Rectangle(29, by, bw, 4), 2))
                using (var b = new SolidBrush(th.Raised))
                    g.FillPath(b, path);
                int fw = Math.Max(0, bw * prog / 100);
                if (fw > 0)
                {
                    using (var path = Round.Path_(new Rectangle(29, by, fw, 4), 2))
                    using (var b = new SolidBrush(fc))
                        g.FillPath(b, path);
                }
                TextRenderer.DrawText(g, pct, fMono, new Rectangle(w - 12 - 40, h - 28, 40, 16), th.TextTertiary,
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            };

            card.Click += (s, e) => EditTask(t);
            return card;
        }

        void CreateBoard()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string id = api.NewBoard();
                    Ui(() =>
                    {
                        if (!string.IsNullOrEmpty(id))
                        {
                            boardId = id;
                            settings.Board = id;
                            settings.Save();
                            BuildMenu();
                            LoadBoard();
                        }
                        else
                        {
                            offline = true;
                            firstLoad = false;
                            Render();
                        }
                    });
                }
                catch
                {
                    Ui(() =>
                    {
                        offline = true;
                        firstLoad = false;
                        Render();
                    });
                }
            });
        }


        Round Card(int w, int h)
        {
            return new Round
            {
                Radius = 8,
                Fill = th.Card,
                BackColor = th.Panel,
                BorderColor = th.Line,
                Size = new Size(w, h),
                Margin = new Padding(0, 0, 0, 12)
            };
        }

        static Label Txt(string text, Theme th, float size, bool bold, Color color)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = FontCache.Get("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = color,
                BackColor = Color.Transparent
            };
        }

        void LoadTrain()
        {
            if (string.IsNullOrEmpty(settings.Key)) return;
            if (Interlocked.CompareExchange(ref trainBusy, 1, 0) == 1) return;
            api.Key = settings.Key;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var data = api.Train();
                    Ui(() =>
                    {
                        train = data;
                        lastSync = DateTime.Now;
                        offline = false;
                        firstLoad = false;
                        Render();
                    });
                }
                catch
                {
                    Ui(() =>
                    {
                        offline = true;
                        firstLoad = false;
                        Render();
                    });
                }
                finally { Interlocked.Exchange(ref trainBusy, 0); }
            });
        }

        void RenderChat()
        {
            int width = Math.Max(320, list.ClientSize.Width - 60);
            var sb = new System.Text.StringBuilder("chat|")
                .Append(chatMsgs.Count).Append('|').Append(chatLast).Append('|').Append(width)
                .Append('|').Append(th.Name).Append('|').Append(L.Lang);
            if (chatMsgs.Count > 0) sb.Append('|').Append(chatMsgs[chatMsgs.Count - 1].Id);
            string sig = sb.ToString();
            if (sig == listSig) return;
            listSig = sig;
            list.SuspendLayout();
            var swC = FpsTest ? System.Diagnostics.Stopwatch.StartNew() : null;
            ListRedraw(false);
            ClearControls(list);
            if (swC != null) FpsLog("clear " + swC.ElapsedMilliseconds + "ms");

            if (chatMsgs.Count == 0)
            {
                var empty = new Round
                {
                    Radius = 8,
                    Fill = th.Card,
                    BackColor = th.Panel,
                    BorderColor = th.Line,
                    Size = new Size(Math.Min(width, 520), 92),
                    Margin = new Padding(0, 0, 0, 12)
                };
                var lb = new Label
                {
                    Text = L.T("chat_empty"),
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = th.Dim,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI", 10f, FontStyle.Regular)
                };
                empty.Controls.Add(lb);
                empty.OpaqueChildren();
                list.Controls.Add(empty);
            }

            var bubbles = new System.Collections.Generic.List<Control>(chatMsgs.Count);
            foreach (var m in chatMsgs)
            {
                bool mine = m.From == "owner";
                int bubbleWidth = Math.Max(220, Math.Min(width, 640));
                var bubble = new Round
                {
                    Radius = 8,
                    Fill = mine ? th.Accent : th.Card,
                    BackColor = th.Panel,
                    BorderColor = mine ? th.Accent : th.Line,
                    Size = new Size(bubbleWidth, 10),
                    Margin = new Padding(mine ? Math.Max(0, width - bubbleWidth) : 0, 0, 0, 10)
                };
                var head = new Label
                {
                    Text = (mine ? L.T("chat_me") : L.T("chat_ai")) + " · " + ChatTime(m.Ts),
                    AutoSize = true,
                    Location = new Point(18, 12),
                    ForeColor = mine ? th.AccentText : th.Dim,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI", 8.5f, FontStyle.Bold)
                };
                var body = new Label
                {
                    Text = m.Text,
                    AutoSize = true,
                    MaximumSize = new Size(bubbleWidth - 36, 0),
                    Location = new Point(18, 34),
                    ForeColor = mine ? th.AccentText : th.Text,
                    BackColor = Color.Transparent,
                    Font = FontCache.Get("Segoe UI", 10f, FontStyle.Regular)
                };
                bubble.Controls.Add(head);
                bubble.Controls.Add(body);
                bubble.Height = body.PreferredHeight + 52;
                bubble.OpaqueChildren();
                bubbles.Add(bubble);
            }
            list.Controls.AddRange(bubbles.ToArray());

            list.ResumeLayout();
            ListRedraw(true);
            if (list.Controls.Count > 0)
            {
                list.ScrollControlIntoView(list.Controls[list.Controls.Count - 1]);
            }
        }

        void LoadChat(bool reset)
        {
            if (string.IsNullOrEmpty(boardId)) return;
            if (reset)
            {
                chatMsgs.Clear();
                chatLast = 0;
                if (chatView) RenderChat();
            }
            if (Interlocked.CompareExchange(ref chatBusy, 1, 0) == 1)
            {
                // запрос уже в пути — вернёмся за результатом ещё раз, а не теряем его
                chatReloadPending = true;
                return;
            }
            long since = chatLast;
            string b = boardId;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<ChatMsg> fresh = null;
                try
                {
                    var snap = api.ChatList(b, since);
                    if (snap != null)
                    {
                        fresh = new List<ChatMsg>();
                        if (snap.ContainsKey("messages") && snap["messages"] is object[])
                        {
                            foreach (var o in (object[])snap["messages"])
                            {
                                var d = o as Dictionary<string, object>;
                                if (d == null) continue;
                                long ts = 0;
                                try { ts = Convert.ToInt64(d.ContainsKey("ts") ? d["ts"] : 0L); } catch { ts = 0; }
                                fresh.Add(new ChatMsg
                                {
                                    Id = Str(d, "id"),
                                    From = Str(d, "from"),
                                    Text = Str(d, "text"),
                                    Ts = ts
                                });
                            }
                        }
                    }
                }
                catch { fresh = null; }

                Interlocked.Exchange(ref chatBusy, 0);
                if (fresh != null)
                {
                    var got = fresh;
                    Ui(() => ApplyChat(got));
                }
                else
                {
                    Ui(() =>
                    {
                        offline = true;
                        firstLoad = false;
                        Render();
                    });
                }
                if (chatReloadPending)
                {
                    chatReloadPending = false;
                    Ui(() => LoadChat(false));
                }
            });
        }

        void ApplyChat(List<ChatMsg> fresh)
        {
            foreach (var msg in fresh)
            {
                if (!string.IsNullOrEmpty(msg.Id) && chatMsgs.Exists(x => x.Id == msg.Id)) continue;
                if (msg.From == "owner")
                    chatMsgs.RemoveAll(x => x.Id != null && x.Id.StartsWith("local:", StringComparison.Ordinal) && x.Text == msg.Text);
                chatMsgs.Add(msg);
                if (msg.Ts > chatLast) chatLast = msg.Ts;
            }
            if (chatMsgs.Count > 300) chatMsgs = chatMsgs.GetRange(chatMsgs.Count - 300, 300);
            if (chatView) RenderChat();
            lblSub.Text = chatLast > 0
                ? (L.Lang == "en" ? "chat · replies come from the AI" : "чат · отвечает ИИ")
                : (L.Lang == "en" ? "chat" : "чат");
        }

        /// <summary>Битый ts не должен валить окно: без времени — прочерк, а не 03:00 1970.</summary>
        static string ChatTime(long ts)
        {
            if (ts <= 0) return "-";
            try
            {
                long ms = ts < 100000000000L ? ts * 1000 : ts;
                return DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("HH:mm");
            }
            catch { return "-"; }
        }

        void SendChat()
        {
            string text = (chatInput.Text ?? "").Trim();
            if (text.Length == 0 || string.IsNullOrEmpty(boardId)) return;

            // пузырь появляется сразу, сеть — потом
            var mine = new ChatMsg
            {
                Id = "local:" + Guid.NewGuid().ToString("N"),
                From = "owner",
                Text = text,
                Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
            chatMsgs.Add(mine);
            chatInput.Text = "";
            if (chatView) RenderChat();
            chatSend.Enabled = false;

            string b = boardId;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = true;
                try { api.ChatSend(b, "owner", text); }
                catch { ok = false; }
                Ui(() =>
                {
                    chatSend.Enabled = true;
                    if (!ok)
                    {
                        chatMsgs.RemoveAll(x => x.Id == mine.Id);
                        if (chatInput.Text.Length == 0) chatInput.Text = text;
                        lblSub.Text = L.T("offline");
                        if (chatView) RenderChat();
                    }
                    LoadChat(false);
                });
            });
        }

        void RenderTraining()
        {
            // сброс сигнатуры: другой вид мог перестроить список
            listSig = "train|" + (train == null ? "null" : (Num(train, "pct").ToString("0") + "/" + Str(train, "step"))) + "|" + th.Name + L.Lang;
            ClearControls(list);
            ListRedraw(false);
            list.FlowDirection = FlowDirection.TopDown;
            list.WrapContents = false;
            int w = Math.Max(600, list.ClientSize.Width - 60);

            if (!HasNexusKey())
            {
                var card = Card(w, 110);
                card.Controls.Add(Abs(Txt(L.Lang == "en"
                    ? "Training is hidden for regular boards.\nSettings (Ctrl+Alt+S) → field «Nexus key»."
                    : "Обучение видно только с ключом Nexus.\nНастройки (Ctrl+Alt+S) → поле «Ключ Nexus».",
                    th, 10f, false, th.Dim), 20, 22));
                card.OpaqueChildren();
                list.Controls.Add(card);
                ListRedraw(true);
                return;
            }
            if (train == null)
            {
                var card = Card(w, 90);
                card.Controls.Add(Abs(Txt(L.T("loading"), th, 10f, false, th.Dim), 20, 24));
                card.OpaqueChildren();
                list.Controls.Add(card);
                ListRedraw(true);
                return;
            }

            bool alive = Str(train, "alive") == "True" || Str(train, "alive") == "true";
            string run = train.ContainsKey("run") ? Str(train, "run") : "—";
            string stage = TrainText(train.ContainsKey("stage") ? Str(train, "stage") : "");
            string unit = TrainText(train.ContainsKey("unit") ? Str(train, "unit") : "");
            string rate = TrainText(train.ContainsKey("rate") ? Str(train, "rate") : "—");
            double pct = train.ContainsKey("pct") ? Num(train, "pct") : 0;
            string step = "—";
            if (train.ContainsKey("step"))
                step = Convert.ToString(train["step"]) + " / " + (train.ContainsKey("total") ? Convert.ToString(train["total"]) : "?") + "  ·  " + pct.ToString("0") + "%";

            var head = Card(w, 168);
            head.Controls.Add(Abs(Txt(alive ? L.T("tr_running") : L.T("tr_dead"), th, 9.5f, true,
                alive ? th.Accent : Color.FromArgb(214, 132, 52)), 22, 18));
            head.Controls.Add(Abs(Txt(run, th, 20f, true, th.Text), 22, 42));
            head.Controls.Add(Abs(Txt((stage + (string.IsNullOrEmpty(unit) ? "" : " · " + unit)).Trim(), th, 9.5f, false, th.Dim), 22, 84));
            var bar = new Bar
            {
                Value = (int)Math.Round(pct),
                Track = th.Raised,
                Fill = th.Accent,
                Location = new Point(22, 112),
                Size = new Size(w - 44, 8)
            };
            head.Controls.Add(bar);
            head.Controls.Add(Abs(Txt(step, th, 10f, false, th.Text), 22, 130));
            head.OpaqueChildren();
            list.Controls.Add(head);

            var metrics = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoSize = true,
                BackColor = th.Panel,
                Margin = new Padding(0, 0, 0, 4)
            };
            int mw = Math.Max(150, (w - 36) / 4);
            metrics.Controls.Add(Metric(L.T("tr_loss"), train.ContainsKey("loss") ? Num(train, "loss").ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) : "—", mw));
            metrics.Controls.Add(Metric(L.T("tr_eta"), train.ContainsKey("remain") ? Str(train, "remain") : "—", mw));
            metrics.Controls.Add(Metric(L.T("tr_rate"), rate, mw));
            metrics.Controls.Add(Metric(L.T("tr_step"), train.ContainsKey("step") ? Convert.ToString(train["step"]) : "—", mw));
            list.Controls.Add(metrics);

            var chain = Card(w, 0);
            chain.AutoSize = false;
            chain.Height = 128;
            chain.Controls.Add(Abs(Txt(L.T("tr_chain"), th, 8.5f, true, th.Dim), 20, 14));
            var chainText = Txt(Join(train, "chainLines", 6), th, 8.5f, false, th.Dim);
            chainText.Font = FontCache.Get("Consolas", 8.5f, FontStyle.Regular);
            chain.Controls.Add(Abs(chainText, 20, 38));
            chain.OpaqueChildren();
            list.Controls.Add(chain);

            var log = Card(w, 0);
            log.AutoSize = false;
            log.Height = 168;
            log.Controls.Add(Abs(Txt(L.T("tr_log"), th, 8.5f, true, th.Dim), 20, 14));
            var mono = Txt(LogTail(10), th, 8.5f, false, th.Dim);
            mono.Font = FontCache.Get("Consolas", 8.5f, FontStyle.Regular);
            log.Controls.Add(Abs(mono, 20, 38));
            log.OpaqueChildren();
            list.Controls.Add(log);
            ListRedraw(true);
        }

        /// <summary>Русские единицы сервера («шагов», «с/шаг») в английском интерфейсе.</summary>
        static string TrainText(string s)
        {
            if (string.IsNullOrEmpty(s) || L.Lang != "en") return s;
            return s.Replace("примеров", "examples")
                    .Replace("шагов", "steps")
                    .Replace("прим/с", "ex/s")
                    .Replace("с/шаг", "s/step");
        }

        /// <summary>Хвост лога: logLines/lines/log из ответа, иначе собираем из того, что сервер отдаёт.</summary>
        string LogTail(int tail)
        {
            if (train == null) return "—";
            object v;
            if (train.TryGetValue("logLines", out v) && v is object[]) return Join(train, "logLines", tail);
            if (train.TryGetValue("lines", out v) && v is object[]) return Join(train, "lines", tail);
            if (train.TryGetValue("log", out v) && v is object[]) return Join(train, "log", tail);
            var parts = new List<string>();
            if (train.TryGetValue("losses", out v) && v is object[])
            {
                var arr = (object[])v;
                for (int i = Math.Max(0, arr.Length - tail); i < arr.Length; i++)
                    parts.Add("eval_loss " + Convert.ToString(arr[i], CultureInfo.InvariantCulture));
            }
            if (parts.Count == 0)
            {
                string stage = Str(train, "stage");
                if (!string.IsNullOrEmpty(stage)) parts.Add("stage " + TrainText(stage));
                if (train.ContainsKey("elapsed")) parts.Add("elapsed " + Str(train, "elapsed"));
                if (train.ContainsKey("logAge")) parts.Add("log " + Str(train, "logAge") + " s ago");
            }
            return parts.Count == 0 ? "—" : string.Join(Environment.NewLine, parts.ToArray());
        }

        Control Abs(Control c, int x, int y)
        {
            c.Location = new Point(x, y);
            return c;
        }

        Control Metric(string label, string value, int width)
        {
            var card = new Round { Radius = 8, Fill = th.Card, BackColor = th.Panel, BorderColor = th.Line, Size = new Size(width, 86), Margin = new Padding(0, 0, 12, 12) };
            card.Controls.Add(Abs(Txt(label.ToUpperInvariant(), th, 8f, true, th.Dim), 16, 14));
            card.Controls.Add(Abs(Txt(value, th, 14f, true, th.Text), 16, 38));
            card.OpaqueChildren();
            return card;
        }

        static string Join(Dictionary<string, object> d, string key, int tail)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return "—";
            var arr = v as object[];
            if (arr == null) return Convert.ToString(v);
            var parts = new List<string>();
            for (int i = Math.Max(0, arr.Length - tail); i < arr.Length; i++) parts.Add(Convert.ToString(arr[i]));
            return string.Join(Environment.NewLine, parts.ToArray());
        }

        void LoadBoard()
        {
            if (string.IsNullOrEmpty(boardId)) return;
            if (Interlocked.CompareExchange(ref boardBusy, 1, 0) == 1) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var snap = api.Snapshot(boardId);
                    var parsedTasks = new List<TaskItem>();
                    var parsedSections = new List<SectionItem>();

                    if (snap != null && snap.ContainsKey("tasks") && snap["tasks"] is object[])
                    {
                        foreach (var o in (object[])snap["tasks"])
                        {
                            var d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            parsedTasks.Add(new TaskItem
                            {
                                Id = Str(d, "Id"),
                                Title = Str(d, "Title"),
                                Note = Str(d, "Note"),
                                Mode = Str(d, "Mode"),
                                Status = Str(d, "Status"),
                                Section = Str(d, "Section"),
                                Updated = Str(d, "Updated"),
                                Progress = (int)Num(d, "Progress")
                            });
                        }
                    }

                    if (snap != null && snap.ContainsKey("sections") && snap["sections"] is object[])
                    {
                        foreach (var o in (object[])snap["sections"])
                        {
                            var d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            parsedSections.Add(new SectionItem { Id = Str(d, "id"), Name = Str(d, "name") });
                        }
                    }

                    Ui(() =>
                    {
                        tasks = parsedTasks;
                        sections = parsedSections;
                        lastSync = DateTime.Now;
                        offline = false;
                        DataReady();
                    });
                }
                catch
                {
                    Ui(() =>
                    {
                        offline = true;
                        firstLoad = false;
                        Render();
                    });
                }
                finally { Interlocked.Exchange(ref boardBusy, 0); }
            });
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null) return Convert.ToString(v);
            return "";
        }

        static double Num(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null)
            {
                double r;
                if (double.TryParse(Convert.ToString(v), NumberStyles.Any, CultureInfo.InvariantCulture, out r)) return r;
            }
            return 0;
        }

        void EditTask(TaskItem t)
        {
            if (string.IsNullOrEmpty(boardId)) return;
            using (var dlg = new TaskDialog(api, boardId, th, sections, t))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (dlg.Deleted)
                {
                    string gone = dlg.DeletedId;
                    if (!string.IsNullOrEmpty(gone)) tasks.RemoveAll(x => x.Id == gone);
                    Render();
                }
                LoadBoard();
            }
        }

        void NewSection()
        {
            if (string.IsNullOrEmpty(boardId)) return;
            string name = Prompt.Show(this, L.T("newsect"), L.T("sectname"), th);
            if (string.IsNullOrEmpty(name)) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { api.AddSection(boardId, name); } catch { }
                Ui(LoadBoard);
            });
        }

        public void ShotLook(string theme, string lang, string view)
        {
            if (view == "chat")
            {
                chatView = true;
            }
            if (view == "views")
            {
                viewsView = true;
            }
            if (view == "train")
            {
                trainView = true;
            }
            if (!string.IsNullOrEmpty(theme))
            {
                th = Theme.Get(theme);
                settings.Theme = th.Name;
            }
            if (!string.IsNullOrEmpty(lang))
            {
                L.Lang = lang == "en" ? "en" : "ru";
            }
            // --shot — только снимок: theme/lang в settings.json не пишем, чтобы не затереть выбор владельца
            ApplyTheme();
            if (chatView) { Render(); LoadChat(true); }
            else if (viewsView) { Render(); LoadViews(); }
            else if (trainView) { Render(); LoadTrain(); }
            else LoadBoard();
        }

        void Click_Theme(object s, EventArgs e)
        {
            int i = 0;
            for (int k = 0; k < Theme.All.Length; k++) if (Theme.All[k].Name == th.Name) i = k;
            th = Theme.All[(i + 1) % Theme.All.Length];
            settings.Theme = th.Name;
            settings.Save();
            ApplyTheme();
        }

        void Click_Lang(object s, EventArgs e)
        {
            L.Lang = L.Lang == "en" ? "ru" : "en";
            settings.Lang = L.Lang;
            settings.Save();
            ApplyTheme();
        }

        void ShowConnect()
        {
            using (var dlg = new KeyDialog(th, boardId))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string key = NormalizeBoardKey(dlg.Key);
                if (!IsBoardKey(key))
                {
                    MessageBox.Show(this, L.Lang == "en"
                        ? "Board key must be 16 hex characters: 0-9, a-f."
                        : "Ключ доски — 16 hex-символов: 0-9, a-f.", "Nexus Board",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                settings.Board = key;
                settings.Save();
                boardId = key;
                tasks.Clear();
                sections.Clear();
                activeSection = "";
                // чужая доска не должна оставлять свои сообщения и позицию опроса
                chatMsgs.Clear();
                chatLast = 0;
                chatReloadPending = false;
                blocks.Clear();
                ClearControls(list);
                Render();
                LoadBoard();
                if (chatView) LoadChat(true);
            }
        }

        internal static bool IsBoardKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length != 16) return false;
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }

        /// <summary>Код доски для глаза и диктовки: 7140-A973-CFE1-946D.</summary>
        internal static string FormatBoardKey(string key)
        {
            string v = (key ?? "").Trim().ToLowerInvariant();
            if (!IsBoardKey(v)) return key ?? "";
            var sb = new StringBuilder(19);
            for (int i = 0; i < v.Length; i++)
            {
                if (i > 0 && i % 4 == 0) sb.Append('-');
                sb.Append(char.ToUpperInvariant(v[i]));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Код из руки или из ссылки: регистр, дефисы и пробелы не важны,
        /// в ссылке b= главнее k= — иначе из ?b=id&amp;k=key взялся бы ключ.
        /// </summary>
        internal static string NormalizeBoardKey(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string v = raw.Trim();
            // Parameter-boundary parsing: "?b=id&k=key" never lets a short b=
            // value pull hex characters out of the k= value.
            string val = LinkParamValue(v, "b");
            if (val == null) val = LinkParamValue(v, "k");
            if (val != null) v = val;
            var sb = new StringBuilder(16);
            foreach (char c in v)
            {
                if (sb.Length >= 16) break;
                char d = char.ToLowerInvariant(c);
                if ((d >= '0' && d <= '9') || (d >= 'a' && d <= 'f')) sb.Append(d);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Value of ?name= up to the next parameter; null when absent. The
        /// name must sit at a parameter boundary ('?' '&amp;' '#' or the start)
        /// and be followed immediately by '=', otherwise a 'b' inside the
        /// host or path would swallow the link. The value is percent-decoded.
        /// </summary>
        internal static string LinkParamValue(string text, string name)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(name)) return null;
            string low = text.ToLowerInvariant();
            string n = name.ToLowerInvariant();
            int i = 0;
            while (true)
            {
                int at = low.IndexOf(n, i, StringComparison.Ordinal);
                if (at < 0) return null;
                int after = at + n.Length;
                bool boundary = at == 0;
                if (!boundary)
                {
                    char prev = text[at - 1];
                    boundary = prev == '?' || prev == '&' || prev == '#'
                        || prev == ' ' || prev == '\t' || prev == '\n' || prev == '\r';
                }
                if (boundary && after < text.Length && text[after] == '=')
                {
                    int end = after + 1;
                    while (end < text.Length)
                    {
                        char c = text[end];
                        if (c == '&' || c == '#' || c == ' ' || c == '\n' || c == '\r' || c == '\t') break;
                        end++;
                    }
                    string v = text.Substring(after + 1, end - after - 1).Trim();
                    try { v = Uri.UnescapeDataString(v); } catch { }
                    return v;
                }
                i = after;
            }
        }

        void OpenSettings()
        {
            string oldBoard = boardId;
            using (var dlg = new SettingsDialog(settings, th, boardId))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    api = new Api(settings.Base);
                    api.Key = settings.Key;
                    boardId = settings.Board;
                    th = Theme.Get(settings.Theme);
                    L.Lang = settings.Lang;
                    if (!string.Equals(oldBoard, boardId, StringComparison.OrdinalIgnoreCase))
                    {
                        // иначе на экране остаются задачи и чат старой доски
                        tasks.Clear();
                        sections.Clear();
                        blocks.Clear();
                        chatMsgs.Clear();
                        chatLast = 0;
                        activeSection = "";
                        blocksVersion = "";
                        feed.Clear();
                    }
                    BuildMenu();
                    ApplyTheme();
                    if (string.IsNullOrEmpty(boardId)) CreateBoard(); else LoadBoard();
                }
            }
        }

        static int[] VerParts(string v)
        {
            if (string.IsNullOrEmpty(v)) return new int[0];
            var parts = new List<int>();
            var sb = new StringBuilder();
            for (int i = 0; i <= v.Length; i++)
            {
                char c = i < v.Length ? v[i] : '.';
                if (c >= '0' && c <= '9') sb.Append(c);
                else
                {
                    if (sb.Length == 0) continue;
                    int n;
                    if (!int.TryParse(sb.ToString(), out n)) n = 0;
                    parts.Add(n);
                    sb.Length = 0;
                }
            }
            return parts.ToArray();
        }

        /// <summary>true только если серверная версия строго новее локальной — никаких откатов.</summary>
        static bool IsNewerVersion(string remote)
        {
            var r = VerParts(remote);
            if (r.Length == 0) return false;
            var l = VerParts(Program.Version);
            int n = Math.Max(r.Length, l.Length);
            for (int i = 0; i < n; i++)
            {
                int a = i < r.Length ? r[i] : 0;
                int b = i < l.Length ? l[i] : 0;
                if (a != b) return a > b;
            }
            return false;
        }

        void SetUpdateAvailable(bool show, string tip)
        {
            if (btnUpdate == null) return;
            btnUpdate.Visible = show;
            btnUpdate.Text = (L.Lang == "en" ? "Update to " : "Обновить до ") + updateVersion;
            btnUpdate.SizeToText();
            if (tipUpdate == null) tipUpdate = new ToolTip();
            tipUpdate.SetToolTip(btnUpdate, tip ?? "");
            LayoutHeader();
        }

        void CheckUpdate()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string raw;
                try { raw = api.CheckUpdate(); }
                catch { return; }
                if (string.IsNullOrEmpty(raw)) return;
                Dictionary<string, object> d;
                try { d = new JavaScriptSerializer().DeserializeObject(raw) as Dictionary<string, object>; }
                catch { return; }
                if (d == null) return;

                string ver = d.ContainsKey("versionName") ? Convert.ToString(d["versionName"]) : "";
                int code = d.ContainsKey("versionCode") ? (int)Num(d, "versionCode") : 0;
                string file = d.ContainsKey("file") ? Convert.ToString(d["file"]) : "";
                string sha = d.ContainsKey("sha256") ? Convert.ToString(d["sha256"]) : "";

                bool newer = IsNewerVersion(ver) || code > Program.VersionCode;
                if (!newer && VerParts(ver).Length == 0 && code == 0) newer = false;

                Ui(() =>
                {
                    if (!newer)
                    {
                        updateVersion = "";
                        updateFile = "";
                        updateSha = "";
                        updateCode = 0;
                        SetUpdateAvailable(false, "");
                        return;
                    }
                    updateVersion = ver;
                    updateFile = file;
                    updateSha = sha;
                    updateCode = code;
                    SetUpdateAvailable(true, L.T("update") + " " + ver);
                });
            });
        }

        // Защита от двойной загрузки: два клика подряд не качают один и тот же .part
        static int UpdateDownloading;
        // хук отмены активной загрузки: окно закрылось/пользователь отказался —
        // download-цикл бросается между блоками чтения, .part удаляется
        static Action UpdateCancel;

        /// <summary>Потоковое скачивание во временный файл с подсчётом SHA-256
        /// по ходу. Установка — только после «Да» в диалоге и совпадения суммы.</summary>
        void AutoInstallUpdate()
        {
            string ver = updateVersion, file = updateFile, sha = updateSha;
            if (string.IsNullOrEmpty(ver)) return;
            if (Interlocked.CompareExchange(ref UpdateDownloading, 1, 0) != 0)
            {
                lblSub.Text = L.Lang == "en" ? "update is already downloading…" : "обновление уже скачивается…";
                return;
            }
            btnUpdate.Enabled = false;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { DoDownloadUpdate(ver, file, sha); }
                finally
                {
                    Interlocked.Exchange(ref UpdateDownloading, 0);
                    Ui(() => { if (btnUpdate != null) btnUpdate.Enabled = true; });
                }
            });
        }

        void DoDownloadUpdate(string ver, string file, string sha)
        {
            string baseUrl = (settings.Base ?? "").TrimEnd('/');
            if (string.IsNullOrEmpty((sha ?? "").Trim()))
            {
                Ui(() => MessageBox.Show(this,
                    L.Lang == "en"
                        ? "The manifest has no checksum — refusing to install the update."
                        : "В манифесте нет контрольной суммы — не ставлю обновление.",
                    "Nexus Board", MessageBoxButtons.OK, MessageBoxIcon.Warning));
                return;
            }
            if (string.IsNullOrEmpty(file)) file = "pc/NexusBoard.exe";
            string url = baseUrl + "/app/" + file.TrimStart('/');

            Ui(() => SetUpdateAvailable(true, L.T("update") + " " + ver));
            Ui(() => lblSub.Text = (L.Lang == "en" ? "downloading " : "скачиваю ") + ver + "…");

            // уникальное имя: две параллельные загрузки не делят один .part
            string tmp = Path.Combine(Path.GetTempPath(), "NexusBoard-" + ver + "-"
                + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
                string part = tmp + ".part";
                string error = "";
                try
                {
                    long total = 0, read = 0, lastUi = -1;
                    string got;
                    using (var resp = api.Download(url))
                    using (var rs = resp.GetResponseStream())
                    using (var outFs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (var sha256 = System.Security.Cryptography.SHA256.Create())
                    {
                        total = resp.ContentLength;
                        var buf = new byte[65536];
                        int n;
                        while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (closing || IsDisposed) throw new OperationCanceledException("cancelled");
                            outFs.Write(buf, 0, n);
                            sha256.TransformBlock(buf, 0, n, null, 0);
                            read += n;
                            if (total > 0 && read * 20 / total != lastUi)
                            {
                                lastUi = read * 20 / total;
                                long rd = read, tt = total;
                                Ui(() =>
                                {
                                    if (tt > 0)
                                        lblSub.Text = (L.Lang == "en" ? "downloading " : "скачиваю ") + ver
                                            + " · " + (rd * 100 / tt) + "% · " + Mb(rd) + "/" + Mb(tt);
                                });
                            }
                        }
                        sha256.TransformFinalBlock(buf, 0, 0);
                        got = BitConverter.ToString(sha256.Hash).Replace("-", "").ToLowerInvariant();
                    }
                    if (read < 20000)
                    {
                        error = L.Lang == "en" ? "downloaded file looks broken" : "скачался битый файл";
                    }
                    else if (total > 0 && read != total)
                    {
                        error = L.Lang == "en" ? "download incomplete" : "файл скачан не полностью";
                    }
                    else
                    {
                        string want = sha.Trim().ToLowerInvariant();
                        // строго 64 hex: короткий префикс из манифеста не должен
                        // пропускать поддельный exe
                        bool match = want.Length == 64 && Regex.IsMatch(want, "^[0-9a-f]{64}$") && got == want;
                        if (!match)
                        {
                            error = L.Lang == "en"
                                ? "Checksum mismatch — update cancelled."
                                : "Контрольная сумма не совпала — обновление отменено.";
                        }
                        else
                        {
                            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                            File.Move(part, tmp);
                        }
                    }
                }
                catch (Exception ex) { error = ex.Message; }
                finally
                {
                    UpdateCancel = null;
                }
                if (closing || IsDisposed)
                {
                    // окно закрылось: ни .part, ни готовый exe не должны
                    // жить в %TEMP% — установка после перезапуска всё равно
                    // начнётся с чистой проверки обновления
                    try { if (File.Exists(part)) File.Delete(part); } catch { }
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    return;
                }

                if (!string.IsNullOrEmpty(error))
                {
                    try { if (File.Exists(part)) File.Delete(part); } catch { }
                    Ui(() =>
                    {
                        lblSub.Text = L.T("offline");
                        MessageBox.Show(this, error, L.T("err"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                    return;
                }
            Ui(() => AskInstall(tmp, ver));
        }

        void AskInstall(string file, string ver)
        {
            if (closing) return;
            string q = L.Lang == "en"
                ? "Update " + ver + " is downloaded. Install it now? The app will restart."
                : "Скачано обновление " + ver + ", установить сейчас? Приложение перезапустится.";
            if (MessageBox.Show(this, q, "Nexus Board", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                // отказ от установки не должен оставлять десятки мегабайт
                // в %TEMP% до следующей попытки
                try { File.Delete(file); } catch { }
                lblSub.Text = (L.Lang == "en" ? "update " : "обновление ") + ver +
                    (L.Lang == "en" ? " is ready, press the update button" : " готово, нажми кнопку обновления");
                return;
            }
            try
            {
                System.Diagnostics.Process.Start(file, Program.UpdateArg + " \"" + Application.ExecutablePath + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, L.T("err"));
                // установщик не запустился — exe уже не нужен
                try { File.Delete(file); } catch { }
                return;
            }
            Close();
        }

        void Click_Update(object s, EventArgs e)
        {
            if (string.IsNullOrEmpty(updateVersion))
            {
                lblSub.Text = L.Lang == "en" ? "checking for updates…" : "проверяю обновления…";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string raw = "";
                    try { raw = api.CheckUpdate(); } catch { }
                    Dictionary<string, object> d = null;
                    try { d = new JavaScriptSerializer().DeserializeObject(raw ?? "") as Dictionary<string, object>; }
                    catch { }
                    string fresh = d != null && d.ContainsKey("versionName") ? Convert.ToString(d["versionName"]) : "";
                    int code = d != null && d.ContainsKey("versionCode") ? (int)Num(d, "versionCode") : 0;
                    string file = d != null && d.ContainsKey("file") ? Convert.ToString(d["file"]) : "";
                    string sha = d != null && d.ContainsKey("sha256") ? Convert.ToString(d["sha256"]) : "";
                    bool newer = IsNewerVersion(fresh) || code > Program.VersionCode;
                    Ui(() =>
                    {
                        if (newer)
                        {
                            updateVersion = fresh;
                            updateFile = file;
                            updateSha = sha;
                            updateCode = code;
                            lblSub.Text = (L.Lang == "en" ? "new version " : "новая версия ") + fresh;
                            SetUpdateAvailable(true, L.T("update") + " " + fresh);
                            AutoInstallUpdate();
                        }
                        else
                        {
                            SetUpdateAvailable(false, "");
                            lblSub.Text = L.Lang == "en" ? "latest version installed" : "установлена последняя версия";
                        }
                    });
                });
                return;
            }
            AutoInstallUpdate();
        }
    }

    class Bar : Panel
    {
        public Color Track = Color.Gray;
        public Color Fill = Color.White;
        public int Value;

        public Bar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int h = Math.Max(3, Height);
            using (var p = new Pen(Track, h)) g.DrawLine(p, 0, h / 2, Width, h / 2);
            int w = (int)(Width * (Math.Max(0, Math.Min(100, Value)) / 100.0));
            if (w > 0)
            {
                Color c = Fill;
                using (var p = new Pen(c, h)) g.DrawLine(p, 0, h / 2, w, h / 2);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0318)
            {
                using (var g = Graphics.FromHdc(m.WParam))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    var e = new PaintEventArgs(g, ClientRectangle);
                    OnPaintBackground(e);
                    OnPaint(e);
                }
                return;
            }
            base.WndProc(ref m);
        }

    }

    class MenuColors : ProfessionalColorTable
    {
        readonly Theme th;

        public MenuColors(Theme t)
        {
            th = t;
        }

        public override Color MenuItemSelected { get { return th.Chip; } }
        public override Color MenuItemBorder { get { return th.Chip; } }
        public override Color MenuBorder { get { return th.Line; } }
        public override Color ToolStripDropDownBackground { get { return th.Panel; } }
        public override Color ImageMarginGradientBegin { get { return th.Panel; } }
        public override Color ImageMarginGradientMiddle { get { return th.Panel; } }
        public override Color ImageMarginGradientEnd { get { return th.Panel; } }
        public override Color SeparatorDark { get { return th.Line; } }
        public override Color SeparatorLight { get { return th.Line; } }
    }

    class TaskDialog : Form
    {
        readonly Api api;
        readonly string boardId;
        readonly Theme th;
        readonly List<SectionItem> sections;
        readonly TaskItem task;

        TextBox txtTitle, txtNote, txtProgress;
        ComboBox cbSection, cbStatus;
        FlatButton okBtn;
        bool deleted;
        string deletedId = "";

        public bool Deleted { get { return deleted; } }

        public string DeletedId { get { return deletedId; } }

        public TaskDialog(Api api, string boardId, Theme th, List<SectionItem> sections, TaskItem task)
        {
            this.api = api;
            this.boardId = boardId;
            this.th = th;
            this.sections = sections;
            this.task = task;

            Text = task == null ? (L.Lang == "en" ? "New task" : "Новая задача") : (L.Lang == "en" ? "Task" : "Задача");
            Width = 620;
            Height = 470;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = th.Back;
            ForeColor = th.Text;
            Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular);

            int y = 18;
            AddLabel(L.T("title"), 20, y); y += 22;
            txtTitle = AddBox(20, y, 560); y += 44;

            AddLabel(L.T("note"), 20, y); y += 22;
            txtNote = AddBox(20, y, 560);
            txtNote.Multiline = true;
            txtNote.Height = 92;
            y += 104;

            AddLabel(L.T("section"), 20, y);
            AddLabel(L.T("status"), 300, y);
            y += 22;
            cbSection = new ComboBox
            {
                Location = new Point(20, y),
                Width = 250,
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = th.Card,
                ForeColor = th.Text
            };
            cbSection.Items.Add("—");
            foreach (var s in sections) cbSection.Items.Add(s.Name);
            cbSection.SelectedIndex = 0;
            Controls.Add(cbSection);

            cbStatus = new ComboBox
            {
                Location = new Point(300, y),
                Width = 220,
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = th.Card,
                ForeColor = th.Text
            };
            cbStatus.Items.Add(L.T("todo"));
            cbStatus.Items.Add(L.T("doing"));
            cbStatus.Items.Add(L.T("blocked"));
            cbStatus.Items.Add(L.T("done"));
            cbStatus.SelectedIndex = 0;
            Controls.Add(cbStatus);
            y += 46;

            AddLabel(L.T("progress"), 20, y); y += 22;
            txtProgress = AddBox(20, y, 90);
            txtProgress.Text = "0";

            okBtn = new FlatButton { Text = L.T("save_task"), Location = new Point(370, y - 6), Size = new Size(150, 36), BackColor = th.Accent, ForeColor = th.AccentText };
            okBtn.Click += (snd, e) => Save();
            Controls.Add(okBtn);

            var cancel = new FlatButton { Text = L.T("cancel"), Location = new Point(528, y - 6), Size = new Size(74, 36), BackColor = th.Card, ForeColor = th.Text };
            cancel.Click += (snd, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            if (task != null)
            {
                txtTitle.Text = task.Title;
                txtNote.Text = task.Note;
                txtProgress.Text = task.Progress.ToString();
                int idx = sections.FindIndex(s => s.Id == task.Section);
                cbSection.SelectedIndex = idx >= 0 ? idx + 1 : 0;
                cbStatus.SelectedIndex = Math.Max(0, cbStatus.Items.IndexOf(L.T(task.Status)));

                var del = new FlatButton { Text = L.T("delete"), Location = new Point(20, y - 6), Size = new Size(110, 36), BackColor = th.Card, ForeColor = Color.FromArgb(220, 90, 90) };
                del.Click += (s, e) =>
                {
                    string ask = L.Lang == "en" ? "Delete this task?" : "Удалить задачу?";
                    if (MessageBox.Show(this, ask, "Nexus Board", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    del.Enabled = false;
                    string id = task.Id;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        int code;
                        try { code = api.DeleteTask(boardId, id); }
                        catch { code = 0; }
                        try
                        {
                            if (IsDisposed) return;
                            BeginInvoke((Action)(() =>
                            {
                                del.Enabled = true;
                                if (code == 200)
                                {
                                    deleted = true;
                                    deletedId = id;
                                    DialogResult = DialogResult.OK;
                                    Close();
                                    return;
                                }
                                if (code == 404)
                                {
                                    MessageBox.Show(this,
                                        L.Lang == "en" ? "Server does not support delete — update the server." : "Сервер не поддерживает удаление — обнови сервер.",
                                        "Nexus Board", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                    return;
                                }
                                MessageBox.Show(this,
                                    L.Lang == "en" ? "Delete failed." : "Удалить не получилось.", L.T("err"));
                            }));
                        }
                        catch { }
                    });
                };
                Controls.Add(del);
            }
        }

        void AddLabel(string text, int x, int y)
        {
            Controls.Add(new Label { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = th.Dim });
        }

        TextBox AddBox(int x, int y, int w)
        {
            var box = new TextBox { Location = new Point(x, y), Width = w, BorderStyle = BorderStyle.FixedSingle, BackColor = th.Card, ForeColor = th.Text };
            Controls.Add(box);
            return box;
        }

        void Save()
        {
            string title = txtTitle.Text.Trim();
            if (title.Length == 0) return;
            string note = txtNote.Text.Trim();
            int prog;
            if (!int.TryParse(txtProgress.Text.Trim(), out prog)) prog = 0;
            prog = Math.Max(0, Math.Min(100, prog));
            string[] keys = { "todo", "doing", "blocked", "done" };
            string status = keys[Math.Max(0, cbStatus.SelectedIndex)];
            string section = cbSection.SelectedIndex > 0 && cbSection.SelectedIndex - 1 < sections.Count ? sections[cbSection.SelectedIndex - 1].Id : "";

            bool isNew = task == null;
            string id = isNew ? "" : task.Id;
            if (okBtn != null) okBtn.Enabled = false;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = "";
                try
                {
                    if (isNew)
                    {
                        api.AddTask(boardId, title, note, section, status, prog);
                    }
                    else
                    {
                        api.UpdateTask(boardId, id, new Dictionary<string, object>
                        {
                            { "title", title }, { "note", note }, { "status", status }, { "progress", prog }, { "section", section }
                        });
                    }
                }
                catch (Exception ex) { err = ex.Message; }

                try
                {
                    if (IsDisposed) return;
                    BeginInvoke((Action)(() =>
                    {
                        if (okBtn != null) okBtn.Enabled = true;
                        if (string.IsNullOrEmpty(err))
                        {
                            DialogResult = DialogResult.OK;
                            Close();
                            return;
                        }
                        MessageBox.Show(this, err, L.T("err"));
                    }));
                }
                catch { }
            });
        }
    }

    class KeyDialog : Form
    {
        public string Key = "";
        readonly Theme th;

        public KeyDialog(Theme theme, string current)
        {
            th = theme;
            Text = L.Lang == "en" ? "Board key" : "Ключ доски";
            Width = 560;
            Height = 268;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = th.Back;
            ForeColor = th.Text;
            Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular);

            Controls.Add(new Label
            {
                Text = L.Lang == "en"
                    ? "Type the key in groups of four (7140-A973-CFE1-946D) or paste it from another device. Both ways work: phone to PC and PC to phone."
                    : "Набери ключ группами по четыре (7140-A973-CFE1-946D) или вставь с другого устройства. Работает в обе стороны: телефон к ПК и ПК к телефону.",
                Location = new Point(20, 16),
                Size = new Size(520, 62),
                ForeColor = th.Dim
            });

            var box = new TextBox
            {
                Location = new Point(20, 84),
                Width = 380,
                Text = MainForm.FormatBoardKey(current),
                BackColor = th.Card,
                ForeColor = th.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = FontCache.Get("Consolas", 12f, FontStyle.Regular),
                MaxLength = 64
            };
            Controls.Add(box);

            var hint = new Label
            {
                Location = new Point(20, 118),
                Size = new Size(520, 22),
                ForeColor = th.Dim
            };
            Controls.Add(hint);

            var paste = new FlatButton { Text = L.Lang == "en" ? "Paste" : "Вставить", Location = new Point(410, 82), Size = new Size(110, 30), BackColor = th.Card, ForeColor = th.Text };
            paste.Click += (s, e) =>
            {
                try
                {
                    string clip = Clipboard.GetText();
                    if (!string.IsNullOrWhiteSpace(clip)) box.Text = MainForm.FormatBoardKey(MainForm.NormalizeBoardKey(clip));
                }
                catch { }
            };
            Controls.Add(paste);

            var copy = new FlatButton { Text = L.Lang == "en" ? "Copy" : "Копировать", Location = new Point(410, 118), Size = new Size(110, 30), BackColor = th.Card, ForeColor = th.Text };
            copy.Click += (s, e) => { try { Clipboard.SetText(MainForm.NormalizeBoardKey(box.Text)); } catch { } };
            Controls.Add(copy);

            Action showCode = () =>
            {
                string raw = MainForm.NormalizeBoardKey(box.Text);
                if (raw.Length == 0)
                {
                    hint.Text = L.Lang == "en" ? "example: 7140-A973-CFE1-946D" : "например: 7140-A973-CFE1-946D";
                    return;
                }
                string code = MainForm.FormatBoardKey(raw);
                hint.Text = raw.Length < 16
                    ? code + "  " + raw.Length + "/16"
                    : code + (L.Lang == "en" ? "  ready to connect" : "  можно подключать");
            };
            box.TextChanged += (s, e) => showCode();
            showCode();

            var ok = new FlatButton { Text = L.Lang == "en" ? "Connect" : "Подключить", Location = new Point(300, 176), Size = new Size(140, 34), BackColor = th.Accent, ForeColor = th.AccentText };
            ok.Click += (s, e) => { Key = MainForm.NormalizeBoardKey(box.Text); DialogResult = DialogResult.OK; Close(); };
            Controls.Add(ok);

            var cancel = new FlatButton { Text = L.Lang == "en" ? "Cancel" : "Отмена", Location = new Point(450, 176), Size = new Size(90, 34), BackColor = th.Card, ForeColor = th.Text };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            AcceptButton = null;
            box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Key = MainForm.NormalizeBoardKey(box.Text); DialogResult = DialogResult.OK; Close(); } };
        }
    }

    class SettingsDialog : Form
    {
        readonly Settings settings;
        readonly Theme th;
        public string BoardId;

        public SettingsDialog(Settings s, Theme th, string boardId)
        {
            settings = s;
            this.th = th;
            BoardId = boardId;

            Text = L.T("settings");
            Width = 640;
            Height = 470;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = th.Back;
            ForeColor = th.Text;
            Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular);

            int y = 20;
            Controls.Add(new Label { Text = L.T("server"), Location = new Point(20, y), AutoSize = true, ForeColor = th.Dim });
            y += 24;
            var url = new TextBox { Location = new Point(20, y), Width = 580, Text = settings.Base, BackColor = th.Card, ForeColor = th.Text, BorderStyle = BorderStyle.FixedSingle };
            Controls.Add(url);
            y += 44;

            Controls.Add(new Label { Text = L.T("sync"), Location = new Point(20, y), AutoSize = true, ForeColor = th.Dim });
            y += 24;
            var key = new TextBox { Location = new Point(20, y), Width = 420, Text = MainForm.FormatBoardKey(BoardId), BackColor = th.Card, ForeColor = th.Text, BorderStyle = BorderStyle.FixedSingle, Font = FontCache.Get("Consolas", 11f, FontStyle.Regular), MaxLength = 64 };
            Controls.Add(key);

            var copy = new FlatButton { Text = L.T("copy"), Location = new Point(450, y - 2), Size = new Size(150, 28), BackColor = th.Card, ForeColor = th.Text };
            copy.Click += (snd, e) => { try { Clipboard.SetText(MainForm.NormalizeBoardKey(key.Text)); } catch { } };
            Controls.Add(copy);
            y += 30;

            Controls.Add(new Label { Text = L.T("sync_hint"), Location = new Point(20, y), AutoSize = true, ForeColor = th.Dim });
            y += 34;

            Controls.Add(new Label { Text = L.T("nexus_key"), Location = new Point(20, y), AutoSize = true, ForeColor = th.Dim });
            y += 24;
            var nkey = new TextBox { Location = new Point(20, y), Width = 420, Text = settings.Key, BackColor = th.Card, ForeColor = th.Text, BorderStyle = BorderStyle.FixedSingle };
            Controls.Add(nkey);
            Controls.Add(new Label { Text = L.T("nexus_hint"), Location = new Point(450, y + 4), AutoSize = true, ForeColor = th.Dim });
            y += 40;

            var fresh = new FlatButton { Text = L.T("newboard"), Location = new Point(20, y), Size = new Size(230, 34), BackColor = th.Card, ForeColor = th.Text };
            fresh.Click += (snd, e) =>
            {
                string baseUrl = NormalizeBase(url.Text);
                if (baseUrl == null)
                {
                    MessageBox.Show(this, BadUrlText(), "Nexus Board", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                fresh.Enabled = false;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string id = "";
                    string err = "";
                    try { id = new Api(baseUrl).NewBoard(); }
                    catch (Exception ex) { err = ex.Message; }
                    try
                    {
                        if (IsDisposed) return;
                        BeginInvoke((Action)(() =>
                        {
                            fresh.Enabled = true;
                            if (!string.IsNullOrEmpty(id))
                            {
                                url.Text = baseUrl;
                                key.Text = id;
                                return;
                            }
                            MessageBox.Show(this, string.IsNullOrEmpty(err) ? L.T("offline") : err, L.T("err"));
                        }));
                    }
                    catch { }
                });
            };
            Controls.Add(fresh);

            var save = new FlatButton { Text = L.T("save_settings"), Location = new Point(420, 370), Size = new Size(180, 38), BackColor = th.Accent, ForeColor = th.AccentText };
            save.Click += (snd, e) =>
            {
                string baseUrl = NormalizeBase(url.Text);
                if (baseUrl == null)
                {
                    MessageBox.Show(this, BadUrlText(), "Nexus Board", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string board = MainForm.NormalizeBoardKey(key.Text);
                if (board.Length > 0 && !MainForm.IsBoardKey(board))
                {
                    MessageBox.Show(this, L.Lang == "en"
                        ? "Board key must be 16 hex characters: 0-9, a-f."
                        : "Ключ доски — 16 hex-символов: 0-9, a-f.",
                        "Nexus Board", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                settings.Base = baseUrl;
                settings.Board = board;
                settings.Key = (nkey.Text ?? "").Trim();
                settings.Save();
                BoardId = settings.Board;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(save);

            var close = new FlatButton { Text = L.T("cancel"), Location = new Point(310, 370), Size = new Size(100, 38), BackColor = th.Card, ForeColor = th.Text };
            close.Click += (snd, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(close);
        }

        static string BadUrlText()
        {
            return L.Lang == "en"
                ? "Server URL must be http:// or https:// without spaces, e.g. https://board.example.ru"
                : "Адрес сервера — http:// или https:// без пробелов, например https://board.example.ru";
        }

        /// <summary>Возвращает нормализованный адрес без хвостового слэша или null, если он неверный.</summary>
        internal static string NormalizeBase(string raw)
        {
            string v = (raw ?? "").Trim();
            if (v.Length == 0) return null;
            if (v.IndexOf(' ') >= 0 || v.IndexOf('\t') >= 0 || v.IndexOf('\n') >= 0) return null;
            if (v.IndexOf("://", StringComparison.Ordinal) < 0) v = "https://" + v;
            Uri uri;
            if (!Uri.TryCreate(v, UriKind.Absolute, out uri)) return null;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
            if (string.IsNullOrEmpty(uri.Host)) return null;
            return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        }
    }

    static class Prompt
    {
        public static string Show(IWin32Window owner, string title, string label, Theme th)
        {
            using (var dlg = new Form())
            {
                dlg.Text = title;
                dlg.Width = 480;
                dlg.Height = 190;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = th.Back;
                dlg.ForeColor = th.Text;
                dlg.Font = FontCache.Get("Segoe UI", 9.5f, FontStyle.Regular);

                dlg.Controls.Add(new Label { Text = label, Location = new Point(18, 16), AutoSize = true, ForeColor = th.Dim });
                var box = new TextBox { Location = new Point(18, 44), Width = 424, BackColor = th.Card, ForeColor = th.Text, BorderStyle = BorderStyle.FixedSingle };
                dlg.Controls.Add(box);

                var ok = new FlatButton { Text = L.T("save"), Location = new Point(330, 92), Size = new Size(112, 34), BackColor = th.Accent, ForeColor = th.AccentText };
                ok.Click += (snd, e) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                dlg.Controls.Add(ok);

                var cancel = new FlatButton { Text = L.T("cancel"), Location = new Point(238, 92), Size = new Size(86, 34), BackColor = th.Card, ForeColor = th.Text };
                cancel.Click += (snd, e) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
                dlg.Controls.Add(cancel);

                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                return dlg.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : "";
            }
        }
    }
}
