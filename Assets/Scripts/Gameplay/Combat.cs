using UnityEngine;

namespace RogueProtocol.Gameplay
{
    /// <summary>What happened to a hit when it reached its target.</summary>
    public enum HitResult
    {
        /// <summary>Took the full hit.</summary>
        Hit,
        /// <summary>Blocked: reduced damage.</summary>
        Blocked,
        /// <summary>Timed block: no damage, and the attacker is stunned.</summary>
        Parried,
        /// <summary>Not hittable right now (e.g. knocked out and resetting).</summary>
        Ignored,
    }

    /// <summary>Anything a fighter's attack can land on.</summary>
    public interface IHittable
    {
        /// <summary>Ground point the target stands on (its pivot).</summary>
        Vector3 Position { get; }

        /// <param name="damage">Damage before blocking.</param>
        /// <param name="direction">+1 if the hit pushes the target to the right, -1 to the left.</param>
        HitResult ReceiveHit(float damage, float direction);
    }
}
