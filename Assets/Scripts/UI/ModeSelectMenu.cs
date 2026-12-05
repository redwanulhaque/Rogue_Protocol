using RogueProtocol.Audio;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// Scene 4: choose the difficulty, then start the fight. The threat panel takes each difficulty's colour (its
    /// frame, glow, name and meter), the meter fills one segment per level, and the name slides
    /// in from the side it was stepped from with a glitchy flicker.
    /// </summary>
    public class ModeSelectMenu : OptionCarousel
    {
        [Header("Threat panel")]
        [Tooltip("Per option, in order: its colour.")]
        [SerializeField] private Color[] colors =
            { new Color(0.16f, 0.9f, 0.67f), new Color(1f, 0.75f, 0.16f), new Color(1f, 0.22f, 0.31f) };
        [Tooltip("Take the option's colour, keeping their own transparency (panel frame, glow).")]
        [SerializeField] private Graphic[] accents = new Graphic[0];
        [Tooltip("Meter segments, left to right: filled up to the option's level.")]
        [SerializeField] private Image[] meterFills = new Image[0];
        [SerializeField] private Image[] meterGlows = new Image[0];
        [SerializeField] private Graphic[] meterFrames = new Graphic[0];
        [SerializeField] private AudioClip changeSound;

        [Header("Into the campaign (satellite uplink transition)")]
        [SerializeField] private Font transitionFont;
        [SerializeField] private Effects.SatelliteUplinkTransition.Sounds uplinkSounds = new Effects.SatelliteUplinkTransition.Sounds();

        private float[] _accentAlpha;
        private float[] _frameAlpha;
        private Vector2 _labelHome;
        private float _pop = 1f;
        private int _popDirection;

        protected override int StartIndex => GameSession.ModeIndex;

        protected override void Awake()
        {
            _accentAlpha = new float[accents.Length];
            for (int i = 0; i < accents.Length; i++) _accentAlpha[i] = accents[i] != null ? accents[i].color.a : 1f;
            _frameAlpha = new float[meterFrames.Length];
            for (int i = 0; i < meterFrames.Length; i++) _frameAlpha[i] = meterFrames[i] != null ? meterFrames[i].color.a : 1f;
            if (OptionLabel != null) _labelHome = OptionLabel.rectTransform.anchoredPosition;
            base.Awake();
        }

        protected override void OnChanged(int direction)
        {
            var c = colors.Length > 0 ? colors[Mathf.Clamp(Index, 0, colors.Length - 1)] : Color.white;
            for (int i = 0; i < accents.Length; i++)
                if (accents[i] != null) accents[i].color = new Color(c.r, c.g, c.b, _accentAlpha[i]);
            if (OptionLabel != null) OptionLabel.color = c;
            int level = Index + 1;
            for (int i = 0; i < meterFills.Length; i++)
            {
                bool on = i < level;
                if (meterFills[i] != null) meterFills[i].color = new Color(c.r, c.g, c.b, on ? 1f : 0.07f);
                if (i < meterGlows.Length && meterGlows[i] != null) meterGlows[i].color = new Color(c.r, c.g, c.b, on ? 0.45f : 0f);
            }
            for (int i = 0; i < meterFrames.Length; i++)
                if (meterFrames[i] != null) meterFrames[i].color = new Color(c.r, c.g, c.b, _frameAlpha[i]);
            _popDirection = direction;
            _pop = direction == 0 ? 1f : 0f;
        }

        protected override void OnKeyStep(int direction)
        {
            if (changeSound != null) UiAudio.Play(changeSound, 0.6f);
        }

        protected override void Update()
        {
            base.Update();
            if (OptionLabel == null || _pop >= 1f) return;
            // The new name slides in from the side it came from, flickering like a hologram as it settles.
            _pop = Mathf.Min(1f, _pop + Time.unscaledDeltaTime / 0.22f);
            float e = 1f - (1f - _pop) * (1f - _pop);
            var rt = OptionLabel.rectTransform;
            rt.anchoredPosition = _labelHome + new Vector2(_popDirection * 46f * (1f - e), 0f);
            rt.localScale = Vector3.one * Mathf.Lerp(1.12f, 1f, e);
            var c = OptionLabel.color;
            c.a = _pop >= 1f ? 1f : (Random.value < 0.25f * (1f - e) ? 0.25f : Mathf.Lerp(0.5f, 1f, e));
            OptionLabel.color = c;
        }

        protected override void OnConfirm()
        {
            if (Effects.SatelliteUplinkTransition.Busy) return;
            GameSession.ModeIndex = Index;
            GameSession.ModeName = Current;
            // Campaign opens through the satellite uplink; Multiplayer (not built yet) still goes to the arena.
            // No game type at all means Play was pressed with this scene open: treat it as the campaign.
            if (GameSession.GameType == GameType.None) GameSession.GameType = GameType.Campaign;
            if (GameSession.GameType == GameType.Campaign)
                Effects.SatelliteUplinkTransition.LoadScene(SceneNames.Campaign, transitionFont, uplinkSounds, Current);
            else
                SceneLoader.Load(SceneNames.Gameplay);
        }

        protected override void OnBack()
        {
            if (Effects.SatelliteUplinkTransition.Busy) return;
            SceneLoader.Load(SceneNames.CharacterSelect);
        }
    }
}
