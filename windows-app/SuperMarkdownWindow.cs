// Super Markdown as a Windows app: its own window, saves straight back to the file,
// and updates when the file changes on disk.
//
//   SuperMarkdownWindow.exe "notes.md"   open the file
//   SuperMarkdownWindow.exe              open the app
//
// The page (SuperMarkdown.html) is inside the exe. Edge WebView2 shows it from a private
// address, https://app.supermarkdown.example/, so nothing is written to disk to show it.
// Pictures next to a file come from https://files.supermarkdown.example/C/path/to/folder/...
// The page talks to this window through WebView2 messages (see src/host.js).
//
// Kept plain for antivirus, like SuperMarkdown.exe: no registry code, no compressed payload,
// no other programs started except links the user clicks (opened in the default browser).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SuperMarkdownWindow
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string file = args.Length > 0 ? args[0] : null;
            if (file != null && !File.Exists(file))
            {
                MessageBox.Show("Super Markdown could not open this file.\n\n" + file + "\n\nThe file was not found. It may have been moved or deleted.",
                    "Super Markdown", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
            Application.Run(new AppWindow(file == null ? null : Path.GetFullPath(file)));
            return 0;
        }
    }

    // How a file was stored, so saving keeps it the same (encoding, BOM, line endings).
    class FileFormat
    {
        public Encoding Encoding = new UTF8Encoding(false);
        public bool Bom;
        public bool Crlf;
    }

    class AppWindow : Form
    {
        const string AppHost = "app.supermarkdown.example";
        const string FilesHost = "files.supermarkdown.example";
        const string AppOrigin = "https://" + AppHost;
        const string FilesOrigin = "https://" + FilesHost;
        const string Marker = "<script type=\"text/markdown\" id=\"sample-md\">";
        const long MaxBytes = 60L * 1024 * 1024;

        // tests point this somewhere else so their documents never appear in the real app
        static readonly string DataDir = Environment.GetEnvironmentVariable("SUPERMARKDOWN_DATA")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SuperMarkdown");
        static readonly string[] PictureTypes = { ".png", ".jpg", ".jpeg", ".gif", ".svg", ".webp", ".bmp", ".ico", ".avif" };
        static readonly string[] TextTypes = { ".md", ".markdown", ".mdown", ".mkd", ".mkdn", ".mdwn", ".mdx", ".txt" };
        const string OpenFilter = "Markdown and text|*.md;*.markdown;*.mdown;*.mkd;*.mkdn;*.mdwn;*.mdx;*.txt|All files|*.*";

        readonly WebView2 web = new WebView2 { Dock = DockStyle.Fill };
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        readonly string launchFile;
        readonly Dictionary<string, FileFormat> formats = new Dictionary<string, FileFormat>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, byte[]> known = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);      // last bytes the page has seen
        readonly Dictionary<string, FileSystemWatcher> watchers = new Dictionary<string, FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Timer> pending = new Dictionary<string, Timer>(StringComparer.OrdinalIgnoreCase);
        string page;
        bool closeConfirmed;
        TaskCompletionSource<int> savedAll;

        public AppWindow(string file)
        {
            launchFile = file;
            Text = file == null ? "Super Markdown" : Path.GetFileName(file) + " - Super Markdown";
            Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            BackColor = Color.White;
            LoadBounds();
            Controls.Add(web);
            Load += async (s, e) => await StartAsync();
        }

        // ---------- start ----------

        async Task StartAsync()
        {
            try
            {
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(DataDir, "WebView2"));
                await web.EnsureCoreWebView2Async(env);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                NoWebView2();
                return;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Super Markdown could not start its window.\n\n" + ex.Message, "Super Markdown", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                closeConfirmed = true;
                Close();
                return;
            }

            CoreWebView2 core = web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = Environment.GetEnvironmentVariable("SUPERMARKDOWN_DEVTOOLS") == "1";
            core.AddWebResourceRequestedFilter(AppOrigin + "/*", CoreWebView2WebResourceContext.All);
            core.AddWebResourceRequestedFilter(FilesOrigin + "/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnRequest;
            core.WebMessageReceived += (s, e) => { string m = e.WebMessageAsJson; BeginInvoke(new Action(() => OnMessage(m))); };
            core.DocumentTitleChanged += (s, e) => Text = core.DocumentTitle;
            core.NewWindowRequested += (s, e) => { e.Handled = true; FollowLink(e.Uri); };
            core.NavigationStarting += (s, e) =>
            {
                if (e.Uri.StartsWith(AppOrigin + "/", StringComparison.OrdinalIgnoreCase) || e.Uri.StartsWith("blob:") || e.Uri.StartsWith("data:")) return;
                e.Cancel = true;
                FollowLink(e.Uri);
            };
            if (launchFile != null) Watch(launchFile);
            core.Navigate(AppOrigin + "/");
        }

        void NoWebView2()
        {
            const string url = "https://developer.microsoft.com/microsoft-edge/webview2/";
            DialogResult r = MessageBox.Show(this,
                "This window needs Microsoft Edge WebView2, which is not on this PC.\n\n" +
                "Yes: open " + (launchFile == null ? "Super Markdown" : Path.GetFileName(launchFile)) + " in your web browser instead.\n" +
                "No: open the WebView2 download page.\n\n" +
                "SuperMarkdown.exe (the single-file version) works without WebView2.",
                "Super Markdown", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information);
            try
            {
                if (r == DialogResult.Yes) Shell(BrowserPage());
                if (r == DialogResult.No) Shell(url);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Super Markdown"); }
            closeConfirmed = true;
            Close();
        }

        static void Shell(string target)
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }

        // links in a document: web links open in the default browser; Markdown files open here
        void FollowLink(string uri)
        {
            Uri u;
            if (!Uri.TryCreate(uri, UriKind.Absolute, out u)) return;
            if (u.Host.Equals(FilesHost, StringComparison.OrdinalIgnoreCase))
            {
                string path = LocalPath(u);
                if (path != null && File.Exists(path) && TextTypes.Contains(Path.GetExtension(path).ToLowerInvariant()))
                    Post(new Dictionary<string, object> { { "type", "show" }, { "files", new[] { FileInfoFor(path) } } });
                return;
            }
            if (u.Scheme == "http" || u.Scheme == "https" || u.Scheme == "mailto") Shell(u.AbsoluteUri);
        }

        // ---------- the page and the pictures next to a file ----------

        string Page()
        {
            if (page == null)
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("SuperMarkdown.html"))
                using (StreamReader r = new StreamReader(s, new UTF8Encoding(false)))
                    page = r.ReadToEnd();
            return page;
        }

        // the page with the launched file inside it, read by the page's boot code
        string PageWithFile(string file, string baseUrl)
        {
            string html = Page();
            if (file == null) return html;
            byte[] bytes = Read(file);
            string tag = "<script type=\"text/plain\" id=\"boot-doc\" data-enc=\"base64\" data-name=\"" + Attr(Path.GetFileName(file)) +
                "\" data-path=\"" + Attr(file) + "\" data-base=\"" + Attr(baseUrl) + "\">" + Convert.ToBase64String(bytes) + "</script>\n";
            return html.Replace(Marker, tag + Marker);
        }

        void OnRequest(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            CoreWebView2Environment env = web.CoreWebView2.Environment;
            try
            {
                Uri u = new Uri(e.Request.Uri);
                if (u.Host.Equals(AppHost, StringComparison.OrdinalIgnoreCase) && u.AbsolutePath == "/")
                {
                    string html = launchFile != null && File.Exists(launchFile)
                        ? PageWithFile(launchFile, FilesUrl(Path.GetDirectoryName(launchFile)))
                        : Page();
                    e.Response = env.CreateWebResourceResponse(new MemoryStream(new UTF8Encoding(false).GetBytes(html)), 200, "OK",
                        "Content-Type: text/html; charset=utf-8\nCache-Control: no-store");
                    return;
                }
                if (u.Host.Equals(FilesHost, StringComparison.OrdinalIgnoreCase))
                {
                    // pictures only: a document can show the pictures beside it, nothing else
                    string path = LocalPath(u);
                    string ext = path == null ? "" : Path.GetExtension(path).ToLowerInvariant();
                    if (path != null && PictureTypes.Contains(ext) && File.Exists(path))
                    {
                        e.Response = env.CreateWebResourceResponse(new MemoryStream(Read(path)), 200, "OK",
                            "Content-Type: " + PictureType(ext) + "\nCache-Control: no-store");
                        return;
                    }
                }
            }
            catch { /* fall through to 404 */ }
            e.Response = env.CreateWebResourceResponse(new MemoryStream(new byte[0]), 404, "Not Found", "Content-Type: text/plain");
        }

        static string PictureType(string ext)
        {
            switch (ext)
            {
                case ".svg": return "image/svg+xml";
                case ".jpg": case ".jpeg": return "image/jpeg";
                case ".ico": return "image/x-icon";
                default: return "image/" + ext.Substring(1);
            }
        }

        // C:\docs\my notes  ->  https://files.supermarkdown.example/C/docs/my%20notes/
        // \\server\share    ->  https://files.supermarkdown.example/UNC/server/share/
        static string FilesUrl(string dir)
        {
            string d = dir.TrimEnd('\\');
            IEnumerable<string> parts = d.StartsWith(@"\\")
                ? new[] { "UNC" }.Concat(d.Substring(2).Split('\\'))
                : new[] { d.Substring(0, 1) }.Concat(d.Substring(2).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries));
            return FilesOrigin + "/" + string.Join("/", parts.Select(Uri.EscapeDataString)) + "/";
        }

        static string LocalPath(Uri u)
        {
            string[] parts = u.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
            if (parts.Length < 2) return null;
            if (parts.Any(p => p.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || p.Contains("\\") || p == "..")) return null;
            if (parts[0] == "UNC") return @"\\" + string.Join("\\", parts.Skip(1));
            if (parts[0].Length != 1 || !char.IsLetter(parts[0][0])) return null;
            return parts[0] + ":\\" + string.Join("\\", parts.Skip(1));
        }

        static string Attr(string s)
        {
            return s.Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        // ---------- messages from the page ----------

        void Post(object message)
        {
            if (web.CoreWebView2 != null) web.CoreWebView2.PostWebMessageAsJson(json.Serialize(message));
        }

        void OnMessage(string raw)
        {
            Dictionary<string, object> m;
            try { m = json.Deserialize<Dictionary<string, object>>(raw); } catch { return; }
            object id;
            m.TryGetValue("id", out id);
            string type = m.ContainsKey("type") ? m["type"] as string : null;
            Dictionary<string, object> reply = new Dictionary<string, object>();
            try
            {
                switch (type)
                {
                    case "open":
                        using (OpenFileDialog d = new OpenFileDialog { Filter = OpenFilter, Multiselect = true })
                            reply["files"] = d.ShowDialog(this) == DialogResult.OK ? d.FileNames.Select(FileInfoFor).ToArray() : new object[0];
                        break;
                    case "read":
                    case "watch":
                        reply = FileInfoFor(Str(m, "path"));
                        break;
                    case "save":
                        reply = Save(Str(m, "path"), Str(m, "text"));
                        break;
                    case "saveAs":
                        using (SaveFileDialog d = new SaveFileDialog { Filter = "Markdown|*.md|Text|*.txt|All files|*.*", FileName = Str(m, "name"), OverwritePrompt = true })
                        {
                            if (d.ShowDialog(this) != DialogResult.OK) { reply["cancelled"] = true; break; }
                            reply = Save(d.FileName, Str(m, "text"));
                        }
                        break;
                    case "savedAll":
                        if (savedAll != null) savedAll.TrySetResult(Convert.ToInt32(m["left"]));
                        return;
                    default:
                        return;
                }
            }
            catch (Exception ex)
            {
                reply = new Dictionary<string, object> { { "error", ex.Message } };
            }
            if (id != null) { reply["id"] = id; Post(reply); }
        }

        static string Str(Dictionary<string, object> m, string key)
        {
            object v;
            if (!m.TryGetValue(key, out v) || !(v is string)) throw new ArgumentException("missing " + key);
            return (string)v;
        }

        // ---------- files ----------

        static byte[] Read(string path)
        {
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (f.Length > MaxBytes) throw new IOException("The file is over 60 MB.");
                byte[] bytes = new byte[f.Length];
                int got = 0;
                while (got < bytes.Length)
                {
                    int n = f.Read(bytes, got, bytes.Length - got);
                    if (n == 0) break;
                    got += n;
                }
                return got == bytes.Length ? bytes : bytes.Take(got).ToArray();
            }
        }

        static long Mtime(string path)
        {
            return (long)(File.GetLastWriteTimeUtc(path) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        Dictionary<string, object> FileInfoFor(string path)
        {
            path = Path.GetFullPath(path);
            byte[] bytes = Read(path);
            formats[path] = Detect(bytes);
            known[path] = bytes;
            Watch(path);
            return Describe(path, bytes);
        }

        static Dictionary<string, object> Describe(string path, byte[] bytes)
        {
            Dictionary<string, object> d = new Dictionary<string, object>
            {
                { "name", Path.GetFileName(path) },
                { "path", path },
                { "base", FilesUrl(Path.GetDirectoryName(path)) },
                { "mtime", Mtime(path) },
            };
            if (bytes != null) d["data"] = Convert.ToBase64String(bytes);
            return d;
        }

        static FileFormat Detect(byte[] b)
        {
            FileFormat f = new FileFormat();
            string text;
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) { f.Encoding = new UTF8Encoding(true); f.Bom = true; text = f.Encoding.GetString(b, 3, b.Length - 3); }
            else if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) { f.Encoding = new UnicodeEncoding(false, true); f.Bom = true; text = f.Encoding.GetString(b, 2, b.Length - 2); }
            else if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) { f.Encoding = new UnicodeEncoding(true, true); f.Bom = true; text = f.Encoding.GetString(b, 2, b.Length - 2); }
            else
            {
                try { text = new UTF8Encoding(false, true).GetString(b); }
                catch (DecoderFallbackException) { f.Encoding = Encoding.GetEncoding(1252); text = f.Encoding.GetString(b); }
            }
            int crlf = 0, lf = 0;
            for (int i = 0; i < text.Length; i++)
                if (text[i] == '\n') { if (i > 0 && text[i - 1] == '\r') crlf++; else lf++; }
            f.Crlf = crlf > lf;
            return f;
        }

        // write the text back the way the file was stored
        Dictionary<string, object> Save(string path, string text)
        {
            path = Path.GetFullPath(path);
            FileFormat f;
            if (!formats.TryGetValue(path, out f))
                f = File.Exists(path) ? Detect(Read(path)) : new FileFormat();
            text = text.Replace("\r\n", "\n");
            if (f.Crlf) text = text.Replace("\n", "\r\n");
            byte[] body;
            if (f.Encoding.CodePage == 1252)
            {
                Encoding strict = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
                try { body = strict.GetBytes(text); }
                catch (EncoderFallbackException) { f.Encoding = new UTF8Encoding(false); body = f.Encoding.GetBytes(text); }   // a character Windows-1252 can't hold
            }
            else body = f.Encoding.GetBytes(text);
            byte[] bom = f.Bom ? f.Encoding.GetPreamble() : new byte[0];
            byte[] bytes = bom.Concat(body).ToArray();
            using (FileStream s = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
                s.Write(bytes, 0, bytes.Length);
            formats[path] = f;
            known[path] = bytes;   // so the change event from this save is ignored
            Watch(path);
            return Describe(path, null);
        }

        // ---------- watching files for changes made by other programs ----------

        void Watch(string path)
        {
            if (watchers.ContainsKey(path)) return;
            try
            {
                FileSystemWatcher w = new FileSystemWatcher(Path.GetDirectoryName(path), Path.GetFileName(path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    SynchronizingObject = this,
                };
                FileSystemEventHandler changed = (s, e) => Soon(path);
                w.Changed += changed;
                w.Created += changed;
                w.Renamed += (s, e) => { if (string.Equals(e.FullPath, path, StringComparison.OrdinalIgnoreCase)) Soon(path); };
                w.EnableRaisingEvents = true;
                watchers[path] = w;
            }
            catch { /* some network folders can't be watched */ }
        }

        // editors save in several steps: wait until the file settles, then send it once
        void Soon(string path)
        {
            Timer t;
            if (!pending.TryGetValue(path, out t))
            {
                t = new Timer { Interval = 300 };
                int tries = 0;
                t.Tick += (s, e) =>
                {
                    byte[] bytes;
                    try { bytes = Read(path); }
                    catch { if (++tries < 10) return; t.Stop(); return; }   // still being written, or gone
                    t.Stop();
                    tries = 0;
                    byte[] last;
                    if (known.TryGetValue(path, out last) && last.SequenceEqual(bytes)) return;
                    known[path] = bytes;
                    formats[path] = Detect(bytes);
                    Dictionary<string, object> d = Describe(path, bytes);
                    d["type"] = "changed";
                    Post(d);
                };
                pending[path] = t;
            }
            t.Stop();
            t.Start();
        }

        // ---------- closing ----------

        protected override async void OnFormClosing(FormClosingEventArgs e)
        {
            if (closeConfirmed || web.CoreWebView2 == null || e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing)
            {
                SaveBounds();
                base.OnFormClosing(e);
                return;
            }
            e.Cancel = true;
            List<string> names = new List<string>();
            try
            {
                object r = json.DeserializeObject(await web.CoreWebView2.ExecuteScriptAsync("window.smdHostDirty ? window.smdHostDirty() : []"));
                if (r is IEnumerable) foreach (object n in (IEnumerable)r) names.Add(Convert.ToString(n));
            }
            catch { /* page not ready: nothing to save */ }

            if (names.Count > 0)
            {
                DialogResult answer = AskToSave(names);
                if (answer == DialogResult.Cancel) return;
                if (answer == DialogResult.Yes)
                {
                    savedAll = new TaskCompletionSource<int>();
                    await web.CoreWebView2.ExecuteScriptAsync("window.smdHostSaveAll()");
                    int left = await savedAll.Task;
                    if (left > 0) return;   // a save failed or was cancelled: stay open
                }
            }
            closeConfirmed = true;
            Close();
        }

        DialogResult AskToSave(List<string> names)
        {
            // tests answer through this variable so no dialog appears on screen
            string test = Environment.GetEnvironmentVariable("SUPERMARKDOWN_TEST_CLOSE");
            if (test == "yes") return DialogResult.Yes;
            if (test == "no") return DialogResult.No;
            if (test == "cancel") return DialogResult.Cancel;
            return MessageBox.Show(this, "Save changes to " + string.Join(", ", names) + "?", "Super Markdown",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        }

        // ---------- window size and place ----------

        static string BoundsFile { get { return Path.Combine(DataDir, "window.txt"); } }

        void LoadBounds()
        {
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(1280, work.Width * 4 / 5), Math.Min(900, work.Height * 9 / 10));
            StartPosition = FormStartPosition.CenterScreen;
            try
            {
                string[] p = File.ReadAllText(BoundsFile).Split(',');
                Rectangle r = new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
                if (r.Width >= 400 && r.Height >= 300 && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(r)))
                {
                    StartPosition = FormStartPosition.Manual;
                    Bounds = r;
                    if (p.Length > 4 && p[4] == "max") WindowState = FormWindowState.Maximized;
                }
            }
            catch { /* first run */ }
        }

        void SaveBounds()
        {
            try
            {
                Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(BoundsFile, r.X + "," + r.Y + "," + r.Width + "," + r.Height + (WindowState == FormWindowState.Maximized ? ",max" : ""));
            }
            catch { /* not important */ }
        }

        // ---------- no WebView2: the same page in the default browser ----------

        string BrowserPage()
        {
            string html = launchFile == null ? Page() : PageWithFile(launchFile, "file:///" + Path.GetDirectoryName(launchFile).Replace('\\', '/').TrimEnd('/')
                .Replace("%", "%25").Replace("#", "%23").Replace("?", "%3F").Replace(" ", "%20") + "/");
            string path = Path.Combine(DataDir, "view", launchFile == null ? "SuperMarkdown.html" : Path.GetFileNameWithoutExtension(launchFile) + ".html");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, html, new UTF8Encoding(false));
            return path;
        }
    }
}
