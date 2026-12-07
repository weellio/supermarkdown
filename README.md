# Super Markdown

A Markdown reader in **one HTML file**. Nothing to install. Works offline.

- **Try it online:** <https://weellio.github.io/supermarkdown/>
- **Download:** [SuperMarkdown.html](https://github.com/weellio/supermarkdown/raw/main/SuperMarkdown.html) (right-click → Save link as)

## Use it

1. Copy `SuperMarkdown.html` anywhere (USB stick, network share, desktop).
2. Double-click it to open it in Edge, Chrome or Firefox.
3. Drag a `.md` file onto the page.

| Want to… | Do this |
|---|---|
| Open a file | Drag it in, or press `Ctrl+O` |
| See images + follow links between files | Drop the whole **folder** |
| Open a Markdown file from the web | Paste its link anywhere on the page, or press `L` |
| Open a document from a sign-in site (claude.ai) | Paste its link, then follow the copy-and-paste steps |
| Send someone a formatted link | `⋯` menu → Copy link to this document |
| Read text from the clipboard | Press `Ctrl+V` anywhere on the page |
| Change theme, font, spacing | Sliders icon (top right) |
| Print or make a PDF | `⋯` menu → Print / save as PDF |
| Send a formatted copy | `⋯` menu → Save as an HTML page |

## Edit

Press `E`, or click the pencil. The Markdown opens on the left. The formatted page updates live on the right.

| Toolbar | What it does |
|---|---|
| Undo, Redo | Same as `Ctrl+Z` and `Ctrl+Y` |
| Style | Normal text or Heading 1 to 4 |
| **B** *I* ~~S~~ | Bold (`Ctrl+B`), italic (`Ctrl+I`), strikethrough |
| Highlighter | ==Highlight== the selection (`Ctrl+Shift+H`) |
| Code, Link, Picture | Inline code (`Ctrl+E`), link (`Ctrl+K`), picture |
| Lists, Quote | Bullet, numbered and tick lists. `Enter` carries a list on; `Tab` nests it |
| Callout | Note, Tip, Important, Warning, Caution, or a folded box |
| Insert | Table, code block, diagram, math, footnote, show/hide section, divider, document info |

- Select text first to format it. Click the button again to undo the format.
- **Save** (`Ctrl+S`) writes back to the file when the browser allows it. Otherwise it asks where to save, or saves to Downloads.
- Unsaved edits are kept in the browser until you save. The **Not saved** marker shows while they are pending.
- **New document** is in the `⋯` menu.

## Windows: double-click .md files

### Portable app (best for locked-down PCs)

1. Download [SuperMarkdown.exe](https://github.com/weellio/supermarkdown/releases/latest/download/SuperMarkdown.exe). Put it in a folder you keep, such as Documents.
2. Double-click it, then click **Make .md files open here**.
3. If Windows asks "How do you want to open this file?", pick **Super Markdown**, tick **Always use this app**, click **OK**.

No install and no admin rights. It writes only to your own user settings.

- Without step 2: right-click a `.md` file, choose **Open with** → **Choose another app** → **Look for another app on this PC**, pick `SuperMarkdown.exe`, tick **Always**.
- If Windows warns "Windows protected your PC", click **More info** → **Run anyway**. The exe is not code-signed.
- If you move the exe, click **Make .md files open here** again.
- **Undo the set-up** in the same window puts every file type back the way it was.
- If IT blocks unknown programs, the exe cannot run. `SuperMarkdown.html` still works: drag files onto it.

### Installer (PowerShell)

1. Download [SuperMarkdown-Windows.zip](https://github.com/weellio/supermarkdown/releases/latest/download/SuperMarkdown-Windows.zip) and unzip it.
2. Double-click **Install Super Markdown.cmd**.

It adds a Start menu entry and a Settings → Apps entry. Remove it there, or with **Uninstall Super Markdown.cmd**.

### Both

- Right-click any Markdown or `.txt` file → **Open with Super Markdown** (Windows 11: under *Show more options*).
- Pictures next to the file show up. To see a changed file, double-click it again.

## Two versions

| File | Size | Has |
|---|---|---|
| `SuperMarkdown.html` | ~4.5 MB | Everything, including Mermaid diagrams and math |
| `SuperMarkdown-lite.html` | ~0.5 MB | Everything except diagrams and math (they show as code) |

## Safe for locked-down machines

- Nothing is ever uploaded. It only goes online for a web link you open, images a document links to, and files linked from a web document.
- Links open directly from sites that allow it (GitHub, Gist, Bitbucket, GitHub Pages). Sites that don't allow it, or need a sign-in, use copy and paste.
- Web links ask the site anonymously: your sign-ins are never sent.
- Scripts inside a Markdown file never run (DOMPurify cleans every page).
- Open documents and settings are kept in the browser's local storage. Turn off **Remember open documents** in the options to stop that.
- Live reload (the green **Live** chip) works in Edge/Chrome when a file is dragged in or opened with `Ctrl+O`.

## Rebuild

Edit the files in `src/`, then:

```bash
cd vendor-src && npm install     # first time only
python scripts/build.py
python scripts/test_browser.py     # browser check of both builds
python scripts/test_exe.py         # the portable exe (add --registry to test double-click set-up)
```

| File | What it is |
|---|---|
| `src/template.html` | Page layout |
| `src/app.css` | Themes and typography |
| `src/app.js` | All behaviour |
| `src/sample.md` | The built-in sample document |
| `src/editor.js` | The editor |
| `windows/SuperMarkdown.cs` | The portable exe (built with the C# compiler in Windows) |
| `scripts/build.py` | Builds the two HTML files, the exe and the installer zip |
