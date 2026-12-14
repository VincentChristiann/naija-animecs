"""Where things live: bundled assets (works from source, pip install and PyInstaller) and user data."""
from __future__ import annotations

import os

PACKAGE_DIR = os.path.dirname(os.path.abspath(__file__))


def asset_dir() -> str:
    return os.path.join(PACKAGE_DIR, "assets")


def user_dir() -> str:
    d = os.path.join(os.path.expanduser("~"), ".naija_animecs")
    try:
        os.makedirs(d, exist_ok=True)
    except OSError:
        pass
    return d
