// Super Markdown for Windows: one portable exe.
//
//   SuperMarkdown.exe "notes.md"   open the file, formatted, in the default browser
//   SuperMarkdown.exe              small window: open the app, open a file, set up double-click
//   SuperMarkdown.exe --register / --unregister   set up / remove double-click, no window
//
// The exe carries the whole app (SuperMarkdown.html, gzipped) as a resource. To show a file it
// writes a copy of the page with the file embedded to %LOCALAPPDATA%\SuperMarkdown\view and opens it.
// Settings go to HKEY_CURRENT_USER only: no admin rights, no installer.
//
// Built with the C# compiler that ships with Windows (.NET Framework 4.x): see scripts/build.py.
// That compiler speaks C# 5, so no string interpolation or ?. here.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Super Markdown")]
[assembly: AssemblyProduct("Super Markdown")]
[assembly: AssemblyDescription("Read Markdown files, formatted.")]
[assembly: AssemblyCompany("weellio")]
[assembly: AssemblyVersion("{{VERSION}}.0.0")]
[assembly: AssemblyFileVersion("{{VERSION}}.0.0")]

static class Program
{
    const string ProgId = "SuperMarkdown.md";
    const string Marker = "<script type=\"text/markdown\" id=\"sample-md\">";
    static readonly string[] MdExts = { ".md", ".markdown", ".mdown", ".mkd", ".mkdn", ".mdwn", ".mdx" };
    static readonly string[] VerbExts = { ".md", ".markdown", ".mdown", ".mkd", ".mkdn", ".mdwn", ".mdx", ".txt" };
    static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SuperMarkdown");

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && args[0] == "--register") { Register(); return 0; }
            if (args.Length > 0 && args[0] == "--unregister") { Unregister(); return 0; }
            if (args.Length > 1 && args[0] == "--page") { Console.WriteLine(MakePage(args[1])); return 0; }   // tests: build the page, don't open it
            if (args.Length > 0) { Open(MakePage(args[0])); return 0; }
            Application.EnableVisualStyles();
            Application.Run(new MainWindow());
            return 0;
        }
        catch (Exception ex)
        {
            if (args.Length > 0 && args[0].StartsWith("--"))
            {
                // command-line modes report in text, never with a pop-up
                Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
                return 1;
            }
            string file = args.Length > 0 ? args[args.Length - 1] : "";
            MessageBox.Show("Super Markdown could not open this file.\n\n" + file + "\n\n" + ex.Message,
                "Super Markdown", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    // ---------- pages ----------

    static string LoadApp()
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.html.gz"))
        using (GZipStream gz = new GZipStream(s, CompressionMode.Decompress))
        using (StreamReader r = new StreamReader(gz, new UTF8Encoding(false)))
            return r.ReadToEnd();
    }

    static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    public static string StartPage()
    {
        string path = Path.Combine(DataDir, "SuperMarkdown.html");
        Write(path, LoadApp());
        return path;
    }

    public static string MakePage(string file)
    {
        FileInfo fi = new FileInfo(Path.GetFullPath(file));
        if (!fi.Exists) throw new FileNotFoundException("The file was not found. It may have been moved or deleted.");
        if (fi.Length > 60L * 1024 * 1024) throw new IOException("The file is over 60 MB.");

        // raw bytes, so the page can work out the encoding itself (UTF-8, UTF-16, Windows-1252)
        string tag = "<script type=\"text/plain\" id=\"boot-doc\" data-enc=\"base64\" data-name=\"" + Attr(fi.Name) +
            "\" data-path=\"" + Attr(fi.FullName) + "\" data-base=\"" + Attr(FileUrl(fi.DirectoryName)) + "\">" +
            Convert.ToBase64String(File.ReadAllBytes(fi.FullName)) + "</script>\n";
        string app = LoadApp();
        if (app.IndexOf(Marker, StringComparison.Ordinal) < 0) throw new InvalidDataException("This copy of Super Markdown is damaged. Download it again.");
        string html = app.Replace(Marker, tag + Marker);

        string view = Path.Combine(DataDir, "view");
        CleanOld(view);
        // one page per source file: its name + a short hash of the full path
        uint h = 7;
        foreach (char c in fi.FullName.ToLowerInvariant()) h = unchecked(h * 31 + c);
        string safe = new string(Array.ConvertAll(Path.GetFileNameWithoutExtension(fi.Name).ToCharArray(),
            c => char.IsLetterOrDigit(c) || c == '-' || c == '.' || c == ' ' ? c : '_'));
        if (safe.Length > 60) safe = safe.Substring(0, 60);
        string outPath = Path.Combine(view, safe + " - " + h + ".html");
        Write(outPath, html);
        return outPath;
    }

    static void CleanOld(string view)
    {
        if (!Directory.Exists(view)) return;
        foreach (string f in Directory.GetFiles(view, "*.html"))
        {
            try { if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-2)) File.Delete(f); } catch { }
        }
    }

    public static void Open(string path)
    {
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    static string Attr(string s)
    {
        return s.Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    static string FileUrl(string dir)
    {
        string p = dir.TrimEnd('\\').Replace('\\', '/') + "/";
        p = p.Replace("%", "%25").Replace("#", "%23").Replace("?", "%3F").Replace(" ", "%20");
        return p.StartsWith("//") ? "file:" + p : "file:///" + p;   // \\server\share or C:\
    }

    // ---------- double-click setup (HKEY_CURRENT_USER only) ----------

    static RegistryKey Key(string path) { return Registry.CurrentUser.CreateSubKey(path); }

    static void Set(string path, string name, object value)
    {
        using (RegistryKey k = Key(path)) k.SetValue(name, value);
    }

    static string UserChoice(string ext)
    {
        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" + ext + @"\UserChoice"))
            return k == null ? null : k.GetValue("ProgId") as string;
    }

    // returns the extensions another app is already chosen for (only the user can change those)
    public static List<string> Register()
    {
        string exe = Assembly.GetExecutingAssembly().Location;
        string cmd = "\"" + exe + "\" \"%1\"";
        string icon = "\"" + exe + "\",0";
        const string C = @"Software\Classes\";

        Set(C + ProgId, "", "Markdown document");
        Set(C + ProgId, "FriendlyTypeName", "Markdown document");
        Set(C + ProgId + @"\DefaultIcon", "", icon);
        Set(C + ProgId + @"\Application", "ApplicationName", "Super Markdown");
        Set(C + ProgId + @"\Application", "ApplicationIcon", icon);
        Set(C + ProgId + @"\Application", "ApplicationDescription", "Read Markdown files, formatted.");
        Set(C + ProgId + @"\shell\open", "FriendlyAppName", "Super Markdown");
        Set(C + ProgId + @"\shell\open\command", "", cmd);

        // what Windows itself writes when someone browses to the exe in "Open with"
        string app = C + @"Applications\" + Path.GetFileName(exe);
        Set(app, "FriendlyAppName", "Super Markdown");
        Set(app + @"\shell\open\command", "", cmd);
        foreach (string ext in VerbExts) Set(app + @"\SupportedTypes", ext, "");

        List<string> elsewhere = new List<string>();
        foreach (string ext in MdExts)
        {
            Set(C + ext + @"\OpenWithProgids", ProgId, "");
            string uc = UserChoice(ext);
            if (uc != null && uc != ProgId) { elsewhere.Add(ext); continue; }
            if (uc != null) continue;
            using (RegistryKey k = Key(C + ext))
            {
                string prev = k.GetValue("") as string ?? "";
                if (prev != ProgId)
                {
                    Set(@"Software\SuperMarkdown\PreviousDefaults", ext, prev);
                    k.SetValue("", ProgId);
                }
            }
        }

        foreach (string ext in VerbExts)
        {
            string verb = C + @"SystemFileAssociations\" + ext + @"\shell\SuperMarkdown";
            Set(verb, "", "Open with Super Markdown");
            Set(verb, "Icon", icon);
            Set(verb + @"\command", "", cmd);
        }

        Set(@"Software\SuperMarkdown\Capabilities", "ApplicationName", "Super Markdown");
        Set(@"Software\SuperMarkdown\Capabilities", "ApplicationDescription", "Read Markdown files, formatted.");
        Set(@"Software\SuperMarkdown\Capabilities", "ApplicationIcon", icon);
        foreach (string ext in MdExts) Set(@"Software\SuperMarkdown\Capabilities\FileAssociations", ext, ProgId);
        Set(@"Software\RegisteredApplications", "Super Markdown", @"Software\SuperMarkdown\Capabilities");
        Set(@"Software\SuperMarkdown", "Exe", exe);

        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);   // file types changed
        return elsewhere;
    }

    public static void Unregister()
    {
        const string C = @"Software\Classes\";
        RegistryKey cu = Registry.CurrentUser;
        Dictionary<string, string> prev = new Dictionary<string, string>();
        using (RegistryKey p = cu.OpenSubKey(@"Software\SuperMarkdown\PreviousDefaults"))
            if (p != null) foreach (string n in p.GetValueNames()) prev[n] = p.GetValue(n) as string ?? "";

        foreach (string ext in MdExts)
        {
            using (RegistryKey o = cu.OpenSubKey(C + ext + @"\OpenWithProgids", true))
                if (o != null) o.DeleteValue(ProgId, false);
            using (RegistryKey k = cu.OpenSubKey(C + ext, true))
            {
                if (k != null && (k.GetValue("") as string) == ProgId)
                {
                    string old;
                    if (prev.TryGetValue(ext, out old) && old != "") k.SetValue("", old);
                    else k.DeleteValue("", false);
                }
            }
            DeleteIfEmpty(C + ext + @"\OpenWithProgids");
            DeleteIfEmpty(C + ext);
            // a remembered "Always use this app" choice is left alone: Windows asks again by itself
        }
        foreach (string ext in VerbExts) cu.DeleteSubKeyTree(C + @"SystemFileAssociations\" + ext + @"\shell\SuperMarkdown", false);
        cu.DeleteSubKeyTree(C + ProgId, false);
        cu.DeleteSubKeyTree(C + @"Applications\" + Path.GetFileName(Assembly.GetExecutingAssembly().Location), false);
        using (RegistryKey r = cu.OpenSubKey(@"Software\RegisteredApplications", true))
            if (r != null) r.DeleteValue("Super Markdown", false);
        cu.DeleteSubKeyTree(@"Software\SuperMarkdown", false);
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    static void DeleteIfEmpty(string path)
    {
        bool empty;
        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(path))
        {
            if (k == null) return;
            empty = k.ValueCount == 0 && k.SubKeyCount == 0;
        }
        if (empty) Registry.CurrentUser.DeleteSubKey(path, false);
    }

    public static bool IsRegisteredHere()
    {
        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\SuperMarkdown"))
            return k != null && string.Equals(k.GetValue("Exe") as string, Assembly.GetExecutingAssembly().Location, StringComparison.OrdinalIgnoreCase);
    }

    // Windows' own "How do you want to open this file?" window, so the user can tick "Always"
    public static void AskWindows()
    {
        string sample = Path.Combine(DataDir, "Welcome.md");
        Write(sample, "# Super Markdown is set up\n\nMarkdown files now open here, formatted.\n\n" +
            "> [!TIP]\n> Right-click any Markdown file and choose **Open with Super Markdown**.\n");
        Process.Start(Path.Combine(Environment.SystemDirectory, "rundll32.exe"), "shell32.dll,OpenAs_RunDLL " + sample);
    }
}

class MainWindow : Form
{
    readonly Label status = new Label();

    public MainWindow()
    {
        Text = "Super Markdown";
        Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        Font = new Font("Segoe UI", 10f);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(440, 360);
        BackColor = Color.White;

        Label title = new Label { Text = "Super Markdown", Font = new Font("Segoe UI Semibold", 16f), AutoSize = true, Location = new Point(24, 18) };
        Label sub = new Label { Text = "Read Markdown files, formatted.", ForeColor = Color.DimGray, AutoSize = true, Location = new Point(26, 56) };

        Button open = MakeButton("Open Super Markdown", 92, true);
        open.Click += delegate { Run(delegate { Program.Open(Program.StartPage()); Close(); }); };

        Button file = MakeButton("Open a Markdown file...", 140, false);
        file.Click += delegate
        {
            using (OpenFileDialog d = new OpenFileDialog { Filter = "Markdown and text|*.md;*.markdown;*.mdown;*.mkd;*.mkdn;*.mdwn;*.mdx;*.txt|All files|*.*" })
                if (d.ShowDialog(this) == DialogResult.OK) Run(delegate { Program.Open(Program.MakePage(d.FileName)); Close(); });
        };

        Button setup = MakeButton("Make .md files open here", 188, false);
        setup.Click += delegate { Run(SetUp); };

        LinkLabel undo = new LinkLabel { Text = "Undo the set-up", AutoSize = true, Location = new Point(26, 324), LinkColor = Color.DimGray };
        undo.LinkClicked += delegate { Run(delegate { Program.Unregister(); status.Text = "Done. Markdown files open the way they did before."; }); };

        status.Location = new Point(26, 236);
        status.Size = new Size(392, 84);
        status.ForeColor = Color.FromArgb(40, 40, 40);
        if (Program.IsRegisteredHere()) status.Text = "Set up on this computer. Double-click a .md file to open it here.";

        Controls.AddRange(new Control[] { title, sub, open, file, setup, status, undo });
        AcceptButton = open;
    }

    Button MakeButton(string text, int top, bool primary)
    {
        Button b = new Button { Text = text, Location = new Point(24, top), Size = new Size(392, 40), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
        b.FlatAppearance.BorderColor = Color.FromArgb(37, 99, 235);
        if (primary) { b.BackColor = Color.FromArgb(37, 99, 235); b.ForeColor = Color.White; }
        else { b.ForeColor = Color.FromArgb(37, 99, 235); }
        return b;
    }

    void SetUp()
    {
        List<string> elsewhere = Program.Register();
        if (elsewhere.Count == 0)
        {
            status.Text = "Done. Double-click any .md file to open it here.\nIf you move SuperMarkdown.exe, click this button again.";
            return;
        }
        status.Text = string.Join(", ", elsewhere.ToArray()) + " files open with another app right now.\n" +
            "In the window that opens: pick Super Markdown, tick \"Always use this app\", click OK.";
        Program.AskWindows();
    }

    void Run(MethodInvoker action)
    {
        try { action(); }
        catch (Exception ex) { status.Text = "That did not work: " + ex.Message; }
    }
}
