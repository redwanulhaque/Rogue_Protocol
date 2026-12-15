using UnityEngine;

namespace RogueProtocol.Core
{
    /// <summary>
    /// The campaign's chain of command: the eight enemies in the order they are fought, and how far the player has
    /// got. Each enemy unlocks when the one before it is beaten. Each difficulty keeps its own progress, so beating enemies
    /// on Easy opens nothing on Hard, and its own lives (see <see cref="LoseLife"/>). Progress lasts only while the game
    /// runs: quitting the game (or leaving Play in the editor) resets it, so each run starts with only the first enemy
    /// open. Defeat an enemy with <see cref="MarkDefeated"/> when their fight is won.
    /// </summary>
    public static class CampaignRoster
    {
        /// <summary>A rank's insignia: chevrons (enlisted), bars (officers), stars (top brass); GRUNT has a dot.</summary>
        public enum Insignia { Dot, Chevrons, Bars, Stars }

        public readonly struct Rank
        {
            /// <summary>The rank (GRUNT ... GENERAL): what the chain, stages and scenes are named by.</summary>
            public readonly string Name;
            /// <summary>The enemy's own name (ARNOLD), shown on their campaign card; empty until they have one.</summary>
            public readonly string Fighter;
            public readonly Insignia Insignia;
            public readonly int Count;

            public Rank(string name, Insignia insignia, int count, string fighter = "")
            {
                Name = name;
                Fighter = fighter;
                Insignia = insignia;
                Count = count;
            }
        }

        /// <summary>Weakest first. Their art is in Assets/Art/Campaign (named by rank) until each has its own.</summary>
        public static readonly Rank[] Ranks =
        {
            new Rank("GRUNT", Insignia.Dot, 1, "ARNOLD"),
            new Rank("SOLDIER", Insignia.Chevrons, 1, "ELECTRO"),
            new Rank("CORPORAL", Insignia.Chevrons, 2, "VEKTOR"),
            new Rank("SERGEANT", Insignia.Chevrons, 3, "AEGIS"),
            new Rank("LIEUTENANT", Insignia.Bars, 1, "DESTRUDO"),
            new Rank("CAPTAIN", Insignia.Bars, 2, "DOMINUS"),
            new Rank("COMMANDER", Insignia.Stars, 1, "SPIRAL-X"),
            new Rank("GENERAL", Insignia.Stars, 3, "VOID CAESAR"),
        };

        public static int Count => Ranks.Length;

        /// <summary>The scene with enemy <paramref name="index"/>'s stage, e.g. Stage_1_GRUNT (Assets/Scenes/Campaign).</summary>
        public static string StageScene(int index) => $"Stage_{index + 1}_{Ranks[index].Name}";

        /// <summary>Where older builds saved progress; cleared at start-up so it no longer carries over.</summary>
        private const string DefeatedKey = "RogueProtocol.Campaign.Defeated";

        /// <summary>Enemies beaten, one count per difficulty (Easy, Medium, Hard).</summary>
        private static readonly int[] _defeated = new int[3];

        /// <summary>Lives for a run through the campaign, per difficulty (Easy, Medium, Hard). 0: played without lives.</summary>
        private static readonly int[] _maxLives = { 0, 5, 3 };

        /// <summary>Lives lost in the current run, per difficulty.</summary>
        private static readonly int[] _livesLost = new int[3];

        /// <summary>The picked difficulty's slot in the arrays above.</summary>
        private static int Slot => Mathf.Clamp((int)GameSession.Difficulty, 0, _defeated.Length - 1);

        /// <summary>Every start of the game (and of Play in the editor, even with domain reload off): back to the start.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnStart()
        {
            ResetProgress();
            if (PlayerPrefs.HasKey(DefeatedKey))
            {
                PlayerPrefs.DeleteKey(DefeatedKey);
                PlayerPrefs.Save();
            }
        }

        /// <summary>How many enemies have been beaten on the picked difficulty, in order (0: only the first is open).</summary>
        public static int DefeatedCount => Mathf.Clamp(_defeated[Slot], 0, Count);

        public static bool IsDefeated(int index) => index < DefeatedCount;

        /// <summary>Open to fight: already beaten, or the next one up.</summary>
        public static bool IsUnlocked(int index) => index >= 0 && index < Count && index <= DefeatedCount;

        /// <summary>The next enemy to beat (Count when the whole chain is beaten).</summary>
        public static int NextTarget => DefeatedCount;

        /// <summary>Call when the player wins the fight against enemy <paramref name="index"/>: opens the next one.</summary>
        public static void MarkDefeated(int index)
        {
            if (index < 0 || index < DefeatedCount) return;
            _defeated[Slot] = Mathf.Min(Count, index + 1);
        }

        public static int MaxLives => _maxLives[Slot];
        public static bool UsesLives => MaxLives > 0;

        /// <summary>Lives left in the run on the picked difficulty.</summary>
        public static int Lives => MaxLives - _livesLost[Slot];

        /// <summary>Hard: losing a fight also goes back one enemy, who must be beaten again.</summary>
        public static bool LossGoesBack => GameSession.Difficulty == Difficulty.Hard;

        /// <summary>
        /// Call when the player loses a fight on a difficulty with lives: takes one (see also <see cref="LossGoesBack"/>).
        /// Losing the last starts the run over (the first enemy, all lives back). Returns the lives left (0: over).
        /// </summary>
        public static int LoseLife()
        {
            int left = Lives - 1;
            if (left > 0)
            {
                _livesLost[Slot]++;
                if (LossGoesBack) _defeated[Slot] = Mathf.Max(0, DefeatedCount - 1);
                return left;
            }
            _livesLost[Slot] = 0;
            _defeated[Slot] = 0;
            return 0;
        }

        /// <summary>Back to the start on every difficulty: only the first enemy open, all lives back.</summary>
        public static void ResetProgress()
        {
            System.Array.Clear(_defeated, 0, _defeated.Length);
            System.Array.Clear(_livesLost, 0, _livesLost.Length);
        }
    }
}
