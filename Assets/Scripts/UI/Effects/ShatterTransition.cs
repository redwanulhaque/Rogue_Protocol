using System.Collections;
using System.Collections.Generic;
using RogueProtocol.Audio;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// "Shatter" scene transition (the VS screen into the fight). The picture freezes; a hit lands on the impact point
    /// (the VS logo) with a flash and a jolt, and cracks race out from it across the screen like glass. A beat later
    /// it breaks: the pieces burst away from the impact, spinning and tumbling off the screen, onto the next scene.
    /// The next scene loads behind the cracked picture; one that needs a moment to set up (the campaign fight's
    /// close-up) asks it to hold with <see cref="HoldUntil"/>.
    /// Built in code, kept across the scene load, destroys itself at the end; blocks clicks while it runs.
    /// </summary>
    public class ShatterTransition : MonoBehaviour
    {
        // Rings of cracks around the impact, from the middle out (jittered per spoke); the last one is past any corner.
        private static readonly Vector2[] RingRadii =
        {
            new Vector2(55f, 85f), new Vector2(150f, 210f), new Vector2(290f, 380f),
            new Vector2(470f, 600f), new Vector2(720f, 900f), new Vector2(3000f, 3000f),
        };
        private const int Spokes = 15;

        private static ShatterTransition _active;
        private static AudioClip _glass;

        /// <summary>True while a transition is running (ignore further clicks).</summary>
        public static bool Busy => _active != null;

        /// <summary>True while the cracked picture still covers the screen (the new scene can set up under it).</summary>
        public static bool Covering => _active != null && !_active._revealing;

        /// <summary>The new scene: keep the cracked picture up until this returns true (at most a few seconds).</summary>
        public static void HoldUntil(System.Func<bool> ready) => _gate = ready;

        private static System.Func<bool> _gate;
        private bool _revealing;

        private AudioClip _crackSound, _shatterSound;
        private AsyncOperation _preloaded;
        private Vector2 _impactScreen;

        private RectTransform _root, _stage;
        private Image _blocker, _flash;
        private RawImage _shot;
        private CrackLines _cracks;
        private Texture2D _shotTex;
        private readonly List<Shard> _shards = new List<Shard>();

        private class Shard
        {
            public RectTransform Rt;
            public ShardGraphic Graphic;
            public Vector2 Velocity;
            public float Spin, Delay;
            public float Distance;                 // from the impact to its nearest corner: when the crack reaches it
            public float Flip, FlipSpeed;          // tumbling about its own axis as it falls (fakes the third dimension)
            public int Ring;                       // 0 at the impact, outward from there
            public float FallingSince = -1f;       // on the fall clock; -1 while still in place
        }

        // Where the light comes from (up and to the left): crack edges facing it catch a highlight.
        private static readonly Vector2 Light = new Vector2(-0.55f, 0.83f).normalized;

        /// <param name="impactScreenPoint">Where the screen breaks from, in screen pixels.</param>
        /// <param name="crackSound">The hit that cracks it.</param>
        /// <param name="shatterSound">The pieces breaking away (a glass break is made up when null).</param>
        /// <param name="preloaded">The scene's load, if the caller started it early (<see cref="AsyncSceneLoad.Begin"/>):
        /// the less is left to load, the sooner the glass breaks.</param>
        public static void LoadScene(string sceneName, Vector2 impactScreenPoint, AudioClip crackSound, AudioClip shatterSound,
            AsyncOperation preloaded = null)
        {
            if (_active != null) return;
            _gate = null;
            var go = new GameObject("ShatterTransition");
            DontDestroyOnLoad(go);
            _active = go.AddComponent<ShatterTransition>();
            _active._impactScreen = impactScreenPoint;
            _active._crackSound = crackSound;
            _active._shatterSound = shatterSound != null ? shatterSound : GlassClip();
            _active._preloaded = preloaded;
            _active.Build();
            _active.StartCoroutine(_active.Run(sceneName));
        }

        // Domain reload is off in this project: forget a transition left over from the last Play session.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _active = null;
            _gate = null;
        }

        private void OnDestroy()
        {
            if (_active == this) _active = null;
            if (_shotTex != null) Destroy(_shotTex);
            if (_glowTex != null) Destroy(_glowTex);
        }

        // ---------------------------------------------------------------- sequence

        private IEnumerator Run(string sceneName)
        {
            ScreenFader.NotifyTransition(0.5f);                 // scene ambience fades out as for a normal fade
            var load = _preloaded ?? AsyncSceneLoad.Begin(sceneName);

            yield return new WaitForEndOfFrame();
            _shotTex = CaptureScreen();
            _shot.texture = _shotTex;
            _shot.enabled = true;
            _blocker.color = Color.black;                         // behind the pieces while the scene underneath switches

            Canvas.ForceUpdateCanvases();
            var size = _root.rect.size;
            var impact = new Vector2(_impactScreen.x / Screen.width - 0.5f, _impactScreen.y / Screen.height - 0.5f) * size;
            BuildShards(size, impact);

            // 1. The hit: a flash on the impact, a jolt, and the cracks race out across the screen. As a crack passes
            //    a piece, the piece tips a little out of the screen's plane: it shades and its picture refracts.
            Play(_crackSound, 0.9f);
            _flash.rectTransform.anchoredPosition = impact;
            _flash.enabled = true;
            _cracks.enabled = true;
            _shot.enabled = false;
            foreach (var s in _shards) s.Graphic.enabled = true;
            const float spread = 0.32f;
            for (float t = 0f; t < spread + 0.18f; t += AsyncSceneLoad.Dt)
            {
                float k = Mathf.Clamp01(t / spread);
                float reveal = Mathf.Lerp(0f, size.magnitude, 1f - Mathf.Pow(1f - k, 3f));
                _cracks.Reveal = reveal;
                foreach (var s in _shards) s.Graphic.Tilt = Mathf.Clamp01((reveal - s.Distance) / 160f);
                float jolt = Mathf.Max(0f, 1f - t / 0.22f) * 14f;
                _stage.anchoredPosition = new Vector2(Random.Range(-jolt, jolt), Random.Range(-jolt, jolt));
                float f = Mathf.Clamp01(t / 0.3f);
                _flash.color = new Color(1f, 1f, 1f, 0.9f * (1f - f));
                _flash.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.6f, 2.2f, f);
                yield return null;
            }
            _stage.anchoredPosition = Vector2.zero;
            _flash.enabled = false;

            // 2. The next scene comes in behind the cracked picture and gets ready under it. The glass doesn't sit
            //    still meanwhile: it trembles and chips drop out of the middle, one after another.
            float clock = 0f;
            bool switched = false;
            var switching = StartCoroutine(Switch(load, sceneName, () => switched = true));
            float nextChip = 0.05f;
            while (!switched || (_gate != null && !_gate() && clock < 8f))
            {
                float dt = AsyncSceneLoad.Dt;
                clock += dt;
                _stage.anchoredPosition = Random.insideUnitCircle * 1.6f;
                if (clock >= nextChip)
                {
                    nextChip = clock + Random.Range(0.08f, 0.16f);
                    var chip = PickChip();
                    if (chip != null) chip.FallingSince = clock;
                }
                StepShards(clock, dt);
                yield return null;
            }
            _gate = null;
            _stage.anchoredPosition = Vector2.zero;

            // 3. It breaks: the rest of the pieces burst away from the impact and fall, onto the new scene.
            _revealing = true;
            _blocker.color = new Color(0f, 0f, 0f, 0f);             // still swallows clicks until the pieces are gone
            Play(_shatterSound, 0.85f);
            float broke = clock;
            foreach (var s in _shards)
                if (s.FallingSince < 0f) s.FallingSince = broke + s.Delay;
            while (clock < broke + 1.05f)
            {
                float dt = AsyncSceneLoad.Dt;
                clock += dt;
                _cracks.Alpha = 1f - Mathf.Clamp01((clock - broke) / 0.1f);
                StepShards(clock, dt);
                yield return null;
            }
            Destroy(gameObject);
        }

        private IEnumerator Switch(AsyncOperation load, string sceneName, System.Action done)
        {
            yield return AsyncSceneLoad.Finish(load, sceneName);
            done();
        }

        /// <summary>A piece near the impact that is still in place, to drop out while the next scene gets ready.</summary>
        private Shard PickChip()
        {
            Shard pick = null;
            int seen = 0;
            foreach (var s in _shards)
            {
                if (s.FallingSince >= 0f || s.Ring > 1) continue;
                if (Random.Range(0, ++seen) == 0) pick = s;                 // a random one of them
            }
            return pick;
        }

        /// <summary>Moves every falling piece on: thrown away from the impact, spinning and tumbling, fading at the end.</summary>
        private void StepShards(float clock, float dt)
        {
            foreach (var s in _shards)
            {
                if (s.FallingSince < 0f || clock < s.FallingSince) continue;
                s.Velocity += new Vector2(0f, -3400f) * dt;
                s.Rt.anchoredPosition += s.Velocity * dt;
                s.Rt.localEulerAngles += new Vector3(0f, 0f, s.Spin * dt);
                float age = clock - s.FallingSince;
                float shrink = Mathf.Lerp(1f, 0.82f, Mathf.Clamp01(age / 0.8f));
                // Tumbling: squashed across as it turns edge-on, darker as it turns away from the light.
                s.Flip += s.FlipSpeed * dt;
                float face = Mathf.Cos(s.Flip);
                s.Rt.localScale = new Vector3(face * shrink, shrink, 1f);
                float lit = Mathf.Lerp(0.45f, 1f, Mathf.Abs(face));
                s.Graphic.color = new Color(lit, lit, lit, 1f - Mathf.Clamp01((age - 0.6f) / 0.3f));
            }
        }

        /// <summary>
        /// The screen as an sRGB texture. The capture comes back flagged linear, which in this project's linear colour
        /// space would draw it washed out.
        /// </summary>
        private static Texture2D CaptureScreen()
        {
            var raw = ScreenCapture.CaptureScreenshotAsTexture();
            var tex = new Texture2D(raw.width, raw.height, TextureFormat.RGBA32, false, false) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(raw.GetPixels32());
            tex.Apply(false);
            Destroy(raw);
            return tex;
        }

        // ---------------------------------------------------------------- pieces

        /// <summary>
        /// Cuts the screen into pieces: jagged spokes out from the impact, crossed by some jagged rings (every spoke
        /// cracks, only some of the rings do, as glass breaks), each piece clipped to the screen. The crack lines are
        /// exactly the pieces' edges.
        /// </summary>
        private void BuildShards(Vector2 size, Vector2 impact)
        {
            var half = size / 2f;
            float step = Mathf.PI * 2f / Spokes;
            var angles = new float[Spokes];
            float turn = Random.value * step;
            for (int j = 0; j < Spokes; j++) angles[j] = turn + step * j + Random.Range(-0.3f, 0.3f) * step;

            // points[ring][spoke]; ring 0 is the impact itself, the last ring is past the screen's corners.
            int rings = RingRadii.Length + 1;
            var points = new Vector2[rings][];
            points[0] = new Vector2[Spokes];
            for (int j = 0; j < Spokes; j++) points[0][j] = impact;
            for (int k = 1; k < rings; k++)
            {
                points[k] = new Vector2[Spokes];
                for (int j = 0; j < Spokes; j++)
                {
                    float r = Random.Range(RingRadii[k - 1].x, RingRadii[k - 1].y);
                    points[k][j] = impact + new Vector2(Mathf.Cos(angles[j]), Mathf.Sin(angles[j])) * r;
                }
            }

            // The crack lines between them, each a jagged polyline; shared by the pieces either side.
            var spoke = new List<Vector2>[rings - 1, Spokes];      // [k, j]: points[k][j] out to points[k + 1][j]
            var ring = new List<Vector2>[rings, Spokes];            // [k, j]: points[k][j] across to points[k][j + 1]
            var cracked = new bool[rings, Spokes];
            var edges = new List<(Vector2 a, Vector2 b)>();
            for (int j = 0; j < Spokes; j++)
            {
                int n = (j + 1) % Spokes;
                for (int k = 0; k < rings - 1; k++)
                {
                    spoke[k, j] = Jagged(points[k][j], points[k + 1][j]);
                    AddEdges(edges, spoke[k, j]);
                }
                for (int k = 1; k < rings; k++)
                {
                    bool last = k == rings - 1;
                    ring[k, j] = last ? new List<Vector2> { points[k][j], points[k][n] } : Jagged(points[k][j], points[k][n]);
                    cracked[k, j] = last || k == 1 || Random.value < 0.35f;
                    if (cracked[k, j] && !last) AddEdges(edges, ring[k, j]);
                }
            }

            // A piece per wedge between two cracked rings.
            for (int j = 0; j < Spokes; j++)
            {
                int n = (j + 1) % Spokes;
                int from = 0;
                for (int k = 1; k < rings; k++)
                {
                    if (!cracked[k, j]) continue;
                    var poly = new List<Vector2>();
                    for (int kk = from; kk < k; kk++) AddRun(poly, spoke[kk, j], false);       // out along one side
                    AddRun(poly, ring[k, j], false);                                           // across the outside
                    for (int kk = k - 1; kk >= from; kk--) AddRun(poly, spoke[kk, n], true);   // back down the other
                    if (from > 0) AddRun(poly, ring[from, j], true);                           // across the inside
                    poly = ClipToRect(poly, -half, half);
                    if (poly.Count >= 3) AddShard(poly, size, impact, from);
                    from = k;
                }
            }
            _cracks.SetEdges(edges, impact);
        }

        /// <summary>A polyline's points, but its last (the next run starts there), optionally backwards.</summary>
        private static void AddRun(List<Vector2> poly, List<Vector2> line, bool reversed)
        {
            for (int i = 0; i < line.Count - 1; i++) poly.Add(line[reversed ? line.Count - 1 - i : i]);
        }

        private static void AddEdges(List<(Vector2 a, Vector2 b)> edges, List<Vector2> line)
        {
            for (int i = 0; i < line.Count - 1; i++) edges.Add((line[i], line[i + 1]));
        }

        /// <summary>A crack from a to b, kinked at a couple of points along the way.</summary>
        private static List<Vector2> Jagged(Vector2 a, Vector2 b)
        {
            var line = new List<Vector2> { a };
            var d = b - a;
            float len = d.magnitude;
            if (len >= 1f)
            {
                var side = new Vector2(-d.y, d.x) / len;
                const int parts = 3;
                for (int i = 1; i < parts; i++)
                    line.Add(a + d * (i / (float)parts) + side * Random.Range(-0.07f, 0.07f) * Mathf.Min(len, 400f));
            }
            line.Add(b);
            return line;
        }

        private void AddShard(List<Vector2> poly, Vector2 size, Vector2 impact, int ring)
        {
            var centre = Vector2.zero;
            foreach (var p in poly) centre += p;
            centre /= poly.Count;

            var rt = new GameObject("Shard", typeof(RectTransform), typeof(CanvasRenderer)).GetComponent<RectTransform>();
            rt.SetParent(_stage, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = centre;
            rt.SetSiblingIndex(_cracks.transform.GetSiblingIndex());     // under the crack lines
            var g = rt.gameObject.AddComponent<ShardGraphic>();
            g.raycastTarget = false;
            var local = new Vector2[poly.Count];
            var uv = new Vector2[poly.Count];
            for (int i = 0; i < poly.Count; i++)
            {
                local[i] = poly[i] - centre;
                uv[i] = new Vector2(poly[i].x / size.x + 0.5f, poly[i].y / size.y + 0.5f);
            }
            // Its tip out of the plane: shaded darker toward one side, its picture shifted a few pixels (refraction).
            var tiltDir = Random.insideUnitCircle.normalized;
            var shift = Random.insideUnitCircle.normalized * Random.Range(3f, 9f);
            g.Set(_shotTex, local, uv, tiltDir, Random.Range(0.6f, 0.9f), new Vector2(shift.x / size.x, shift.y / size.y));
            g.enabled = false;

            float nearest = float.MaxValue;
            foreach (var p in poly) nearest = Mathf.Min(nearest, (p - impact).magnitude);

            // Away from the impact, harder near it; a little lift so they arc before they drop.
            var away = centre - impact;
            var dir = away.sqrMagnitude > 1f ? away.normalized : Random.insideUnitCircle.normalized;
            float push = Mathf.Lerp(1100f, 380f, Mathf.Clamp01(away.magnitude / 900f)) * Random.Range(0.8f, 1.2f);
            _shards.Add(new Shard
            {
                Rt = rt,
                Graphic = g,
                Velocity = dir * push + new Vector2(Random.Range(-80f, 80f), Random.Range(150f, 420f)),
                Spin = Random.Range(-260f, 260f) * (ring == 0 ? 1.6f : 1f),
                Delay = ring * 0.035f + Random.Range(0f, 0.04f),         // breaks from the middle out
                Distance = nearest,
                Ring = ring,
                FlipSpeed = Random.Range(4f, 10f) * (Random.value < 0.5f ? -1f : 1f),
            });
        }

        /// <summary>Sutherland-Hodgman: the part of a polygon inside a rectangle.</summary>
        private static List<Vector2> ClipToRect(List<Vector2> poly, Vector2 min, Vector2 max)
        {
            poly = ClipEdge(poly, p => p.x >= min.x, (a, b) => Cross(a, b, (min.x - a.x) / (b.x - a.x)));
            poly = ClipEdge(poly, p => p.x <= max.x, (a, b) => Cross(a, b, (max.x - a.x) / (b.x - a.x)));
            poly = ClipEdge(poly, p => p.y >= min.y, (a, b) => Cross(a, b, (min.y - a.y) / (b.y - a.y)));
            poly = ClipEdge(poly, p => p.y <= max.y, (a, b) => Cross(a, b, (max.y - a.y) / (b.y - a.y)));
            return poly;
        }

        private static Vector2 Cross(Vector2 a, Vector2 b, float t) => a + (b - a) * t;

        private static List<Vector2> ClipEdge(List<Vector2> poly, System.Func<Vector2, bool> inside,
            System.Func<Vector2, Vector2, Vector2> cut)
        {
            var result = new List<Vector2>();
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % poly.Count];
                bool ia = inside(a), ib = inside(b);
                if (ia) result.Add(a);
                if (ia != ib) result.Add(cut(a, b));
            }
            return result;
        }

        // ---------------------------------------------------------------- building

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 999; // above scene UI (and the fight intro's black), under the black fader
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            _root = Stretch("Root", transform);
            _blocker = _root.gameObject.AddComponent<Image>();
            _blocker.color = new Color(0f, 0f, 0f, 0f);   // clear until the screenshot is taken (or it would be in it); swallows clicks

            _stage = Stretch("Stage", _root);
            _shot = Stretch("Picture", _stage).gameObject.AddComponent<RawImage>();
            _shot.raycastTarget = false;
            _shot.enabled = false;

            var cracksRt = Stretch("Cracks", _stage);
            cracksRt.gameObject.AddComponent<CanvasRenderer>();   // nested graphics don't get theirs added for them
            _cracks = cracksRt.gameObject.AddComponent<CrackLines>();
            _cracks.raycastTarget = false;
            _cracks.enabled = false;

            _flash = new GameObject("ImpactFlash", typeof(RectTransform)).AddComponent<Image>();
            _flash.rectTransform.SetParent(_stage, false);
            _flash.rectTransform.anchorMin = _flash.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _flash.rectTransform.sizeDelta = new Vector2(520f, 520f);
            _flash.sprite = GlowSprite();
            _flash.raycastTarget = false;
            _flash.enabled = false;
        }

        private static RectTransform Stretch(string name, Transform parent)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        private Texture2D _glowTex;

        private Sprite GlowSprite()
        {
            const int n = 64;
            _glowTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                float a = Mathf.Clamp01(1f - d);
                _glowTex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            _glowTex.Apply();
            return Sprite.Create(_glowTex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        private static void Play(AudioClip clip, float volume)
        {
            if (clip != null) UiAudio.Play(clip, volume);
        }

        /// <summary>A made-up glass break: a noise crash with bright, ringing shards in it.</summary>
        private static AudioClip GlassClip()
        {
            if (_glass != null) return _glass;
            const int rate = 44100;
            int length = (int)(rate * 0.9f);
            var data = new float[length];
            var rng = new System.Random(7);
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = noise * Mathf.Exp(-t * 9f) * 0.55f;
            }
            // Tinkles: short high pings scattered over the first half second.
            for (int p = 0; p < 26; p++)
            {
                int start = (int)(rate * 0.5f * (float)rng.NextDouble() * (float)rng.NextDouble());
                float freq = 2500f + (float)rng.NextDouble() * 5500f;
                float amp = 0.12f + (float)rng.NextDouble() * 0.18f;
                for (int i = start; i < length; i++)
                {
                    float t = (i - start) / (float)rate;
                    float env = Mathf.Exp(-t * 28f);
                    if (env < 0.001f) break;
                    data[i] += Mathf.Sin(2f * Mathf.PI * freq * t) * env * amp;
                }
            }
            for (int i = 0; i < length; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            _glass = AudioClip.Create("GlassShatter", length, 1, rate, false);
            _glass.SetData(data, 0);
            return _glass;
        }

        // ---------------------------------------------------------------- graphics

        /// <summary>
        /// One piece of the picture: a polygon (around its own centre) showing its part of the screenshot. <see cref="Tilt"/>
        /// (0 to 1) tips it out of the screen's plane: shaded darker toward one side and its picture shifted (refraction).
        /// </summary>
        private class ShardGraphic : MaskableGraphic
        {
            private Texture _texture;
            private Vector2[] _points, _uv;
            private Vector2 _tiltDir, _uvShift;
            private float _dark, _tilt, _extent;
            private List<int> _triangles;

            public override Texture mainTexture => _texture != null ? _texture : s_WhiteTexture;

            public float Tilt
            {
                set
                {
                    if (Mathf.Approximately(value, _tilt)) return;
                    _tilt = value;
                    SetVerticesDirty();
                }
            }

            public void Set(Texture texture, Vector2[] points, Vector2[] uv, Vector2 tiltDir, float dark, Vector2 uvShift)
            {
                _texture = texture;
                _points = points;
                _uv = uv;
                _tiltDir = tiltDir;
                _dark = dark;
                _uvShift = uvShift;
                _extent = 1f;
                foreach (var p in points) _extent = Mathf.Max(_extent, Mathf.Abs(Vector2.Dot(p, tiltDir)));
                _triangles = Triangulate(points);
                SetAllDirty();
            }

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                if (_points == null || _points.Length < 3) return;
                var tint = color;
                for (int i = 0; i < _points.Length; i++)
                {
                    float side = Vector2.Dot(_points[i], _tiltDir) / _extent * 0.5f + 0.5f;   // 0 to 1 across the piece
                    float shade = Mathf.Lerp(1f, Mathf.Lerp(_dark, 1f, side), _tilt);
                    var c = new Color(tint.r * shade, tint.g * shade, tint.b * shade, tint.a);
                    vh.AddVert(_points[i], c, _uv[i] + _uvShift * _tilt);
                }
                for (int i = 0; i + 2 < _triangles.Count; i += 3)
                    vh.AddTriangle(_triangles[i], _triangles[i + 1], _triangles[i + 2]);
            }

            /// <summary>Ear clipping: a polygon (convex or not, either winding) into triangles.</summary>
            private static List<int> Triangulate(Vector2[] p)
            {
                var tris = new List<int>();
                var idx = new List<int>();
                for (int i = 0; i < p.Length; i++) idx.Add(i);
                float area = 0f;
                for (int i = 0; i < p.Length; i++)
                {
                    var a = p[i];
                    var b = p[(i + 1) % p.Length];
                    area += a.x * b.y - b.x * a.y;
                }
                float sign = area >= 0f ? 1f : -1f;
                int guard = 0;
                while (idx.Count > 3 && guard++ < 1000)
                {
                    bool clipped = false;
                    for (int i = 0; i < idx.Count; i++)
                    {
                        int i0 = idx[(i + idx.Count - 1) % idx.Count], i1 = idx[i], i2 = idx[(i + 1) % idx.Count];
                        var a = p[i0];
                        var b = p[i1];
                        var c = p[i2];
                        if (sign * ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x)) <= 0f) continue;   // reflex
                        bool inside = false;
                        foreach (int o in idx)
                        {
                            if (o == i0 || o == i1 || o == i2) continue;
                            if (InTriangle(p[o], a, b, c)) { inside = true; break; }
                        }
                        if (inside) continue;
                        tris.Add(i0); tris.Add(i1); tris.Add(i2);
                        idx.RemoveAt(i);
                        clipped = true;
                        break;
                    }
                    if (!clipped) break;                                    // degenerate: fan the rest
                }
                for (int i = 1; i + 1 < idx.Count; i++) { tris.Add(idx[0]); tris.Add(idx[i]); tris.Add(idx[i + 1]); }
                return tris;
            }

            private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
            {
                float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
                float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
                float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
                bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
                return !(neg && pos);
            }
        }

        /// <summary>The cracks: the pieces' edges, drawn out from the impact as far as <see cref="Reveal"/>.</summary>
        private class CrackLines : MaskableGraphic
        {
            private List<(Vector2 a, Vector2 b)> _edges = new List<(Vector2, Vector2)>();
            private Vector2 _impact;
            private float _reveal, _alpha = 1f;

            public float Reveal { set { _reveal = value; SetVerticesDirty(); } }
            public float Alpha { set { _alpha = value; SetVerticesDirty(); } }

            public void SetEdges(List<(Vector2 a, Vector2 b)> edges, Vector2 impact)
            {
                _edges = edges;
                _impact = impact;
                SetVerticesDirty();
            }

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                var shadow = new Color(0f, 0f, 0f, 0.6f * _alpha);
                var dark = new Color(0f, 0f, 0f, 0.9f * _alpha);
                var bright = new Color(0.95f, 0.98f, 1f, 0.95f * _alpha);
                foreach (var (a0, b0) in _edges)
                {
                    // From the end nearer the impact, as far as the cracks have run.
                    var a = a0;
                    var b = b0;
                    if ((b - _impact).sqrMagnitude < (a - _impact).sqrMagnitude) (a, b) = (b, a);
                    float start = (a - _impact).magnitude;
                    if (start >= _reveal) continue;
                    float len = (b - a).magnitude;
                    float shown = Mathf.Min(len, _reveal - start);
                    if (shown <= 0.5f) continue;
                    var end = a + (b - a) / len * shown;
                    // A bevelled edge: a soft shadow on the side away from the light, the dark crack itself, and a
                    // bright lip on the side facing the light.
                    var normal = new Vector2(-(b - a).y, (b - a).x) / len;
                    if (Vector2.Dot(normal, Light) < 0f) normal = -normal;
                    Line(vh, a - normal * 3f, end - normal * 3f, 6f, shadow);
                    Line(vh, a, end, 2.5f, dark);
                    Line(vh, a + normal * 2f, end + normal * 2f, 1.6f, bright);
                }
            }

            private static void Line(VertexHelper vh, Vector2 a, Vector2 b, float width, Color color)
            {
                var n = new Vector2(-(b - a).y, (b - a).x).normalized * (width / 2f);
                int i = vh.currentVertCount;
                vh.AddVert(a - n, color, Vector2.zero);
                vh.AddVert(a + n, color, Vector2.zero);
                vh.AddVert(b + n, color, Vector2.zero);
                vh.AddVert(b - n, color, Vector2.zero);
                vh.AddTriangle(i, i + 1, i + 2);
                vh.AddTriangle(i, i + 2, i + 3);
            }
        }
    }
}
