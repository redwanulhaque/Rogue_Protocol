using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Embers drifting up across the screen, swaying and fading as they rise. Most are orange
    /// sparks; a few are cyan data motes. Fills the RectTransform it sits on.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class FloatingSparks : MonoBehaviour
    {
        [SerializeField] private Sprite sprite;
        [SerializeField] private int count = 28;
        [SerializeField] private Vector2 size = new Vector2(5f, 13f);
        [SerializeField] private Vector2 riseSpeed = new Vector2(25f, 70f);
        [SerializeField] private Color ember = new Color(1f, 0.45f, 0.15f);
        [SerializeField] private Color mote = new Color(0.3f, 1f, 1f);
        [Range(0f, 1f)] [SerializeField] private float moteShare = 0.2f;
        [SerializeField] private Vector2 swayRange = new Vector2(10f, 40f);
        [SerializeField] private Vector2 lifeRange = new Vector2(4f, 9f);

        private struct Spark
        {
            public RectTransform rt;
            public Image image;
            public Vector2 pos;
            public float speed, sway, phase, life, age, peak;
        }

        private Spark[] _sparks;
        private RectTransform _area;

        public void Configure(Sprite glow) => sprite = glow;

        /// <summary>Full setup, e.g. for bubbles rising in a tank.</summary>
        public void Configure(Sprite glow, int amount, Vector2 sizes, Vector2 speeds, Vector2 sway, Vector2 lives,
            Color main, Color alt, float altShare)
        {
            sprite = glow;
            count = amount;
            size = sizes;
            riseSpeed = speeds;
            swayRange = sway;
            lifeRange = lives;
            ember = main;
            mote = alt;
            moteShare = altShare;
        }

        private void Awake()
        {
            _area = (RectTransform)transform;
            _sparks = new Spark[count];
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject($"Spark_{i}", typeof(RectTransform));
                go.transform.SetParent(transform, false);
                var s = new Spark { rt = (RectTransform)go.transform, image = go.AddComponent<Image>() };
                s.image.sprite = sprite;
                s.image.raycastTarget = false;
                s.rt.anchorMin = s.rt.anchorMax = new Vector2(0.5f, 0.5f);
                s.image.color = Color.clear;
                _sparks[i] = s;
            }
        }

        // Scatter them in Start, once the canvas has its final size.
        private void Start()
        {
            for (int i = 0; i < _sparks.Length; i++) Respawn(ref _sparks[i], true);
        }

        private void Respawn(ref Spark s, bool anywhere)
        {
            var r = _area.rect;
            s.pos = new Vector2(Random.Range(r.xMin, r.xMax),
                anywhere ? Random.Range(r.yMin, r.yMax) : r.yMin - 20f);
            s.speed = Random.Range(riseSpeed.x, riseSpeed.y);
            s.sway = Random.Range(swayRange.x, swayRange.y);
            s.phase = Random.Range(0f, 10f);
            s.life = Random.Range(lifeRange.x, lifeRange.y);
            s.age = anywhere ? Random.Range(0f, s.life) : 0f;
            s.peak = Random.Range(0.35f, 0.9f);
            float d = Random.Range(size.x, size.y);
            s.rt.sizeDelta = new Vector2(d, d);
            var c = Random.value < moteShare ? mote : ember;
            c.a = 0f;
            s.image.color = c;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float top = _area.rect.yMax + 20f;
            for (int i = 0; i < _sparks.Length; i++)
            {
                var s = _sparks[i];
                s.age += dt;
                s.pos.y += s.speed * dt;
                if (s.age >= s.life || s.pos.y > top) Respawn(ref s, false);

                float x = s.pos.x + Mathf.Sin(s.age * 1.3f + s.phase) * s.sway;
                s.rt.anchoredPosition = new Vector2(x, s.pos.y);
                float fade = Mathf.Sin(Mathf.PI * Mathf.Clamp01(s.age / s.life)); // in, then out
                float twinkle = 0.75f + 0.25f * Mathf.Sin(s.age * 9f + s.phase);
                var c = s.image.color;
                c.a = s.peak * fade * twinkle;
                s.image.color = c;
                _sparks[i] = s;
            }
        }
    }
}
