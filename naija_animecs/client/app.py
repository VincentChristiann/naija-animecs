"""pygame application shell and scene switching."""
from __future__ import annotations

import os
import sys

import pygame

from ..engine import Mode
from ..save import SaveData
from ..story import CHAPTERS, Chapter, build_game
from . import theme as T


class App:
    def __init__(self):
        pygame.init()
        pygame.display.set_caption("Naija Animecs")
        self.screen = pygame.display.set_mode((T.W, T.H), pygame.SCALED | pygame.RESIZABLE)
        self.clock = pygame.time.Clock()
        self.running = True
        self.scene = None
        self.save = SaveData()
        self.net = None            # NetClient while online
        self.hosted = None         # embedded ServerThread when hosting
        self.goto_menu()

    def goto_menu(self):
        from .menu import Menu
        self.scene = Menu(self)

    def start_battle(self, mode: Mode, seed=None):
        from .battle import Battle
        self.scene = Battle(self, mode, seed, player_deck=self.save.active_deck_cards())

    # ---------- online ----------
    def goto_online(self, message="", bad=False):
        from .online import OnlineMenu
        self.scene = OnlineMenu(self, message, bad)

    def drop_net(self):
        if self.net:
            self.net.close(); self.net = None

    def start_net_battle(self, start_msg):
        from .online import NetBattle
        self.scene = NetBattle(self, start_msg)

    def goto_shop(self):
        from .shop import Shop
        self.scene = Shop(self)

    def goto_decks(self, back=None):
        from .deck_builder import DeckBuilder
        self.scene = DeckBuilder(self, back or self.goto_menu)

    # ---------- story flow ----------
    def goto_story(self, message=""):
        from .story_scenes import StoryMap
        self.scene = StoryMap(self, message)

    def play_chapter(self, ch: Chapter):
        """intro dialogue -> battle -> (win) outro -> rewards -> map"""
        from .battle import Battle
        from .story_scenes import Dialogue, RewardScreen

        def fight():
            game = build_game(ch, self.save.collection, deck=self.save.active_deck_cards())
            self.scene = Battle(self, ch.mode, game=game, on_finish=after, label=f"Ch.{ch.id} {ch.title}")

        def after(won: bool):
            if not won:
                self.save.record_loss()
                self.goto_story("Defeated! Check your deck and try again.")
                return
            first = ch.id not in self.save.cleared
            new, coins = self.save.clear_chapter(ch)

            def rewards():
                def finish():
                    if first and ch.id == len(CHAPTERS):
                        self.scene = Dialogue(self, [("Mama Oracle", "Tunde... you did it. All of Naija knows your name now."),
                                                     ("Tunde", "Na the cards, Mama. And the people wey believe."),
                                                     ("Mama Oracle", "The road never ends. Replay any chapter, or wait for new legends to rise!")],
                                              "Epilogue", self.goto_story, "THE END... FOR NOW")
                    else:
                        self.goto_story()
                self.scene = RewardScreen(self, new, ch, finish, coins)
            self.scene = Dialogue(self, ch.outro, ch.place, rewards, f"Chapter {ch.id} complete")

        self.scene = Dialogue(self, ch.intro, ch.place, fight, f"Chapter {ch.id}: {ch.title}")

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
        self.drop_net()
        if self.hosted: self.hosted.stop()
        pygame.quit()


def main():
    App().run()


if __name__ == "__main__":
    main()
