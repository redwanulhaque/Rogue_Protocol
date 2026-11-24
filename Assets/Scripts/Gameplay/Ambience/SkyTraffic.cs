using UnityEngine;

namespace RogueProtocol.Gameplay.Ambience
{
    /// <summary>
    /// Flying cars crossing the city outside the window: a pair of headlights with a fading light trail, at random
    /// heights, speeds, directions and distances (farther cars are smaller, slower and dimmer). Built at start from
    /// the given sprites; the cars only show inside a SpriteMask (the window glass).
    /// </summary>
    public class SkyTraffic : MonoBehaviour
    {
        [SerializeField] private Sprite lights;
        [SerializeField] private Sprite trail;
        [SerializeField] private Material material;
        [SerializeField] private int cars = 5;
        [Tooltip("World-space box the cars fly through: x = left / right edge, y = lowest / highest height.")]
        [SerializeField] private Rect area = new Rect(-6f, -1f, 12f, 3f);
        [SerializeField] private int sortingOrder = -85;

        private class Car
        {
            public Transform root;
            public SpriteRenderer lights, trail;
            public float speed, wait, phase;
        }

        private Car[] _cars;

        public void Configure(Sprite carLights, Sprite carTrail, Material mat, int count, Rect box, int order)
        {
            lights = carLights;
            trail = carTrail;
            material = mat;
            cars = count;
            area = box;
            sortingOrder = order;
        }

        private void Start()
        {
            _cars = new Car[cars];
            for (int i = 0; i < cars; i++)
            {
                var root = new GameObject($"Car_{i}").transform;
                root.SetParent(transform, false);
                var car = new Car
                {
                    root = root,
                    phase = Random.Range(0f, 10f),
                    trail = Part(root, "Trail", trail, sortingOrder),
                    lights = Part(root, "Lights", lights, sortingOrder + 1),
                };
                _cars[i] = car;
                Launch(car, Random.Range(0f, 1f));      // spread them out at the start
            }
        }

        private SpriteRenderer Part(Transform root, string name, Sprite sprite, int order)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(root, false);
            sr.sprite = sprite;
            sr.sortingOrder = order;
            sr.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            if (material != null) sr.sharedMaterial = material;
            return sr;
        }

        /// <summary>Starts a car on a new pass; progress 0 = at the edge, otherwise somewhere along it.</summary>
        private void Launch(Car car, float progress)
        {
            float depth = Random.value;                            // 0 near, 1 far
            float scale = Mathf.Lerp(1f, 0.4f, depth);
            float dir = Random.value < 0.5f ? 1f : -1f;
            car.speed = dir * Mathf.Lerp(2.6f, 0.9f, depth) * Random.Range(0.85f, 1.2f);
            car.wait = progress > 0f ? 0f : Random.Range(0.5f, 4f);
            float y = Mathf.Lerp(area.yMin, area.yMax, Mathf.Lerp(Random.value, 0.6f + 0.4f * Random.value, depth));
            float x = dir > 0f ? area.xMin - 1.5f : area.xMax + 1.5f;
            x += (area.width + 3f) * progress * dir;
            car.root.position = new Vector3(x, y, 0f);
            car.root.localScale = new Vector3(scale, scale, 1f);

            // Lights: about 0.5 x 0.19 units at full size; the trail streams out behind (its bright end at the car).
            Fit(car.lights, 0.5f, 0.19f);
            Fit(car.trail, 2.4f, 0.22f);
            car.trail.transform.localPosition = new Vector3(-dir * 1.25f, 0f, 0f);
            car.trail.flipX = dir < 0f;
            bool red = Random.value < 0.35f;                         // some show their tail lights
            float bright = Mathf.Lerp(1f, 0.45f, depth);
            car.lights.color = red ? new Color(1f, 0.3f, 0.35f, bright) : new Color(0.85f, 0.95f, 1f, bright);
            car.trail.color = red ? new Color(1f, 0.25f, 0.4f, 0.35f * bright) : new Color(0.4f, 0.85f, 1f, 0.35f * bright);
        }

        private static void Fit(SpriteRenderer sr, float width, float height)
        {
            if (sr.sprite == null) return;
            var size = sr.sprite.bounds.size;
            sr.transform.localScale = new Vector3(width / size.x, height / size.y, 1f);
        }

        private void Update()
        {
            if (_cars == null) return;
            float dt = Time.deltaTime;
            foreach (var car in _cars)
            {
                if (car.wait > 0f)
                {
                    car.wait -= dt;
                    car.lights.enabled = car.trail.enabled = car.wait <= 0f;
                    continue;
                }
                car.lights.enabled = car.trail.enabled = true;
                var p = car.root.position;
                p.x += car.speed * dt;
                p.y += Mathf.Sin(Time.time * 1.3f + car.phase) * 0.03f * dt;   // a gentle drift
                car.root.position = p;
                if ((car.speed > 0f && p.x > area.xMax + 3f) || (car.speed < 0f && p.x < area.xMin - 3f))
                    Launch(car, 0f);
            }
        }
    }
}
