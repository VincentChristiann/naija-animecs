"""Build a standalone executable with PyInstaller for the platform you run this on.

    pip install pygame-ce pyinstaller
    python tools/build.py            # -> dist/NaijaAnimecs (or NaijaAnimecs.exe / NaijaAnimecs.app)
    python tools/build.py --server   # also builds the dedicated multiplayer server binary

PyInstaller cannot cross-compile: run this on Windows for .exe, macOS for .app, Linux for Linux.
"""
import argparse
import os
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)


def run(cmd):
    print("+", " ".join(cmd)); subprocess.run(cmd, check=True, cwd=ROOT)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--server", action="store_true", help="also build the headless server")
    ap.add_argument("--smoke", action="store_true", help="run the built game with --selftest afterwards")
    a = ap.parse_args()
    try:
        import PyInstaller  # noqa: F401
    except ImportError:
        sys.exit("PyInstaller missing: pip install pyinstaller")
    sep = ";" if os.name == "nt" else ":"
    assets = os.path.join("naija_animecs", "assets")
    os.environ.setdefault("SDL_VIDEODRIVER", "dummy")
    from naija_animecs.client.icon import write_icons
    icons = tempfile.mkdtemp(prefix="naija_icons_")
    png, ico = os.path.join(icons, "icon.png"), os.path.join(icons, "icon.ico")
    write_icons(png, ico)
    icon = ico if sys.platform == "win32" else png if sys.platform.startswith("linux") else None
    base = [sys.executable, "-m", "PyInstaller", "--noconfirm", "--clean", "--name", "NaijaAnimecs",
            "--add-data", f"{assets}{sep}naija_animecs/assets", "--windowed"]
    if icon: base += ["--icon", icon]
    if sys.platform == "darwin": base += ["--onedir"]
    else: base += ["--onefile"]
    run(base + [os.path.join("tools", "entry.py")])
    if a.server:
        run([sys.executable, "-m", "PyInstaller", "--noconfirm", "--clean", "--name", "NaijaAnimecsServer",
             "--onefile", "--console", os.path.join("tools", "entry_server.py")])
    if a.smoke:
        exe = {"win32": "dist/NaijaAnimecs.exe", "darwin": "dist/NaijaAnimecs.app/Contents/MacOS/NaijaAnimecs"}.get(sys.platform, "dist/NaijaAnimecs")
        env = dict(os.environ, SDL_VIDEODRIVER="dummy", SDL_AUDIODRIVER="dummy")
        run_env = subprocess.run([os.path.join(ROOT, exe), "--selftest"], env=env, cwd=ROOT, timeout=180)
        sys.exit(run_env.returncode)


if __name__ == "__main__":
    main()
