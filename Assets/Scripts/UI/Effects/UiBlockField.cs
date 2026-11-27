using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Draws many coloured quads in one UI graphic (one draw call), each with its own rect and UV rect into
    /// <see cref="texture"/> (white when none). Used by <see cref="HologramTransition"/> for the picture breaking
    /// into blocks; the owner fills <see cref="quads"/> and calls SetVerticesDirty.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class UiBlockField : MaskableGraphic
    {
        public struct Quad
        {
            public Rect rect;      // in this graphic's local space
            public Rect uv;
            public Color color;
        }

        public Texture texture;
        public readonly List<Quad> quads = new List<Quad>();

        public override Texture mainTexture => texture != null ? texture : s_WhiteTexture;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            foreach (var q in quads)
            {
                if (q.color.a <= 0.003f) continue;
                int v = vh.currentVertCount;
                vh.AddVert(new Vector3(q.rect.xMin, q.rect.yMin), q.color, new Vector2(q.uv.xMin, q.uv.yMin));
                vh.AddVert(new Vector3(q.rect.xMin, q.rect.yMax), q.color, new Vector2(q.uv.xMin, q.uv.yMax));
                vh.AddVert(new Vector3(q.rect.xMax, q.rect.yMax), q.color, new Vector2(q.uv.xMax, q.uv.yMax));
                vh.AddVert(new Vector3(q.rect.xMax, q.rect.yMin), q.color, new Vector2(q.uv.xMax, q.uv.yMin));
                vh.AddTriangle(v, v + 1, v + 2);
                vh.AddTriangle(v, v + 2, v + 3);
            }
        }
    }
}
