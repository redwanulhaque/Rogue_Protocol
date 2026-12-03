using RogueProtocol.Audio;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// Scene 7: the VS screen between picking a campaign enemy and the fight, in the fighting-game style. The picked
    /// fighter slides in from the left over cyan, the enemy from the right over red, speed streaks race across, VS
    /// slams down in the middle with a flash and a shake, the name plates come up, and after a few seconds (or a key,
    /// once it has landed) a white flash cuts to the fight. The enemy is drawn as a black silhouette lit from behind
    /// until they have their own art (Assets/Art/Enemies/RANK/Portrait.png; the scene generator picks it up).
    /// </summary>
    public class VersusScreen : MonoBehaviour
    {
        [Header("Who is shown (by GameSession.FighterIndex / EnemyIndex)")]
        [SerializeField] private Sprite[] fighterPortraits;
        [Tooltip("Per fighter: their art faces left, so it is mirrored to face the enemy.")]
        [SerializeField] private bool[] fighterMirrored;
        [SerializeField] private string[] fighterNames;
        [SerializeField] private Color[] fighterAccents;
        [SerializeField] private Sprite[] enemyPortraits;
        [Tooltip("Per enemy: true while their portrait is the placeholder silhouette (it is lit from behind).")]
        [SerializeField] private bool[] enemyIsSilhouette;
        [SerializeField] private Sprite[] enemyInsignia;

        [Header("Scene references")]
        [SerializeField] private RectTransform shakeRoot;
        [SerializeField] private RectTransform leftSide;
        [SerializeField] private RectTransform rightSide;
        [SerializeField] private Image leftPortrait;
        [SerializeField] private Image rightPortrait;
        [SerializeField] private Image rightBacklight;
        [SerializeField] private Graphic[] leftAccents;
        [SerializeField] private RectTransform leftPlate;
        [SerializeField] private RectTransform rightPlate;
        [SerializeField] private Text leftName;
        [SerializeField] private Text leftTag;
        [SerializeField] private Text rightName;
        [SerializeField] private Text rightTag;
        [SerializeField] private Image rightInsignia;
        [SerializeField] private RectTransform vs;
        [SerializeField] private Graphic[] vsGraphics;
        [SerializeField] private Image flash;
        [SerializeField] private RectTransform[] streaksLeft;
        [SerializeField] private RectTransform[] streaksRight;
        [SerializeField] private Text hint;

        [Header("Timing (seconds)")]
        [SerializeField] private float slideSeconds = 0.4f;
        [SerializeField] private float slamAt = 0.5f;
        [SerializeField] private float platesAt = 0.65f;
        [SerializeField] private float holdUntil = 3.2f;
        [Tooltip("A key skips ahead to the fight from this point on.")]
        [SerializeField] private float skippableAfter = 1.0f;

        [Header("Sound")]
        [SerializeField] private AudioClip slideSound;
        [SerializeField] private AudioClip slamSound;
        [SerializeField] private AudioClip outSound;

        private float _t;
        private bool _slammed, _leaving, _loaded;
        private float _leaveT;
        private Vector2 _leftHome, _rightHome, _leftPlateHome, _rightPlateHome;
        private float[] _streakSpeed;

        private void Awake()
        {
            int f = Pick(GameSession.FighterIndex, fighterPortraits);
            if (f >= 0)
            {
                leftPortrait.sprite = fighterPortraits[f];
                leftPortrait.preserveAspect = true;
                bool mirror = fighterMirrored != null && f < fighterMirrored.Length && fighterMirrored[f];
                var s = leftPortrait.rectTransform.localScale;
                leftPortrait.rectTransform.localScale = new Vector3(mirror ? -Mathf.Abs(s.x) : Mathf.Abs(s.x), s.y, s.z);
                if (leftName != null) leftName.text = f < fighterNames.Length ? fighterNames[f] : "FIGHTER";
                if (fighterAccents != null && f < fighterAccents.Length)
                {
                    var c = fighterAccents[f];
                    if (leftName != null) leftName.color = c;
                    foreach (var g in leftAccents)
                        if (g != null) g.color = new Color(c.r, c.g, c.b, g.color.a);
                }
            }
            if (leftTag != null) leftTag.text = "OPERATIVE";

            int e = Mathf.Clamp(GameSession.EnemyIndex < 0 ? 0 : GameSession.EnemyIndex, 0, CampaignRoster.Count - 1);
            var rank = CampaignRoster.Ranks[e];
            if (enemyPortraits != null && e < enemyPortraits.Length && enemyPortraits[e] != null)
            {
                rightPortrait.sprite = enemyPortraits[e];
                rightPortrait.preserveAspect = true;
            }
            bool silhouette = enemyIsSilhouette == null || e >= enemyIsSilhouette.Length || enemyIsSilhouette[e];
            rightPortrait.color = silhouette ? Color.black : Color.white;
            if (rightBacklight != null) rightBacklight.enabled = silhouette;
            if (rightName != null) rightName.text = rank.Name;
            string threat = string.IsNullOrEmpty(GameSession.ModeName) ? GameSession.Difficulty.ToString().ToUpperInvariant()
                                                                         : GameSession.ModeName;
            if (rightTag != null) rightTag.text = $"RANK {e + 1:00} / {CampaignRoster.Count:00}    THREAT {threat}";
            if (rightInsignia != null && enemyInsignia != null && e < enemyInsignia.Length) rightInsignia.sprite = enemyInsignia[e];

            _leftHome = leftSide.anchoredPosition;
            _rightHome = rightSide.anchoredPosition;
            if (leftPlate != null) _leftPlateHome = leftPlate.anchoredPosition;
            if (rightPlate != null) _rightPlateHome = rightPlate.anchoredPosition;
            _streakSpeed = new float[(streaksLeft?.Length ?? 0) + (streaksRight?.Length ?? 0)];
            for (int i = 0; i < _streakSpeed.Length; i++) _streakSpeed[i] = Random.Range(1400f, 3200f);
            Layout(0f);
            if (hint != null) hint.enabled = false;
            UiAudio.Play(slideSound, 0.7f);
        }

        /// <summary>The wanted index if it has art, else the first that has.</summary>
        private static int Pick(int wanted, Sprite[] sprites)
        {
            if (sprites == null || sprites.Length == 0) return -1;
            if (wanted >= 0 && wanted < sprites.Length && sprites[wanted] != null) return wanted;
            for (int i = 0; i < sprites.Length; i++)
                if (sprites[i] != null) return i;
            return -1;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 20f);
            _t += dt;
            Layout(dt);

            var kb = Keyboard.current;
            bool skip = _t >= skippableAfter && ((kb != null && kb.anyKey.wasPressedThisFrame) ||
                                                 (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame));
            if (!_leaving && (_t >= holdUntil || skip)) Leave();
            if (hint != null) hint.enabled = !_leaving && _t >= skippableAfter + 0.3f && Mathf.Repeat(_t, 1.1f) < 0.75f;

            if (_leaving)
            {
                _leaveT += dt;
                flash.color = new Color(1f, 1f, 1f, Mathf.Clamp01(_leaveT / 0.12f));
                if (!_loaded && _leaveT >= 0.12f)
                {
                    _loaded = true;
                    SceneLoader.Load(SceneNames.Gameplay);
                }
            }
        }

        private void Leave()
        {
            _leaving = true;
            _leaveT = 0f;
            UiAudio.Play(outSound, 0.8f);
        }

        private static float EaseOut(float k) => 1f - Mathf.Pow(1f - Mathf.Clamp01(k), 3f);

        private void Layout(float dt)
        {
            // Both sides slide in, overshooting a touch.
            float k = EaseOut(_t / slideSeconds);
            leftSide.anchoredPosition = _leftHome + new Vector2(-1400f * (1f - k), 0f);
            rightSide.anchoredPosition = _rightHome + new Vector2(1400f * (1f - k), 0f);

            // VS slams down: huge and transparent to its size, a white flash, the screen shakes.
            float s = (_t - slamAt) / 0.16f;
            if (vs != null)
            {
                float a = Mathf.Clamp01(s);
                vs.localScale = Vector3.one * Mathf.Lerp(3.2f, 1f, EaseOut(s)) *
                                (_t > slamAt + 0.2f ? 1f + 0.015f * Mathf.Sin(_t * 9f) : 1f);
                foreach (var g in vsGraphics)
                    if (g != null)
                    {
                        var c = g.color;
                        c.a = a * (g is Text ? 1f : 0.6f);
                        g.color = c;
                    }
            }
            if (!_slammed && _t >= slamAt + 0.16f)
            {
                _slammed = true;
                UiAudio.Play(slamSound, 1f);
            }
            float since = _t - (slamAt + 0.16f);
            if (!_leaving && flash != null)
                flash.color = new Color(1f, 1f, 1f, since >= 0f ? Mathf.Clamp01(0.85f * (1f - since / 0.3f)) : 0f);
            if (shakeRoot != null)
            {
                float shake = since >= 0f && since < 0.3f ? 16f * (1f - since / 0.3f) : 0f;
                shakeRoot.anchoredPosition = shake > 0f ? Random.insideUnitCircle * shake : Vector2.zero;
            }

            // Name plates rise in.
            float p = EaseOut((_t - platesAt) / 0.3f);
            if (leftPlate != null) leftPlate.anchoredPosition = _leftPlateHome + new Vector2(0f, -220f * (1f - p));
            if (rightPlate != null) rightPlate.anchoredPosition = _rightPlateHome + new Vector2(0f, -220f * (1f - p));

            // Speed streaks race toward the middle on each side.
            int n = 0;
            void Race(RectTransform[] streaks, float dir)
            {
                if (streaks == null) return;
                foreach (var st in streaks)
                {
                    float speed = _streakSpeed[n++];
                    var pos = st.anchoredPosition;
                    pos.x += dir * speed * dt;
                    if (dir > 0f && pos.x > 200f) pos = new Vector2(-1300f, Random.Range(-480f, 480f));
                    if (dir < 0f && pos.x < -200f) pos = new Vector2(1300f, Random.Range(-480f, 480f));
                    st.anchoredPosition = pos;
                }
            }
            Race(streaksLeft, 1f);
            Race(streaksRight, -1f);

            // The silhouette's backlight flickers like a failing lamp behind them.
            if (rightBacklight != null && rightBacklight.enabled)
            {
                var c = rightBacklight.color;
                c.a = 0.55f + 0.15f * Mathf.Sin(_t * 7f) + (Random.value < 0.04f ? -0.3f : 0f);
                rightBacklight.color = c;
            }
        }
    }
}
