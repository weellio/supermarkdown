"""Test dist/SuperMarkdown.exe as a portable file.

    python scripts/test_exe.py              pages + Defender scan
    python scripts/test_exe.py --registry   also set up and undo double-click (HKCU), then put back what was there

Makes its own test files. Exits non-zero on the first failed check.
"""
import base64
import shutil
import subprocess
import sys
import tempfile
import winreg
from pathlib import Path
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parent.parent
failures = []


def check(label, ok, detail=""):
    print(("  ok   " if ok else "  FAIL ") + label + (f"  ({detail})" if detail and not ok else ""))
    if not ok:
        failures.append(label)


work = Path(tempfile.mkdtemp(prefix="smd exe test "))
port = work / "portable copy"            # spaces, like Downloads or a USB stick
docs = work / "docs folder #1"           # '#' must survive into the file URL
(docs / "img").mkdir(parents=True)
port.mkdir()
EXE = port / "SuperMarkdown.exe"
shutil.copy2(ROOT / "dist" / "SuperMarkdown.exe", EXE)
(docs / "img" / "p.png").write_bytes(base64.b64decode(
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg=="))
(docs / "My notes [v2] & more.md").write_text(
    "# Notes from disk\n\n![pic](img/p.png)\n\nCafé ✓ 日本語\n\n| A | B |\n|---|---|\n| [x] | done |\n", encoding="utf-8")
(docs / "old.markdown").write_bytes("# Café\n\nrésumé".encode("cp1252"))


def run(*args):
    r = subprocess.run([str(EXE), *map(str, args)], capture_output=True, text=True, timeout=60)
    return r.returncode, r.stdout.strip(), r.stderr.strip()


print("exe")
v = subprocess.run(["powershell.exe", "-NoProfile", "-Command", f"(Get-Item -LiteralPath '{EXE}').VersionInfo.FileDescription"],
                   capture_output=True, text=True).stdout.strip()
check("Windows shows the name 'Super Markdown'", v == "Super Markdown", v)
mp = Path(r"C:\Program Files\Windows Defender\MpCmdRun.exe")
if mp.exists():
    r = subprocess.run([str(mp), "-Scan", "-ScanType", "3", "-File", str(EXE), "-DisableRemediation"], capture_output=True, text=True, timeout=300)
    check("Defender finds no threats", "found no threats" in r.stdout, r.stdout[-200:])

print("pages")
pages = {}
for name in ["My notes [v2] & more.md", "old.markdown"]:
    code, out, err = run("--page", docs / name)
    check(f"page built for {name}", code == 0 and Path(out).exists(), err)
    pages[name] = out
code, out, err = run("--page", docs / "nope.md")
check("missing file reports in text, no pop-up", code == 1 and "not found" in err, err)

with sync_playwright() as p:
    b = p.chromium.launch()
    page = b.new_page()
    errs = []
    page.on("pageerror", lambda e: errs.append(str(e)))
    page.goto(Path(pages["My notes [v2] & more.md"]).as_uri(), wait_until="domcontentloaded", timeout=15000)
    page.wait_for_timeout(400)
    s = page.evaluate("""() => ({ h1: document.querySelector('#doc h1')?.textContent, text: document.querySelector('#doc').textContent,
        img: (document.querySelector('#doc img') || {}).naturalWidth, box: document.querySelectorAll('#doc td input:checked').length })""")
    check("UTF-8 file renders with its picture", s["h1"] == "Notes from disk" and "日本語" in s["text"] and s["img"] == 1 and s["box"] == 1, s)
    page.goto(Path(pages["old.markdown"]).as_uri(), wait_until="domcontentloaded", timeout=15000)
    page.wait_for_timeout(300)
    check("Windows-1252 file decodes", page.text_content("#doc h1") == "Café" and "résumé" in page.text_content("#doc"))
    check("no page errors", not errs, errs[:2])
    b.close()

if "--registry" in sys.argv:
    print("double-click setup")
    HK = winreg.HKEY_CURRENT_USER
    EXTS = [".md", ".markdown", ".mdown", ".mkd", ".mkdn", ".mdwn", ".mdx", ".txt"]

    def default(path):
        try:
            with winreg.OpenKey(HK, path) as k:
                return winreg.QueryValueEx(k, "")[0]
        except OSError:
            return None

    def names(path):
        try:
            with winreg.OpenKey(HK, path) as k:
                return sorted(winreg.EnumValue(k, i)[0] for i in range(winreg.QueryInfoKey(k)[1]))
        except OSError:
            return None

    def snapshot():
        s = {e: (default(rf"Software\Classes\{e}"), names(rf"Software\Classes\{e}\OpenWithProgids"),
                 default(rf"Software\Classes\SystemFileAssociations\{e}\shell\SuperMarkdown\command")) for e in EXTS}
        s["progid"] = default(r"Software\Classes\SuperMarkdown.md\shell\open\command")
        s["regapps"] = names(r"Software\RegisteredApplications")
        return s

    before = snapshot()
    cmd = f'"{EXE}" "%1"'
    code, _, err = run("--register")
    check("register", code == 0, err)
    check(".md lists Super Markdown under Open with", "SuperMarkdown.md" in (names(r"Software\Classes\.md\OpenWithProgids") or []))
    check("double-click runs this exe", default(r"Software\Classes\SuperMarkdown.md\shell\open\command") == cmd)
    check("right-click verb runs this exe", default(r"Software\Classes\SystemFileAssociations\.md\shell\SuperMarkdown\command") == cmd)
    check("'Look for another app' entry", default(r"Software\Classes\Applications\SuperMarkdown.exe\shell\open\command") == cmd)
    code, _, err = run("--unregister")
    after = snapshot()
    check("undo leaves nothing behind", code == 0 and "SuperMarkdown" not in str(after) and
          default(r"Software\Classes\Applications\SuperMarkdown.exe\shell\open\command") is None, str(after)[:300])
    # put back a PowerShell install that was there before the test
    if before["progid"]:
        z = ROOT / "dist" / "SuperMarkdown-Windows.zip"
        unz = work / "zip"
        subprocess.run(["powershell.exe", "-NoProfile", "-Command", f"Expand-Archive -LiteralPath '{z}' -DestinationPath '{unz}'"], check=True)
        subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
                        str(unz / "SuperMarkdown-Windows" / "files" / "install.ps1"), "-Quiet"], capture_output=True, timeout=120)
    check("file types back exactly as before", snapshot() == before,
          {k: (before[k], snapshot()[k]) for k in before if before[k] != snapshot()[k]})

shutil.rmtree(work, ignore_errors=True)
print("\nALL PASSED" if not failures else f"\n{len(failures)} FAILED: {failures}")
sys.exit(1 if failures else 0)
