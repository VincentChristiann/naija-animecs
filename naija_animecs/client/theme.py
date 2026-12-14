"""Colours, fonts and shared constants for the pygame client."""
from __future__ import annotations
import pygame

W, H = 1280, 760
FPS = 60

BG = (14, 12, 26)
PANEL = (28, 24, 48)
PANEL_HI = (44, 38, 72)
TEXT = (240, 236, 255)
MUTED = (150, 144, 180)
GOOD = (90, 220, 130)
BAD = (240, 90, 100)
VIBE = (120, 200, 255)
NAIJA_GREEN = (0, 150, 70)

RARITY = {   # frame colour, glow colour
    "Common": ((170, 170, 185), (110, 110, 125)),
    "Rare": ((80, 160, 255), (40, 90, 200)),
    "Epic": ((190, 100, 255), (120, 40, 190)),
    "Unique": ((255, 110, 150), (190, 40, 90)),
    "Legendary": ((255, 205, 70), (230, 130, 20)),
}

ELEMENT = {   # (bg top, bg bottom, outfit, accent)
    "Gold": ((255, 214, 120), (190, 110, 30), (230, 170, 40), (255, 245, 190)),
    "Fire": ((255, 150, 90), (140, 30, 30), (210, 60, 40), (255, 210, 120)),
    "Iron": ((170, 185, 205), (60, 70, 95), (95, 110, 140), (210, 225, 245)),
    "Wind": ((170, 240, 215), (30, 120, 120), (50, 175, 150), (230, 255, 245)),
    "Earth": ((190, 215, 120), (70, 100, 40), (120, 160, 60), (240, 230, 160)),
    "Water": ((130, 200, 255), (25, 60, 160), (60, 130, 230), (200, 235, 255)),
    "Shadow": ((160, 110, 210), (25, 10, 55), (90, 50, 150), (230, 170, 255)),
}

_fonts: dict = {}


def font(size: int, bold: bool = False) -> pygame.font.Font:
    key = (size, bold)
    if key not in _fonts:
        _fonts[key] = pygame.font.SysFont("inter,freesans,dejavusans,arial", size, bold=bold)
    return _fonts[key]


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))
