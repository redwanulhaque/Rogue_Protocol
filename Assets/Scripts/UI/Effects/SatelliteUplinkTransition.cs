using System.Collections;
using RogueProtocol.Audio;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// "Satellite uplink" scene transition (the difficulty screen into the campaign). The picture freezes and shrinks
    /// into a small feed while a tactical city map (streets, blocks, a river and a grid) comes up
    /// around it; the feed cuts out. Eight red markers ping one by one up the chain of command (GRUNT to GENERAL,
    /// rising across the city), each joined to the last by a red line: beaten ranks ping green, the current target
    /// pulses. A reticle locks onto the current target (the next rank to fight) and the camera dives into it; the campaign opens out of a flash.
    /// Built in code, kept across the scene load, destroys itself at the end; blocks clicks until the new screen is up.
    /// </summary>
    public class SatelliteUplinkTransition : MonoBehaviour
    {
        /// <summary>Sounds for the transition; any can be null.</summary>
        [System.Serializable]
        public class Sounds
        {
            [Tooltip("The feed shrinks and the map comes up.")] public AudioClip uplink;
            [Tooltip("Each marker pinging (pitch rises up the chain).")] public AudioClip ping;
            [Tooltip("The reticle locks on and the dive starts.")] public AudioClip dive;
            [Tooltip("The new screen opening.")] public AudioClip arrive;
        }

        private static readonly Color Cyan = new Color(0.3f, 0.92f, 1f);
        private static readonly Color Red = new Color(1f, 0.22f, 0.3f);
        private static readonly Color Green = new Color(0.25f, 0.95f, 0.7f);
        // The map is twice the screen each way (screen in the middle), so the dive into any marker never runs off its edge.
        private const float MapUnitsW = 3840f, MapUnitsH = 2160f;
        private const int MapW = 2560, MapH = 1440;            // its texture (1.5 units a pixel)

        private static SatelliteUplinkTransition _active;

        /// <summary>True while a transition is running (ignore further clicks).</summary>
        public static bool Busy => _active != null;

        private Font _font;
        private Sounds _sounds;
        private string _threat;

        private RectTransform _root, _map, _feedFrame, _reticle;
        private Image _blocker, _black, _flash;
        private RawImage _shot, _mapImage, _grid;
        private Text _header, _coords, _tracking, _threatText;
        private Marker[] _markers;
        private Texture2D _shotTex, _mapTex, _gridTex, _ringTex, _glowTex;
        private Sprite _ringSprite, _glowSprite;
        private bool _scanning;

        private class Marker
        {
            public RectTransform Root;
            public Image Ring, Dot, Link;
            public Text Label;
            public Color Color;
            public bool Target;
        }

        public static void LoadScene(string sceneName, Font font, Sounds sounds, string threatLevel)
        {
            if (_active != null || CameraFeedTransition.Busy || HologramTransition.Busy || TargetLockTransition.Busy) return;
            var go = new GameObject("SatelliteUplinkTransition");
            DontDestroyOnLoad(go);
            _active = go.AddComponent<SatelliteUplinkTransition>();
            _active._font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _active._sounds = sounds ?? new Sounds();
            _active._threat = string.IsNullOrEmpty(threatLevel) ? "UNKNOWN" : threatLevel.ToUpperInvariant();
            _active.Build();
            _active.StartCoroutine(_active.Run(sceneName));
        }

        // Domain reload is off in this project: forget a transition left over from the last Play session.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _active = null;

        private void OnDestroy()
        {
            if (_active == this) _active = null;
            foreach (var t in new[] { _shotTex, _mapTex, _gridTex, _ringTex, _glowTex })
                if (t != null) Destroy(t);
        }

        // ---------------------------------------------------------------- sequence

        private IEnumerator Run(string sceneName)
        {
            ScreenFader.NotifyTransition(0.5f);                 // scene ambience fades out as for a normal fade
            var load = AsyncSceneLoad.Begin(sceneName);           // loads in the background during the sequence

            yield return new WaitForEndOfFrame();
            _shotTex = ScreenCapture.CaptureScreenshotAsTexture();
            _shot.texture = _shotTex;
            _shot.enabled = true;
            _blocker.color = new Color(0.01f, 0.02f, 0.04f, 1f);   // the map's backdrop, now the picture is taken
            _scanning = true;                                     // the current target pings while the map is up
            StartCoroutine(Coordinates());

            // 1. Uplink: the picture shrinks into a small framed feed while the map comes up around it.
            Play(_sounds.uplink, 0.6f);
            var shotRt = _shot.rectTransform;
            var full = _root.rect.size;
            yield return Animate(0.9f, t =>
            {
                float e = EaseInOut(t);
                shotRt.sizeDelta = full * Mathf.Lerp(1f, 0.26f, e);
                shotRt.anchoredPosition = Vector2.Lerp(Vector2.zero, new Vector2(-560f, 300f), e);
                _feedFrame.sizeDelta = shotRt.sizeDelta + new Vector2(10f, 10f);
                _feedFrame.anchoredPosition = shotRt.anchoredPosition;
                SetAlpha(_mapImage, Mathf.Clamp01(t * 1.6f));
                SetAlpha(_grid, 0.35f * Mathf.Clamp01(t * 1.6f));
            });
            _header.enabled = _coords.enabled = _tracking.enabled = _threatText.enabled = true;
            StartCoroutine(TypeText(_header, "SAT-UPLINK  //  KESTREL-7  //  ESTABLISHED", 0.5f));

            // The feed glitches out.
            yield return Animate(0.35f, t =>
            {
                bool on = Random.value > t;
                _shot.color = new Color(1f, 1f, 1f, on ? 1f - t * 0.6f : 0.15f);
                SetAlpha(_feedFrame.GetComponent<Image>(), on ? 0.9f : 0.2f);
            });
            _shot.enabled = false;
            _feedFrame.gameObject.SetActive(false);

            // 2. The chain of command pings up the city, marker by marker.
            for (int i = 0; i < _markers.Length; i++)
            {
                _tracking.text = $"TARGETS ACQUIRED  {i + 1} / {_markers.Length}";
                Play(_sounds.ping, 0.45f, Mathf.Lerp(0.9f, 1.35f, i / (float)(_markers.Length - 1)));
                StartCoroutine(PingMarker(_markers[i]));
                yield return Wait(0.24f);
            }
            yield return Wait(0.4f);

            // 3. Reticle locks onto the current target (the next rank to fight), then the camera dives into it.
            var target = _markers[Mathf.Clamp(CampaignRoster.NextTarget, 0, _markers.Length - 1)];   // all beaten: GENERAL
            var targetPos = target.Root.anchoredPosition;
            _reticle.anchoredPosition = targetPos;
            _reticle.gameObject.SetActive(true);
            Play(_sounds.dive, 0.7f);
            yield return Animate(0.4f, t =>
            {
                float e = 1f - (1f - t) * (1f - t);
                _reticle.localScale = Vector3.one * Mathf.Lerp(5f, 1f, e);
                _reticle.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(90f, 0f, e));
                SetAlpha(_reticle.GetComponent<Image>(), t);
            });
            yield return Wait(0.43f);

            _scanning = false;
            _header.enabled = _coords.enabled = _tracking.enabled = _threatText.enabled = false;
            _black.enabled = true;
            yield return Animate(0.9f, t =>
            {
                float e = t * t * t;
                float z = Mathf.Lerp(1f, 14f, e);
                _map.localScale = Vector3.one * z;
                _map.anchoredPosition = -targetPos * z;           // keep the target under the screen centre
                SetAlpha(_black, Mathf.Clamp01((t - 0.55f) / 0.45f));
            });

            // 4. Switch to the campaign behind the black (mostly loaded by now).
            yield return AsyncSceneLoad.Finish(load, sceneName);
            _map.gameObject.SetActive(false);

            // 5. It opens out of a red-white flash.
            Play(_sounds.arrive, 0.6f);
            _flash.enabled = true;
            _black.enabled = false;
            yield return Animate(0.7f, t =>
            {
                var c = Color.Lerp(new Color(1f, 0.85f, 0.88f), Red, t);
                c.a = 1f - EaseInOut(t);
                _flash.color = c;
                _blocker.raycastTarget = t < 0.6f;
            });
            Destroy(gameObject);
        }

        private IEnumerator PingMarker(Marker m)
        {
            m.Root.gameObject.SetActive(true);
            // The link from the marker below grows toward this one.
            if (m.Link != null)
            {
                m.Link.gameObject.SetActive(true);
                var linkRt = m.Link.rectTransform;
                float length = linkRt.sizeDelta.x;
                StartCoroutine(Animate(0.18f, t => linkRt.sizeDelta = new Vector2(length * t, linkRt.sizeDelta.y)));
            }
            var ringRt = m.Ring.rectTransform;
            var dotRt = m.Dot.rectTransform;
            yield return Animate(0.55f, t =>
            {
                ringRt.localScale = Vector3.one * Mathf.Lerp(0.2f, 2.6f, 1f - (1f - t) * (1f - t));
                SetAlpha(m.Ring, 1f - t);
                dotRt.localScale = Vector3.one * Overshoot(Mathf.Clamp01(t * 2.5f));
                SetAlpha(m.Label, Mathf.Clamp01(t * 3f));
            });
            // The current target keeps pinging.
            while (m.Target && _scanning)
            {
                yield return Animate(0.7f, t =>
                {
                    ringRt.localScale = Vector3.one * Mathf.Lerp(0.6f, 2.2f, t);
                    SetAlpha(m.Ring, 0.8f * (1f - t));
                });
            }
        }

        private IEnumerator Coordinates()
        {
            while (this != null)
            {
                if (_coords.enabled)
                    _coords.text = $"LAT {35.68f + Random.Range(0f, 0.01f):0.0000}  LON {139.76f + Random.Range(0f, 0.01f):0.0000}\n" +
                                   $"ALT 412 KM  //  SIG {Random.Range(92, 99)}%";
                yield return Wait(0.08f);
            }
        }

        private static IEnumerator TypeText(Text text, string full, float seconds)
        {
            for (float t = 0f; t < seconds; t += AsyncSceneLoad.Dt)
            {
                text.text = full.Substring(0, Mathf.Clamp(Mathf.CeilToInt(full.Length * t / seconds), 0, full.Length)) + "_";
                yield return null;
            }
            text.text = full;
        }

        // ---------------------------------------------------------------- helpers

        private static IEnumerator Animate(float seconds, System.Action<float> step)
        {
            for (float t = 0f; t < seconds; t += AsyncSceneLoad.Dt)
            {
                step(Mathf.Clamp01(t / seconds));
                yield return null;
            }
            step(1f);
        }

        private static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += AsyncSceneLoad.Dt) yield return null;
        }

        private static float EaseInOut(float t) => t * t * (3f - 2f * t);

        private static float Overshoot(float t)
        {
            const float s = 1.8f;
            t -= 1f;
            return t * t * ((s + 1f) * t + s) + 1f;
        }

        private static void SetAlpha(Graphic g, float a)
        {
            if (g == null) return;
            var c = g.color;
            c.a = a;
            g.color = c;
        }

        private static void Play(AudioClip clip, float volume, float pitch = 1f)
        {
            if (clip != null) UiAudio.Play(clip, volume, pitch);
        }

        // ---------------------------------------------------------------- building

        private void Build()
        {
            _glowTex = MakeGlowTexture();
            _glowSprite = Sprite.Create(_glowTex, new Rect(0, 0, _glowTex.width, _glowTex.height), new Vector2(0.5f, 0.5f));
            _ringTex = MakeRingTexture();
            _ringSprite = Sprite.Create(_ringTex, new Rect(0, 0, _ringTex.width, _ringTex.height), new Vector2(0.5f, 0.5f));

            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 999; // above scene UI, under the black fader
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            _root = Rect("Root", transform, Vector2.zero, Vector2.one);
            _blocker = _root.gameObject.AddComponent<Image>();
            _blocker.color = new Color(0.01f, 0.02f, 0.04f, 0f);    // clear until the screenshot is taken (or it would be in it); swallows clicks

            // The map (and everything on it) lives under one rect, so the dive zooms it all together.
            _map = Rect("Map", _root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _map.sizeDelta = new Vector2(MapUnitsW, MapUnitsH);
            _mapTex = MakeMapTexture();
            _mapImage = Rect("City", _map, Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            _mapImage.texture = _mapTex;
            _mapImage.color = new Color(1f, 1f, 1f, 0f);
            _mapImage.raycastTarget = false;
            _gridTex = MakeGridTexture();
            _grid = Rect("Grid", _map, Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            _grid.texture = _gridTex;
            _grid.uvRect = new Rect(0f, 0f, MapUnitsW / 96f, MapUnitsH / 96f);   // a 96 px grid, tiled
            _grid.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0f);
            _grid.raycastTarget = false;

            BuildMarkers();

            _reticle = Rect("Reticle", _map, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _reticle.sizeDelta = new Vector2(120f, 120f);
            var reticleImage = _reticle.gameObject.AddComponent<Image>();
            reticleImage.sprite = _ringSprite;
            reticleImage.color = new Color(1f, 1f, 1f, 0f);
            reticleImage.raycastTarget = false;
            for (int i = 0; i < 4; i++)                  // cross-hair ticks
            {
                var tick = Rect("Tick", _reticle, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                bool vertical = i % 2 == 0;
                tick.sizeDelta = vertical ? new Vector2(4f, 34f) : new Vector2(34f, 4f);
                float d = 76f * (i < 2 ? 1f : -1f);
                tick.anchoredPosition = vertical ? new Vector2(0f, d) : new Vector2(d, 0f);
                var ti = tick.gameObject.AddComponent<Image>();
                ti.color = Color.white;
                ti.raycastTarget = false;
            }
            _reticle.gameObject.SetActive(false);

            // Screen-space overlays: the frozen picture and its frame, the readouts.

            _feedFrame = Rect("FeedFrame", _root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            var frameImage = _feedFrame.gameObject.AddComponent<Image>();
            frameImage.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.9f);
            frameImage.raycastTarget = false;
            _shot = Rect("Picture", _root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)).gameObject.AddComponent<RawImage>();
            _shot.rectTransform.sizeDelta = _root.rect.size;
            _shot.raycastTarget = false;
            _shot.enabled = false;

            _header = Label(_root, "Header", "", 28, Cyan, TextAnchor.UpperLeft, new Vector2(1200f, 40f));
            Corner(_header.rectTransform, new Vector2(0f, 1f), new Vector2(48f, -40f));
            _coords = Label(_root, "Coords", "", 22, new Color(Cyan.r, Cyan.g, Cyan.b, 0.8f), TextAnchor.UpperRight, new Vector2(600f, 70f));
            Corner(_coords.rectTransform, new Vector2(1f, 1f), new Vector2(-48f, -40f));
            _tracking = Label(_root, "Tracking", "TARGETS ACQUIRED  0 / 8", 26, Red, TextAnchor.LowerLeft, new Vector2(700f, 40f));
            Corner(_tracking.rectTransform, new Vector2(0f, 0f), new Vector2(48f, 40f));
            _threatText = Label(_root, "Threat", $"THREAT LEVEL  {_threat}", 26, new Color(1f, 1f, 1f, 0.85f), TextAnchor.LowerRight,
                new Vector2(600f, 40f));
            Corner(_threatText.rectTransform, new Vector2(1f, 0f), new Vector2(-48f, 40f));
            _header.enabled = _coords.enabled = _tracking.enabled = _threatText.enabled = false;

            _black = Rect("Black", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            _black.color = new Color(0f, 0f, 0f, 0f);
            _black.raycastTarget = false;
            _black.enabled = false;
            _flash = Rect("Flash", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            _flash.raycastTarget = false;
            _flash.enabled = false;

            Canvas.ForceUpdateCanvases();
            _shot.rectTransform.sizeDelta = _root.rect.size;
        }

        /// <summary>Eight markers rising across the city from the lower left (GRUNT) to the upper right (GENERAL).</summary>
        private void BuildMarkers()
        {
            int n = CampaignRoster.Count;
            _markers = new Marker[n];
            var rng = new System.Random(7);
            int target = CampaignRoster.NextTarget;
            Vector2 previous = Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                float f = n > 1 ? i / (float)(n - 1) : 0f;
                var pos = new Vector2(Mathf.Lerp(-700f, 640f, f) + (float)(rng.NextDouble() - 0.5) * 120f,
                                      Mathf.Lerp(-330f, 260f, f) + (float)(rng.NextDouble() - 0.5) * 110f);
                bool beaten = CampaignRoster.IsDefeated(i);
                var color = beaten ? Green : Red;

                var m = new Marker { Color = color, Target = i == target };
                if (i > 0)
                {
                    // The link from the previous marker: a thin bar from there to here, grown at its ping.
                    var link = Rect("Link", _map, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                    var d = pos - previous;
                    link.pivot = new Vector2(0f, 0.5f);
                    link.anchoredPosition = previous;
                    link.sizeDelta = new Vector2(d.magnitude, 3f);
                    link.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                    m.Link = link.gameObject.AddComponent<Image>();
                    m.Link.color = new Color(Red.r, Red.g, Red.b, 0.55f);
                    m.Link.raycastTarget = false;
                    link.SetSiblingIndex(2);                     // above the city and the grid, under the markers
                    link.gameObject.SetActive(false);
                }

                var root = Rect($"Marker_{i}", _map, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                root.anchoredPosition = pos;
                root.sizeDelta = Vector2.zero;
                m.Root = root;

                var glow = Rect("Glow", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                glow.sizeDelta = new Vector2(90f, 90f);
                var gi = glow.gameObject.AddComponent<Image>();
                gi.sprite = _glowSprite;
                gi.color = new Color(color.r, color.g, color.b, 0.45f);
                gi.raycastTarget = false;

                var ring = Rect("Ring", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                ring.sizeDelta = new Vector2(64f, 64f);
                m.Ring = ring.gameObject.AddComponent<Image>();
                m.Ring.sprite = _ringSprite;
                m.Ring.color = color;
                m.Ring.raycastTarget = false;

                var dot = Rect("Dot", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                dot.sizeDelta = new Vector2(14f, 14f);
                dot.localEulerAngles = new Vector3(0f, 0f, 45f);       // a diamond
                m.Dot = dot.gameObject.AddComponent<Image>();
                m.Dot.color = Color.Lerp(color, Color.white, 0.35f);
                m.Dot.raycastTarget = false;
                dot.localScale = Vector3.zero;

                var rank = CampaignRoster.Ranks[i].Name;
                m.Label = Label(root, "Label", $"{i + 1:00}  {rank}" + (beaten ? "\n// ELIMINATED" : m.Target ? "\n// TARGET" : ""),
                    20, Color.Lerp(color, Color.white, 0.25f), TextAnchor.UpperLeft, new Vector2(420f, 52f));
                m.Label.rectTransform.pivot = new Vector2(0f, 1f);
                m.Label.rectTransform.anchoredPosition = new Vector2(m.Target ? 92f : 22f, 12f);   // beside the marker (the target's clear of the reticle), tag under it
                SetAlpha(m.Label, 0f);

                root.gameObject.SetActive(false);
                _markers[i] = m;
                previous = pos;
            }
        }

        private Text Label(RectTransform parent, string name, string text, int size, Color color, TextAnchor align, Vector2 box)
        {
            var rt = Rect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            rt.sizeDelta = box;
            var t = rt.gameObject.AddComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private static void Corner(RectTransform rt, Vector2 corner, Vector2 offset)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = corner;
            rt.anchoredPosition = offset;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        // ---------------------------------------------------------------- textures

        /// <summary>A dark tactical map of a made-up city: blocks with building footprints, streets (a few major
        /// ones brighter), parks and a river. The same city every time (fixed seed).</summary>
        private static Texture2D MakeMapTexture()
        {
            var px = new Color32[MapW * MapH];
            var bg = new Color32(4, 9, 17, 255);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            var rng = new System.Random(1984);

            void Fill(int x0, int y0, int x1, int y1, Color32 c)
            {
                x0 = Mathf.Clamp(x0, 0, MapW); x1 = Mathf.Clamp(x1, 0, MapW);
                y0 = Mathf.Clamp(y0, 0, MapH); y1 = Mathf.Clamp(y1, 0, MapH);
                for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++) px[y * MapW + x] = c;
            }
            void Outline(int x0, int y0, int x1, int y1, Color32 c)
            {
                Fill(x0, y0, x1, y0 + 1, c); Fill(x0, y1 - 1, x1, y1, c);
                Fill(x0, y0, x0 + 1, y1, c); Fill(x1 - 1, y0, x1, y1, c);
            }

            // Street lines: uneven spacing, every few a major road.
            var xs = new System.Collections.Generic.List<int>();
            for (int x = rng.Next(10, 40); x < MapW; x += rng.Next(46, 90)) xs.Add(x);
            var ys = new System.Collections.Generic.List<int>();
            for (int y = rng.Next(10, 40); y < MapH; y += rng.Next(40, 76)) ys.Add(y);

            // Blocks between the streets: footprints, sometimes a park.
            for (int i = 0; i + 1 < xs.Count; i++)
            for (int j = 0; j + 1 < ys.Count; j++)
            {
                int bx0 = xs[i] + 4, bx1 = xs[i + 1] - 3, by0 = ys[j] + 4, by1 = ys[j + 1] - 3;
                if (bx1 - bx0 < 8 || by1 - by0 < 8) continue;
                if (rng.NextDouble() < 0.08)
                {
                    Fill(bx0, by0, bx1, by1, new Color32(6, 24, 20, 255));      // park
                    continue;
                }
                Fill(bx0, by0, bx1, by1, new Color32(8, 17, 28, 255));
                int count = rng.Next(2, 6);
                for (int k = 0; k < count; k++)
                {
                    int w = rng.Next(8, Mathf.Max(9, (bx1 - bx0) / 2)), h = rng.Next(8, Mathf.Max(9, (by1 - by0) / 2));
                    int x0 = rng.Next(bx0 + 2, Mathf.Max(bx0 + 3, bx1 - w - 1)), y0 = rng.Next(by0 + 2, Mathf.Max(by0 + 3, by1 - h - 1));
                    byte lift = (byte)rng.Next(0, 10);
                    Fill(x0, y0, x0 + w, y0 + h, new Color32((byte)(13 + lift), (byte)(28 + lift), (byte)(42 + lift), 255));
                    Outline(x0, y0, x0 + w, y0 + h, new Color32(26, 70, 92, 255));
                }
            }
            for (int i = 0; i < xs.Count; i++)
            {
                bool major = i % 4 == 2;
                Fill(xs[i] - (major ? 2 : 1), 0, xs[i] + (major ? 3 : 1), MapH, major ? new Color32(24, 70, 92, 255) : new Color32(12, 32, 46, 255));
            }
            for (int j = 0; j < ys.Count; j++)
            {
                bool major = j % 4 == 1;
                Fill(0, ys[j] - (major ? 2 : 1), MapW, ys[j] + (major ? 3 : 1), major ? new Color32(24, 70, 92, 255) : new Color32(12, 32, 46, 255));
            }

            // A river winding across.
            for (int x = 0; x < MapW; x++)
            {
                float cy = MapH * 0.46f + Mathf.Sin(x * 0.006f) * 70f + Mathf.Sin(x * 0.019f + 1.3f) * 18f;
                for (int y = (int)(cy - 16); y <= (int)(cy + 16); y++)
                {
                    if (y < 0 || y >= MapH) continue;
                    float edge = Mathf.Abs(y - cy) / 16f;
                    px[y * MapW + x] = edge > 0.85f ? new Color32(30, 90, 120, 255) : new Color32(3, 14, 30, 255);
                }
            }

            var tex = new Texture2D(MapW, MapH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        /// <summary>One grid cell: a thin line on two edges (tiled by the RawImage).</summary>
        private static Texture2D MakeGridTexture()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
                px[y * s + x] = x == 0 || y == 0 ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeRingTexture()
        {
            const int s = 128;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f));
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - s * 0.44f) / 3f);
                px[y * s + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeGlowTexture()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f)) / (s / 2f);
                float a = Mathf.Clamp01(1f - d);
                px[y * s + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
