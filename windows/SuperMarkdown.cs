// Super Markdown for Windows: one portable exe that opens Markdown files, formatted.
//
//   SuperMarkdown.exe "notes.md"   open the file, formatted, in the default browser
//   SuperMarkdown.exe              small window: open the app, open a file, set up double-click
//
// The exe carries the whole app (SuperMarkdown.html, as plain text) as a resource. To show a file
// it writes a copy of the page with the file embedded to %LOCALAPPDATA%\SuperMarkdown\view and
// opens that page.
//
// Kept deliberately plain so antivirus has nothing to misread (v1.3 was flagged as
// Trojan:Win32/Wacatac.B!ml):
//   - no registry code: Windows' own "Open with" window sets up double-click
//   - no compressed payload: the page is stored as readable text
//   - no rundll32, no P/Invoke, no other programs started except the page itself
//
// Built with the C# compiler that ships with Windows (.NET Framework 4.x): see scripts/build.py.
// That compiler speaks C# 5, so no string interpolation or ?. here.

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("Super Markdown")]
[assembly: AssemblyProduct("Super Markdown")]
[assembly: AssemblyDescription("Read Markdown files, formatted.")]
[assembly: AssemblyCompany("weellio")]
[assembly: AssemblyCopyright("MIT License. github.com/weellio/supermarkdown")]
[assembly: AssemblyVersion("{{VERSION}}.0.0")]
[assembly: AssemblyFileVersion("{{VERSION}}.0.0")]

static class Program
{
    const string Marker = "<script type=\"text/markdown\" id=\"sample-md\">";
    static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SuperMarkdown");

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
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

    public static string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }

    // ---------- pages ----------

    static string LoadApp()
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("SuperMarkdown.html"))
        using (StreamReader r = new StreamReader(s, new UTF8Encoding(false)))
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

    // ---------- double-click setup: Windows' own "Open with" window does it ----------

    // Writes Welcome.md and shows it selected in File Explorer, ready to right-click.
    public static void ShowWelcomeFile()
    {
        string sample = Path.Combine(DataDir, "Welcome.md");
        Write(sample, "# Super Markdown is set up\n\nMarkdown files now open here, formatted.\n\n" +
            "> [!TIP]\n> To change it back, right-click a Markdown file, choose **Open with**, and pick another app.\n");
        Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + sample + "\"") { UseShellExecute = true });
    }
}

class MainWindow : Form
{
    readonly Label status = new Label();

    public MainWindow()
    {
        Text = "Super Markdown";
        Icon = Icon.ExtractAssociatedIcon(Program.ExePath);
        Font = new Font("Segoe UI", 10f);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(440, 252);   // grows when there is a message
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

        status.Location = new Point(26, 238);
        status.Size = new Size(392, 150);
        status.ForeColor = Color.FromArgb(40, 40, 40);

        Controls.AddRange(new Control[] { title, sub, open, file, setup, status });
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
        Clipboard.SetText(Program.ExePath);
        Say(
            "A folder opens with Welcome.md selected.\n" +
            "1. Right-click it: Open with, then Choose another app.\n" +
            "2. Tick \"Always use this app to open .md files\".\n" +
            "3. More apps, then \"Look for another app on this PC\".\n" +
            "4. Press Ctrl+V, then Enter. (This app's path is copied.)\n" +
            "If you move SuperMarkdown.exe, do this again.");
        Program.ShowWelcomeFile();
    }

    void Run(MethodInvoker action)
    {
        try { action(); }
        catch (Exception ex) { Say("That did not work: " + ex.Message); }
    }

    void Say(string text)
    {
        status.Text = text;
        ClientSize = new Size(440, 400);
    }
}
