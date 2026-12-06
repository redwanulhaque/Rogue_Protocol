using UnityEngine;

namespace RogueProtocol.Core
{
    /// <summary>
    /// The campaign's chain of command: the eight enemies in the order they are fought, and how far the player has
    /// got. Each enemy unlocks when the one before it is beaten; progress is saved on this computer (PlayerPrefs), so
    /// it survives quitting the game. Defeat an enemy with <see cref="MarkDefeated"/> when their fight is won.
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
            new Rank("CORPORAL", Insignia.Chevrons, 2),
            new Rank("SERGEANT", Insignia.Chevrons, 3),
            new Rank("LIEUTENANT", Insignia.Bars, 1),
            new Rank("CAPTAIN", Insignia.Bars, 2),
            new Rank("COMMANDER", Insignia.Stars, 1),
            new Rank("GENERAL", Insignia.Stars, 3),
        };

        public static int Count => Ranks.Length;

        /// <summary>The scene with enemy <paramref name="index"/>'s stage, e.g. Stage_1_GRUNT (Assets/Scenes/Campaign).</summary>
        public static string StageScene(int index) => $"Stage_{index + 1}_{Ranks[index].Name}";

        private const string DefeatedKey = "RogueProtocol.Campaign.Defeated";

        /// <summary>How many enemies have been beaten, in order (0: only the first is open).</summary>
        public static int DefeatedCount => Mathf.Clamp(PlayerPrefs.GetInt(DefeatedKey, 0), 0, Count);

        public static bool IsDefeated(int index) => index < DefeatedCount;

        /// <summary>Open to fight: already beaten, or the next one up.</summary>
        public static bool IsUnlocked(int index) => index >= 0 && index < Count && index <= DefeatedCount;

        /// <summary>The next enemy to beat (Count when the whole chain is beaten).</summary>
        public static int NextTarget => DefeatedCount;

        /// <summary>Call when the player wins the fight against enemy <paramref name="index"/>: opens the next one.</summary>
        public static void MarkDefeated(int index)
        {
            if (index < 0 || index < DefeatedCount) return;
            PlayerPrefs.SetInt(DefeatedKey, Mathf.Min(Count, index + 1));
            PlayerPrefs.Save();
        }

        /// <summary>Back to the start: only the first enemy open.</summary>
        public static void ResetProgress()
        {
            PlayerPrefs.DeleteKey(DefeatedKey);
            PlayerPrefs.Save();
        }
    }
}
