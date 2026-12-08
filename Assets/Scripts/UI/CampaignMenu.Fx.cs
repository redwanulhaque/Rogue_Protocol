using RogueProtocol.Audio;
using RogueProtocol.Core;
using RogueProtocol.UI.Effects;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RogueProtocol.UI
{
    /// <summary>
    /// The chain of command's motion (the rest of CampaignMenu is in CampaignMenu.cs):
    ///  - entrance: the cards deal in left to right (their UiEntrance) while the chain line draws itself across with a
    ///    bright head, each arrow popping in as the head passes it; locked cards' CLASSIFIED decrypts out of noise;
    ///  - the target: plays the enemy's idle animation (when they have one);
    ///  - idle: a red pulse runs down the chain every few seconds, kicking each arrow as it passes; a faint scan line
    ///    sweeps the locked silhouettes; now and then one CLASSIFIED re-scrambles;
    ///  - hover: open cards lift; locked cards crackle with static, and clicking one flashes ACCESS DENIED.
    /// </summary>
    public partial class CampaignMenu
    {
        // Entrance timing, shared with the scene generator (the cards' and arrows' UiEntrance delays).
        public const float CardEntranceStart = 0.25f, CardEntranceStep = 0.08f, CardEntranceSeconds = 0.45f;
        public const float ChainDrawStart = 0.2f, ChainDrawSeconds = 0.8f;

        private const string Glyphs = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789#%&@$/<>?";
        private const float SignalPeriod = 2.8f, SignalTravel = 1.4f;
        private const float LiftPixels = 14f;

        private float _openedAt;
        private RectTransform[] _cardRts;
        private UiEntrance[] _entrances;
        private Vector2[] _home;
        private float[] _lift, _hoverStart, _deniedAt, _scrambleStart, _scrambleLength;
        private bool[] _hovered;
        private string[] _statusText;
        private Color[] _statusColor, _silhouetteColor;
        private Image[] _scanLines;
        private float _nextRescramble;

        private RectTransform _chainRt;
        private float _chainLeft, _chainWidth, _chainY;
        private Image _signal;
        private Color[] _linkColor;

        private void SetUpFx()
        {
            _openedAt = Time.unscaledTime;
            int n = cards.Length;
            _cardRts = new RectTransform[n];
            _entrances = new UiEntrance[n];
            _home = new Vector2[n];
            _lift = new float[n];
            _hoverStart = new float[n];
            _deniedAt = new float[n];
            _scrambleStart = new float[n];
            _scrambleLength = new float[n];
            _hovered = new bool[n];
            _statusText = new string[n];
            _statusColor = new Color[n];
            _silhouetteColor = new Color[n];
            _scanLines = new Image[n];

            // Every enemy's body is drawn the same height: the tallest that lets each one fit whole inside its card.
            float bodyHeight = float.MaxValue;
            foreach (var c in cards)
                if (c.idleFrames != null && c.idleFrames.Length > 0 && c.idleFrames[0] != null && c.silhouette != null)
                    bodyHeight = Mathf.Min(bodyHeight, FittingBodyHeight(c));

            for (int i = 0; i < n; i++)
            {
                var card = cards[i];
                var rt = (RectTransform)card.button.transform;
                _cardRts[i] = rt;
                _entrances[i] = rt.GetComponent<UiEntrance>();
                _home[i] = rt.anchoredPosition;
                _hoverStart[i] = _deniedAt[i] = -99f;
                _scrambleStart[i] = -99f;
                _statusText[i] = card.status != null ? card.status.text : "";
                _statusColor[i] = card.status != null ? card.status.color : Color.white;
                _silhouetteColor[i] = card.silhouette != null ? card.silhouette.color : Color.white;
                rt.gameObject.AddComponent<CardPointer>().Init(this, i);

                bool open = CampaignRoster.IsUnlocked(i);
                // The idle frames face right; the cards' enemies face left (toward the chain's start). Locked, the
                // card shows the same figure, still and dark (a silhouette), at the size it will have when it opens.
                if (card.idleFrames != null && card.idleFrames.Length > 0 && card.idleFrames[0] != null && card.silhouette != null)
                {
                    if (!open) card.silhouette.sprite = card.idleFrames[0];
                    FitIdle(card, bodyHeight);
                    card.silhouette.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
                }
                if (!open)
                {
                    // Who they are stays secret until they're unlocked.
                    var fighterName = rt.Find("FighterName");
                    if (fighterName != null) fighterName.gameObject.SetActive(false);
                    // CLASSIFIED decrypts as its card lands.
                    _scrambleStart[i] = _openedAt + CardEntranceStart + i * CardEntranceStep + 0.1f;
                    _scrambleLength[i] = 0.55f;
                    _scanLines[i] = MakeScanLine(rt);
                }
            }

            if (chainLine != null)
            {
                // Grow from the left end: pivot there, same place on screen.
                _chainRt = chainLine.rectTransform;
                _chainWidth = _chainRt.rect.width;
                _chainRt.pivot = new Vector2(0f, 0.5f);
                _chainRt.anchoredPosition -= new Vector2(_chainWidth * 0.5f, 0f);
                _chainLeft = _chainRt.anchoredPosition.x;
                _chainY = _chainRt.anchoredPosition.y;
                _chainRt.localScale = new Vector3(0f, 1f, 1f);

                var go = new GameObject("ChainSignal", typeof(RectTransform));
                go.transform.SetParent(_chainRt.parent, false);
                go.transform.SetSiblingIndex(_chainRt.GetSiblingIndex() + 1);
                _signal = go.AddComponent<Image>();
                _signal.sprite = chainLine.sprite;
                _signal.raycastTarget = false;
                _signal.rectTransform.sizeDelta = new Vector2(90f, 30f);
                _signal.color = Color.clear;
            }
            _linkColor = new Color[links != null ? links.Length : 0];
            for (int i = 0; i < _linkColor.Length; i++) _linkColor[i] = links[i] != null ? links[i].color : Color.white;

            _nextRescramble = _openedAt + 3.5f;
        }

        private const float FigureFill = 0.94f;     // of the figure area's height: a little headroom under the name row
        private const float FigureSides = 0.98f;    // of its width: a hair of room at the sides, nothing cut off

        private static bool HasBox(Vector4 box) => box.z > box.x && box.w > box.y;

        /// <summary>The tallest the card's body (card.idleBox) can be drawn and still fit whole in the figure area, in
        /// its units; MaxValue when the body isn't known.</summary>
        private static float FittingBodyHeight(Card card)
        {
            var box = card.idleBox;
            if (!HasBox(box)) return float.MaxValue;
            var area = card.silhouette.rectTransform.rect.size;
            var body = new Vector2((box.z - box.x) * card.idleFrames[0].rect.width, (box.w - box.y) * card.idleFrames[0].rect.height);
            float scale = Mathf.Min(area.y * FigureFill / body.y, area.x * FigureSides / body.x);
            return body.y * scale;
        }

        /// <summary>
        /// The idle frames are cropped for every move (a stride, a jump), so the standing body is only part of each
        /// frame. Scales the frames so the body (card.idleBox) is <paramref name="bodyHeight"/> tall (the same for every
        /// card, so the enemies match), feet on the name plate, centred, all of it inside the card (unless the card is
        /// centred on the body, card.cardCentre: then a wide part on one side, like wings, is trimmed).
        /// </summary>
        private static void FitIdle(Card card, float bodyHeight)
        {
            var box = card.idleBox;
            var sprite = card.idleFrames[0];
            if (!HasBox(box) || sprite == null) return;
            var rt = card.silhouette.rectTransform;
            var area = rt.rect.size;
            var areaCentre = rt.anchoredPosition;

            // A mask the size of the figure area, in the image's place; the image moves into it.
            var mask = new GameObject("FigureMask", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            mask.SetParent(rt.parent, false);
            mask.SetSiblingIndex(rt.GetSiblingIndex());
            mask.anchorMin = rt.anchorMin;
            mask.anchorMax = rt.anchorMax;
            mask.pivot = new Vector2(0.5f, 0.5f);
            mask.sizeDelta = area;
            mask.anchoredPosition = areaCentre;
            rt.SetParent(mask, false);

            var px = sprite.rect.size;
            float scale = Mathf.Min(bodyHeight, FittingBodyHeight(card)) / ((box.w - box.y) * px.y);
            card.silhouette.preserveAspect = false;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            float centre = card.cardCentre > 0f ? card.cardCentre : (box.x + box.z) * 0.5f;
            rt.pivot = new Vector2(centre, box.y);                      // the body's bottom centre (the flip keeps it there)
            rt.sizeDelta = px * scale;
            rt.anchoredPosition = new Vector2(0f, -area.y * 0.5f);
        }

        private void UpdateFx()
        {
            float now = Time.unscaledTime;
            float since = now - _openedAt;
            UpdateChain(now, since);

            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                bool open = CampaignRoster.IsUnlocked(i);
                bool settled = _entrances[i] == null || !_entrances[i].enabled;

                // The enemy's idle animation.
                if (open && card.idleFrames != null && card.idleFrames.Length > 0 && card.silhouette != null)
                {
                    int f = (int)(since * Mathf.Max(card.idleFps, 1f)) % card.idleFrames.Length;
                    card.silhouette.sprite = card.idleFrames[f];
                }

                // Hover: open cards lift; locked ones crackle with static.
                _lift[i] = Mathf.MoveTowards(_lift[i], _hovered[i] && open ? 1f : 0f, Time.unscaledDeltaTime / 0.15f);
                if (settled)
                {
                    float jitter = 0f;
                    if (!open && card.silhouette != null)
                    {
                        float s = now - _hoverStart[i];
                        bool crackle = s < 0.3f || now - _deniedAt[i] < 0.3f;
                        jitter = crackle ? Random.Range(-4f, 4f) : 0f;
                        var c = _silhouetteColor[i];
                        if (crackle) c.a *= Random.value < 0.5f ? 0.25f : 1.6f;
                        card.silhouette.color = c;
                    }
                    float e = 1f - (1f - _lift[i]) * (1f - _lift[i]);
                    _cardRts[i].anchoredPosition = _home[i] + new Vector2(jitter, LiftPixels * e);
                }

                UpdateStatus(i, now);
                UpdateScanLine(i, now);
            }

            // Now and then a CLASSIFIED re-scrambles, as if something is trying to break in.
            if (now >= _nextRescramble)
            {
                _nextRescramble = now + Random.Range(2.5f, 5f);
                int locked = cards.Length - Mathf.Min(CampaignRoster.DefeatedCount + 1, cards.Length);
                if (locked > 0)
                {
                    int pick = cards.Length - 1 - Random.Range(0, locked);
                    if (now > _scrambleStart[pick] + _scrambleLength[pick])
                    {
                        _scrambleStart[pick] = now;
                        _scrambleLength[pick] = 0.35f;
                    }
                }
            }
        }

        private void UpdateChain(float now, float since)
        {
            if (_chainRt == null) return;
            float draw = Mathf.Clamp01((since - ChainDrawStart) / ChainDrawSeconds);
            float eased = 1f - (1f - draw) * (1f - draw);
            _chainRt.localScale = new Vector3(eased, 1f, 1f);

            // The signal: the drawing head first, then a pulse down the chain every few seconds.
            float x;
            float alpha;
            if (draw < 1f)
            {
                x = _chainLeft + _chainWidth * eased;
                alpha = draw > 0f ? 1f : 0f;
            }
            else
            {
                float cycle = (since - ChainDrawStart - ChainDrawSeconds) % SignalPeriod;
                float p = cycle / SignalTravel;
                x = _chainLeft + _chainWidth * Mathf.Clamp01(p);
                alpha = p < 1f ? Mathf.Sin(Mathf.Clamp01(p) * Mathf.PI) * 0.9f : 0f;
            }
            _signal.rectTransform.anchoredPosition = new Vector2(x, _chainY);
            _signal.color = new Color(1f, 0.55f, 0.6f, alpha);

            // Arrows kick as the signal goes by.
            for (int i = 0; i < _linkColor.Length; i++)
            {
                var link = links[i];
                if (link == null) continue;
                float near = alpha > 0f ? Mathf.Clamp01(1f - Mathf.Abs(link.rectTransform.anchoredPosition.x - x) / 60f) * alpha : 0f;
                link.color = Color.Lerp(_linkColor[i], Color.white, near * 0.8f);
                link.rectTransform.localScale = Vector3.one * (1f + 0.45f * near);
            }
        }

        private void UpdateStatus(int i, float now)
        {
            var status = cards[i].status;
            if (status == null) return;
            if (now - _deniedAt[i] < 0.9f)
            {
                status.text = "ACCESS DENIED";
                status.color = targetColor;
                return;
            }
            float p = (now - _scrambleStart[i]) / Mathf.Max(_scrambleLength[i], 0.01f);
            var full = _statusText[i];
            status.color = _statusColor[i];
            if (p >= 0f && p < 1f)
            {
                // Left to right, letters lock into place out of random noise.
                int solid = Mathf.FloorToInt(full.Length * p);
                var chars = full.ToCharArray();
                for (int k = solid; k < chars.Length; k++)
                    if (chars[k] != ' ') chars[k] = Glyphs[Random.Range(0, Glyphs.Length)];
                status.text = new string(chars);
            }
            else if (p < 0f && now < _openedAt + 2f)
                status.text = "";                       // nothing until its decrypt starts
            else
                status.text = full;
        }

        private void UpdateScanLine(int i, float now)
        {
            var line = _scanLines[i];
            if (line == null) return;
            // Every few seconds a faint line runs down the silhouette, staggered card to card.
            const float period = 4.2f, travel = 1.1f;
            float cycle = (now - _openedAt + 1.5f + i * 0.45f) % period;
            float p = cycle / travel;
            if (p >= 1f || now - _openedAt < 1.2f) { line.enabled = false; return; }
            line.enabled = true;
            line.rectTransform.anchoredPosition = new Vector2(0f, Mathf.Lerp(180f, -175f, p));
            line.color = new Color(0.55f, 0.75f, 1f, 0.35f * Mathf.Sin(p * Mathf.PI));
        }

        private void OnCardPointer(int index, bool enter)
        {
            _hovered[index] = enter;
            if (enter && !CampaignRoster.IsUnlocked(index)) _hoverStart[index] = Time.unscaledTime;
        }

        private void OnCardClicked(int index)
        {
            if (CampaignRoster.IsUnlocked(index)) return;   // open cards: their Button picks them
            _deniedAt[index] = Time.unscaledTime;
            if (deniedSound != null) UiAudio.Play(deniedSound, 0.45f, 1.3f);
        }

        // ---------------------------------------------------------------- building

        private static Image MakeScanLine(RectTransform card)
        {
            var go = new GameObject("ScanLine", typeof(RectTransform));
            go.transform.SetParent(card, false);
            var img = go.AddComponent<Image>();
            img.raycastTarget = false;
            img.rectTransform.sizeDelta = new Vector2(card.rect.width - 24f, 3f);
            img.enabled = false;
            return img;
        }

        /// <summary>Tells the menu about the pointer on a card (Buttons ignore it when locked; this doesn't).</summary>
        private class CardPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
        {
            private CampaignMenu _menu;
            private int _index;

            public void Init(CampaignMenu menu, int index)
            {
                _menu = menu;
                _index = index;
            }

            public void OnPointerEnter(PointerEventData e) => _menu.OnCardPointer(_index, true);
            public void OnPointerExit(PointerEventData e) => _menu.OnCardPointer(_index, false);
            public void OnPointerClick(PointerEventData e) => _menu.OnCardClicked(_index);
        }
    }
}
