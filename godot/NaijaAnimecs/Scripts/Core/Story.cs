using System;
using System.Collections.Generic;
using System.Linq;

namespace Naija.Core
{
    public sealed class StoryLine
    {
        public readonly string Speaker, Text;
        public StoryLine(string speaker, string text) { Speaker = speaker; Text = text; }
    }

    /// <summary>An AI opponent (or AI ally) in a story chapter.</summary>
    public sealed class Foe
    {
        public string Name;
        public List<string> Deck;
        public string Style = "balanced";
        public double HpMult = 1.0;
        public int BonusVibes;
        public List<string> StartBoard = new List<string>();
        public List<KeyValuePair<string, int>> Powerups = new List<KeyValuePair<string, int>>();   // (powerup id, level)
        public string PortraitId;                           // card whose art stands in for this character
    }

    public sealed class Chapter
    {
        public int Id;
        public string Title, Place, Blurb, Rule;
        public Mode Mode;
        public List<Foe> Foes;
        public Foe Ally;                                    // 2v2 AI partner
        public List<StoryLine> Intro, Outro;
        public string[] RewardCards = new string[0];
        public int RewardNaira, RewardGems;
        public bool Boss;
        public string ModeLabel => Mode == Mode.Duel ? "1v1" : Mode == Mode.Teams ? "2v2" : "FREE FOR ALL";
    }

    /// <summary>
    /// Story mode content: 8 chapters with decks, modifiers and dialogue. Ported from naija_animecs/story.py; decks and boss
    /// modifiers are the simulation-tuned values. The player brings their own active deck (see Story.Build).
    /// </summary>
    public static class Story
    {
        /// <summary>Which card's artwork stands in for a speaker in dialogue scenes (story NPCs have no cards of their own).</summary>
        public static readonly Dictionary<string, string> Portraits = new Dictionary<string, string>
        {
            ["Tunde"] = "danfo_drift", ["Mama Oracle"] = "igbo_sage", ["Conductor Bisi"] = "okada_rider",
            ["Mama Ngozi"] = "mama_put", ["Chief Agbero"] = "agbero_ace", ["DJ Spinz"] = "amapiano_queen",
            ["Spinz's Cousin"] = "puff_puff", ["Otun Titan"] = "wrestler_otun", ["Senator Oga"] = "oga_politician",
            ["Zara.exe"] = "tech_bro", ["Jaga Phantom"] = "jagabaan_ghost", ["Ally"] = "owambe_dancer",
            ["Owambe Ally"] = "owambe_dancer", ["Gala Guard"] = "agbero_ace", ["Gala Singer"] = "pidgin_poet",
        };

        public static string PortraitFor(string speaker) => Portraits.TryGetValue(speaker, out var id) ? id : "danfo_drift";

        static List<string> Deck(string spec)
        {
            var o = new List<string>();
            foreach (var tok in spec.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = tok.Split('*'); int n = p.Length > 1 ? int.Parse(p[1]) : 1;
                for (int i = 0; i < n; i++) o.Add(p[0]);
            }
            return o;
        }

        static Foe F(string name, string deck, string style = "balanced", double hp = 1.0, int vibes = 0, string pu = null, string[] start = null) =>
            new Foe
            {
                Name = name, Deck = Deck(deck), Style = style, HpMult = hp, BonusVibes = vibes, PortraitId = PortraitFor(name),
                StartBoard = (start ?? new string[0]).ToList(),
                // "jollof_boost:2 wahala_bomb" -> [(jollof_boost,2),(wahala_bomb,1)]
                Powerups = (pu ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => { var q = t.Split(':'); return new KeyValuePair<string, int>(q[0], q.Length > 1 ? int.Parse(q[1]) : 1); }).ToList(),
            };

        static List<StoryLine> L(params string[] pairs)
        {
            var o = new List<StoryLine>();
            for (int i = 0; i + 1 < pairs.Length; i += 2) o.Add(new StoryLine(pairs[i], pairs[i + 1]));
            return o;
        }

        public static readonly List<Chapter> Chapters = new List<Chapter>
        {
            new Chapter { Id = 1, Title = "Danfo Dash", Place = "Oshodi, Lagos", Mode = Mode.Duel,
                Blurb = "Every legend starts on the yellow bus. Beat the conductor to earn your seat.",
                Foes = new List<Foe> { F("Conductor Bisi", "danfo_drift*2 mama_put*2 owambe_dancer*2 suya_sensei jollof_judge*2 agbero_ace*2 lagos_hustler", "balanced", 1.33, 0, "jollof_boost") },
                Intro = L("Mama Oracle", "Tunde! You wan become a Naija legend? Then you must win with your cards, not your mouth.",
                          "Tunde", "I get these cards from my grandfather. Dem say na the street go teach me.",
                          "Conductor Bisi", "Oya enter! Na 'Oshodi, Oshodi, Oshodi!' First, you go collect my fare... with your cards!"),
                Outro = L("Conductor Bisi", "Haba! You beat me. Take am, na your fare change.",
                          "Mama Oracle", "Good. But Lagos big. Mama Ngozi's kitchen dey next."),
                RewardCards = new[] { "pidgin_poet" }, RewardNaira = 240, Rule = "Tutorial fight. Deploy cards, then use moves!" },

            new Chapter { Id = 2, Title = "Mama Put Cook-Off", Place = "Yaba, Lagos", Mode = Mode.Duel,
                Blurb = "Mama Ngozi's army is hard to kill: she heals everything. Burn through her.",
                Foes = new List<Foe> { F("Mama Ngozi", "mama_put*2 jollof_judge*2 owambe_dancer suya_sensei*2 danfo_drift lagos_hustler nollywood_diva skit_maker", "defender", 1.38, 0, "jollof_boost") },
                Intro = L("Mama Ngozi", "You think you fit chop my jollof? Sit down, small boy.",
                          "Tunde", "Aunty, I no come for food. I come for the cook-off crown."),
                Outro = L("Mama Ngozi", "Hmm. The boy get fire. Take this card. She go wipe tears... of your enemies.",
                          "Tunde", "Thank you, Aunty!"),
                RewardCards = new[] { "influencer" }, RewardNaira = 300, Rule = "Mama Ngozi has +38% HP, heals a lot and can Jollof Boost. Use burn and big hits." },

            new Chapter { Id = 3, Title = "Motor Park Showdown", Place = "Ojota, Lagos", Mode = Mode.Duel,
                Blurb = "Chief Agbero collects 'park fee'. His fighters stun you, so spread your threats.",
                Foes = new List<Foe> { F("Chief Agbero", "agbero_ace*2 danfo_drift suya_sensei jollof_judge*2 skit_maker lagos_hustler super_eagle influencer pidgin_poet", "controller", 1.05, 0, "pepper_soup") },
                Intro = L("Chief Agbero", "Who send you? Park fee na double today, my friend.",
                          "Tunde", "I no get money, but I get cards."),
                Outro = L("Chief Agbero", "Okay okay, I respect. Make we no fight again. Take this card, she dey light up the whole park."),
                RewardCards = new[] { "nepa_wizard" }, RewardNaira = 360, Rule = "Chief Agbero stuns your fighters and has a Pepper Soup powerup." },

            new Chapter { Id = 4, Title = "Owambe Tag Team", Place = "Ibadan", Mode = Mode.Teams,
                Blurb = "A 2v2 party brawl! You and Owambe Spinner against DJ Spinz and his crew.",
                Foes = new List<Foe>
                {
                    F("DJ Spinz", "owambe_dancer*2 suya_sensei jollof_judge*2 danfo_drift skit_maker super_eagle lagos_hustler nollywood_diva pidgin_poet", "aggressive", 1.1, 0, "agbada_shield"),
                    F("Spinz's Cousin", "danfo_drift suya_sensei*2 jollof_judge*2 agbero_ace*2 skit_maker lagos_hustler influencer mama_put", "balanced", 1.1),
                },
                Ally = F("Owambe Ally", "owambe_dancer*2 mama_put*2 jollof_judge*2 danfo_drift*2 suya_sensei*2 agbero_ace lagos_hustler", "defender", 1.0, 0, "agbada_shield"),
                Intro = L("DJ Spinz", "Welcome to my owambe! Today, the music na weapon!",
                          "Tunde", "Ah, we get party to win.",
                          "Ally", "Don't worry Tunde, I go cover your back!"),
                Outro = L("DJ Spinz", "Una wan finish my party? Fine... take my drum. Na the ancestors dey play am."),
                RewardCards = new[] { "talking_drum" }, RewardNaira = 450, Rule = "2v2: win as a team. Your partner is an AI ally." },

            new Chapter { Id = 5, Title = "Ring of Otun", Place = "Abeokuta", Mode = Mode.Duel, Boss = true,
                Blurb = "BOSS. Otun Titan is a wall of muscle. Stun him and keep your own fighters alive.",
                Foes = new List<Foe> { F("Otun Titan", "agbero_ace*3 jollof_judge*2 danfo_drift*2 suya_sensei*2 skit_maker lagos_hustler wrestler_otun", "aggressive", 1.18, 0, "wahala_bomb") },
                Intro = L("Otun Titan", "Many don try, many don fall. The ring no dey forgive.",
                          "Mama Oracle", "He is big, but even mountains get cracks. Stun him and strike!"),
                Outro = L("Otun Titan", "Eh! I never see this one before. The ring is yours. Take my belt... I mean, my card."),
                RewardCards = new[] { "wrestler_otun" }, RewardNaira = 600, RewardGems = 10, Rule = "Boss: Otun Titan has +18% HP and a deadly Powerbomb. Stun him!" },

            new Chapter { Id = 6, Title = "Senator's Gala", Place = "Abuja", Mode = Mode.FreeForAll,
                Blurb = "A free-for-all at the Senator's party. Everyone is your enemy. Survive!",
                Foes = new List<Foe>
                {
                    F("Senator Oga", "agbero_ace*2 lagos_hustler jollof_judge*2 suya_sensei*2 nollywood_diva skit_maker*2 pidgin_poet", "defender", 1.35, 0, "agbada_shield"),
                    F("Gala Guard", "agbero_ace*2 danfo_drift*2 suya_sensei jollof_judge*2 mama_put*2 owambe_dancer lagos_hustler", "aggressive", 1.35),
                    F("Gala Singer", "pidgin_poet*2 owambe_dancer*2 skit_maker danfo_drift*2 mama_put*2 suya_sensei*2 influencer", "balanced", 1.35),
                },
                Intro = L("Senator Oga", "Welcome to Abuja! Here, na who get connection get everything.",
                          "Tunde", "Four of us, one winner... na so dem set am?"),
                Outro = L("Senator Oga", "I dey impressed. Chop these cards as 'palliative'."),
                RewardCards = new[] { "amapiano_queen", "igbo_sage" }, RewardNaira = 540, Rule = "Free-for-all: everyone fights everyone. The guests have +35% HP." },

            new Chapter { Id = 7, Title = "Yaba Tech Heist", Place = "Yaba, Lagos", Mode = Mode.Duel,
                Blurb = "Zara.exe has hacked the street cards. Her Series A strike hits your whole board.",
                Foes = new List<Foe> { F("Zara.exe", "lagos_hustler*2 pidgin_poet*2 nollywood_diva skit_maker tech_bro super_eagle*2 amapiano_queen influencer nepa_wizard", "aggressive", 1.07, 1, "wahala_bomb") },
                Intro = L("Zara.exe", "Your cards are 2004. Let me upgrade you.",
                          "Tunde", "My cards get culture, na that one no fit upload."),
                Outro = L("Zara.exe", "Error 404... your weakness not found. Take this, it's open source."),
                RewardCards = new[] { "tech_bro" }, RewardNaira = 600, Rule = "Zara has +7% HP, +1 Vibe per turn, area damage and a Wahala Bomb." },

            new Chapter { Id = 8, Title = "Eclipse Over Eko", Place = "Eko Atlantic", Mode = Mode.Duel, Boss = true,
                Blurb = "FINAL BOSS. The Jaga Phantom, spirit of the underworld, wants every legend's card.",
                Foes = new List<Foe> { F("Jaga Phantom", "agbero_ace*2 skit_maker*2 lagos_hustler super_eagle pidgin_poet jollof_judge*2 mama_put*2 jagabaan_ghost", "controller", 1.1, 1, "pepper_soup agbada_shield") },
                Intro = L("Jaga Phantom", "Every legend I take becomes a shadow. Come, Tunde, be my next.",
                          "Mama Oracle", "Tunde, everything you have learned... use it now.",
                          "Tunde", "Naija no dey carry last. Not today!"),
                Outro = L("Jaga Phantom", "Impossible... the street... remembers you.",
                          "Mama Oracle", "You are a legend now, Tunde. The Starboy card is yours.",
                          "Tunde", "Na so e start. Naija go win!"),
                RewardCards = new[] { "wizkid_sun", "nigerian_mother" }, RewardNaira = 1200, RewardGems = 25, Rule = "FINAL BOSS: +10% HP, +1 Vibe per turn and two powerups." },
        };

        public static Chapter Get(int id) => Chapters.First(c => c.Id == id);

        static Player FoePlayer(int pid, int team, Foe f, int size = Game.DeckSize)
        {
            var deck = f.Deck.Select(Roster.Get).ToList();
            if (size < deck.Count)   // evenly spaced picks keep the foe's mix of cards
                deck = Enumerable.Range(0, size).Select(i => deck[i * deck.Count / size]).ToList();
            while (deck.Count < size) deck.Add(deck.OrderBy(c => c.Cost).First());   // pad short decks
            var p = new Player
            {
                Pid = pid, Name = f.Name, Team = team, Deck = deck, IsAi = true,
                HpMult = f.HpMult, BonusVibes = f.BonusVibes, AiStyle = f.Style,
                StartBoard = f.StartBoard.Select(Roster.Get).ToList(),
            };
            foreach (var kv in f.Powerups) p.Powerups.Add(new PowerupSlot(Powerups.Get(kv.Key), kv.Value));
            return p;
        }

        /// <summary>
        /// Builds the chapter's game. Player 0 is always you. Teams mode: seats 0 and 2 are your team (turn order you, foe, ally, foe).
        /// </summary>
        public static Game Build(Chapter ch, string playerName, List<Card> deck, List<PowerupSlot> powerups = null, int? seed = null)
        {
            var me = new Player { Pid = 0, Name = playerName, Team = 0, Deck = deck };
            if (powerups != null) me.Powerups.AddRange(powerups);
            List<Player> players;
            int sz = Decks.FoeSize(deck.Count);
            if (ch.Mode == Mode.Duel) players = new List<Player> { me, FoePlayer(1, 1, ch.Foes[0], sz) };
            else if (ch.Mode == Mode.Teams) players = new List<Player> { me, FoePlayer(1, 1, ch.Foes[0], sz), FoePlayer(2, 0, ch.Ally, sz), FoePlayer(3, 1, ch.Foes[1], sz) };
            else players = new List<Player> { me }.Concat(ch.Foes.Select((f, i) => FoePlayer(i + 1, i + 1, f, sz))).ToList();
            return new Game(players, seed);
        }
    }
}
