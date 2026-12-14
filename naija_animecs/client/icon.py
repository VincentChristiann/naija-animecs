"""Generates the app icon (a card-art crop) for the window and for the packaged executables."""
from __future__ import annotations

import struct

import pygame

from ..roster import CARDS
from .art import get_portrait


def make_icon(size=256) -> pygame.Surface:
    por = get_portrait(CARDS["wizkid_sun"])
    w, h = por.get_size()
    crop = por.subsurface(pygame.Rect(w // 2 - 70, 14, 140, 140)).copy()
    icon = pygame.Surface((size, size), pygame.SRCALPHA)
    pygame.draw.rect(icon, (255, 215, 90), icon.get_rect(), border_radius=size // 6)
    inner = pygame.Rect(0, 0, size - size // 8, size - size // 8); inner.center = icon.get_rect().center
    mask = pygame.Surface(inner.size, pygame.SRCALPHA)
    pygame.draw.rect(mask, (255, 255, 255, 255), mask.get_rect(), border_radius=size // 7)
    art = pygame.Surface(inner.size, pygame.SRCALPHA)       # no convert_alpha: works without a display
    art.blit(pygame.transform.smoothscale(crop, inner.size), (0, 0))
    art.blit(mask, (0, 0), special_flags=pygame.BLEND_RGBA_MULT)
    icon.blit(art, inner)
    return icon


def write_icons(png_path: str, ico_path: str):
    """PNG for Linux/mac packaging; ICO (PNG-compressed entry, valid on Windows Vista+) for Windows."""
    icon = make_icon(256)
    pygame.image.save(icon, png_path)
    with open(png_path, "rb") as f:
        png = f.read()
    header = struct.pack("<HHH", 0, 1, 1)
    entry = struct.pack("<BBBBHHII", 0, 0, 0, 0, 1, 32, len(png), 22)     # 0 = 256px
    with open(ico_path, "wb") as f:
        f.write(header + entry + png)
