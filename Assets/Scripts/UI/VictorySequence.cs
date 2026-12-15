using System;
using System.Collections;
using System.Collections.Generic;
using RogueProtocol.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// The campaign's victory screen, played when the last enemy falls: the chain of command collapsing rank by rank,
    /// the GEN-CORP broadcast being hijacked and the beaten officers listed as liberated, a terminal shutting the
    /// regime's network down, then the title card. It builds its own UI (nothing to set up in a scene) and runs on
    /// unscaled time. Escape jumps to the title card; Enter, Space or a click there returns to the menu.
    /// </summary>
    public class VictorySequence : MonoBehaviour
    {
        private static readonly Color Cyan = new Color(0.1f, 0.95f, 1f);
        private static readonly Color Magenta = new Color(1f, 0.2f, 0.75f);
        private static readonly Color Red = new Color(1f, 0.2f, 0.28f);
        private static readonly Color Green = new Color(0.3f, 1f, 0.6f);
        private static readonly Color Ink = new Color(0.02f, 0.04f, 0.07f);

        private Font _font;
        private Sprite _city, _group;
        private Action _done;

        private RectTransform _content;          // everything but the static overlay: shaken as a whole
        private RawImage _noise;
        private Texture2D _noiseTex;
        private Color32[] _noiseBuf;
        private float _noiseAlpha, _noiseNext;
        private Image _flash;
        private AudioSource _audio;
        private float _shake;
        private bool _skip;
        private readonly List<Action<float>> _tickers = new List<Action<float>>();

        private AudioClip _sGlitch, _sBoom, _sClick, _sSting, _sSlam, _sStatic, _sBlip;

        /// <summary>Start the sequence. <paramref name="city"/> is the art behind REGIME OVERTHROWN and
        /// <paramref name="group"/> the art behind the final title card (city when null); either may be null.</summary>
        public static VictorySequence Begin(Font font, Sprite city, Action onDone, Sprite group = null)
        {
            var go = new GameObject("VictorySequence");
            var v = go.AddComponent<VictorySequence>();
            v._font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            v._city = city;
            v._group = group != null ? group : city;
            v._done = onDone;
            v.Build();
            v.StartCoroutine(v.Run());
            return v;
        }

        // ------------------------------------------------------------------ set-up

        private void Build()
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _content = Rect(canvasGo.transform, "Content");
            Stretch(_content);
            var black = Fill(_content, "Black", Color.black);
            black.rectTransform.offsetMin = new Vector2(-90f, -90f);
            black.rectTransform.offsetMax = new Vector2(90f, 90f);

            var noiseGo = new GameObject("Static", typeof(RectTransform));
            noiseGo.transform.SetParent(canvasGo.transform, false);
            Stretch(noiseGo.GetComponent<RectTransform>());
            _noise = noiseGo.AddComponent<RawImage>();
            _noise.raycastTarget = false;
            _noiseTex = new Texture2D(192, 108, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            _noiseBuf = new Color32[192 * 108];
            _noise.texture = _noiseTex;
            _noise.color = new Color(1f, 1f, 1f, 0f);

            _flash = Fill(canvasGo.transform, "Flash", new Color(1f, 1f, 1f, 0f));

            _audio = gameObject.AddComponent<AudioSource>();
            _audio.spatialBlend = 0f;
            _audio.playOnAwake = false;

            _sGlitch = Make("glitch", 0.28f, (t, k) => (UnityEngine.Random.value * 2f - 1f) * Mathf.Pow(1f - k, 2f) * (Mathf.Sin(t * 90f) > -0.2f ? 1f : 0.2f));
            _sBoom = Make("boom", 1.3f, (t, k) => (Mathf.Sin(2f * Mathf.PI * (36f + 90f * Mathf.Exp(-t * 7f)) * t) * 0.9f
                + (UnityEngine.Random.value * 2f - 1f) * 0.35f * Mathf.Exp(-t * 9f)) * Mathf.Exp(-t * 2.6f));
            _sClick = Make("click", 0.03f, (t, k) => Mathf.Sin(2f * Mathf.PI * 2600f * t) * (1f - k) * 0.5f);
            _sBlip = Make("blip", 0.09f, (t, k) => Mathf.Sin(2f * Mathf.PI * 880f * t) * (1f - k) * 0.4f);
            _sSting = Make("sting", 1.1f, (t, k) =>
            {
                float f = 220f * Mathf.Pow(2f, Mathf.Floor(k * 6f) / 12f * 3f);
                return (Mathf.Sin(2f * Mathf.PI * f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * f * 1.5f * t)) * 0.35f * (1f - k);
            });
            _sSlam = Make("slam", 0.8f, (t, k) => (Mathf.Sin(2f * Mathf.PI * (60f + 140f * Mathf.Exp(-t * 14f)) * t)
                + (UnityEngine.Random.value * 2f - 1f) * 0.5f * Mathf.Exp(-t * 20f)) * Mathf.Exp(-t * 4.5f));
            _sStatic = Make("static", 0.6f, (t, k) => (UnityEngine.Random.value * 2f - 1f) * 0.45f);
        }

        private static AudioClip Make(string name, float seconds, Func<float, float, float> f)
        {
            const int rate = 44100;
            int n = (int)(seconds * rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)rate, i / (float)n), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void Sfx(AudioClip clip, float volume = 0.7f)
        {
            if (clip != null) _audio.PlayOneShot(clip, volume * GameSettings.EffectsVolume);
        }

        // ------------------------------------------------------------------ per frame

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) _skip = true;

            _shake = Mathf.MoveTowards(_shake, 0f, dt * 40f);
            _content.anchoredPosition = _shake > 0.01f
                ? new Vector2(UnityEngine.Random.Range(-_shake, _shake), UnityEngine.Random.Range(-_shake, _shake))
                : Vector2.zero;

            for (int i = 0; i < _tickers.Count; i++) _tickers[i](dt);

            _noise.color = new Color(1f, 1f, 1f, _noiseAlpha);
            if (_noiseAlpha > 0.01f && Time.unscaledTime >= _noiseNext)
            {
                _noiseNext = Time.unscaledTime + 0.045f;
                for (int i = 0; i < _noiseBuf.Length; i++)
                {
                    byte g = (byte)UnityEngine.Random.Range(0, 255);
                    _noiseBuf[i] = new Color32(g, g, g, 255);
                }
                _noiseTex.SetPixels32(_noiseBuf);
                _noiseTex.Apply(false);
            }
        }

        private void OnDestroy()
        {
            if (_noiseTex != null) Destroy(_noiseTex);
        }

        // ------------------------------------------------------------------ the sequence

        private IEnumerator Run()
        {
            yield return W(0.6f);
            if (!_skip) yield return Chain();
            if (!_skip) yield return Broadcast();
            if (!_skip) yield return Terminal();
            yield return TitleCard();
            _done?.Invoke();
        }

        // ---- 1. the chain of command collapses

        private class Row
        {
            public RectTransform Rect;
            public Vector2 Base;
            public List<Image> Parts = new List<Image>();
            public Image Back, Stripe, Strike;
            public Text Name, Status;
            public Color BackColor;
        }

        private IEnumerator Chain()
        {
            var p = Panel("Chain");
            var title = Label(p, "", 34, Cyan, new Vector2(0f, 455f), new Vector2(1200f, 60f));
            yield return Type(title, "// CHAIN OF COMMAND //", 28f);

            int n = CampaignRoster.Count;
            var rows = new List<Row>();
            for (int k = 0; k < n; k++)                       // GENERAL at the top, GRUNT at the bottom
            {
                rows.Add(MakeRow(p, n - 1 - k, 350f - k * 84f));
                Sfx(_sBlip, 0.4f);
                yield return W(0.1f);
            }
            yield return W(0.9f);

            for (int k = rows.Count - 1; k >= 0; k--)         // collapse from the bottom up
                yield return Collapse(rows[k], k == 0);
            yield return W(0.6f);
            yield return FadeOut(p, 0.5f);

            // The line that crosses the screen.
            var band = Panel("Band");
            Box(band, "Top", Red, new Vector2(2200f, 6f), new Vector2(0f, 110f));
            Box(band, "Bottom", Red, new Vector2(2200f, 6f), new Vector2(0f, -110f));
            var line = Label(band, "CHAIN OF COMMAND: SEVERED.", 120, Red, new Vector2(2900f, 0f), new Vector2(3600f, 200f));
            Sfx(_sGlitch, 0.8f);
            float x = 2900f;
            while (x > -2900f && !_skip)
            {
                x -= 1700f * Time.unscaledDeltaTime;
                line.rectTransform.anchoredPosition = new Vector2(x, UnityEngine.Random.Range(-3f, 3f));
                yield return null;
            }
            Destroy(band.gameObject);
            yield return W(0.4f);

            // REGIME OVERTHROWN over the city.
            var t = Panel("Regime");
            if (_city != null)
            {
                var bg = CoverImage(t, _city, new Color(0.35f, 0.38f, 0.45f, 1f));
                yield return FadeGraphic(bg, 0f, 1f, 1f);
            }
            var a = Label(t, "REGIME", 190, Color.white, new Vector2(0f, 120f), new Vector2(1800f, 240f));
            var b = Label(t, "OVERTHROWN", 190, Cyan, new Vector2(0f, -90f), new Vector2(1800f, 240f));
            a.rectTransform.localScale = b.rectTransform.localScale = Vector3.one * 2.4f;
            Sfx(_sSlam, 1f);
            _shake = 34f;
            Flash(0.5f);
            float s = 0f;
            while (s < 0.22f && !_skip)
            {
                s += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(s / 0.22f);
                a.rectTransform.localScale = b.rectTransform.localScale = Vector3.one * Mathf.Lerp(2.4f, 1f, k * k);
                yield return null;
            }
            a.rectTransform.localScale = b.rectTransform.localScale = Vector3.one;
            yield return W(2.6f);
            yield return FadeOut(t, 0.7f);
        }

        private Row MakeRow(Transform parent, int rank, float y)
        {
            var info = CampaignRoster.Ranks[rank];
            var row = new Row { Base = new Vector2(0f, y) };
            row.Rect = Rect(parent, "Row_" + info.Name);
            row.Rect.anchoredPosition = row.Base;
            row.BackColor = new Color(0.04f, 0.1f, 0.15f, 0.9f);
            row.Back = Box(row.Rect, "Back", row.BackColor, new Vector2(1100f, 74f), Vector2.zero);
            row.Stripe = Box(row.Rect, "Stripe", Cyan, new Vector2(5f, 74f), new Vector2(-547f, 0f));
            row.Parts = Insignia(row.Rect, info.Insignia, info.Count, new Vector2(-488f, 0f), 0.9f);
            string who = string.IsNullOrEmpty(info.Fighter) ? "" : "  //  " + info.Fighter;
            row.Name = Label(row.Rect, info.Name + who, 34, Cyan, new Vector2(-110f, 0f), new Vector2(620f, 60f), TextAnchor.MiddleLeft);
            row.Status = Label(row.Rect, "ACTIVE", 30, Green, new Vector2(370f, 0f), new Vector2(300f, 60f), TextAnchor.MiddleRight);
            row.Strike = Box(row.Rect, "Strike", Red, new Vector2(0f, 5f), Vector2.zero);
            return row;
        }

        private static void Tint(Row r, Color c)
        {
            foreach (var i in r.Parts) i.color = c;
            r.Name.color = r.Status.color = r.Stripe.color = c;
        }

        private IEnumerator Collapse(Row r, bool last)
        {
            float dur = last ? 1.5f : 0.55f;
            Sfx(_sGlitch, 0.8f);
            if (last) { Sfx(_sBoom, 1f); _shake = 26f; }
            for (float t = 0f; t < dur && !_skip; t += Time.unscaledDeltaTime)
            {
                float mag = last ? 26f : 16f;
                r.Rect.anchoredPosition = r.Base + new Vector2(UnityEngine.Random.Range(-mag, mag), UnityEngine.Random.Range(-4f, 4f));
                float roll = UnityEngine.Random.value;
                Tint(r, roll < 0.45f ? Red : (roll < 0.7f ? Color.white : Cyan));
                r.Status.text = UnityEngine.Random.value < 0.5f ? Garble("ACTIVE") : "ACTIVE";
                yield return null;
            }
            r.Rect.anchoredPosition = r.Base;
            Tint(r, new Color(0.55f, 0.12f, 0.16f, 0.75f));
            r.Back.color = new Color(0.1f, 0.02f, 0.03f, 0.9f);
            r.Status.text = "SEVERED";
            r.Strike.rectTransform.sizeDelta = new Vector2(1100f, 5f);
            r.Strike.color = Red;
            if (last) Flash(0.8f);
            yield return W(last ? 0.2f : 0.05f);
        }

        // ---- 2. the broadcast is hijacked

        private IEnumerator Broadcast()
        {
            var p = Panel("Broadcast");
            var fill = Fill(p, "Fill", new Color(0.14f, 0.03f, 0.04f, 1f));
            var frame = new List<Image>
            {
                Box(p, "T", Red, new Vector2(1760f, 4f), new Vector2(0f, 480f)),
                Box(p, "B", Red, new Vector2(1760f, 4f), new Vector2(0f, -400f)),
                Box(p, "L", Red, new Vector2(4f, 884f), new Vector2(-880f, 40f)),
                Box(p, "R", Red, new Vector2(4f, 884f), new Vector2(880f, 40f)),
            };
            var logo = Label(p, "GEN-CORP", 64, Red, new Vector2(-640f, 410f), new Vector2(600f, 90f), TextAnchor.MiddleLeft);
            var live = Label(p, "● LIVE BROADCAST", 34, Red, new Vector2(480f, 410f), new Vector2(700f, 60f), TextAnchor.MiddleRight);
            var big = Label(p, "ORDER IS PEACE", 140, new Color(1f, 0.85f, 0.85f), new Vector2(0f, 60f), new Vector2(1700f, 220f));
            var ghostC = Label(p, "", 140, new Color(0.1f, 0.95f, 1f, 0.55f), new Vector2(0f, 60f), new Vector2(1700f, 220f));
            var ghostM = Label(p, "", 140, new Color(1f, 0.2f, 0.75f, 0.55f), new Vector2(0f, 60f), new Vector2(1700f, 220f));
            var sub = Label(p, "COMPLIANCE KEEPS YOU SAFE", 46, new Color(1f, 0.6f, 0.6f), new Vector2(0f, -110f), new Vector2(1700f, 80f));
            var mask = Rect(p, "TickMask");
            mask.sizeDelta = new Vector2(1760f, 70f);
            mask.anchoredPosition = new Vector2(0f, -340f);
            mask.gameObject.AddComponent<RectMask2D>();
            var tickBar = Box(mask, "TickBar", new Color(0.5f, 0.05f, 0.08f, 1f), new Vector2(1760f, 70f), Vector2.zero);
            var ticker = Label(mask, "GEN-CORP PROTECTS  //  REPORT DISSENT  //  THE REGIME IS ETERNAL  //  GEN-CORP PROTECTS  //  REPORT DISSENT  //  THE REGIME IS ETERNAL  //  ",
                36, Color.white, Vector2.zero, new Vector2(5200f, 70f));
            ticker.horizontalOverflow = HorizontalWrapMode.Overflow;
            float tx = 900f;
            Action<float> tick = dt =>
            {
                tx -= 260f * dt;
                if (tx < -900f) tx = 900f;
                ticker.rectTransform.anchoredPosition = new Vector2(tx, 0f);
                live.color = new Color(live.color.r, live.color.g, live.color.b, 0.55f + 0.45f * Mathf.Sign(Mathf.Sin(Time.unscaledTime * 5f)));
            };
            _tickers.Add(tick);

            _noiseAlpha = 1f; Sfx(_sStatic, 0.6f);
            yield return W(0.7f);
            _noiseAlpha = 0f;
            yield return W(3.2f);

            // The hijack: static bursts, the slogan tearing apart.
            for (int i = 0; i < 9 && !_skip; i++)
            {
                Sfx(_sGlitch, 0.7f);
                _shake = 10f;
                big.text = ghostC.text = ghostM.text = Garble(i % 2 == 0 ? "ORDER IS PEACE" : "ORDER IS LIES");
                ghostC.rectTransform.anchoredPosition = new Vector2(UnityEngine.Random.Range(-18f, 18f), 60f);
                ghostM.rectTransform.anchoredPosition = new Vector2(UnityEngine.Random.Range(-18f, 18f), 60f);
                _noiseAlpha = i % 3 == 0 ? 0.9f : 0.25f;
                yield return W(0.12f);
                _noiseAlpha = 0f;
                yield return W(0.1f);
            }
            ghostC.text = ghostM.text = "";
            _noiseAlpha = 1f; Sfx(_sStatic, 0.8f); Sfx(_sSting, 0.8f);
            yield return W(0.35f);

            // Taken over.
            fill.color = new Color(0.01f, 0.05f, 0.08f, 1f);
            foreach (var f in frame) f.color = Cyan;
            logo.text = "ROGUE PROTOCOL"; logo.color = Cyan;
            live.text = "● SIGNAL ESTABLISHED"; live.color = Cyan;
            tickBar.color = new Color(0.03f, 0.35f, 0.4f, 1f);
            ticker.text = "YOU ARE NOT ALONE  //  THE CITY BELONGS TO ITS PEOPLE  //  YOU ARE NOT ALONE  //  THE CITY BELONGS TO ITS PEOPLE  //  ";
            sub.text = "THE BROADCAST IS OURS NOW"; sub.color = Magenta;
            big.color = Cyan;
            _noiseAlpha = 0f;
            big.text = "";
            Flash(0.4f);
            yield return Type(big, "THE CITY IS FREE", 16f);
            yield return W(2.6f);
            _tickers.Remove(tick);
            yield return FadeOut(p, 0.6f);

            // The liberated board.
            var b = Panel("Board");
            var head = Label(b, "", 44, Cyan, new Vector2(0f, 440f), new Vector2(1500f, 70f));
            yield return Type(head, "// OFFICERS OF THE REGIME: STATUS UPDATE //", 36f);
            int n = CampaignRoster.Count;
            for (int i = 0; i < n; i++)
            {
                if (_skip) break;
                float cx = -690f + (i % 4) * 460f;
                float cy = 170f - (i / 4) * 280f;
                var plate = Rect(b, "Plate_" + i);
                plate.anchoredPosition = new Vector2(cx, cy);
                Box(plate, "Back", new Color(0.04f, 0.1f, 0.15f, 0.92f), new Vector2(420f, 230f), Vector2.zero);
                Box(plate, "Top", Cyan, new Vector2(420f, 4f), new Vector2(0f, 113f));
                var info = CampaignRoster.Ranks[i];
                Insignia(plate, info.Insignia, info.Count, new Vector2(-150f, 40f), 1.3f);
                Label(plate, info.Name, 40, Cyan, new Vector2(40f, 50f), new Vector2(300f, 60f));
                Label(plate, string.IsNullOrEmpty(info.Fighter) ? "UNKNOWN" : info.Fighter, 30, Color.white, new Vector2(40f, 10f), new Vector2(300f, 50f));
                var stamp = Label(plate, "LIBERATED", 54, Magenta, new Vector2(0f, -55f), new Vector2(400f, 80f));
                stamp.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -8f);
                stamp.rectTransform.localScale = Vector3.one * 2f;
                Sfx(_sSlam, 0.45f);
                _shake = 7f;
                for (float t = 0f; t < 0.14f && !_skip; t += Time.unscaledDeltaTime)
                {
                    stamp.rectTransform.localScale = Vector3.one * Mathf.Lerp(2f, 1f, t / 0.14f);
                    yield return null;
                }
                stamp.rectTransform.localScale = Vector3.one;
                yield return W(0.3f);
            }
            yield return W(2.2f);
            yield return FadeOut(b, 0.6f);
        }

        // ---- 3. the terminal

        private IEnumerator Terminal()
        {
            var p = Panel("Terminal");
            var lines = new[]
            {
                ("> COMMAND NETWORK ............ ", "OFFLINE", Red),
                ("> GEN-CORP UPLINK ............ ", "SEVERED", Red),
                ("> NEURAL LINK INTEGRITY ...... ", "0.0%", Red),
                ("> OVERLORD PROTOCOL .......... ", "PURGED", Red),
                ("> SURVEILLANCE GRID .......... ", "DARK", Red),
                ("> ROGUE PROTOCOL ............. ", "COMPLETE", Green),
            };
            float y = 250f;
            foreach (var (text, status, color) in lines)
            {
                if (_skip) break;
                var t = Label(p, "", 44, Cyan, new Vector2(0f, y), new Vector2(1500f, 60f), TextAnchor.MiddleLeft);
                yield return Type(t, text, 46f);
                yield return W(0.25f);
                t.text = text + status;
                t.text = text + "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">" + status + "</color>";
                t.supportRichText = true;
                Sfx(color == Green ? _sSting : _sBlip, 0.6f);
                y -= 88f;
                yield return W(0.45f);
            }
            yield return W(1.4f);
            yield return FadeOut(p, 0.6f);
        }

        // ---- the title card

        private IEnumerator TitleCard()
        {
            foreach (Transform c in _content) if (c.name.StartsWith("Panel_")) Destroy(c.gameObject);
            _tickers.Clear();
            _noiseAlpha = 0f;
            var p = Panel("Title");
            Image bg = null;
            if (_group != null) bg = CoverImage(p, _group, new Color(0.95f, 0.95f, 1f, 1f));
            // Soft shades under the text, so the picture itself stays clear.
            Box(p, "ShadeTop", new Color(0.01f, 0.02f, 0.05f, 0.5f), new Vector2(2200f, 330f), new Vector2(0f, 460f));
            Box(p, "ShadeBottom", new Color(0.01f, 0.02f, 0.05f, 0.5f), new Vector2(2200f, 120f), new Vector2(0f, -500f));
            var year = Label(p, "YEAR 2099", 34, Cyan, new Vector2(0f, 490f), new Vector2(1200f, 50f));
            var glow = Label(p, "ROGUE PROTOCOL", 130, new Color(0.1f, 0.95f, 1f, 0.5f), new Vector2(4f, 400f), new Vector2(1800f, 180f));
            var title = Label(p, "ROGUE PROTOCOL", 130, Color.white, new Vector2(0f, 404f), new Vector2(1800f, 180f));
            var free = Label(p, "THE CITY IS FREE", 48, Magenta, new Vector2(0f, 318f), new Vector2(1500f, 70f));
            var prompt = Label(p, "PRESS ENTER TO RETURN TO THE MENU", 30, Color.white, new Vector2(0f, -500f), new Vector2(1500f, 60f));
            var grp = p.GetComponent<CanvasGroup>();
            grp.alpha = 0f;
            prompt.color = new Color(1f, 1f, 1f, 0f);

            Sfx(_sSting, 1f);
            _shake = 12f;
            Flash(0.5f);
            for (float t = 0f; t < 1.4f; t += Time.unscaledDeltaTime)
            {
                grp.alpha = Mathf.Clamp01(t / 0.8f);
                yield return null;
            }
            grp.alpha = 1f;

            float zoom = 1f, readyAt = Time.unscaledTime + 1.2f;
            bool done = false;
            while (!done)
            {
                zoom += Time.unscaledDeltaTime * 0.004f;
                if (bg != null) bg.rectTransform.localScale = Vector3.one * zoom;
                glow.rectTransform.anchoredPosition = new Vector2(4f + Mathf.Sin(Time.unscaledTime * 2f) * 4f, 400f);
                if (Time.unscaledTime > readyAt)
                {
                    float a = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f));
                    prompt.color = new Color(1f, 1f, 1f, a);
                    var kb = Keyboard.current;
                    var mouse = Mouse.current;
                    done = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                           || (mouse != null && mouse.leftButton.wasPressedThisFrame);
                }
                yield return null;
            }
            Sfx(_sClick, 1f);
        }

        // ------------------------------------------------------------------ helpers

        private IEnumerator W(float seconds)
        {
            for (float t = 0f; t < seconds && !_skip; t += Time.unscaledDeltaTime) yield return null;
        }

        private IEnumerator Type(Text text, string full, float charsPerSecond)
        {
            float t = 0f;
            int shown = 0;
            while (shown < full.Length && !_skip)
            {
                t += Time.unscaledDeltaTime * charsPerSecond;
                int target = Mathf.Min(full.Length, (int)t);
                if (target != shown)
                {
                    shown = target;
                    if (shown % 2 == 0) Sfx(_sClick, 0.35f);
                }
                text.text = full.Substring(0, shown) + "_";
                yield return null;
            }
            text.text = full;
        }

        private void Flash(float strength) => StartCoroutine(FlashRoutine(strength));

        private IEnumerator FlashRoutine(float strength)
        {
            for (float t = 0f; t < 0.45f; t += Time.unscaledDeltaTime)
            {
                _flash.color = new Color(1f, 1f, 1f, strength * (1f - t / 0.45f));
                yield return null;
            }
            _flash.color = new Color(1f, 1f, 1f, 0f);
        }

        private IEnumerator FadeOut(RectTransform panel, float seconds)
        {
            var g = panel.GetComponent<CanvasGroup>();
            for (float t = 0f; t < seconds && !_skip; t += Time.unscaledDeltaTime)
            {
                g.alpha = 1f - t / seconds;
                yield return null;
            }
            Destroy(panel.gameObject);
        }

        private IEnumerator FadeGraphic(Graphic g, float from, float to, float seconds)
        {
            var c = g.color;
            for (float t = 0f; t < seconds && !_skip; t += Time.unscaledDeltaTime)
            {
                g.color = new Color(c.r, c.g, c.b, Mathf.Lerp(from, to, t / seconds));
                yield return null;
            }
            g.color = new Color(c.r, c.g, c.b, to);
        }

        private static string Garble(string s)
        {
            const string junk = "#@%&*?01/\\|<>";
            var chars = s.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (chars[i] != ' ' && UnityEngine.Random.value < 0.35f) chars[i] = junk[UnityEngine.Random.Range(0, junk.Length)];
            return new string(chars);
        }

        private static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            return rt;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;
        }

        /// <summary>A full-screen layer under the shaking content, with a CanvasGroup so it can fade.</summary>
        private RectTransform Panel(string name)
        {
            var rt = Rect(_content, "Panel_" + name);
            Stretch(rt);
            rt.gameObject.AddComponent<CanvasGroup>();
            return rt;
        }

        private static Image Fill(Transform parent, string name, Color c)
        {
            var rt = Rect(parent, name);
            Stretch(rt);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        private static Image Box(Transform parent, string name, Color c, Vector2 size, Vector2 pos)
        {
            var rt = Rect(parent, name);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        private Text Label(Transform parent, string text, int size, Color c, Vector2 pos, Vector2 box,
            TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var rt = Rect(parent, "Text");
            rt.sizeDelta = box;
            rt.anchoredPosition = pos;
            var t = rt.gameObject.AddComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.color = c;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            return t;
        }

        /// <summary>The city art filling the screen (cropping, not stretching).</summary>
        private static Image CoverImage(Transform parent, Sprite sprite, Color tint)
        {
            var rt = Rect(parent, "City");
            float a = sprite.rect.width / sprite.rect.height;
            rt.sizeDelta = a >= 1920f / 1080f ? new Vector2(1080f * a, 1080f) : new Vector2(1920f, 1920f / a);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = tint;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>A rank's insignia drawn from plain shapes (the campaign draws them the same way): a dot, chevrons,
        /// bars or stars.</summary>
        private static List<Image> Insignia(Transform parent, CampaignRoster.Insignia kind, int count, Vector2 pos, float scale)
        {
            var parts = new List<Image>();
            var root = Rect(parent, "Insignia");
            root.anchoredPosition = pos;
            root.localScale = Vector3.one * scale;
            switch (kind)
            {
                case CampaignRoster.Insignia.Dot:
                    parts.Add(Box(root, "Dot", Cyan, new Vector2(20f, 20f), Vector2.zero));
                    parts[0].rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    break;
                case CampaignRoster.Insignia.Chevrons:
                    for (int i = 0; i < count; i++)
                    {
                        float y = ((count - 1) / 2f - i) * 15f;
                        var l = Box(root, "L", Cyan, new Vector2(30f, 7f), new Vector2(-12f, y));
                        var r = Box(root, "R", Cyan, new Vector2(30f, 7f), new Vector2(12f, y));
                        l.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 35f);
                        r.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -35f);
                        parts.Add(l); parts.Add(r);
                    }
                    break;
                case CampaignRoster.Insignia.Bars:
                    for (int i = 0; i < count; i++)
                        parts.Add(Box(root, "Bar", Cyan, new Vector2(46f, 9f), new Vector2(0f, ((count - 1) / 2f - i) * 16f)));
                    break;
                default:
                    for (int i = 0; i < count; i++)
                    {
                        float x = (i - (count - 1) / 2f) * 30f;
                        var s1 = Box(root, "S1", Cyan, new Vector2(16f, 16f), new Vector2(x, 0f));
                        var s2 = Box(root, "S2", Cyan, new Vector2(16f, 16f), new Vector2(x, 0f));
                        s2.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                        parts.Add(s1); parts.Add(s2);
                    }
                    break;
            }
            return parts;
        }
    }
}
