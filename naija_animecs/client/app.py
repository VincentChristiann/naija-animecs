"""pygame application shell and scene switching."""
from __future__ import annotations

import os
import sys

import pygame

from ..engine import Mode
from ..save import SaveData
from ..story import CHAPTERS, Chapter, build_game
from . import audio
from . import theme as T


MUSIC = {"Battle": "battle", "NetBattle": "battle"}     # everything else plays the "menu" track


class App:
    def __init__(self):
        pygame.init()
        pygame.display.set_caption("Naija Animecs")
        self.save = SaveData()
        flags = pygame.SCALED | pygame.RESIZABLE | (pygame.FULLSCREEN if self.save.settings["fullscreen"] else 0)
        try:
            self.screen = pygame.display.set_mode((T.W, T.H), flags)
        except pygame.error:
            self.screen = pygame.display.set_mode((T.W, T.H), pygame.SCALED | pygame.RESIZABLE)
        try:
            from .icon import make_icon
            pygame.display.set_icon(make_icon(64))
        except Exception:
            pass
        audio.get().init(self.save.settings["music"], self.save.settings["sfx"])
        self.muted = False
        self.clock = pygame.time.Clock()
        self.running = True
        self._scene = None
        self.net = None            # NetClient while online
        self.hosted = None         # embedded ServerThread when hosting
        self.goto_menu()

    @property
    def scene(self):
        return self._scene

    @scene.setter
    def scene(self, scene):
        self._scene = scene
        audio.music(MUSIC.get(type(scene).__name__, "menu") if scene is not None else None)

    def set_fullscreen(self, on: bool):
        self.save.set_setting("fullscreen", on)
        try:
            if bool(pygame.display.get_surface().get_flags() & pygame.FULLSCREEN) != on:
                pygame.display.toggle_fullscreen()
        except pygame.error:
            pass

    def toggle_mute(self):
        self.muted = not self.muted
        au = audio.get()
        au.set_volumes(0.0 if self.muted else self.save.settings["music"], 0.0 if self.muted else self.save.settings["sfx"])

    def goto_settings(self):
        from .settings import Settings
        self.scene = Settings(self)

    def goto_howto(self):
        from .settings import HowToPlay
        self.scene = HowToPlay(self)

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
                elif ev.type == pygame.KEYDOWN and ev.key == pygame.K_F11:
                    self.set_fullscreen(not self.save.settings["fullscreen"])
                elif ev.type == pygame.KEYDOWN and ev.key == pygame.K_m and not getattr(self.scene, "typing", False):
                    self.toggle_mute()
                else:
                    self.scene.handle_event(ev)
            self.scene.update(dt)
            self.scene.draw(self.screen)
            pygame.display.flip()
        self.drop_net()
        if self.hosted: self.hosted.stop()
        audio.get().shutdown()
        pygame.quit()


def selftest() -> int:
    """Boot the real client headlessly, render every top-level screen, exit 0 on success.
    Used by CI and to verify packaged executables (run with SDL_VIDEODRIVER=dummy)."""
    app = App()
    audio.get().wait_ready(60)
    steps = [app.goto_menu, app.goto_story, app.goto_shop, app.goto_decks, app.goto_online, app.goto_settings, app.goto_howto]
    for go in steps:
        go()
        for _ in range(3):
            app.scene.update(0.05); app.scene.draw(app.screen)
    app.start_battle(Mode.DUEL, seed=1)
    for _ in range(5):
        app.scene.update(0.05); app.scene.draw(app.screen)
    from ..roster import CARDS
    from .art import get_portrait
    assert all(get_portrait(c) for c in CARDS.values())
    au = audio.get()
    print(f"selftest ok: {len(CARDS)} cards, audio={'on' if au.enabled else 'off'}, sfx={len(au.sounds)}, music={sorted(au.music_files)}")
    app.running = False
    audio.get().shutdown()
    pygame.quit()
    return 0


def main(argv=None):
    import traceback
    from .. import paths
    argv = sys.argv[1:] if argv is None else argv
    if "--version" in argv:
        from .. import __version__
        print(__version__); return
    try:
        if "--selftest" in argv:
            sys.exit(selftest())
        App().run()
    except SystemExit:
        raise
    except Exception:
        tb = traceback.format_exc()
        try:
            with open(os.path.join(paths.user_dir(), "crash.log"), "a", encoding="utf-8") as f:
                f.write(tb + "\n")
        except OSError:
            pass
        try:
            pygame.display.message_box("Naija Animecs crashed", "Sorry! Details were saved to ~/.naija_animecs/crash.log\n\n" + tb[-600:], message_type="error")
        except Exception:
            print(tb, file=sys.stderr)
        sys.exit(1)


if __name__ == "__main__":
    main()
