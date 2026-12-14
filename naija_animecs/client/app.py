"""pygame application shell and scene switching."""
from __future__ import annotations

import os
import sys

import pygame

from ..engine import Mode
from . import theme as T


class App:
    def __init__(self):
        pygame.init()
        pygame.display.set_caption("Naija Animecs")
        self.screen = pygame.display.set_mode((T.W, T.H), pygame.SCALED | pygame.RESIZABLE)
        self.clock = pygame.time.Clock()
        self.running = True
        self.scene = None
        self.goto_menu()

    def goto_menu(self):
        from .menu import Menu
        self.scene = Menu(self)

    def start_battle(self, mode: Mode, seed=None):
        from .battle import Battle
        self.scene = Battle(self, mode, seed)

    def quit(self):
        self.running = False

    def run(self):
        while self.running:
            dt = min(0.05, self.clock.tick(T.FPS) / 1000)
            for ev in pygame.event.get():
                if ev.type == pygame.QUIT:
                    self.running = False
                else:
                    self.scene.handle_event(ev)
            self.scene.update(dt)
            self.scene.draw(self.screen)
            pygame.display.flip()
        pygame.quit()


def main():
    App().run()


if __name__ == "__main__":
    main()
