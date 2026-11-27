using UnityEngine;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Turns a UI element steadily around its pivot (e.g. a radar sweep). Put it inside a parent squashed on one
    /// axis to turn along an ellipse (a radar seen in perspective). Runs on unscaled time.
    /// </summary>
    public class UiSpin : MonoBehaviour
    {
        [Tooltip("Degrees per second (negative = clockwise).")]
        [SerializeField] private float degreesPerSecond = -60f;
        [SerializeField] private float startAngle;

        public void Configure(float speed, float start)
        {
            degreesPerSecond = speed;
            startAngle = start;
        }

        private void Update() =>
            transform.localRotation = Quaternion.Euler(0f, 0f, startAngle + degreesPerSecond * Time.unscaledTime);
    }
}
