using RogueProtocol.UI.Effects;

namespace RogueProtocol.Core
{
    /// <summary>Single place for scene transitions. Fades through black between scenes.</summary>
    public static class SceneLoader
    {
        public static void Load(string sceneName)
        {
            ScreenFader.LoadScene(sceneName);
        }
    }
}
