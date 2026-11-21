using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>A fading neon copy of a sprite, left behind during fast moves.</summary>
    public class Afterimage : MonoBehaviour
    {
        private SpriteRenderer _renderer;
        private Color _color;
        private float _life, _age;

        public static void Spawn(SpriteRenderer source, Color color, float seconds)
        {
            var go = new GameObject("Afterimage");
            go.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            go.transform.localScale = source.transform.lossyScale;
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = source.sprite;
            r.sharedMaterial = source.sharedMaterial;
            r.sortingLayerID = source.sortingLayerID;
            r.sortingOrder = source.sortingOrder - 1;
            r.color = color;
            var a = go.AddComponent<Afterimage>();
            a._renderer = r;
            a._color = color;
            a._life = seconds;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float k = 1f - _age / _life;
            if (k <= 0f)
            {
                Destroy(gameObject);
                return;
            }
            var c = _color;
            c.a *= k;
            _renderer.color = c;
        }
    }
}
