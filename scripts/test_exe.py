"""Test dist/SuperMarkdown.exe as a portable file.

    python scripts/test_exe.py     pages, Defender scan, and nothing antivirus misreads

For Defender's download and launch checks, see scripts/defender_download.ps1 and defender_launch.ps1.

Makes its own test files. Exits non-zero on the first failed check.
"""
import base64
import shutil
import subprocess
import sys
import tempfile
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

# v1.3 was flagged Trojan:Win32/Wacatac.B!ml. Keep out what made it look like malware.
data = EXE.read_bytes()
for bad in ["rundll32", "OpenAs_RunDLL", "Software\Classes", "shell\open\command", "RegistryKey", "GZipStream", "DllImport", "SHChangeNotify"]:
    found = bad.encode("ascii") in data or bad.encode("utf-16-le") in data
    check(f"exe does not contain {bad}", not found)
check("page is stored as plain text", "id=\"sample-md\"".encode("ascii") in data)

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

shutil.rmtree(work, ignore_errors=True)
print("\nALL PASSED" if not failures else f"\n{len(failures)} FAILED: {failures}")
sys.exit(1 if failures else 0)
