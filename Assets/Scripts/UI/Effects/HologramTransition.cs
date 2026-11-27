using System.Collections;
using RogueProtocol.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// "Hologram dissolve" scene transition (Campaign into the character lobby). The current picture turns into a
    /// flickering cyan hologram, then breaks into pixel blocks that stream off to the right like data being uploaded,
    /// sweeping from the left edge. While the next scene loads, an UPLOADING readout fills a bar. Then a bright cyan
    /// scan line runs down the screen and the new scene assembles block by block behind it, each block flashing cyan
    /// as it lands. Built in code, kept across the scene load, destroys itself at the end; blocks clicks until the
    /// new picture is up.
    /// </summary>
    public class HologramTransition : MonoBehaviour
    {
        private static readonly Color Cyan = new Color(0.35f, 0.95f, 1f);
        private const int Cols = 64, Rows = 36;

        private static HologramTransition _active;

        /// <summary>True while a transition is running (ignore further clicks).</summary>
        public static bool Busy => _active != null;

        private Font _font;
        private CameraFeedTransition.Sounds _sounds;
        private string _label;

        private RectTransform _root;
        private Image _blocker, _black, _scan, _scanGlow, _barBack, _barFill;
        private UiBlockField _picture, _cover;
        private Text _status, _percent;
        private Texture2D _shot, _glowTex;
        private float[] _delay, _speed, _wobble;

        /// <param name="label">Shown while loading, e.g. "LOCKER ROOM".</param>
        /// <param name="sounds">glitch: the picture breaking up; powerOn: the scan rebuilding the new scene.</param>
        public static void LoadScene(string sceneName, string label, Font font, CameraFeedTransition.Sounds sounds)
        {
            if (_active != null || CameraFeedTransition.Busy) return;
            var go = new GameObject("HologramTransition");
            DontDestroyOnLoad(go);
            _active = go.AddComponent<HologramTransition>();
            _active._font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _active._sounds = sounds ?? new CameraFeedTransition.Sounds();
            _active._label = label;
            _active.Build();
            _active.StartCoroutine(_active.Run(sceneName));
        }

        private void OnDestroy()
        {
            if (_active == this) _active = null;
            if (_shot != null) Destroy(_shot);
            if (_glowTex != null) Destroy(_glowTex);
        }

        // ---------------------------------------------------------------- sequence

        private IEnumerator Run(string sceneName)
        {
            ScreenFader.NotifyTransition(0.5f); // ambient sound fades out as for a normal fade

            yield return new WaitForEndOfFrame();
            _shot = ScreenCapture.CaptureScreenshotAsTexture();
            _picture.texture = _shot;
            _picture.enabled = true;
            _black.enabled = true;

            var r = _root.rect;
            float bw = r.width / Cols, bh = r.height / Rows;
            int n = Cols * Rows;
            _delay = new float[n];
            _speed = new float[n];
            _wobble = new float[n];
            for (int i = 0; i < n; i++)
            {
                float x = (i % Cols) / (float)(Cols - 1);
                _delay[i] = x * 0.42f + Random.Range(0f, 0.16f);         // sweeps in from the left edge
                _speed[i] = Random.Range(0.7f, 1.3f);
                _wobble[i] = Random.Range(-1f, 1f);
            }

            // 1. The picture turns into a flickering hologram: cyan tint, rows jittering sideways.
            Play(_sounds.glitch, 0.75f);
            yield return Animate(0.22f, t => DrawPicture(r, bw, bh, t, -1f));

            // 2. Disintegrate: blocks shrink, flare cyan and stream off to the right.
            const float dissolve = 0.85f;
            yield return Animate(dissolve, t => DrawPicture(r, bw, bh, 1f, t * dissolve));
            _picture.enabled = false;

            // 3. Uploading readout while the next scene loads.
            var load = SceneManager.LoadSceneAsync(sceneName);
            if (load != null) load.allowSceneActivation = false;
            _status.enabled = _percent.enabled = _barBack.enabled = _barFill.enabled = true;
            float shown = 0f;
            while (shown < 0.55f || (load != null && load.progress < 0.9f))
            {
                float p = Mathf.Min(Mathf.Clamp01(shown / 0.55f), load != null ? Mathf.Clamp01(load.progress / 0.9f) : 1f);
                ShowProgress(p, shown);
                shown += Time.unscaledDeltaTime;
                yield return null;
            }
            ShowProgress(1f, shown);
            yield return Wait(0.12f);

            // Cover the screen with black blocks before the new scene appears under them.
            DrawCover(r, bw, bh, -1f);
            _cover.enabled = true;
            _black.enabled = false;
            _status.enabled = _percent.enabled = _barBack.enabled = _barFill.enabled = false;
            if (load != null)
            {
                load.allowSceneActivation = true;
                while (!load.isDone) yield return null;
            }
            else SceneManager.LoadScene(sceneName);
            yield return null; // let the new scene run Awake/Start

            // 4. Scan line runs down; the new scene assembles behind it, block by block.
            for (int i = 0; i < n; i++)
            {
                float fromTop = (i / Cols) / (float)(Rows - 1);
                _delay[i] = fromTop * 0.6f + Random.Range(0f, 0.12f);
            }
            Play(_sounds.powerOn, 0.7f);
            _scan.enabled = _scanGlow.enabled = true;
            const float rebuild = 0.95f;
            yield return Animate(rebuild, t =>
            {
                float time = t * rebuild;
                DrawCover(r, bw, bh, time);
                float y = Mathf.Lerp(r.height * 0.5f, -r.height * 0.5f, Mathf.Clamp01(time / 0.66f));
                _scan.rectTransform.anchoredPosition = _scanGlow.rectTransform.anchoredPosition = new Vector2(0f, y);
                float a = 1f - Mathf.Clamp01((time - 0.62f) / 0.25f);
                SetAlpha(_scan, a);
                SetAlpha(_scanGlow, 0.55f * a);
                _blocker.raycastTarget = time < 0.7f;
            });
            Destroy(gameObject);
        }

        /// <summary>The captured picture as blocks. <paramref name="tint"/> 0..1 = how hologram-like it is;
        /// <paramref name="time"/> &lt; 0 = still whole, else seconds into the dissolve.</summary>
        private void DrawPicture(Rect r, float bw, float bh, float tint, float time)
        {
            var q = _picture.quads;
            q.Clear();
            var holo = Color.Lerp(Color.white, new Color(0.55f, 1f, 1f, 1f), tint);
            float flicker = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * 60f);
            int rowShift = Random.Range(0, Rows);
            for (int row = 0; row < Rows; row++)
            {
                // Hologram jitter: a few rows slip sideways each frame.
                float jitter = (row == rowShift || Random.value < 0.06f * tint) ? Random.Range(-14f, 14f) * tint : 0f;
                for (int col = 0; col < Cols; col++)
                {
                    int i = row * Cols + col;
                    var home = new Rect(r.xMin + col * bw + jitter, r.yMin + row * bh, bw, bh);
                    var uv = new Rect(col / (float)Cols, row / (float)Rows, 1f / Cols, 1f / Rows);
                    var c = holo * flicker;
                    c.a = 1f;
                    if (time >= 0f)
                    {
                        float k = (time - _delay[i]) / (0.42f / _speed[i]);
                        if (k >= 1f) continue;
                        if (k > 0f)
                        {
                            // Shrinks to a data pixel, flares cyan and accelerates off to the right.
                            float s = Mathf.Lerp(1f, 0.32f, Mathf.Sqrt(k));
                            float dx = k * k * r.width * 0.45f * _speed[i];
                            float dy = Mathf.Sin(k * 9f + _wobble[i] * 3f) * bh * 0.5f * k * _wobble[i];
                            var center = home.center + new Vector2(dx, dy);
                            home = new Rect(center.x - bw * s * 0.5f, center.y - bh * s * 0.5f, bw * s, bh * s);
                            c = Color.Lerp(c, new Color(0.7f, 1f, 1f, 1f), Mathf.Clamp01(k * 3f));
                            c.a = 1f - k * k;
                        }
                    }
                    q.Add(new UiBlockField.Quad { rect = home, uv = uv, color = c });
                }
            }
            _picture.SetVerticesDirty();
        }

        /// <summary>Black blocks over the new scene. <paramref name="time"/> &lt; 0 = all solid, else seconds into the
        /// rebuild: each block flashes cyan as the scan reaches it, then clears.</summary>
        private void DrawCover(Rect r, float bw, float bh, float time)
        {
            var q = _cover.quads;
            q.Clear();
            for (int row = 0; row < Rows; row++)
            for (int col = 0; col < Cols; col++)
            {
                int i = row * Cols + col;
                // Rows count up from the bottom; the scan starts at the top.
                var rect = new Rect(r.xMin + col * bw, r.yMax - (row + 1) * bh, bw, bh);
                var c = Color.black;
                if (time >= 0f)
                {
                    float k = (time - _delay[i]) / 0.2f;
                    if (k >= 1f) continue;
                    if (k > 0f)
                    {
                        // Lands as a bright cyan pixel that shrinks and fades, showing the scene under it.
                        float s = Mathf.Lerp(1f, 0.45f, k);
                        var center = rect.center;
                        rect = new Rect(center.x - bw * s * 0.5f, center.y - bh * s * 0.5f, bw * s, bh * s);
                        c = Color.Lerp(new Color(0.6f, 1f, 1f, 0.9f), new Color(Cyan.r, Cyan.g, Cyan.b, 0f), k);
                    }
                }
                q.Add(new UiBlockField.Quad { rect = rect, uv = new Rect(0f, 0f, 1f, 1f), color = c });
            }
            _cover.SetVerticesDirty();
        }

        private void ShowProgress(float p, float t)
        {
            _barFill.rectTransform.anchorMax = new Vector2(p, 1f);
            _percent.text = $"{Mathf.RoundToInt(p * 100f)}%";
            var c = Cyan;
            c.a = Mathf.Repeat(t, 0.5f) < 0.35f ? 1f : 0.55f;
            _status.color = c;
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
            _blocker.color = Color.clear; // swallows clicks until the new picture is up

            _black = Rect("Black", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            _black.color = new Color(0.01f, 0.03f, 0.05f, 1f);
            _black.raycastTarget = false;
            _black.enabled = false;

            _picture = Rect("Picture", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<UiBlockField>();
            _picture.raycastTarget = false;
            _picture.enabled = false;

            _cover = Rect("Cover", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<UiBlockField>();
            _cover.raycastTarget = false;
            _cover.enabled = false;

            // Uploading readout.
            _status = Label("Status", $"UPLOADING  //  {_label}", 34, new Vector2(0f, 46f));
            _percent = Label("Percent", "0%", 26, new Vector2(0f, -46f));
            _percent.color = new Color(0.85f, 0.95f, 1f, 0.9f);
            var bar = Rect("Bar", _root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            bar.sizeDelta = new Vector2(520f, 8f);
            _barBack = bar.gameObject.AddComponent<Image>();
            _barBack.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.18f);
            _barBack.raycastTarget = false;
            _barFill = Rect("Fill", bar, Vector2.zero, new Vector2(0f, 1f)).gameObject.AddComponent<Image>();
            _barFill.color = Cyan;
            _barFill.raycastTarget = false;
            _status.enabled = _percent.enabled = _barBack.enabled = _barFill.enabled = false;

            // Scan line: a soft wide glow and a bright core.
            var glow = Rect("ScanGlow", _root, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f));
            glow.sizeDelta = new Vector2(0f, 90f);
            _scanGlow = glow.gameObject.AddComponent<Image>();
            _scanGlow.sprite = Sprite.Create(_glowTex, new Rect(0, 0, _glowTex.width, _glowTex.height), new Vector2(0.5f, 0.5f));
            _scanGlow.color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.55f);
            _scanGlow.raycastTarget = false;
            var line = Rect("Scan", _root, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f));
            line.sizeDelta = new Vector2(0f, 4f);
            _scan = line.gameObject.AddComponent<Image>();
            _scan.color = new Color(0.85f, 1f, 1f, 1f);
            _scan.raycastTarget = false;
            _scan.enabled = _scanGlow.enabled = false;

            Canvas.ForceUpdateCanvases();
        }

        private Text Label(string name, string content, int size, Vector2 offset)
        {
            var rt = Rect(name, _root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            rt.sizeDelta = new Vector2(1200f, size * 1.5f);
            rt.anchoredPosition = offset;
            var text = rt.gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.color = Cyan;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = content;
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

        /// <summary>Soft glow, bright in the middle row fading up and down (the scan line's halo).</summary>
        private static Texture2D MakeGlowTexture()
        {
            const int w = 4, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
            {
                float d = Mathf.Clamp01(1f - Mathf.Abs((y + 0.5f) / h * 2f - 1f));
                for (int x = 0; x < w; x++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, d * d));
            }
            tex.Apply();
            return tex;
        }
    }
}
