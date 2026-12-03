using System.Collections;
using RogueProtocol.Audio;
using UnityEngine;
using RogueProtocol.Core;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// "Target lock" scene transition (character select into the difficulty screen). The picture freezes; red
    /// targeting brackets snap in from wide onto the picked fighter, a scan line runs down over them with a readout
    /// beside them, then FIGHTER LOCKED // NAME stamps on above them and the brackets flash. The view zooms into the
    /// fighter and goes black while the next scene loads, which then opens behind a bright scan line. Built in code,
    /// kept across the scene load, destroys itself at the end; blocks clicks until the new screen is up.
    /// </summary>
    public class TargetLockTransition : MonoBehaviour
    {
        private static readonly Color Red = new Color(1f, 0.25f, 0.35f);
        private static readonly Color Cyan = new Color(0.35f, 0.95f, 1f);

        private static TargetLockTransition _active;

        /// <summary>True while a transition is running (ignore further clicks).</summary>
        public static bool Busy => _active != null;

        private Font _font;
        private CameraFeedTransition.Sounds _sounds;
        private string _name, _stamp = "FIGHTER LOCKED";
        private RectTransform _target;

        private RectTransform _root;
        private Image _blocker, _black, _tint, _scan, _scanGlow, _openLine;
        private RawImage _shot;
        private RectTransform[] _corners;
        private Image[] _cornerParts;
        private Text _locked, _fighter, _readout;
        private Texture2D _shotTex, _glowTex;

        /// <param name="target">The picked fighter's portrait: the brackets lock onto its on-screen rect.</param>
        /// <param name="sounds">glitch: brackets lock on; powerOff: the stamp; powerOn: the new screen opening.</param>
        /// <param name="stamp">The words stamped above the brackets (the campaign locks onto an enemy: TARGET LOCKED).</param>
        public static void LoadScene(string sceneName, RectTransform target, string fighterName, Font font,
            CameraFeedTransition.Sounds sounds, string stamp = "FIGHTER LOCKED")
        {
            if (_active != null || CameraFeedTransition.Busy || HologramTransition.Busy) return;
            var go = new GameObject("TargetLockTransition");
            DontDestroyOnLoad(go);
            _active = go.AddComponent<TargetLockTransition>();
            _active._font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _active._sounds = sounds ?? new CameraFeedTransition.Sounds();
            _active._name = string.IsNullOrEmpty(fighterName) ? "FIGHTER" : fighterName.ToUpperInvariant();
            _active._stamp = stamp;
            _active._target = target;
            _active.Build();
            _active.StartCoroutine(_active.Run(sceneName));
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
            ScreenFader.NotifyTransition(0.5f); // ambient sound fades out as for a normal fade
            var load = AsyncSceneLoad.Begin(sceneName);   // loads in the background during the lock-on

            // Where the fighter is, in this overlay's space (before freezing the picture).
            var r = _root.rect;
            var lockRect = TargetRect(r);
            yield return new WaitForEndOfFrame();
            _shotTex = ScreenCapture.CaptureScreenshotAsTexture();
            _shot.texture = _shotTex;
            _shot.enabled = true;

            // 1. Brackets snap in from wide onto the fighter, with a slight overshoot; the picture tints red.
            Play(_sounds.glitch, 0.7f);
            var wide = new Rect(lockRect.center - lockRect.size, lockRect.size * 2f);
            SetCorners(wide, 0f);
            foreach (var rt in _corners) rt.gameObject.SetActive(true);
            yield return Animate(0.26f, t =>
            {
                float e = Overshoot(t);
                SetCorners(LerpRect(wide, lockRect, e), Mathf.Clamp01(t * 3f));
                SetAlpha(_tint, 0.18f * t);
            });

            // 2. Scan line down over the fighter, with a readout counting up beside the brackets.
            _scan.enabled = _scanGlow.enabled = _readout.enabled = true;
            // Beside the brackets, on whichever side has room.
            bool right = lockRect.xMax + 460f < r.xMax;
            _readout.rectTransform.pivot = new Vector2(right ? 0f : 1f, 1f);
            _readout.alignment = right ? TextAnchor.UpperLeft : TextAnchor.UpperRight;
            _readout.rectTransform.anchoredPosition = new Vector2(right ? lockRect.xMax + 24f : lockRect.xMin - 24f, lockRect.yMax - 10f);
            yield return Animate(0.5f, t =>
            {
                float y = Mathf.Lerp(lockRect.yMax, lockRect.yMin, t);
                _scan.rectTransform.anchoredPosition = _scanGlow.rectTransform.anchoredPosition = new Vector2(lockRect.center.x, y);
                _scan.rectTransform.sizeDelta = new Vector2(lockRect.width + 30f, 3f);
                _scanGlow.rectTransform.sizeDelta = new Vector2(lockRect.width + 60f, 46f);
                int pct = Mathf.RoundToInt(t * 100f);
                _readout.text = $"SCANNING  {pct,3}%\nBIO-SIGNATURE  {(t > 0.5f ? "MATCH" : "....")}\nCOMBAT RATING  {(t > 0.8f ? "S" : "-")}";
                // Brackets tick: a little pulse in step with the scan.
                SetCorners(lockRect, 0.75f + 0.25f * Mathf.Sin(t * 40f));
            });
            _scan.enabled = _scanGlow.enabled = false;

            // 3. FIGHTER LOCKED // NAME stamps on above the brackets; the brackets flash white.
            Play(_sounds.powerOff, 0.8f);
            var labelPos = new Vector2(lockRect.center.x, Mathf.Min(lockRect.yMax + 70f, r.yMax - 90f));
            _locked.rectTransform.anchoredPosition = labelPos;
            _fighter.rectTransform.anchoredPosition = labelPos + new Vector2(0f, -52f);
            _locked.enabled = _fighter.enabled = true;
            yield return Animate(0.22f, t =>
            {
                float e = 1f - (1f - t) * (1f - t);
                _locked.rectTransform.localScale = _fighter.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.7f, 1f, e);
                SetAlpha(_locked, t);
                SetAlpha(_fighter, t);
                var flash = Color.Lerp(Color.white, Red, t);
                foreach (var p in _cornerParts) p.color = flash;
            });
            yield return Wait(0.35f);

            // 4. Zoom into the fighter while the picture goes black; the brackets fly outward with the zoom.
            _readout.enabled = false;
            var c = lockRect.center;
            var screenCentre = new Vector2((c.x - r.xMin) / r.width, (c.y - r.yMin) / r.height);
            _black.enabled = true;
            yield return Animate(0.42f, t =>
            {
                float e = t * t;
                float z = Mathf.Lerp(1f, 3.2f, e);
                _shot.uvRect = new Rect(screenCentre.x * (1f - 1f / z), screenCentre.y * (1f - 1f / z), 1f / z, 1f / z);
                SetCorners(new Rect(c - lockRect.size * 0.5f * z, lockRect.size * z), 1f - t);
                SetAlpha(_locked, 1f - t);
                SetAlpha(_fighter, 1f - t);
                SetAlpha(_black, Mathf.Clamp01((t - 0.35f) / 0.65f));
            });
            _shot.enabled = _tint.enabled = _locked.enabled = _fighter.enabled = false;
            foreach (var rt in _corners) rt.gameObject.SetActive(false);

            // 5. Switch to the next scene behind the black (mostly loaded by now).
            yield return AsyncSceneLoad.Finish(load, sceneName);

            // 6. The new screen opens behind a bright scan line running down it.
            Play(_sounds.powerOn, 0.7f);
            _openLine.enabled = true;
            yield return Animate(0.45f, t =>
            {
                float e = 1f - (1f - t) * (1f - t);
                float y = Mathf.Lerp(r.yMax, r.yMin, e);
                _openLine.rectTransform.anchoredPosition = new Vector2(0f, y);
                // The black shrinks to the part the line hasn't passed yet.
                _black.rectTransform.anchorMax = new Vector2(1f, Mathf.Clamp01((y - r.yMin) / r.height));
                SetAlpha(_openLine, 1f - Mathf.Clamp01((t - 0.7f) / 0.3f));
                _blocker.raycastTarget = t < 0.6f;
            });
            Destroy(gameObject);
        }

        /// <summary>The fighter's on-screen rect in the root's space (centre of the screen if there is no target).</summary>
        private Rect TargetRect(Rect r)
        {
            if (_target == null) return new Rect(-160f, -260f, 320f, 520f);
            var corners = new Vector3[4];
            _target.GetWorldCorners(corners);            // overlay canvas: these are screen pixels
            var cam = (Camera)null;
            var canvas = _target.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) cam = canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_root,
                RectTransformUtility.WorldToScreenPoint(cam, corners[0]), null, out var a);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_root,
                RectTransformUtility.WorldToScreenPoint(cam, corners[2]), null, out var b);
            var rect = UnityEngine.Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            // A little tighter than the portrait's frame box, which has room around him.
            rect = new Rect(rect.x + rect.width * 0.1f, rect.y + rect.height * 0.02f, rect.width * 0.8f, rect.height * 0.96f);
            return rect;
        }

        private void SetCorners(Rect rect, float alpha)
        {
            _corners[0].anchoredPosition = new Vector2(rect.xMin, rect.yMin);
            _corners[1].anchoredPosition = new Vector2(rect.xMin, rect.yMax);
            _corners[2].anchoredPosition = new Vector2(rect.xMax, rect.yMax);
            _corners[3].anchoredPosition = new Vector2(rect.xMax, rect.yMin);
            foreach (var p in _cornerParts) SetAlpha(p, alpha);
        }

        private static UnityEngine.Rect LerpRect(UnityEngine.Rect a, UnityEngine.Rect b, float t) =>
            UnityEngine.Rect.MinMaxRect(Mathf.LerpUnclamped(a.xMin, b.xMin, t), Mathf.LerpUnclamped(a.yMin, b.yMin, t),
                            Mathf.LerpUnclamped(a.xMax, b.xMax, t), Mathf.LerpUnclamped(a.yMax, b.yMax, t));

        private static float Overshoot(float t)
        {
            const float s = 1.6f;
            t -= 1f;
            return t * t * ((s + 1f) * t + s) + 1f;
        }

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
            var glowSprite = Sprite.Create(_glowTex, new Rect(0, 0, _glowTex.width, _glowTex.height), new Vector2(0.5f, 0.5f));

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
            _blocker.color = Color.clear; // swallows clicks until the new screen is up

            _shot = Rect("Picture", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
            _shot.raycastTarget = false;
            _shot.enabled = false;

            _tint = Rect("Tint", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            _tint.color = new Color(Red.r * 0.4f, 0f, 0.02f, 0f);
            _tint.raycastTarget = false;

            // Four corner brackets (each an L of two bars), positioned by their corner point.
            _corners = new RectTransform[4];
            var parts = new System.Collections.Generic.List<Image>();
            var dirs = new[] { new Vector2(1, 1), new Vector2(1, -1), new Vector2(-1, -1), new Vector2(-1, 1) };
            for (int i = 0; i < 4; i++)
            {
                var corner = Rect($"Corner_{i}", _root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                corner.sizeDelta = Vector2.zero;
                const float arm = 64f, thick = 5f;
                var d = dirs[i];
                parts.Add(Bar(corner, new Vector2(d.x > 0 ? 0f : 1f, 0.5f), new Vector2(arm, thick), new Vector2(0f, d.y * thick * 0.5f)));
                parts.Add(Bar(corner, new Vector2(0.5f, d.y > 0 ? 0f : 1f), new Vector2(thick, arm), new Vector2(d.x * thick * 0.5f, 0f)));
                corner.gameObject.SetActive(false);
                _corners[i] = corner;
            }
            _cornerParts = parts.ToArray();

            var glow = Rect("ScanGlow", _root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _scanGlow = glow.gameObject.AddComponent<Image>();
            _scanGlow.sprite = glowSprite;
            _scanGlow.color = new Color(Red.r, Red.g, Red.b, 0.45f);
            _scanGlow.raycastTarget = false;
            var line = Rect("Scan", _root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _scan = line.gameObject.AddComponent<Image>();
            _scan.color = new Color(1f, 0.75f, 0.8f, 1f);
            _scan.raycastTarget = false;
            _scan.enabled = _scanGlow.enabled = false;

            _readout = Label("Readout", 22, new Color(Cyan.r, Cyan.g, Cyan.b, 0.95f), TextAnchor.UpperLeft, new Vector2(0f, 1f));
            _readout.rectTransform.sizeDelta = new Vector2(420f, 100f);
            _locked = Label("Locked", 60, Red, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f));
            _locked.text = _stamp;
            _fighter = Label("Fighter", 34, new Color(1f, 0.9f, 0.92f, 1f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f));
            _fighter.text = $"//  {_name}";
            _readout.enabled = _locked.enabled = _fighter.enabled = false;

            _black = Rect("Black", _root, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            _black.color = new Color(0f, 0f, 0f, 0f);
            _black.raycastTarget = false;
            _black.enabled = false;

            var open = Rect("OpenLine", _root, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f));
            open.sizeDelta = new Vector2(0f, 4f);
            _openLine = open.gameObject.AddComponent<Image>();
            _openLine.color = new Color(1f, 0.8f, 0.85f, 1f);
            _openLine.raycastTarget = false;
            _openLine.enabled = false;

            Canvas.ForceUpdateCanvases();
        }

        private static Image Bar(RectTransform corner, Vector2 pivot, Vector2 size, Vector2 offset)
        {
            var rt = Rect("Bar", corner, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            rt.pivot = pivot;
            rt.sizeDelta = size;
            rt.anchoredPosition = offset;
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Red;
            img.raycastTarget = false;
            return img;
        }

        private Text Label(string name, int size, Color color, TextAnchor align, Vector2 pivot)
        {
            var rt = Rect(name, _root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            rt.pivot = pivot;
            rt.sizeDelta = new Vector2(1000f, size * 1.4f);
            var text = rt.gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var shadow = rt.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(3f, -3f);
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
