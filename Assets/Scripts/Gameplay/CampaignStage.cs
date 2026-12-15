using System.Collections;
using RogueProtocol.Core;
using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>
    /// One campaign stage (Assets/Scenes/Campaign/Stage_N_RANK): what makes the fight against that rank its own.
    /// The arena loads the picked enemy's stage next to itself (see TrainingSetup) and calls <see cref="Begin"/>.
    /// Put the stage's own art, lights and ambience under this object in its scene; until then it tints the
    /// arena in the stage's colour as a placeholder.
    /// Winning (the enemy knocked out) marks the rank defeated, which unlocks the next one: the enemy's KO fall plays,
    /// then a CONTINUE sign comes up at the right of the screen, and the stage ends (back to the campaign screen) when
    /// the player walks off to the right, presses Enter or clicks the sign. Being knocked out: the fighter's death
    /// fall, DEFEATED, and back to the campaign screen.
    /// </summary>
    public class CampaignStage : MonoBehaviour
    {
        [Tooltip("Which enemy this stage is for (index into CampaignRoster.Ranks: 0 = GRUNT ... 7 = GENERAL).")]
        [SerializeField] private int rankIndex;

        [Header("The stage's own place (replaces the training room)")]
        [Tooltip("Full-screen background art. Set: the training room's art and its light effects are hidden.")]
        [SerializeField] private Sprite background;
        [Tooltip("0: the art fills the screen by cropping its sides. Up to 1: it is squeezed sideways to show more of the width (no bars).")]
        [Range(0f, 1f)] [SerializeField] private float backgroundFit = 0f;
        [Tooltip("Looping ambience. Set: plays instead of the training room's hum.")]
        [SerializeField] private AudioClip ambience;
        [Range(0f, 1f)] [SerializeField] private float ambienceVolume = 0.35f;
        [Tooltip("A boss's own theme: loops through the fight in place of the campaign's shuffled songs.")]
        [SerializeField] private AudioClip bossMusic;
        [Range(0f, 1f)] [SerializeField] private float bossMusicVolume = 0.5f;

        [Header("The last stage: the campaign's victory screen")]
        [Tooltip("Winning this stage plays the victory sequence (VictorySequence) in place of the CONTINUE sign, then returns to the main menu.")]
        [SerializeField] private bool endsCampaign;
        [SerializeField] private AudioClip victoryMusic;
        [Range(0f, 1f)] [SerializeField] private float victoryMusicVolume = 0.5f;
        [SerializeField] private Font victoryFont;
        [Tooltip("The final title card's picture (empty: the stage background).")]
        [SerializeField] private Sprite victoryArt;

        [Header("The enemy (empty: the hologram training dummy stands in)")]
        [SerializeField] private string enemyName = "";
        [Tooltip("The enemy's idle loop, facing right (made by Tools/grunt_enemy_frames.py + make_grunt_enemy_frames.py).")]
        [SerializeField] private Sprite[] enemyIdle;
        [SerializeField] private float enemyIdleFps = 30f;
        [Tooltip("The enemy's moveset (run, jump, crouch, crouch-walk), from the same tools. Empty: it stands its ground.")]
        [SerializeField] private EnemyMoves enemyMoves;
        [Tooltip("The enemy's KO fall, facing right (Tools/grunt_enemy_frames.py death + make_death_frames.py). Empty: he dims.")]
        [SerializeField] private Sprite[] enemyDeath;
        [SerializeField] private float enemyDeathFps = 30f;

        [Header("Rounds (VOID CAESAR)")]
        [Tooltip("How many times the enemy has to be knocked out. Between rounds he gets back up and both have full health again.")]
        [Min(1)] [SerializeField] private int rounds = 1;
        [Tooltip("Every hit on the enemy does its damage x this. Below 1: he takes less.")]
        [Range(0.1f, 1f)] [SerializeField] private float enemyDamageTaken = 1f;
        [Tooltip("The round he starts using his ranged attacks in (the enemy moves' Ranged list).")]
        [Min(1)] [SerializeField] private int rangedFromRound = 2;
        [Tooltip("Getting back up after the KO fall, facing right (Tools/enemy_frames.py rise + make_death_frames.py).")]
        [SerializeField] private Sprite[] enemyRise;
        [SerializeField] private float enemyRiseFps = 30f;
        [Tooltip("Knocked out with a round to go: how long he lies there before he starts to get up.")]
        [SerializeField] private float lyingPause = 0.8f;
        [SerializeField] private AudioClip fightSound;

        [Header("Placeholder look (until the stage has its own art)")]
        [SerializeField] private Color tint = new Color(0.3f, 0.9f, 0.6f);
        [Range(0f, 1f)] [SerializeField] private float tintStrength = 0.07f; // UI and sprites blend in linear space here: a little goes a long way
        [Tooltip("Unlit sprite material: the arena has no 2D lights.")]
        [SerializeField] private Material material;
        [Tooltip("Draw order of the tint: above the arena background and its ambience, under the fighters.")]
        [SerializeField] private int sortingOrder = -50;

        [Header("End of the fight")]
        [SerializeField] private float returnDelay = 2.5f;
        [Tooltip("Knocked out: after the fighter's death fall, a beat before DEFEATED comes up.")]
        [SerializeField] private float defeatedPause = 0.35f;
        [Tooltip("Won: after the enemy's KO fall, a beat before the CONTINUE sign comes up.")]
        [SerializeField] private float continuePause = 0.5f;

        /// <summary>The stage has its own sound: the training room's hum stays off.</summary>
        public bool HasAmbience => ambience != null;
        private string RankName =>
            rankIndex >= 0 && rankIndex < CampaignRoster.Count ? CampaignRoster.Ranks[rankIndex].Name : "TARGET";

        /// <summary>
        /// The fight HUD's name for the enemy: "RANK - NAME" (GRUNT - ARNOLD) once the roster names them, as on the VS
        /// screen; until then this stage's enemy name, or the rank.
        /// </summary>
        private string HudName
        {
            get
            {
                if (rankIndex >= 0 && rankIndex < CampaignRoster.Count && !string.IsNullOrEmpty(CampaignRoster.Ranks[rankIndex].Fighter))
                    return $"{CampaignRoster.Ranks[rankIndex].Name} - {CampaignRoster.Ranks[rankIndex].Fighter}";
                return string.IsNullOrEmpty(enemyName) ? RankName : enemyName;
            }
        }

        private TrainingHud _hud;
        private TrainingFighter _fighter;
        private TrainingDummy _enemy;
        private int _round = 1;
        private bool _over, _leaving;
        private int _livesLeft = -1;        // after losing a fight (-1: not played with lives)

        /// <summary>
        /// Play pressed with a stage scene open: it has no camera or fighters of its own (the arena loads it), so
        /// open the arena with this stage instead of showing "No cameras rendering".
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void PlayedOnItsOwn()
        {
            string opened = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            for (int i = 0; i < CampaignRoster.Count; i++)
            {
                if (opened != CampaignRoster.StageScene(i)) continue;
                GameSession.GameType = GameType.Campaign;
                GameSession.EnemyIndex = i;
                GameSession.EnemyName = CampaignRoster.Ranks[i].Name;
                UnityEngine.SceneManagement.SceneManager.LoadScene(SceneNames.Gameplay);
                return;
            }
        }

        /// <summary>Connect the stage to the fight: the loaded fighter kit (player and enemy) and the HUD.</summary>
        public void Begin(GameObject kitRoot, TrainingHud hud)
        {
            _hud = hud;
            if (background != null) ReplaceBackground();
            if (HasAmbience) StartAmbience();
            if (bossMusic != null) StartBossMusic();
            if (tintStrength > 0f && background == null) CreateTint();     // a placeholder: not over the stage's own art
            if (hud != null && CampaignRoster.UsesLives) hud.SetLives(CampaignRoster.Lives, CampaignRoster.MaxLives);
            if (kitRoot == null) return;

            _fighter = kitRoot.GetComponentInChildren<TrainingFighter>(true);
            var enemy = _enemy = kitRoot.GetComponentInChildren<TrainingDummy>(true);
            if (enemy != null && enemyIdle != null && enemyIdle.Length > 0)
            {
                enemy.BecomeEnemy(enemyIdle, enemyIdleFps, enemyMoves);
                if (enemyDeath != null && enemyDeath.Length > 0) enemy.SetDeath(enemyDeath, enemyDeathFps);
                if (hud != null) hud.SetDummyName(HudName);
            }
            if (enemy != null)
            {
                enemy.DamageTaken = enemyDamageTaken;
                enemy.UsesRanged = _round >= rangedFromRound;
                enemy.SetRise(enemyRise, enemyRiseFps);
                enemy.KnockedOut += () =>
                {
                    if (_round < rounds) StartCoroutine(NextRound());
                    else End(true, enemy.HeadPosition());
                };
            }
            if (_fighter != null) _fighter.KnockedOut += () => End(false, _fighter.HeadPosition());
        }

        private static readonly Color RoundColor = new Color(0.85f, 0.95f, 1f), FightColor = new Color(1f, 0.3f, 0.4f);

        /// <summary>A fight with rounds says so once the intro is over and the player can move.</summary>
        private IEnumerator Start()
        {
            if (rounds < 2 || _hud == null || _fighter == null) yield break;
            for (float t = 0f; !_fighter.InputLocked && t < 2f; t += Time.deltaTime) yield return null;   // the intro takes over
            while (_fighter.InputLocked) yield return null;
            if (!_over) _hud.Banner("ROUND 1", RoundColor, seconds: 1.1f);
        }

        /// <summary>
        /// The enemy is down with a round to go: he lies there, gets back up as his health refills, then ROUND 2, FIGHT!
        /// with the player's health full again too.
        /// </summary>
        private IEnumerator NextRound()
        {
            _round++;
            yield return new WaitForSeconds(_enemy.DeathSeconds + lyingPause);
            if (_over) yield break;
            _enemy.UsesRanged = _round >= rangedFromRound;
            _enemy.Rise();
            while (_enemy.Rising) yield return null;
            if (_over || _fighter == null) yield break;
            _fighter.InputLocked = true;                // neither can fight until FIGHT!
            _fighter.Refill();
            if (_hud != null) _hud.Banner($"ROUND {_round}", RoundColor, seconds: 1.2f);
            yield return new WaitForSeconds(1.25f);
            if (_hud != null) _hud.Banner("FIGHT!", FightColor, seconds: 0.6f);
            if (fightSound != null) RogueProtocol.Audio.UiAudio.Play(fightSound, 0.6f);
            yield return new WaitForSeconds(0.3f);
            _fighter.InputLocked = false;
        }

        private void End(bool won, Vector3 at)
        {
            if (_over) return;
            _over = true;
            if (!won)
            {
                if (_fighter != null) _fighter.InputLocked = true;
                // Taken at the knockout, so leaving early doesn't save it.
                if (CampaignRoster.UsesLives)
                {
                    _livesLeft = CampaignRoster.LoseLife();
                    if (_hud != null) _hud.SetLives(_livesLeft, CampaignRoster.MaxLives);
                }
                StartCoroutine(Defeated());
                return;
            }
            CampaignRoster.MarkDefeated(rankIndex);
            if (_hud != null)
                _hud.Popup($"{RankName} ELIMINATED", at + Vector3.up * 1.6f, new Color(0.25f, 0.95f, 0.7f), 60);
            StartCoroutine(Won());
        }

        /// <summary>
        /// Won: the enemy's KO fall plays out (the player can still move), then the CONTINUE sign; the stage ends when
        /// the player walks off to the right, presses Enter or clicks it.
        /// </summary>
        private IEnumerator Won()
        {
            yield return new WaitForSeconds((_enemy != null ? _enemy.DeathSeconds : 0f) + continuePause);
            if (endsCampaign)
            {
                if (_fighter != null) _fighter.InputLocked = true;
                if (victoryMusic != null) PlayStageMusic(victoryMusic, victoryMusicVolume);
                RogueProtocol.UI.VictorySequence.Begin(victoryFont, background, () =>
                {
                    _leaving = true;
                    SceneLoader.Load(SceneNames.MainMenu);
                }, victoryArt);
                yield break;
            }
            if (_hud != null) _hud.ShowContinue(Leave);
            else Leave();
            while (!_leaving)
            {
                if (_fighter != null && _fighter.Grounded && _fighter.Position.x >= _fighter.ArenaRight - 0.05f) Leave();
                yield return null;
            }
        }

        private void Leave()
        {
            if (_leaving) return;
            _leaving = true;
            if (_fighter != null) _fighter.InputLocked = true;
            SceneLoader.Load(SceneNames.Campaign);
        }

        /// <summary>Knocked out: the fighter's death fall plays out, then DEFEATED, then back to the campaign.</summary>
        private IEnumerator Defeated()
        {
            float fall = _fighter != null ? _fighter.DeathSeconds : 0f;
            // The fall starts once he is on the ground (knocked out mid-jump, he lands first).
            float wait = 0f;
            while (_fighter != null && !_fighter.Grounded && wait < 2f) { wait += Time.deltaTime; yield return null; }
            yield return new WaitForSeconds(fall + defeatedPause);
            if (_hud != null)
                _hud.Banner(_livesLeft == 0 ? "GAME OVER" : "DEFEATED", new Color(1f, 0.22f, 0.3f), under: LivesMessage());
            yield return ReturnToCampaign();
        }

        /// <summary>Under DEFEATED: the lives left and who comes next (null when played without lives).</summary>
        private string LivesMessage()
        {
            if (_livesLeft < 0) return null;
            if (_livesLeft == 0) return $"NO LIVES LEFT  //  START AGAIN FROM {CampaignRoster.Ranks[0].Name}";
            // On Hard the loss goes back one enemy; otherwise it's this one again.
            string next = CampaignRoster.LossGoesBack ? CampaignRoster.Ranks[CampaignRoster.NextTarget].Name : RankName;
            return $"{_livesLeft} {(_livesLeft == 1 ? "LIFE" : "LIVES")} LEFT  //  NEXT FIGHT: {next}";
        }

        private IEnumerator ReturnToCampaign()
        {
            yield return new WaitForSecondsRealtime(returnDelay);
            SceneLoader.Load(SceneNames.Campaign);
        }

        /// <summary>The stage art in place of the training room, filling the camera (cropping, not stretching).</summary>
        private void ReplaceBackground()
        {
            // The arena scene's own background and its glowing signs/lights belong to the training room.
            foreach (var name in new[] { "ArenaBackground", "ArenaAmbience" })
            {
                var go = GameObject.Find(name);
                if (go != null) go.SetActive(false);
            }

            var (centre, width, height) = CameraView();
            var sr = new GameObject("StageBackground").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.transform.position = new Vector3(centre.x, centre.y, 0f);
            var size = background.bounds.size;
            float cover = Mathf.Max(width / size.x, height / size.y) * 1.06f; // a little extra for camera shake
            float coverX = Mathf.Lerp(cover, Mathf.Min(cover, width / size.x * 1.06f), backgroundFit);
            sr.transform.localScale = new Vector3(coverX, cover, 1f);
            sr.sprite = background;
            sr.sortingOrder = -100;                     // where the arena's background was
            if (material != null) sr.sharedMaterial = material;
        }

        private GameObject _ownMusic;

        /// <summary>The boss theme: through the campaign's music player (so it also follows the Music setting and
        /// the shuffle resumes afterwards); on its own when the arena was opened without it.</summary>
        private void StartBossMusic() => PlayStageMusic(bossMusic, bossMusicVolume);

        private void PlayStageMusic(AudioClip clip, float level)
        {
            if (RogueProtocol.Audio.CampaignMusic.PlayBoss(clip, level)) return;
            if (_ownMusic != null) Destroy(_ownMusic);
            // The stage may still be switched off (Begin runs before it is); playOnAwake starts it once it is live.
            _ownMusic = new GameObject("StageMusic");
            _ownMusic.transform.SetParent(transform, false);
            var src = _ownMusic.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = true;
            src.spatialBlend = 0f;
            src.volume = level * RogueProtocol.Core.GameSettings.MusicVolume;
        }

        private void OnDestroy() => RogueProtocol.Audio.CampaignMusic.EndBoss();

        private void StartAmbience()
        {
            var go = new GameObject("StageAmbience");
            go.SetActive(false);                        // configure before its Awake reads the clip
            go.transform.SetParent(transform, false);
            go.AddComponent<AudioSource>();
            go.AddComponent<RogueProtocol.Audio.AmbientLoop>().Configure(ambience, ambienceVolume);
            go.SetActive(true);
        }

        private static (Vector2 centre, float width, float height) CameraView()
        {
            var cam = Camera.main;
            float height = cam != null && cam.orthographic ? cam.orthographicSize * 2f : 20f;
            float width = height * (cam != null ? cam.aspect : 16f / 9f);
            Vector2 centre = cam != null ? (Vector2)cam.transform.position : Vector2.zero;
            return (centre, width, height);
        }

        /// <summary>A full-screen wash of the stage colour over the arena.</summary>
        private void CreateTint()
        {
            var (centre, width, height) = CameraView();

            var tex = Texture2D.whiteTexture;
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            var sr = new GameObject("StageTint").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.transform.position = new Vector3(centre.x, centre.y, 0f);
            sr.transform.localScale = new Vector3(width * 1.5f, height * 1.5f, 1f); // room for camera shake
            sr.sprite = sprite;
            sr.color = new Color(tint.r, tint.g, tint.b, tintStrength);
            sr.sortingOrder = sortingOrder;
            if (material != null) sr.sharedMaterial = material;
        }
    }
}
