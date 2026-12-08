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
    /// CampaignRoster). Picking one opens the VS screen. Escape / BACK return
    /// to the difficulty screen.
    /// </summary>
    public partial class CampaignMenu : MonoBehaviour
    {
        [Serializable]
        public class Card
        {
            public Button button;
            [Tooltip("The silhouette: the target brackets lock onto it.")]
            public Image silhouette;
            [Tooltip("The enemy's own art (shown in colour when open), not the placeholder black silhouette.")]
            public bool portrait;
            [Tooltip("The enemy's idle loop (their arena frames, facing right): played on the card while it's open.")]
            public Sprite[] idleFrames;
            public float idleFps = 30f;
            [Tooltip("Where the body is in the idle frames (x0, y0, x1, y1, fractions from the bottom-left; Enemy.json " +
                     "idleBox): the card scales the frames so the body fills it. Zero: the frames keep the card's own fit.")]
            public Vector4 idleBox;
            [Tooltip("Centre the card on this x of the idle frames (a fraction; Enemy.json cardCentre) instead of the " +
                     "middle of idleBox: the body, when a wide part (wings) spreads to one side and gets trimmed. Zero: idleBox's middle.")]
            public float cardCentre;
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
        [Tooltip("The red line through the cards: it draws itself in, then a pulse runs along it.")]
        [SerializeField] private Image chainLine;
        [Tooltip("The arrows between the cards, left to right.")]
        [SerializeField] private Text[] links = new Text[0];
        [Tooltip("Clicking a locked card.")]
        [SerializeField] private AudioClip deniedSound;

        [Header("Colours")]
        [SerializeField] private Color targetColor = new Color(1f, 0.22f, 0.3f);
        [SerializeField] private Color clearedColor = new Color(0.25f, 0.95f, 0.7f);
        [SerializeField] private Color lockedColor = new Color(0.45f, 0.48f, 0.56f);

        private int _target = -1;
        private bool _leaving;

        private void Awake()
        {
            // This screen is the campaign, even when Play was pressed with it open (the session starts as None).
            GameSession.GameType = GameType.Campaign;
            if (cards == null || cards.Length == 0)
            {
                Debug.LogError("Campaign scene is out of date. Stop Play mode and run " +
                               "Rogue Protocol > Regenerate Single Scene > 06 Campaign.", this);
                enabled = false;
                return;
            }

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
                // Locked: the silhouette is barely there, and nothing lights it. Open: an enemy's own art shows in colour.
                if (card.silhouette != null)
                    card.silhouette.color = !open ? new Color(0.05f, 0.06f, 0.09f, 0.75f) : card.portrait ? Color.white : Color.black;
                if (card.backlight != null) card.backlight.color = new Color(c.r, c.g, c.b, open ? 0.55f : 0.08f);
                foreach (var g in card.frame)
                    if (g != null) g.color = new Color(c.r, c.g, c.b, g.color.a);
            }
            if (backButton != null) backButton.onClick.AddListener(GoBack);
            SetUpFx();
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
            UpdateFx();
        }

        private void Pick(int index)
        {
            if (_leaving || !CampaignRoster.IsUnlocked(index)) return;
            _leaving = true;
            GameSession.EnemyIndex = index;
            GameSession.EnemyName = CampaignRoster.Ranks[index].Name;
            SceneLoader.Load(SceneNames.Versus);       // the VS screen is the show; just fade to it
        }

        private void GoBack()
        {
            if (_leaving) return;
            _leaving = true;
            SceneLoader.Load(SceneNames.ModeSelect);
        }
    }
}
