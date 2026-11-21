using UnityEngine;
using UnityEngine.UI;

namespace RogueProtocol.UI.Effects
{
    /// <summary>
    /// Plays a fighter's pre-rendered character select animation on a UI Image.
    /// Seated on frame 0 of <see cref="standUp"/>. While <see cref="playWhenEnabled"/> is showing
    /// (the fighter's selection glow) the fighter stands up, plays <see cref="greet"/> once, then loops
    /// <see cref="idle"/>. When the selection goes away, the fighter sits back down (the stand-up
    /// played backward). All frames must be the same size so they line up.
    /// </summary>
    public class UiPoseFrames : MonoBehaviour
    {
        [SerializeField] private Image target;
        [Tooltip("Seated (first frame) to standing (last frame).")]
        [SerializeField] private Sprite[] standUp;
        [Tooltip("Played once after standing up. Optional.")]
        [SerializeField] private Sprite[] greet;
        [Tooltip("Looped while standing. Optional; without it the fighter holds the last stand-up frame.")]
        [SerializeField] private Sprite[] idle;
        [SerializeField] private float standUpFps = 24f;
        [Tooltip("Frame rate of the greet and idle frames.")]
        [SerializeField] private float loopFps = 12f;
        [Tooltip("While this graphic is enabled the fighter stands; otherwise sits.")]
        [SerializeField] private Graphic playWhenEnabled;

        private enum State { Seated, Rising, Greeting, Idling, Sitting }

        private State _state = State.Seated;
        private float _frame;

        /// <summary>True while the fighter is up (or getting up), for effects that only suit sitting.</summary>
        public bool IsUp => _state != State.Seated;

        private void OnEnable()
        {
            if (target == null) target = GetComponent<Image>();
            _state = State.Seated;
            _frame = 0f;
            Show(standUp, 0f);
        }

        private void Update()
        {
            if (target == null || standUp == null || standUp.Length == 0) return;
            bool selected = playWhenEnabled != null && playWhenEnabled.enabled &&
                            playWhenEnabled.gameObject.activeInHierarchy;
            float dt = Time.unscaledDeltaTime;
            int lastStand = standUp.Length - 1;

            if (selected && (_state == State.Seated || _state == State.Sitting)) _state = State.Rising;
            if (!selected && _state != State.Seated && _state != State.Sitting)
            {
                // From the wave or idle, drop back to the standing pose they both start from, then sit.
                if (_state != State.Rising) _frame = lastStand;
                _state = State.Sitting;
            }

            switch (_state)
            {
                case State.Rising:
                    _frame = Mathf.MoveTowards(_frame, lastStand, standUpFps * dt);
                    if (_frame >= lastStand) Next(HasFrames(greet) ? State.Greeting : State.Idling);
                    break;
                case State.Sitting:
                    _frame = Mathf.MoveTowards(_frame, 0f, standUpFps * dt);
                    if (_frame <= 0f) _state = State.Seated;
                    break;
                case State.Greeting:
                    _frame += loopFps * dt;
                    if (_frame >= greet.Length) Next(State.Idling);
                    break;
                case State.Idling:
                    if (HasFrames(idle)) _frame = (_frame + loopFps * dt) % idle.Length;
                    break;
            }

            switch (_state)
            {
                case State.Greeting: Show(greet, _frame); break;
                case State.Idling:
                    if (HasFrames(idle)) Show(idle, _frame); else Show(standUp, lastStand);
                    break;
                default: Show(standUp, _frame); break;
            }
        }

        private void Next(State state)
        {
            _state = state;
            _frame = 0f;
        }

        private static bool HasFrames(Sprite[] frames) => frames != null && frames.Length > 0;

        private void Show(Sprite[] frames, float frame)
        {
            if (target == null || !HasFrames(frames)) return;
            var sprite = frames[Mathf.Clamp(Mathf.FloorToInt(frame + 0.001f), 0, frames.Length - 1)];
            if (sprite != null && target.sprite != sprite) target.sprite = sprite;
        }
    }
}
