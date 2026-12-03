namespace RogueProtocol.Core
{
    /// <summary>Scene names, in build order. Must match the .unity file names.</summary>
    public static class SceneNames
    {
        public const string Intro = "01_IntroScene";
        public const string MainMenu = "02_MainMenuScene";
        public const string CharacterSelect = "03_CharacterSelectScene";
        public const string ModeSelect = "04_ModeSelectScene";
        public const string Gameplay = "05_TrainingScene";
        public const string Campaign = "06_CampaignScene";
        /// <summary>Campaign: the VS screen between picking an enemy and the fight.</summary>
        public const string Versus = "07_VersusScene";

        public static readonly string[] BuildOrder =
        {
            Intro, MainMenu, CharacterSelect, ModeSelect, Gameplay, Campaign, Versus
        };
    }
}
