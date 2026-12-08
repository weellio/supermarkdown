"""Test the Windows app (dist/SuperMarkdown-Window.zip) end to end.

    python scripts/test_window.py

Unzips the real zip, opens test files in SuperMarkdownWindow.exe and drives the page over
WebView2's remote debugging port. Uses its own data folder (SUPERMARKDOWN_DATA), so nothing
shows up in the real app. Close prompts are answered by SUPERMARKDOWN_TEST_CLOSE: no dialogs.
"""
import base64
import ctypes
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import urllib.request
import zipfile
from pathlib import Path
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parent.parent
failures = []


def check(label, ok, detail=""):
    print(("  ok   " if ok else "  FAIL ") + label + (f"  ({detail})" if detail and not ok else ""))
    if not ok:
        failures.append(label)


def wait(fn, timeout=10.0, step=0.15):
    end = time.time() + timeout
    while time.time() < end:
        try:
            v = fn()
            if v:
                return v
        except Exception:
            pass
        time.sleep(step)
    return None


work = Path(tempfile.mkdtemp(prefix="smd window test "))
with zipfile.ZipFile(ROOT / "dist" / "SuperMarkdown-Window.zip") as z:
    z.extractall(work)
EXE = work / "SuperMarkdown-Window" / "SuperMarkdownWindow.exe"
data = work / "appdata"
docs = work / "docs folder #1"
(docs / "img").mkdir(parents=True)
(docs / "img" / "p.png").write_bytes(base64.b64decode(
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg=="))
crlf = docs / "notes.md"
crlf.write_bytes("# Notes\r\n\r\n![pic](img/p.png)\r\n\r\nCafé ✓\r\n".encode("utf-8"))
old = docs / "old.md"
old.write_bytes("# Café old\r\n".encode("cp1252"))
bom = docs / "bom.md"
bom.write_bytes(b"\xef\xbb\xbf# BOM\n")


def free_port():
    s = socket.socket()
    s.bind(("127.0.0.1", 0))
    port = s.getsockname()[1]
    s.close()
    return port


def browser_running():
    """WebView2 browser processes still using the test's data folder."""
    r = subprocess.run(["powershell.exe", "-NoProfile", "-Command",
                        "(Get-CimInstance Win32_Process -Filter \"Name='msedgewebview2.exe'\" | Where-Object { $_.CommandLine -like '*smd window test*' }).Count"],
                       capture_output=True, text=True)
    return r.stdout.strip() not in ("", "0")


def launch(file, close_answer="no"):
    # a new window joins a browser that is still shutting down, and then ignores its debug port
    wait(lambda: not browser_running(), 20, 0.5)
    port = free_port()
    env = dict(os.environ, SUPERMARKDOWN_DATA=str(data), SUPERMARKDOWN_TEST_CLOSE=close_answer,
               WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=f"--remote-debugging-port={port}")
    proc = subprocess.Popen([str(EXE), str(file)], env=env)
    url = f"http://127.0.0.1:{port}"
    ok = wait(lambda: urllib.request.urlopen(url + "/json/version", timeout=1).status == 200, 30)
    return proc, url, bool(ok)


def close_window(proc):
    u = ctypes.windll.user32
    found = []
    cb_t = ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)

    def cb(h, _):
        pid = ctypes.c_ulong()
        u.GetWindowThreadProcessId(h, ctypes.byref(pid))
        if pid.value == proc.pid and u.IsWindowVisible(h):
            found.append(h)
        return True
    u.EnumWindows(cb_t(cb), 0)
    for h in found:
        # the X button: WM_SYSCOMMAND SC_CLOSE. A bare WM_CLOSE from another program counts as
        # Task Manager closing the app, which skips the save prompt on purpose.
        u.PostMessageW(h, 0x0112, 0xF060, 0)
    return bool(found)


def app_page(pw, url):
    """Connect to the window's page. Connecting while the window is still blank can leave a
    stale view of it, so reconnect until the app page shows up."""
    for _ in range(4):
        b = pw.chromium.connect_over_cdp(url)
        page = wait(lambda: next((p for c in b.contexts for p in c.pages if "supermarkdown.example" in p.url), None), 6)
        if page:
            return b, page
        b.close()
    return None, None


def host(page, msg):
    """Send one message straight to the window and return its reply."""
    return page.evaluate("""msg => new Promise(res => {
        const id = 900000 + Math.floor(Math.random() * 99999);
        const on = e => { if (e.data && e.data.id === id) { window.chrome.webview.removeEventListener('message', on); res(e.data); } };
        window.chrome.webview.addEventListener('message', on);
        window.chrome.webview.postMessage(Object.assign({ id }, msg));
    })""", msg)


print("exe")
blob = EXE.read_bytes()
for bad in ["rundll32", "OpenAs_RunDLL", "Software\Classes", "shell\open\command", "RegistryKey", "GZipStream"]:
    check(f"exe does not contain {bad}", bad.encode("ascii") not in blob and bad.encode("utf-16-le") not in blob)
check("only the expected files in the zip", sorted(f.name for f in EXE.parent.iterdir()) == sorted([
    "How to set up.txt", "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll",
    "SuperMarkdownWindow.exe", "SuperMarkdownWindow.exe.config", "WebView2Loader.dll"]))

procs = []
try:
    with sync_playwright() as pw:
        print("open a file")
        proc, url, ok = launch(crlf)
        procs.append(proc)
        check("window starts with WebView2", ok)
        b, page = app_page(pw, url)
        check("page loads from inside the exe", page is not None)
        wait(lambda: page.text_content("#doc h1") == "Notes", 15)
        check("file shows formatted", page.text_content("#doc h1") == "Notes" and "Café ✓" in page.text_content("#doc"))
        check("picture next to the file shows", wait(lambda: page.evaluate("() => (document.querySelector('#doc img') || {}).naturalWidth === 1")))
        check("window title is the file name", wait(lambda: page.title().startswith("notes.md") or page.title().startswith("Notes")), page.title())
        check("live-update marker shows", wait(lambda: page.is_visible("#live-chip")))
        check("no 'Get the Windows app' menu item", not page.evaluate("() => document.documentElement.classList.contains('is-windows')"))

        print("save in place")
        page.keyboard.press("e")
        wait(lambda: page.is_visible("#ed-text"))
        page.evaluate("() => { const t = document.querySelector('#ed-text'); t.focus(); t.setSelectionRange(t.value.length, t.value.length); }")
        page.keyboard.type("Added line\n")
        check("Not saved marker", wait(lambda: page.is_visible("#dirty-chip")))
        page.keyboard.press("Control+s")
        check("Ctrl+S saves straight to the file", wait(lambda: b"Added line" in crlf.read_bytes()))
        raw = crlf.read_bytes()
        check("Windows line endings kept", raw.count(b"\r\n") >= 5 and raw.count(b"\n") == raw.count(b"\r\n"), raw[:80])
        check("UTF-8 kept, no BOM added", not raw.startswith(b"\xef\xbb\xbf") and "Café ✓".encode("utf-8") in raw)
        check("Not saved marker clears", wait(lambda: not page.is_visible("#dirty-chip")))
        page.keyboard.press("Escape")

        print("changes on disk")
        crlf.write_bytes("# Changed outside\r\n\r\nby another program\r\n".encode("utf-8"))
        check("page updates when the file changes", wait(lambda: page.text_content("#doc h1") == "Changed outside"))
        page.keyboard.press("e")
        wait(lambda: page.is_visible("#ed-text"))
        page.evaluate("() => { const t = document.querySelector('#ed-text'); t.focus(); t.setSelectionRange(t.value.length, t.value.length); }")
        page.keyboard.type("my edit")
        wait(lambda: page.is_visible("#dirty-chip"))
        crlf.write_bytes("# Changed again\r\n".encode("utf-8"))
        check("unsaved edits are kept when the file changes", wait(lambda: "changed on disk" in (page.text_content("#toasts") or page.content())) and
              "my edit" in page.evaluate("() => document.querySelector('#ed-text').value"))

        print("encodings")
        r = host(page, {"type": "watch", "path": str(old)})
        check("Windows-1252 file is read", r.get("name") == "old.md" and base64.b64decode(r["data"]) == "# Café old\r\n".encode("cp1252"))
        host(page, {"type": "save", "path": str(old), "text": "# Café saved\n"})
        check("Windows-1252 file stays Windows-1252", old.read_bytes() == "# Café saved\r\n".encode("cp1252"), old.read_bytes())
        host(page, {"type": "save", "path": str(old), "text": "# Emoji 😀\n"})
        check("a character 1252 can't hold switches it to UTF-8", old.read_bytes() == "# Emoji 😀\r\n".encode("utf-8"), old.read_bytes())
        host(page, {"type": "watch", "path": str(bom)})
        host(page, {"type": "save", "path": str(bom), "text": "# BOM saved\n"})
        check("UTF-8 BOM kept", bom.read_bytes() == b"\xef\xbb\xbf# BOM saved\n", bom.read_bytes())

        print("pictures only")
        ini = r"https://files.supermarkdown.example/C/Windows/win.ini"
        status = page.evaluate("u => fetch(u).then(r => r.status, () => 'blocked')", ini)
        check("other files can't be read through the picture address", status in (404, "blocked"), status)

        print("close with unsaved edits")
        close_window(proc)
        check("answer No: the window closes", wait(lambda: proc.poll() is not None, 15))
        check("answer No: the file is not changed", crlf.read_bytes() == "# Changed again\r\n".encode("utf-8"))
        b.close()

        proc, url, ok = launch(crlf, close_answer="yes")
        procs.append(proc)
        check("second window starts", ok)
        b, page = app_page(pw, url)
        check("unsaved edits from last time are kept and flagged",
              wait(lambda: "my edit" in page.text_content("#doc") and "unsaved edits from last time" in page.text_content("#toasts")),
              (page.text_content("#doc")[:120], page.text_content("#toasts")))
        page.keyboard.press("e")
        wait(lambda: page.is_visible("#ed-text"))
        page.evaluate("() => { const t = document.querySelector('#ed-text'); t.focus(); t.setSelectionRange(t.value.length, t.value.length); }")
        page.keyboard.type("saved on close")
        wait(lambda: page.is_visible("#dirty-chip"))
        close_window(proc)
        check("answer Yes: saves, then closes", wait(lambda: proc.poll() is not None, 15) and b"saved on close" in crlf.read_bytes())
        b.close()

        proc, url, ok = launch(crlf, close_answer="cancel")
        procs.append(proc)
        b, page = app_page(pw, url)
        wait(lambda: page.text_content("#doc h1"), 15)
        page.keyboard.press("e")
        wait(lambda: page.is_visible("#ed-text"))
        page.keyboard.type("x")
        wait(lambda: page.is_visible("#dirty-chip"))
        close_window(proc)
        time.sleep(2)
        check("answer Cancel: the window stays open", proc.poll() is None)
        b.close()
finally:
    for p in procs:
        if p.poll() is None:
            p.kill()   # only the test's own windows
    time.sleep(1)
    shutil.rmtree(work, ignore_errors=True)

print("\nALL PASSED" if not failures else f"\n{len(failures)} FAILED: {failures}")
sys.exit(1 if failures else 0)
