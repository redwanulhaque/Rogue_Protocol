using UnityEditor;
using UnityEngine;

namespace RogueProtocol.EditorTools
{
    /// <summary>
    /// Per-fighter stats for the training arena, applied by the scene generator after it wires a fighter's frames
    /// (so they survive regenerating the scene). One method per fighter; add yours to <see cref="Apply"/>.
    /// Values not set here keep TrainingFighter's defaults (which are SENTRY's).
    /// Run Rogue Protocol > Regenerate Single Scene > 05 Training after changing anything here.
    /// </summary>
    public static class FighterTuning
    {
        public static void Apply(string fighterName, SerializedObject fighter)
        {
            switch (fighterName)
            {
                case "LANKYLEGS": LankyLegs(fighter); break;
                case "AQUASTAR": AquaStar(fighter); break;
            }
        }

        /// <summary>
        /// LANKYLEGS: fights only with long cyborg legs. His reach and where his kicks land are measured from his
        /// animations (Tools/make_fighter2_arena_frames.py writes them to Arena.json); this sets damage and feel.
        /// Set a reach here (e.g. Float(f, "kickReach", 4f)) only to override the measured one.
        /// </summary>
        private static void LankyLegs(SerializedObject f)
        {
            // J, J, J: kick 1, kick 2, kick 3 (the third is the heavy finisher).
            Float(f, "attackDamage", 5f);
            Vector(f, "punchKnock", new Vector2(3f, 0f));
            Vector(f, "finisherKnock", new Vector2(10f, 3.5f));
            Float(f, "comboFinisherBonus", 1.6f);

            // W + J: up kick (launches).
            Float(f, "uppercutDamage", 8f);
            Vector(f, "uppercutKnock", new Vector2(1.5f, 10f));

            // A / D + J: forward kick.
            Float(f, "kickDamage", 9f);
            Vector(f, "kickKnock", new Vector2(13f, 0f));

            // S + J: down kick (a spinning kick that drops into a crouch).
            Float(f, "sweepDamage", 8f);
            Vector(f, "sweepKnock", new Vector2(6f, 5f));

            // L: Piston Strike.
            Float(f, "specialDamage", 28f);
            Vector(f, "laserKnock", new Vector2(15f, 3f));      // the special's knockback (named for SENTRY's laser)

            // Long legs: he keeps more room between himself and his opponent.
            Float(f, "bodySpacing", 1.4f);
            Float(f, "jumpVelocity", 13.5f);
        }

        /// <summary>
        /// AQUASTAR: the gunslinger. Pistol whip, then SENTRY's punch and MMA kick as the J chain; the uppercut is
        /// SENTRY's; A / D + J is a pistol shot; S + J is LANKYLEGS' down kick; L holds the shooting pose.
        /// Her reach and where each hit lands are measured from her animations (Tools/make_fighter3_arena_frames.py
        /// writes them to Arena.json); this sets damage and feel. These numbers are a first pass to playtest.
        /// </summary>
        private static void AquaStar(SerializedObject f)
        {
            // J, J, J: pistol whip, punch, MMA kick (the finisher).
            Float(f, "attackDamage", 4f);
            Vector(f, "punchKnock", new Vector2(2.5f, 0f));
            Vector(f, "finisherKnock", new Vector2(9f, 3f));
            Float(f, "comboFinisherBonus", 1.5f);

            // W + J: uppercut (launches).
            Float(f, "uppercutDamage", 7f);
            Vector(f, "uppercutKnock", new Vector2(1.5f, 9f));

            // A / D + J: pistol shot (pushes back, light damage).
            Float(f, "kickDamage", 7f);
            Vector(f, "kickKnock", new Vector2(11f, 0f));

            // S + J: down kick.
            Float(f, "sweepDamage", 7f);
            Vector(f, "sweepKnock", new Vector2(5f, 4.5f));

            // L: the shooting pose held (special).
            Float(f, "specialDamage", 24f);
            Vector(f, "laserKnock", new Vector2(13f, 2.5f));
            // Pistol testing: a shot costs less than a full bar and recharges quicker than SENTRY's laser (tune later).
            Float(f, "specialCost", 40f);
            Float(f, "specialCooldown", 0.8f);

            Float(f, "bodySpacing", 1.2f);
            Float(f, "jumpVelocity", 14f);
        }

        private static void Float(SerializedObject so, string field, float value) => Prop(so, field).floatValue = value;
        private static void Vector(SerializedObject so, string field, Vector2 value) => Prop(so, field).vector2Value = value;

        private static SerializedProperty Prop(SerializedObject so, string field) =>
            so.FindProperty(field) ?? throw new System.ArgumentException($"TrainingFighter has no field '{field}'.");
    }
}
