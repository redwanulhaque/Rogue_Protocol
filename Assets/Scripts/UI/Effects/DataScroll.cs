using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Scrolling readout on a hologram: lines of made-up lab telemetry drift upward and new ones
    /// appear at the bottom. Put it on a Text inside a RectMask2D; the Text's pivot should be at the top.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public class DataScroll : MonoBehaviour
    {
        [SerializeField] private int lines = 16;
        [Tooltip("Canvas units per second.")]
        [SerializeField] private float speed = 14f;

        private static readonly string[] Labels =
        {
            "BIO-SIG", "GENE SEQ", "CELL SYNC", "NEURAL", "O2 SAT", "CRYO TMP", "MUTAGEN", "PULSE",
            "DNA LOCK", "SUBJ", "CORE TMP", "ADRENAL",
        };

        private Text _text;
        private RectTransform _rt;
        private string[] _rows;
        private float _offset;
        private Vector2 _home;

        private void Awake()
        {
            _text = GetComponent<Text>();
            _rt = (RectTransform)transform;
            _home = _rt.anchoredPosition;
            _rows = new string[lines];
            for (int i = 0; i < lines; i++) _rows[i] = RandomRow();
            Rebuild();
        }

        private void Update()
        {
            float lineHeight = _text.fontSize * _text.lineSpacing * 1.15f;
            _offset += speed * Time.unscaledDeltaTime;
            while (_offset >= lineHeight)
            {
                _offset -= lineHeight;
                System.Array.Copy(_rows, 1, _rows, 0, _rows.Length - 1);
                _rows[_rows.Length - 1] = RandomRow();
                Rebuild();
            }
            _rt.anchoredPosition = _home + new Vector2(0f, _offset);
        }

        private void Rebuild()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _rows.Length; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(_rows[i]);
            }
            _text.text = sb.ToString();
        }

        private static string RandomRow()
        {
            switch (Random.Range(0, 4))
            {
                case 0: return $"{Labels[Random.Range(0, Labels.Length)],-9}{Random.Range(10, 100)}.{Random.Range(0, 10)}%";
                case 1: return $"0x{Random.Range(0, 0xFFFF):X4} {Random.Range(0, 0xFFFF):X4}";
                case 2:
                    int n = Random.Range(2, 9);
                    return new string('|', n) + new string('.', 10 - n);
                default: return $"{Labels[Random.Range(0, Labels.Length)],-9}{(Random.value < 0.85f ? "OK" : "WARN")}";
            }
        }
    }
}
