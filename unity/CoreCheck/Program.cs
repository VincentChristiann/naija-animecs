using System;
using System.Collections.Generic;
using System.Linq;
using Naija.Core;

static class Program
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL: " + what); } }

    static int Main()
    {
        Check(Roster.All.Count == 28, "28 cards");
        foreach (var c in Roster.All) Check(c.Moves.Length >= 1 && c.Hp > 0, c.Id);

        // Deck rules
        var rng = new Random(1);
        for (int i = 0; i < 200; i++) Check(Decks.Validate(Decks.BuildRandom(rng)) == null, "random deck legal");
        var bad = Enumerable.Repeat(Roster.Get("wizkid_sun"), 12).ToList();
        Check(Decks.Validate(bad) != null, "12x legendary rejected");

        // Scripted rule checks
        Scripted();

        // Bot-vs-bot: every game must finish; no exceptions; hype/powerups must engage.
        int games = 400, stalls = 0, p0 = 0, powerUses = 0;
        for (int s = 0; s < games; s++)
        {
            var r = new Random(s);
            var pw = Powerups.All.OrderBy(_ => r.Next()).Take(3).Select(d => new PowerupSlot(d, 1)).ToList();
            var pw2 = Powerups.All.OrderBy(_ => r.Next()).Take(3).Select(d => new PowerupSlot(d, 1)).ToList();
            var g = Game.NewDuel("A", "B", Decks.BuildRandom(r), Decks.BuildRandom(r), pw, pw2, s);
            g.Players[0].IsAi = true;
            int guard = 0;
            while (!g.Over && guard++ < 400) Ai.TakeTurn(g);
            if (!g.Over) stalls++; else if (g.WinnerTeam == 0) p0++;
            powerUses += pw.Count(x => x.Used) + pw2.Count(x => x.Used);
        }
        Console.WriteLine($"bot games: {games}, stalls: {stalls}, seat0 wins: {100.0 * p0 / games:0}%, powerups fired: {powerUses}");
        Check(stalls == 0, "no stalled games");
        Check(powerUses > games / 4, "powerups get used");

        Console.WriteLine(fails == 0 ? "ALL CHECKS PASSED" : $"{fails} CHECK(S) FAILED");
        return fails == 0 ? 0 : 1;
    }

    static Game Duel(string a, string b, params string[] _) =>
        Game.NewDuel("A", "B", Enumerable.Repeat(Roster.Get(a), 12).ToList(), Enumerable.Repeat(Roster.Get(b), 12).ToList(), seed: 7);

    static void Scripted()
    {
        // agbero_ace (hp28 atk4 def1) vs suya_sensei (hp20 atk3 def0)
        var g = Duel("agbero_ace", "suya_sensei");
        Check(g.Active.Pid == 0 && g.Active.Vibes == 1 && g.TurnNo == 1, "turn 1 setup");
        // deploy a 2-cost card with 1 vibe must fail
        try { g.PlayCard(0); Check(false, "should lack vibes"); } catch (GameError) { }
        g.EndTurn();                                   // B's turn, 1 vibe
        var suya = Roster.Get("suya_sensei");
        g.PlayCard(0);                                 // suya costs 1
        Check(g.Active.Board.Count == 1 && g.Active.Vibes == 0, "suya deployed");
        Check(g.Active.Hype == Game.HypePerDeploy, "hype from deploy");
        g.EndTurn();                                   // -> A, 2 vibes
        Check(g.Active.Pid == 0 && g.Active.Vibes == 2, "back to A with 2 vibes");
        g.PlayCard(0);
        var ace = g.Players[0].Board[0];
        var foe = g.Players[1].Board[0];
        g.EndTurn(); g.EndTurn();                      // B passes, A: ace can act now
        Check(!ace.Acted, "ace ready");
        int before = foe.Hp;
        g.UseMove(ace.Uid, 0, foe.Uid);                // Park Fee Punch: 4 + ATK 4 - DEF 0 = 8
        Check(before - foe.Hp == 8, $"damage formula ({before - foe.Hp})");
        Check(g.Players[0].Hype >= Game.HypePerDeploy + Game.HypePerMove, "hype from move");
        try { g.UseMove(ace.Uid, 0, foe.Uid); Check(false, "double act"); } catch (GameError) { }

        // Powerup: Wahala Bomb needs 75 hype, hits all enemies for 6 true damage, once only
        var g2 = Game.NewDuel("A", "B", Enumerable.Repeat(Roster.Get("suya_sensei"), 12).ToList(),
            Enumerable.Repeat(Roster.Get("suya_sensei"), 12).ToList(),
            new List<PowerupSlot> { new PowerupSlot(Powerups.Get("wahala_bomb"), 1) }, null, 3);
        try { g2.UsePowerup(0); Check(false, "not enough hype"); } catch (GameError) { }
        g2.Players[0].Hype = 80;
        g2.PlayCard(0); g2.EndTurn(); g2.PlayCard(0); g2.EndTurn();
        var enemy = g2.Players[1].Board[0]; int hp0 = enemy.Hp;
        g2.UsePowerup(0);
        Check(hp0 - enemy.Hp == 6, "wahala bomb true damage");
        Check(g2.Players[0].Hype < 80, "hype spent");
        try { g2.UsePowerup(0); Check(false, "single use"); } catch (GameError) { }
    }
}
