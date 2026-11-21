using System.Collections;
using RogueProtocol.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// "Camera feed cuts out" scene transition, like a security camera losing signal. The current picture tears into
    /// glitching slices, collapses into a bright line and a dot (CRT power-off), then static with SIGNAL LOST
    /// while the next scene loads. The new scene opens out of a line as a fresh feed, with a camera readout
    /// ("REC  CAM 03 // LOCKER ROOM", timestamp) that fades away. Built in code, kept across the scene load,
    /// destroys itself at the end. Blocks clicks until the new picture is up.
    /// </summary>
    public class CameraFeedTransition : MonoBehaviour
    {
        /// <summary>Sounds for the transition; any can be null.</summary>
        [System.Serializable]
        public class Sounds
        {
            public AudioClip glitch, powerOff, powerOn;
        }

        private static readonly Color Cyan = new Color(0.16f, 0.9f, 1f);
        private static readonly Color Red = new Color(1f, 0.22f, 0.3f);

        private static CameraFeedTransition _active;

        /// <summary>True while a transition is running (ignore further clicks).</summary>
        public static bool Busy => _active != null;

        private Font _font;
        private Sounds _sounds;
        private string _cameraLabel;

        private RectTransform _root;
        private Image _blocker, _black;
        private RawImage _feed, _noise;
        private Image _feedWhite, _dot, _topBar, _bottomBar, _line;
        private RawImage[] _slices;
        private Text _lost, _reconnect;
        private CanvasGroup _osd;
        private Text _rec, _clock;
        private Texture2D _shot, _noiseTex, _glowTex;
        private Color32[] _noisePixels;

        public static void LoadScene(string sceneName, string cameraLabel, Font font, Sounds sounds)
        {
            if (_active != null) return;
            var go = new GameObject("CameraFeedTransition");
            DontDestroyOnLoad(go);
            _active = go.AddComponent<CameraFeedTransition>();
            _active._font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _active._sounds = sounds ?? new Sounds();
            _active._cameraLabel = cameraLabel;
            _active.Build();
            _active.StartCoroutine(_active.Run(sceneName));
        }

        private void OnDestroy()
        {
            if (_active == this) _active = null;
            if (_shot != null) Destroy(_shot);
            if (_noiseTex != null) Destroy(_noiseTex);
            if (_glowTex != null) Destroy(_glowTex);
        }

        // ---------------------------------------------------------------- sequence

        private IEnumerator Run(string sceneName)
        {
            ScreenFader.NotifyTransition(0.5f); // ambient sound fades out as for a normal fade

            // Freeze the current picture so it can be torn up.
            yield return new WaitForEndOfFrame();
            _shot = ScreenCapture.CaptureScreenshotAsTexture();
            _feed.texture = _shot;
            foreach (var s in _slices) s.texture = _shot;
            _feed.enabled = true;
            _black.enabled = true;

            // 1. Glitch: shifted, colour-split slices and a jittering picture.
            Play(_sounds.glitch, 0.8f);
            for (float t = 0f; t < 0.45f; t += 0.045f)
            {
                Glitch(Mathf.Lerp(0.4f, 1f, t / 0.45f));
                yield return Wait(0.045f);
            }
            foreach (var s in _slices) s.enabled = false;
            _feed.rectTransform.anchoredPosition = Vector2.zero;

            // 2. CRT power-off: squash into a white line, then the line into a dot, then the dot fades.
            Play(_sounds.powerOff, 0.7f);
            var frt = _feed.rectTransform;
            yield return Animate(0.16f, t =>
            {
                float e = t * t;
                frt.localScale = new Vector3(1f + 0.04f * t, Mathf.Lerp(1f, 0.006f, e), 1f);
                SetAlpha(_feedWhite, Mathf.Lerp(0f, 1f, t));
            });
            yield return Animate(0.12f, t => frt.localScale = new Vector3(Mathf.Lerp(1.04f, 0f, t * t), 0.006f, 1f));
            _feed.enabled = false;
            _feedWhite.enabled = false;
            _dot.enabled = true;
            yield return Animate(0.22f, t =>
            {
                SetAlpha(_dot, 1f - t);
                _dot.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 0.3f, t);
            });
            _dot.enabled = false;

            // 3. Static and SIGNAL LOST while the next scene loads.
            var load = SceneManager.LoadSceneAsync(sceneName);
            if (load != null) load.allowSceneActivation = false;
            _noise.enabled = true;
            _lost.enabled = _reconnect.enabled = true;
            float shown = 0f;
            while (shown < 0.75f || (load != null && load.progress < 0.9f))
            {
                StepStatic(shown, 0.55f);
                shown += Time.unscaledDeltaTime;
                yield return null;
            }
            _lost.enabled = _reconnect.enabled = false;
            if (load != null)
            {
                load.allowSceneActivation = true;
                while (!load.isDone) { StepStatic(shown, 0.55f); yield return null; }
            }
            else
            {
                SceneManager.LoadScene(sceneName);
            }
            yield return null; // let the new scene run Awake/Start

            // 4. New feed: black bars open from a bright centre line; static fades out.
            _black.enabled = false;
            _topBar.enabled = _bottomBar.enabled = _line.enabled = true;
            Play(_sounds.powerOn, 0.7f);
            yield return Animate(0.32f, t =>
            {
                float e = 1f - (1f - t) * (1f - t);
                float half = _root.rect.height * 0.5f;
                _topBar.rectTransform.anchoredPosition = new Vector2(0f, e * half);
                _bottomBar.rectTransform.anchoredPosition = new Vector2(0f, -e * half);
                SetAlpha(_line, 1f - t);
                StepStatic(shown, 0.55f * (1f - t));
                shown += Time.unscaledDeltaTime;
            });
            _topBar.enabled = _bottomBar.enabled = _line.enabled = _noise.enabled = false;
            _blocker.raycastTarget = false; // the new screen is usable while the readout fades

            // 5. Camera readout, then fade it away.
            _osd.alpha = 1f;
            for (float t = 0f; t < 1.4f; t += Time.unscaledDeltaTime)
            {
                _rec.enabled = Mathf.Repeat(t, 0.8f) < 0.5f;
                _clock.text = System.DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss") + $":{Mathf.FloorToInt(t * 30f) % 30:00}";
                yield return null;
            }
            yield return Animate(0.4f, t => _osd.alpha = 1f - t);
            Destroy(gameObject);
        }

        private void Glitch(float amount)
        {
            float w = _root.rect.width;
            _feed.rectTransform.anchoredPosition = new Vector2(Random.Range(-14f, 14f) * amount, Random.Range(-4f, 4f) * amount);
            foreach (var s in _slices)
            {
                bool on = Random.value < 0.75f;
                s.enabled = on;
                if (!on) continue;
                float y = Random.value * 0.95f, h = Random.Range(0.02f, 0.12f) * amount;
                var rt = s.rectTransform;
                rt.anchorMin = new Vector2(0f, y);
                rt.anchorMax = new Vector2(1f, Mathf.Min(1f, y + h));
                rt.anchoredPosition = new Vector2(Random.Range(-0.08f, 0.08f) * w * amount, 0f);
                s.uvRect = new Rect(0f, y, 1f, Mathf.Min(1f, y + h) - y);
                float r = Random.value;
                s.color = r < 0.33f ? new Color(1f, 0.45f, 0.55f) : r < 0.66f ? new Color(0.5f, 1f, 1f) : Color.white;
            }
        }

        private void StepStatic(float t, float alpha)
        {
            for (int i = 0; i < _noisePixels.Length; i++)
            {
                byte v = (byte)Random.Range(0, 256);
                _noisePixels[i] = new Color32(v, v, v, 255);
            }
            _noiseTex.SetPixels32(_noisePixels);
            _noiseTex.Apply(false);
            _noise.uvRect = new Rect(Random.value, Random.value, 1f, 1f);
            SetAlpha(_noise, alpha * (0.85f + 0.15f * Mathf.Sin(t * 40f)));
            if (_lost.enabled) _lost.color = new Color(Red.r, Red.g, Red.b, Mathf.Repeat(t, 0.6f) < 0.4f ? 1f : 0.15f);
        }

        private static IEnumerator Animate(float seconds, System.Action<float> step)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                step(Mathf.Clamp01(t / seconds));
                yield return null;
            }
            step(1f);
        }

        private static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }

        private static void SetAlpha(Graphic g, float a)
        {
            var c = g.color;
            c.a = a;
            g.color = c;
        }

        private static void Play(AudioClip clip, float volume)
        {
            if (clip != null) UiAudio.Play(clip, volume);
        }

        // ---------------------------------------------------------------- building

        private void Build()
        {
            _glowTex = MakeGlowTexture();
            _noiseTex = new Texture2D(240, 135, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            _noisePixels = new Color32[240 * 135];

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
            _blocker.color = Color.clear; // swallows clicks until the new feed is up

            _black = Fill("Black", Color.black);
            _black.enabled = false;

            _feed = Rect("Feed", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            _feed.raycastTarget = false;
            _feed.enabled = false;
            _feedWhite = Rect("Whiteout", _feed.rectTransform, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            _feedWhite.color = new Color(0.9f, 0.98f, 1f, 0f);
            _feedWhite.raycastTarget = false;

            _slices = new RawImage[7];
            for (int i = 0; i < _slices.Length; i++)
            {
                _slices[i] = Rect("Slice", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
                _slices[i].raycastTarget = false;
                _slices[i].enabled = false;
            }

            var dot = Rect("Dot", _root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            dot.sizeDelta = new Vector2(120f, 120f);
            _dot = dot.gameObject.AddComponent<Image>();
            _dot.sprite = Sprite.Create(_glowTex, new Rect(0, 0, _glowTex.width, _glowTex.height), new Vector2(0.5f, 0.5f));
            _dot.color = new Color(0.9f, 0.98f, 1f, 1f);
            _dot.raycastTarget = false;
            _dot.enabled = false;

            _noise = Rect("Static", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            _noise.texture = _noiseTex;
            _noise.color = new Color(0.75f, 0.85f, 0.9f, 0f);
            _noise.raycastTarget = false;
            _noise.enabled = false;

            _lost = Label("SignalLost", _root, "SIGNAL LOST", 64, Red, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), TextAnchor.MiddleCenter);
            _reconnect = Label("Reconnecting", _root, "RECONNECTING...", 26, new Color(0.85f, 0.9f, 0.95f, 0.9f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), TextAnchor.MiddleCenter);
            _lost.enabled = _reconnect.enabled = false;

            // Black bars that open from the centre onto the new scene.
            _topBar = Fill("TopBar", Color.black, new Vector2(0f, 0.5f), Vector2.one);
            _bottomBar = Fill("BottomBar", Color.black, Vector2.zero, new Vector2(1f, 0.5f));
            var line = Rect("Line", _root, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f));
            line.sizeDelta = new Vector2(0f, 6f);
            _line = line.gameObject.AddComponent<Image>();
            _line.color = new Color(0.9f, 0.98f, 1f, 1f);
            _line.raycastTarget = false;
            _topBar.enabled = _bottomBar.enabled = _line.enabled = false;

            // Camera readout.
            var osd = Rect("Readout", _root, Vector2.zero, Vector2.one);
            _osd = osd.gameObject.AddComponent<CanvasGroup>();
            _osd.alpha = 0f;
            _osd.blocksRaycasts = false;
            _rec = Label("Rec", osd, "● REC", 30, Red, new Vector2(0f, 1f), new Vector2(60f, -54f), TextAnchor.MiddleLeft);
            Label("Camera", osd, _cameraLabel, 30, Cyan, new Vector2(0f, 1f), new Vector2(200f, -54f), TextAnchor.MiddleLeft);
            _clock = Label("Clock", osd, "", 24, new Color(0.85f, 0.92f, 0.96f, 0.9f), new Vector2(1f, 1f), new Vector2(-60f, -54f),
                TextAnchor.MiddleRight);
            // Viewfinder corners.
            for (int cx = 0; cx <= 1; cx++)
            for (int cy = 0; cy <= 1; cy++)
            {
                var corner = new Vector2(cx, cy);
                var inset = new Vector2(cx == 0 ? 36f : -36f, cy == 0 ? 36f : -36f);
                Bar(osd, corner, inset, new Vector2(70f, 4f), cx == 0 ? 0f : 1f, cy == 0 ? 0f : 1f);
                Bar(osd, corner, inset, new Vector2(4f, 70f), cx == 0 ? 0f : 1f, cy == 0 ? 0f : 1f);
            }

            Canvas.ForceUpdateCanvases();
        }

        private void Bar(RectTransform parent, Vector2 corner, Vector2 offset, Vector2 size, float px, float py)
        {
            var rt = Rect("Corner", parent, corner, corner);
            rt.pivot = new Vector2(px, py);
            rt.sizeDelta = size;
            rt.anchoredPosition = offset;
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0.9f, 0.96f, 1f, 0.8f);
            img.raycastTarget = false;
        }

        private Image Fill(string name, Color color) => Fill(name, color, Vector2.zero, Vector2.one);

        private Image Fill(string name, Color color, Vector2 min, Vector2 max)
        {
            var img = Rect(name, _root, min, max).gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private Text Label(string name, RectTransform parent, string content, int size, Color color, Vector2 anchor,
            Vector2 offset, TextAnchor align)
        {
            var rt = Rect(name, parent, anchor, anchor);
            rt.pivot = new Vector2(align == TextAnchor.MiddleLeft ? 0f : align == TextAnchor.MiddleRight ? 1f : 0.5f, 0.5f);
            rt.sizeDelta = new Vector2(900f, size * 1.5f);
            rt.anchoredPosition = offset;
            var text = rt.gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = content;
            var shadow = rt.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>Soft round glow (bright centre fading to clear) for the power-off dot.</summary>
        private static Texture2D MakeGlowTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, d * d * d));
            }
            tex.Apply();
            return tex;
        }
    }
}
