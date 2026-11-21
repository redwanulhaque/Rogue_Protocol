using RogueProtocol.Audio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Opening animation for the title screen, timed to the music (100 BPM, a beat every 0.6 s):
    ///   0.0 - 5.4  boot screen: terminal lines type out one per couple of beats, then the red
    ///              ROGUE PROTOCOL warning types in and blinks
    ///   5.4 - 7.2  data corruption: glitch cut to black, a beat of silence, then the music starts
    ///              and bursts of shifted, colour-split slices of the city flash through the black
    ///   7.2 - 12.0 city reveal: the city breaks through, the corruption settles until the picture
    ///              locks in (9.0), while the view pulls back out of a blur, the city brightens
    ///              and the neon signs switch on one by one
    ///   12.0 - 13.8 the title powers on through the fog like a neon tube, then YEAR 2099,
    ///              then the menu, which becomes clickable at the end
    /// Plays once per session; any key, click or tap skips it. Everything is driven from one
    /// timeline function (<see cref="Apply"/>), so skipping is just jumping to the end.
    /// </summary>
    public class IntroSequence : MonoBehaviour
    {
        [Header("Boot screen")]
        [SerializeField] private CanvasGroup boot;
        [SerializeField] private Text[] bootLines;

        [Header("City reveal")]
        [SerializeField] private IntroAnimator animator;
        [SerializeField] private float startZoom = 1.4f;
        [SerializeField] private Graphic blurOverlay;
        [SerializeField] private Graphic darkOverlay;
        [SerializeField] private NeonFlicker[] signs;

        [Header("Title power-on")]
        [SerializeField] private Graphic titleCover;
        [SerializeField] private Graphic yearCover;
        [SerializeField] private Graphic menuCover;
        [SerializeField] private SignGlitch titleGlitch;
        [SerializeField] private Graphic titleFlash;

        [Header("Sound")]
        [SerializeField] private AudioClip typeClick;
        [SerializeField] private AudioClip bootBeep;
        [SerializeField] private AudioClip glitchHit;
        [SerializeField] private AudioClip revealBoom;
        [SerializeField] private AudioClip neonPowerOn;

        [Tooltip("Invisible full-screen image that blocks clicks until the menu is ready.")]
        [SerializeField] private Graphic inputBlocker;

        // Timeline (seconds), on the beat.
        private const float BootEnd = 5.4f;
        // Glitch-in. The music starts with the first corruption; from there on it's all on its beat.
        private const float GlitchStart = 6.0f;    // music + first burst, after a beat of black
        private const float BreakIn = 7.2f;        // the city breaks through the black
        private const float LockIn = 9.0f;         // corruption has settled; picture locks in
        private const float MusicFadeIn = 0.6f;
        // Bursts of corruption flashing through the black before the break-in (start, end).
        private static readonly Vector2[] Bursts =
        {
            new Vector2(6.0f, 6.12f), new Vector2(6.3f, 6.4f), new Vector2(6.6f, 6.78f), new Vector2(6.9f, 7.2f)
        };
        private const int SliceCount = 16;
        private const int BlockCount = 14;
        private const int TileCount = 10;
        private const int TextCount = 7;
        private static readonly string[] DataFragments =
        {
            "0x7F3A::SEGFAULT", "ERR_NEURAL_SYNC", "ROGUE.EXE", "// BREACH //", "0xDEADC0DE",
            "MEM CORRUPT @4B2F", "SIGNAL LOST", "01101001 10010110", "[REDACTED]", "OVERRIDE ACCEPTED",
            "BIO-LINK: UNSTABLE", "#@%&$!?", "CHECKSUM FAIL", "NODE 7-B OFFLINE", ">> INJECT PAYLOAD"
        };
        private static readonly Color[] BlockColors =
        {
            new Color(0.2f, 1f, 1f), new Color(1f, 0.2f, 0.75f), Color.white, Color.black, new Color(0.1f, 0.1f, 0.2f)
        };
        // Reveal
        private const float ZoomEnd = 12.0f;
        private const float BlurStart = 7.4f;
        private const float BlurEnd = 11.0f;
        private const float DarkEnd = 11.6f;
        private const float SignsStart = 9.0f;
        private const float SignsSpacing = 0.3f;
        // Title
        private const float TitleStart = 12.0f;
        private const float YearStart = 12.6f;
        private const float MenuStart = 12.9f;
        private const float End = 13.8f;

        // Boot screen: when each line starts typing (the last one is the warning), on the beat.
        private static readonly float[] LineStarts = { 0.3f, 1.2f, 2.4f, 3.6f };
        private const float TypeCharsPerSecond = 45f;

        // Neon-tube start-up for the title: cover alpha per step (1 = title hidden).
        private static readonly float[] TitleFlicker = { 0, 1, 1, 0, 1, 0, 0, 1, 0, 0, 0, 0 };
        private const float TitleFlickerStep = 0.05f;

        private static bool _playedThisSession;

        // The project has domain reload disabled (Enter Play Mode Options), so statics survive
        // between Play sessions in the editor. Reset here so the opening plays on every Play.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _playedThisSession = false;

        private string[] _lineText;
        private float _start;
        private bool _running;
        private int _signsOn;
        private bool _titleGlitched;

        // Sound cue state
        private float[] _lineStart;
        private bool[] _lineBegun;
        private int _clicks;
        private bool _cutPlayed, _neonPlayed, _musicStarted, _breakPlayed, _lockPlayed;
        private int _burstsPlayed;

        // Glitch-in layer, built at runtime (see BuildGlitchIn).
        private GameObject _glitch;
        private RectTransform _art, _mirror;
        private Rect _artUV;
        private Image _glitchCover, _glitchFlash;
        private RawImage[] _slices, _ghosts, _tiles;
        private RawImage _chromaA, _chromaB;
        private Image[] _blocks;
        private Text[] _texts;
        private Image _rollBar;
        private float _nextShuffle, _nextCrackle;
        private Vector2 _shake, _appliedShake, _shakenPosition;

        private void Awake()
        {
            _lineText = new string[bootLines != null ? bootLines.Length : 0];
            for (int i = 0; i < _lineText.Length; i++) _lineText[i] = bootLines[i].text;

            _lineStart = new float[_lineText.Length];
            _lineBegun = new bool[_lineText.Length];
            for (int i = 0; i < _lineText.Length; i++) _lineStart[i] = LineStart(i, _lineText.Length);

            BuildGlitchIn();

            // The opening starts the music itself, with the glitch-in.
            if (!_playedThisSession) MenuMusic.Hold();
        }

        /// <summary>Start time of line i; the last line (the warning) always uses the last slot.</summary>
        private static float LineStart(int i, int count)
        {
            if (i == count - 1) return LineStarts[LineStarts.Length - 1];
            return i < LineStarts.Length - 1 ? LineStarts[i] : LineStarts[LineStarts.Length - 2];
        }

        private void Start()
        {
            if (_playedThisSession)
            {
                Finish();
                return;
            }
            _playedThisSession = true;
            _running = true;
            _start = Time.unscaledTime;
            foreach (var s in signs) if (s != null) s.SetOff();
            Apply(0f);
        }

        private void Update()
        {
            if (!_running) return;
            float t = Time.unscaledTime - _start;
            if (t >= End)
            {
                Finish();
                return;
            }
            if (SkipPressed())
            {
                UiAudio.StopAll(); // cut the opening's sounds along with its visuals
                Finish();
                return;
            }
            Apply(t);
            PlayCues(t);
        }

        /// <summary>Fires each sound once when the timeline passes its moment.</summary>
        private void PlayCues(float t)
        {
            int typed = 0;
            for (int i = 0; i < _lineText.Length; i++)
            {
                bool warning = i == _lineText.Length - 1;
                if (!_lineBegun[i] && t >= _lineStart[i])
                {
                    _lineBegun[i] = true;
                    if (warning) UiAudio.Play(glitchHit, 0.55f);
                    else UiAudio.Play(bootBeep, 0.22f);
                }
                if (!warning)
                    typed += Mathf.Clamp(Mathf.FloorToInt((t - _lineStart[i]) * TypeCharsPerSecond), 0, _lineText[i].Length);
            }
            // A key click every few characters (every character would be a buzz at this speed).
            if (typed / 3 > _clicks)
            {
                _clicks = typed / 3;
                UiAudio.Play(typeClick, 0.3f, Random.Range(0.85f, 1.25f));
            }

            if (!_cutPlayed && t >= BootEnd)
            {
                _cutPlayed = true;
                UiAudio.Play(glitchHit, 0.75f, 0.9f);
            }
            if (!_musicStarted && t >= GlitchStart)
            {
                _musicStarted = true;
                MenuMusic.Release(MusicFadeIn);
            }
            // A glitch crackle on each burst, louder as more of the city gets through.
            while (_burstsPlayed < Bursts.Length && t >= Bursts[_burstsPlayed].x)
            {
                UiAudio.Play(glitchHit, 0.3f + 0.1f * _burstsPlayed, Random.Range(0.95f, 1.35f));
                _burstsPlayed++;
            }
            if (!_breakPlayed && t >= BreakIn)
            {
                _breakPlayed = true;
                UiAudio.Play(glitchHit, 0.6f, 0.8f);
            }
            if (!_lockPlayed && t >= LockIn)
            {
                _lockPlayed = true;
                UiAudio.Play(bootBeep, 0.4f, 1.5f);
            }
            if (!_neonPlayed && t >= TitleStart)
            {
                _neonPlayed = true;
                UiAudio.Play(neonPowerOn, 0.7f);
            }
        }

        private static bool SkipPressed()
        {
            return (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
                || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                || (Gamepad.current != null && (Gamepad.current.startButton.wasPressedThisFrame
                                                || Gamepad.current.buttonSouth.wasPressedThisFrame))
                || (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame);
        }

        private void Apply(float t)
        {
            ApplyBoot(t);

            // --- reveal ---
            float zoom = Mathf.Lerp(startZoom, 1f, EaseOutCubic(Progress(t, BreakIn, ZoomEnd)));
            if (animator != null) animator.SequenceZoom = zoom;
            SetAlpha(blurOverlay, 1f - Smooth(Progress(t, BlurStart, BlurEnd)));
            SetAlpha(darkOverlay, 0.75f * (1f - Smooth(Progress(t, BreakIn, DarkEnd))));
            ApplyGlitchIn(t);

            while (_signsOn < signs.Length && t >= SignsStart + _signsOn * SignsSpacing)
            {
                if (signs[_signsOn] != null) signs[_signsOn].PowerOn(Random.Range(0.25f, 0.5f));
                _signsOn++;
            }

            // --- title ---
            int step = Mathf.FloorToInt((t - TitleStart) / TitleFlickerStep);
            float cover = step < 0 ? 1f : step >= TitleFlicker.Length ? 0f : TitleFlicker[step];
            SetAlpha(titleCover, cover);
            if (!_titleGlitched && t >= TitleStart + 0.1f)
            {
                _titleGlitched = true;
                if (titleGlitch != null) titleGlitch.Burst(0.35f);
            }
            float flashAge = t - (TitleStart + TitleFlicker.Length * TitleFlickerStep * 0.5f);
            SetAlpha(titleFlash, flashAge < 0f ? 0f : 0.55f * Mathf.Exp(-flashAge * 4f));

            SetAlpha(yearCover, 1f - Smooth(Progress(t, YearStart, YearStart + 0.4f)));
            SetAlpha(menuCover, 1f - Smooth(Progress(t, MenuStart, MenuStart + 0.6f)));
        }

        /// <summary>
        /// Data-corruption glitch-in between the boot screen and the city. Before the break-in,
        /// short bursts of shifted, colour-split slices of the city flash through the black;
        /// at the break-in the black drops away and the corruption settles until the picture
        /// locks into place with a flash. On top: screen shake, a full-frame colour split,
        /// displaced macro-blocks, corrupted data text and a rolling interference bar.
        /// </summary>
        private void ApplyGlitchIn(float t)
        {
            if (_glitch == null || !_glitch.activeSelf) return;
            if (t >= LockIn + 0.6f)
            {
                ClearShake();
                _glitch.SetActive(false);
                return;
            }

            // amount: how badly corrupted (offsets); coverage: share of slices showing.
            float amount, coverage, cover;
            int burst = -1;
            if (t < GlitchStart)
            {
                amount = 0f; coverage = 0f; cover = 1f;
            }
            else if (t < BreakIn)
            {
                burst = BurstIndex(t);
                amount = 1f;
                coverage = burst < 0 ? 0f : 0.2f + 0.12f * burst; // each burst lets more through
                cover = 1f;
            }
            else
            {
                float p = Progress(t, BreakIn, LockIn);
                amount = Mathf.Pow(1f - p, 1.5f);
                coverage = amount;
                // The black stutters away over the first half-beat of the break-in.
                cover = t < BreakIn + 0.3f && Mathf.FloorToInt((t - BreakIn) / 0.05f) % 2 == 0 ? 1f : 0f;
                if (t >= LockIn - 0.12f && t < LockIn) { amount = 0.6f; coverage = 0.8f; } // last jolt
            }

            SetAlpha(_glitchCover, cover);
            float flashAge = t - LockIn;
            SetAlpha(_glitchFlash, flashAge < 0f ? 0f : 0.35f * Mathf.Exp(-flashAge * 6f));

            // Interference bar rolling down the screen.
            float y = 1.1f - Mathf.Repeat((t - GlitchStart) * 0.9f, 1f) * 1.25f;
            Stretch(_rollBar.rectTransform, new Vector2(0f, y - 0.03f), new Vector2(1f, y + 0.03f));
            SetAlpha(_rollBar, t < BreakIn ? (burst >= 0 ? 0.2f : 0f) : 0.16f * amount);

            if (coverage <= 0f)
            {
                HideCorruption();
            }
            else if (Time.unscaledTime >= _nextShuffle)
            {
                _nextShuffle = Time.unscaledTime + Random.Range(0.035f, 0.08f); // jumpy, not smooth
                ShuffleCorruption(amount, coverage);

                // Stuttering crackles while it settles.
                if (t > BreakIn + 0.3f && t < LockIn && Time.unscaledTime >= _nextCrackle
                    && Random.value < amount * 0.6f)
                {
                    _nextCrackle = Time.unscaledTime + 0.15f;
                    UiAudio.Play(glitchHit, 0.05f + 0.2f * amount, Random.Range(1.2f, 1.8f));
                }
            }
        }

        /// <summary>
        /// Screen shake, applied after the IntroAnimator has placed the artwork this frame, and
        /// the slice layer following the artwork (zoom, drift and shake).
        /// </summary>
        private void LateUpdate()
        {
            if (!_running || _glitch == null || !_glitch.activeSelf || _art == null) return;
            float t = Time.unscaledTime - _start;

            // If nothing moved the artwork since last frame, take last frame's shake off first.
            if (_art.anchoredPosition == _shakenPosition) _art.anchoredPosition -= _appliedShake;
            float kick = t >= BreakIn ? 45f * Mathf.Exp(-(t - BreakIn) * 6f) : 0f;
            _appliedShake = _shake + Random.insideUnitCircle * kick;
            _art.anchoredPosition += _appliedShake;
            _shakenPosition = _art.anchoredPosition;

            _mirror.anchorMin = _art.anchorMin;
            _mirror.anchorMax = _art.anchorMax;
            _mirror.pivot = _art.pivot;
            _mirror.anchoredPosition = _art.anchoredPosition;
            _mirror.sizeDelta = _art.sizeDelta;
            _mirror.localScale = _art.localScale;
        }

        private void ClearShake()
        {
            if (_art != null && _art.anchoredPosition == _shakenPosition) _art.anchoredPosition -= _appliedShake;
            _appliedShake = _shake = Vector2.zero;
        }

        private static int BurstIndex(float t)
        {
            for (int i = 0; i < Bursts.Length; i++)
                if (t >= Bursts[i].x && t < Bursts[i].y) return i;
            return -1;
        }

        private void HideCorruption()
        {
            for (int i = 0; i < _slices.Length; i++) _slices[i].enabled = _ghosts[i].enabled = false;
            foreach (var b in _blocks) b.enabled = false;
            foreach (var tile in _tiles) tile.enabled = false;
            foreach (var text in _texts) text.enabled = false;
            _chromaA.enabled = _chromaB.enabled = false;
            _shake = Vector2.zero;
            _nextShuffle = 0f;
        }

        private void ShuffleCorruption(float amount, float coverage)
        {
            float width = _mirror.rect.width;
            float aspect = _mirror.rect.width / Mathf.Max(_mirror.rect.height, 1f);

            _shake = Random.insideUnitCircle * (4f + 14f * amount);

            // Whole-frame colour split: cyan and magenta copies pulled apart.
            float chroma = Mathf.Lerp(6f, 36f, amount) * Random.Range(0.6f, 1.4f);
            float chromaAlpha = 0.18f + 0.15f * amount;
            _chromaA.enabled = _chromaB.enabled = true;
            _chromaA.rectTransform.offsetMin = _chromaA.rectTransform.offsetMax = new Vector2(chroma, 0f);
            _chromaB.rectTransform.offsetMin = _chromaB.rectTransform.offsetMax = new Vector2(-chroma, Random.Range(-4f, 4f));
            _chromaA.color = new Color(0.2f, 1f, 1f, chromaAlpha);
            _chromaB.color = new Color(1f, 0.2f, 0.75f, chromaAlpha);

            // Torn horizontal slices, each with a colour-split ghost.
            for (int i = 0; i < _slices.Length; i++)
            {
                bool show = Random.value < coverage;
                _slices[i].enabled = _ghosts[i].enabled = show;
                if (!show) continue;
                float h = Random.Range(0.02f, 0.12f);
                float y = Random.Range(0f, 1f - h);
                float shift = Random.Range(-1f, 1f) * amount * 0.25f * width;
                float split = (Random.value < 0.5f ? -1f : 1f) * Mathf.Lerp(6f, 40f, amount);
                PlaceSlice(_slices[i], y, h, shift, new Color(0.95f, 0.95f, 1f, 1f));
                PlaceSlice(_ghosts[i], y, h, shift + split,
                    Random.value < 0.5f ? new Color(0.2f, 1f, 1f, 0.6f) : new Color(1f, 0.2f, 0.75f, 0.6f));
            }

            // Macro-blocks: square tiles showing the wrong part of the picture.
            foreach (var tile in _tiles)
            {
                tile.enabled = Random.value < coverage * amount * 0.8f;
                if (!tile.enabled) continue;
                float w = Random.Range(0.03f, 0.09f), h = w * aspect;
                var min = new Vector2(Random.Range(0f, 1f - w), Random.Range(0f, 1f - h));
                Stretch(tile.rectTransform, min, min + new Vector2(w, h));
                var src = new Vector2(Mathf.Clamp(min.x + Random.Range(-0.15f, 0.15f), 0f, 1f - w),
                                      Mathf.Clamp(min.y + Random.Range(-0.15f, 0.15f), 0f, 1f - h));
                tile.uvRect = new Rect(_artUV.x + src.x * _artUV.width, _artUV.y + src.y * _artUV.height,
                                       w * _artUV.width, h * _artUV.height);
                tile.color = Random.value < 0.7f ? Color.white : new Color(0.5f, 1f, 1f);
            }

            // Solid corrupted blocks.
            foreach (var b in _blocks)
            {
                b.enabled = Random.value < coverage * amount;
                if (!b.enabled) continue;
                float w = Random.Range(0.02f, 0.25f), h = Random.Range(0.005f, 0.04f);
                var min = new Vector2(Random.Range(0f, 1f - w), Random.Range(0f, 1f - h));
                Stretch(b.rectTransform, min, min + new Vector2(w, h));
                var c = BlockColors[Random.Range(0, BlockColors.Length)];
                c.a = Random.Range(0.4f, 0.9f);
                b.color = c;
            }

            // Corrupted data text.
            foreach (var text in _texts)
            {
                text.enabled = Random.value < coverage * (0.25f + 0.35f * amount);
                if (!text.enabled) continue;
                text.text = DataFragments[Random.Range(0, DataFragments.Length)];
                text.fontSize = Random.Range(20, 34);
                var c = BlockColors[Random.Range(0, 3)]; // cyan, magenta, white
                if (Random.value < 0.25f) c = new Color(1f, 0.22f, 0.32f); // the boot screen's warning red
                c.a = Random.Range(0.6f, 1f);
                text.color = c;
                var rt = text.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(Random.Range(0.02f, 0.8f), Random.Range(0.05f, 0.95f));
                rt.anchoredPosition = Vector2.zero;
            }
        }

        private void PlaceSlice(RawImage raw, float y, float h, float shift, Color color)
        {
            var rt = raw.rectTransform;
            rt.anchorMin = new Vector2(0f, y);
            rt.anchorMax = new Vector2(1f, y + h);
            rt.offsetMin = rt.offsetMax = new Vector2(shift, 0f);
            raw.uvRect = new Rect(_artUV.x, _artUV.y + y * _artUV.height, _artUV.width, h * _artUV.height);
            raw.color = color;
        }

        /// <summary>
        /// Builds the glitch-in layer just under the boot screen: a black cover, colour-split
        /// copies, slices and macro-blocks of the city art, corrupted blocks and text, an
        /// interference bar and a flash. Built at runtime so the scene needs no extra setup.
        /// </summary>
        private void BuildGlitchIn()
        {
            if (boot == null || darkOverlay == null) return;
            _art = darkOverlay.transform.parent as RectTransform;
            var artImage = _art != null ? _art.GetComponent<Image>() : null;
            if (artImage == null || artImage.sprite == null) return;
            var sprite = artImage.sprite;
            var tex = sprite.texture;
            var tr = sprite.textureRect;
            _artUV = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);

            _glitch = new GameObject("GlitchIn", typeof(RectTransform));
            _glitch.transform.SetParent(boot.transform.parent, false);
            _glitch.transform.SetSiblingIndex(boot.transform.GetSiblingIndex());
            Stretch((RectTransform)_glitch.transform, Vector2.zero, Vector2.one);

            _glitchCover = MakeImage("Cover", _glitch.transform, Color.black);
            Stretch(_glitchCover.rectTransform, Vector2.zero, Vector2.one);

            // Everything cut from the artwork lives in a rect that follows it (see LateUpdate).
            var mirrorGo = new GameObject("Slices", typeof(RectTransform));
            mirrorGo.transform.SetParent(_glitch.transform, false);
            _mirror = (RectTransform)mirrorGo.transform;

            _chromaA = MakeRaw("ChromaCyan", _mirror, tex);
            _chromaB = MakeRaw("ChromaMagenta", _mirror, tex);
            foreach (var c in new[] { _chromaA, _chromaB })
            {
                Stretch(c.rectTransform, Vector2.zero, Vector2.one);
                c.uvRect = _artUV;
            }

            _slices = new RawImage[SliceCount];
            _ghosts = new RawImage[SliceCount];
            for (int i = 0; i < SliceCount; i++)
            {
                _ghosts[i] = MakeRaw($"Ghost_{i}", _mirror, tex); // behind its slice
                _slices[i] = MakeRaw($"Slice_{i}", _mirror, tex);
            }

            _tiles = new RawImage[TileCount];
            for (int i = 0; i < TileCount; i++) _tiles[i] = MakeRaw($"Tile_{i}", _mirror, tex);

            _blocks = new Image[BlockCount];
            for (int i = 0; i < BlockCount; i++) _blocks[i] = MakeImage($"Block_{i}", _glitch.transform, Color.clear);

            var font = bootLines != null && bootLines.Length > 0 ? bootLines[0].font : null;
            _texts = new Text[TextCount];
            for (int i = 0; i < TextCount; i++)
            {
                var go = new GameObject($"Data_{i}", typeof(RectTransform));
                go.transform.SetParent(_glitch.transform, false);
                var text = go.AddComponent<Text>();
                if (font != null) text.font = font;
                text.alignment = TextAnchor.MiddleLeft;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.raycastTarget = false;
                text.rectTransform.pivot = new Vector2(0f, 0.5f);
                text.rectTransform.sizeDelta = new Vector2(600f, 40f);
                _texts[i] = text;
            }

            _rollBar = MakeImage("RollBar", _glitch.transform, new Color(0.8f, 1f, 1f, 0f));

            _glitchFlash = MakeImage("Flash", _glitch.transform, new Color(0.8f, 1f, 1f, 0f));
            Stretch(_glitchFlash.rectTransform, Vector2.zero, Vector2.one);

            HideCorruption();
        }

        private static RawImage MakeRaw(string name, Transform parent, Texture texture)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var raw = go.AddComponent<RawImage>();
            raw.texture = texture;
            raw.raycastTarget = false;
            raw.enabled = false;
            return raw;
        }

        private static Image MakeImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private void ApplyBoot(float t)
        {
            if (boot == null) return;

            if (t < BootEnd)
            {
                boot.alpha = 1f;
                boot.transform.localPosition = Vector3.zero;
            }
            else
            {
                // Glitch cut: a few hard flickers with sideways jumps, then gone.
                float g = t - BootEnd;
                bool visible = g < 0.18f && Mathf.FloorToInt(g / 0.03f) % 2 == 0;
                boot.alpha = visible ? 1f : 0f;
                boot.transform.localPosition = new Vector3(visible ? Random.Range(-40f, 40f) : 0f, 0f, 0f);
            }

            // Lines type out one after another; the last one (the warning) blinks.
            for (int i = 0; i < bootLines.Length; i++)
            {
                bool warning = i == bootLines.Length - 1;
                float lineStart = _lineStart[i];
                string full = _lineText[i];
                int shown = Mathf.Clamp(Mathf.FloorToInt((t - lineStart) * TypeCharsPerSecond), 0, full.Length);
                bool typing = shown > 0 && shown < full.Length;
                bool cursor = typing || (shown == full.Length && !warning && i == LastStarted(t)
                                         && Mathf.FloorToInt(t * 3f) % 2 == 0);
                bootLines[i].text = full.Substring(0, shown) + (cursor ? "_" : "");
                if (warning && shown == full.Length)
                {
                    var c = bootLines[i].color;
                    c.a = Mathf.FloorToInt((t - lineStart) * 8f) % 2 == 0 ? 1f : 0.35f;
                    bootLines[i].color = c;
                }
            }
        }

        private int LastStarted(float t)
        {
            int last = -1;
            for (int i = 0; i < bootLines.Length - 1; i++)
                if (t >= _lineStart[i]) last = i;
            return t >= _lineStart[_lineStart.Length - 1] ? -1 : last;
        }

        private void Finish()
        {
            _running = false;
            MenuMusic.Release(MusicFadeIn); // no-op if already playing (e.g. skipped after the cue)
            if (boot != null) boot.gameObject.SetActive(false);
            if (_glitch != null)
            {
                ClearShake();
                _glitch.SetActive(false);
            }
            if (animator != null) animator.SequenceZoom = 1f;
            foreach (var g in new[] { blurOverlay, darkOverlay, titleCover, yearCover, menuCover, titleFlash })
                if (g != null) g.gameObject.SetActive(false);
            foreach (var s in signs) if (s != null) s.PowerOn(0f);
            // Drop the click blocker a moment later, so the click that skipped doesn't also press a button.
            Invoke(nameof(HideBlocker), 0.15f);
        }

        private void HideBlocker()
        {
            if (inputBlocker != null) inputBlocker.gameObject.SetActive(false);
        }

        private static float Progress(float t, float a, float b) => Mathf.Clamp01((t - a) / (b - a));
        private static float Smooth(float x) => x * x * (3f - 2f * x);
        private static float EaseOutCubic(float x) => 1f - Mathf.Pow(1f - x, 3f);

        private static void SetAlpha(Graphic g, float a)
        {
            if (g == null) return;
            var c = g.color;
            c.a = a;
            g.color = c;
        }
    }
}
