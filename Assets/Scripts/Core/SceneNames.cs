namespace RogueProtocol.Core
{
    /// <summary>Scene names, in build order. Must match the .unity file names.</summary>
    public static class SceneNames
    {
        public const string Intro = "01_IntroScene";
        public const string MainMenu = "02_MainMenuScene";
        public const string CharacterSelect = "03_CharacterSelectScene";
        public const string ModeSelect = "04_ModeSelectScene";
        public const string Gameplay = "05_GameplayScene";

        public static readonly string[] BuildOrder =
        {
            Intro, MainMenu, CharacterSelect, ModeSelect, Gameplay
        };
    }
}
