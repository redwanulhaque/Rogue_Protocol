namespace RogueProtocol.Core
{
    public enum GameType { None, Campaign, Multiplayer, Training }

    /// <summary>Order must match the options on the mode select screen.</summary>
    public enum Difficulty { Easy, Medium, Hard }

    /// <summary>
    /// Holds the player's menu choices across scene loads.
    /// Static so it survives scene changes without needing a persistent GameObject.
    /// </summary>
    public static class GameSession
    {
        public static GameType GameType { get; set; } = GameType.None;
        public static int FighterIndex { get; set; } = -1;
        public static string FighterName { get; set; } = string.Empty;
        public static int ModeIndex { get; set; } = -1;
        public static string ModeName { get; set; } = string.Empty;

        public static Difficulty Difficulty => ModeIndex < 0 ? Difficulty.Medium : (Difficulty)ModeIndex;
        /// <summary>Campaign: the enemy picked to fight (index into CampaignRoster.Ranks), or -1.</summary>
        public static int EnemyIndex { get; set; } = -1;
        public static string EnemyName { get; set; } = string.Empty;

        // Domain reload is off in this project (Enter Play Mode options), so statics keep their values between
        // Play sessions. Start every session clean, or a pick from the last session leaks into the next one.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Reset();

        public static void Reset()
        {
            GameType = GameType.None;
            FighterIndex = -1;
            FighterName = string.Empty;
            ModeIndex = -1;
            ModeName = string.Empty;
            EnemyIndex = -1;
            EnemyName = string.Empty;
        }
    }
}
