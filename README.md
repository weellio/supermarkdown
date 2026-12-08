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
2. Right-click the exe → **Properties**. Tick **Unblock** at the bottom, then click **OK**.
3. Right-click any `.md` file → **Open with** → **Choose another app**.
4. Tick **Always use this app to open .md files**.
5. Click **More apps** → **Look for another app on this PC**, and pick `SuperMarkdown.exe`.

No install and no admin rights. The exe changes no settings itself: Windows' own **Open with** window does the set-up.

- Double-click the exe for a small window. **Make .md files open here** copies the exe's path and shows a sample file to right-click, so in step 5 you just press `Ctrl+V` and `Enter`.
- Step 2 tells Windows you trust the download. Skip it, and Windows may warn "Windows protected your PC" each time: click **More info** → **Run anyway**. The exe is not code-signed.
- No **Unblock** box? The file is already unblocked, or your PC's policy hides it. Use **Run anyway** instead.
- If you move the exe, do the steps again.
- To stop, pick another app the same way.
- If IT blocks unknown programs, the exe cannot run. `SuperMarkdown.html` still works: drag files onto it.

Version 1.3 of the exe was flagged by Microsoft Defender as `Trojan:Win32/Wacatac.B!ml`, a machine-learning false positive. Version 1.4 drops what made it look like malware: it has no registry code, no compressed payload and no `rundll32`. `scripts/test_exe.py` checks that these stay out.

### App with its own window

[SuperMarkdown-Window.zip](https://github.com/weellio/supermarkdown/releases/latest/download/SuperMarkdown-Window.zip) is a small folder: `SuperMarkdownWindow.exe` and 3 helper files from Microsoft.

| | Portable app (`SuperMarkdown.exe`) | App with its own window |
|---|---|---|
| Files | 1 | A folder of 4. Keep them together. |
| Shows files in | Your web browser | Its own window |
| `Ctrl+S` | Asks where to save | Saves straight back to the file |
| File changed by another program | Double-click it again | Updates by itself |
| Needs | Nothing | Microsoft Edge WebView2. Windows 11 has it, and so do most Windows 10 PCs. |

1. Download the zip. Right-click it → **Properties**. Tick **Unblock**, then click **OK**.
2. Unzip it to a folder you keep, such as Documents.
3. Right-click any `.md` file → **Open with** → **Choose another app**.
4. Tick **Always use this app to open .md files**.
5. Click **More apps** → **Look for another app on this PC**, and pick `SuperMarkdownWindow.exe`.

- If you close it with unsaved edits, it asks whether to save them.
- It keeps its window size and place.
- If a PC has no WebView2, it offers to open the file in your web browser instead.

### Installer (PowerShell)

1. Download [SuperMarkdown-Windows.zip](https://github.com/weellio/supermarkdown/releases/latest/download/SuperMarkdown-Windows.zip).
2. Right-click the zip → **Properties**. Tick **Unblock**, then click **OK**. Do this before you unzip, so the files inside are unblocked too.
3. Unzip it, then double-click **Install Super Markdown.cmd**.

It adds a Start menu entry and a Settings → Apps entry. Remove it there, or with **Uninstall Super Markdown.cmd**.

It also adds **Open with Super Markdown** to the right-click menu of Markdown and `.txt` files (Windows 11: under *Show more options*).

### All of them

- Pictures next to the file show up.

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
- Live reload (the green **Live** chip) works in Edge/Chrome when a file is dragged in or opened with `Ctrl+O`, and always in the app with its own window.

## Rebuild

Edit the files in `src/`, then:

```bash
cd vendor-src && npm install     # first time only
python scripts/build.py
python scripts/test_browser.py     # browser check of both builds
python scripts/test_exe.py         # the portable exe
python scripts/test_window.py      # the app with its own window (needs the .NET SDK to build)
powershell -ExecutionPolicy Bypass -File scripts/defender_download.ps1 dist/SuperMarkdown.exe   # Defender's download check
```

| File | What it is |
|---|---|
| `src/template.html` | Page layout |
| `src/app.css` | Themes and typography |
| `src/app.js` | All behaviour |
| `src/sample.md` | The built-in sample document |
| `src/editor.js` | The editor |
| `src/host.js` | How the page talks to the app with its own window |
| `windows/SuperMarkdown.cs` | The portable exe (built with the C# compiler in Windows) |
| `windows-app/` | The app with its own window (.NET Framework 4.8 + Edge WebView2) |
| `scripts/build.py` | Builds the two HTML files, the exe, the window app and the installer zip |
