using System;
using RogueProtocol.Core;
using RogueProtocol.UI.Effects;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// Scene 6: the campaign's chain of command. Eight dossier cards, GRUNT to GENERAL, each a black silhouette lit
    /// from behind with the rank's insignia and name. The next enemy to beat is the TARGET (its card pulses red);
    /// beaten ones are ELIMINATED and can be fought again; the rest are CLASSIFIED and can't be picked yet (see
    /// CampaignRoster). Picking one locks onto it (TargetLockTransition) and opens the VS screen. Escape / BACK return
    /// to the difficulty screen.
    /// </summary>
    public class CampaignMenu : MonoBehaviour
    {
        [Serializable]
        public class Card
        {
            public Button button;
            [Tooltip("The silhouette: the target brackets lock onto it.")]
            public Image silhouette;
            [Tooltip("The light behind the silhouette.")]
            public Image backlight;
            public Text status;
            public Text nameLabel;
            public Image insignia;
            [Tooltip("The card's frame and corner brackets: they take the card's state colour.")]
            public Graphic[] frame;
        }

        [SerializeField] private Card[] cards;
        [SerializeField] private Button backButton;
        [Tooltip("Shows the operative (the picked fighter) and the difficulty.")]
        [SerializeField] private Text subtitle;

        [Header("Colours")]
        [SerializeField] private Color targetColor = new Color(1f, 0.22f, 0.3f);
        [SerializeField] private Color clearedColor = new Color(0.25f, 0.95f, 0.7f);
        [SerializeField] private Color lockedColor = new Color(0.45f, 0.48f, 0.56f);

        [Header("Transition to the VS screen (target lock on the picked enemy)")]
        [SerializeField] private Font transitionFont;
        [SerializeField] private CameraFeedTransition.Sounds transitionSounds = new CameraFeedTransition.Sounds();

        private int _target = -1;

        private void Awake()
        {
            if (cards == null || cards.Length == 0)
            {
                Debug.LogError("Campaign scene is out of date. Stop Play mode and run " +
                               "Rogue Protocol > Regenerate Single Scene > 06 Campaign.", this);
                enabled = false;
                return;
            }

            string fighter = string.IsNullOrEmpty(GameSession.FighterName) ? "UNASSIGNED" : GameSession.FighterName;
            string threat = string.IsNullOrEmpty(GameSession.ModeName) ? GameSession.Difficulty.ToString().ToUpperInvariant()
                                                                         : GameSession.ModeName;
            if (subtitle != null) subtitle.text = $"OPERATIVE  {fighter}     //     THREAT LEVEL  {threat}";

            _target = CampaignRoster.NextTarget;
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                int index = i;
                bool cleared = CampaignRoster.IsDefeated(i);
                bool open = CampaignRoster.IsUnlocked(i);
                var c = cleared ? clearedColor : open ? targetColor : lockedColor;

                card.button.interactable = open;
                // Locked cards don't light up under the pointer.
                var highlight = card.button.GetComponent<MenuHighlight>();
                if (highlight != null) highlight.enabled = open;
                if (open) card.button.onClick.AddListener(() => Pick(index));
                if (card.status != null)
                {
                    card.status.text = cleared ? "ELIMINATED" : open ? "TARGET" : "CLASSIFIED";
                    card.status.color = c;
                }
                if (card.nameLabel != null) card.nameLabel.color = open ? Color.white : new Color(0.55f, 0.58f, 0.66f);
                if (card.insignia != null) card.insignia.color = new Color(c.r, c.g, c.b, open ? 1f : 0.45f);
                // Locked: the silhouette is barely there, and nothing lights it.
                if (card.silhouette != null) card.silhouette.color = open ? Color.black : new Color(0.05f, 0.06f, 0.09f, 0.75f);
                if (card.backlight != null) card.backlight.color = new Color(c.r, c.g, c.b, open ? 0.55f : 0.08f);
                foreach (var g in card.frame)
                    if (g != null) g.color = new Color(c.r, c.g, c.b, g.color.a);
            }
            if (backButton != null) backButton.onClick.AddListener(GoBack);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) GoBack();

            // The target's backlight breathes, so the eye goes to it.
            if (_target >= 0 && _target < cards.Length && cards[_target].backlight != null)
            {
                var b = cards[_target].backlight;
                var c = b.color;
                c.a = 0.45f + 0.25f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f));
                b.color = c;
            }
        }

        private void Pick(int index)
        {
            if (TargetLockTransition.Busy || CameraFeedTransition.Busy || HologramTransition.Busy) return;
            if (!CampaignRoster.IsUnlocked(index)) return;
            GameSession.EnemyIndex = index;
            GameSession.EnemyName = CampaignRoster.Ranks[index].Name;
            TargetLockTransition.LoadScene(SceneNames.Versus, cards[index].silhouette.rectTransform, GameSession.EnemyName,
                transitionFont, transitionSounds, "TARGET LOCKED");
        }

        private void GoBack()
        {
            if (TargetLockTransition.Busy) return;
            SceneLoader.Load(SceneNames.ModeSelect);
        }
    }
}
