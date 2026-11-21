using RogueProtocol.Core;

namespace RogueProtocol.UI
{
    /// <summary>Scene 4: choose a game mode, then start the fight.</summary>
    public class ModeSelectMenu : OptionCarousel
    {
        protected override int StartIndex => GameSession.ModeIndex;

        protected override void OnConfirm()
        {
            GameSession.ModeIndex = Index;
            GameSession.ModeName = Current;
            SceneLoader.Load(SceneNames.Gameplay);
        }

        protected override void OnBack() => SceneLoader.Load(SceneNames.CharacterSelect);
    }
}
