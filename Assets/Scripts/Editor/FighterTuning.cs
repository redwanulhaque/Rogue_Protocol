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
                case "SOUL": Soul(fighter); break;
                case "AQUASTAR": AquaStar(fighter); break;
            }
        }

        /// <summary>The HUD's name for a fighter's special, or null for the default (named after the special).</summary>
        public static string SpecialName(string fighterName) => fighterName switch
        {
            "SOUL" => "SOUL RUSH",
            _ => null,
        };

        /// <summary>Fighters whose special (L) is Soul Rush (a dash through the target) instead of the eye laser.</summary>
        public static bool UsesSoulRush(string fighterName) => fighterName == "SOUL";

        /// <summary>Soul Rush's timing and reach (see SoulRush). Unset values keep the component's defaults.</summary>
        public static void ApplySoulRush(string fighterName, SerializedObject rush)
        {
            if (fighterName != "SOUL") return;
            // SOUL is 0.85 x SENTRY's height: his chest (the wind-up glow) sits lower than the component's default.
            Float(rush, "chestHeight", 2.4f * 0.85f + 0.2f);
        }

        /// <summary>Per-fighter colour of the lightning crackling off the eye. Unset values keep SENTRY's blue.</summary>
        public static void ApplyEyeLightning(string fighterName, SerializedObject lightning)
        {
            if (fighterName != "SOUL") return;
            Colour(lightning, "boltColor", new Color(0.35f, 1f, 0.7f, 1f));
            Colour(lightning, "coreColor", new Color(0.9f, 1f, 0.95f, 1f));
            Colour(lightning, "glowColor", new Color(0.35f, 1f, 0.7f, 0.3f));
            Colour(lightning, "haloColor", new Color(0.4f, 1f, 0.75f, 0.6f));
        }

        /// <summary>
        /// SOUL: a streetwear street brawler with a green visor. Movement, stance and block are SENTRY's clips on his
        /// model; his attacks are his own (Tools/fighter3_arena_frames.py ATTACKS): K, K, K jab / cross / hook,
        /// W + K a flying knee (launcher), A / D + K a hurricane kick, S + K a leg sweep (trips), L Soul Rush (a dash
        /// through the target). Lighter jabs than SENTRY, but a wider parry window, a longer counter, faster energy and
        /// a cheap half-bar rush: plays around pressure and switching sides.
        /// Each move's reach and contact height are measured from his frames (Arena.json); set them here only to
        /// override the measurement.
        /// </summary>
        private static void Soul(SerializedObject f)
        {
            // SOUL is about 0.85 x SENTRY's height (1.7 m against 2 m). The sparring dummy is his own hologram, so its
            // body (for where the special's burst lands) and the spacing between them shrink with him.
            const float Size = 0.85f;
            Vector(f, "laserBody", new Vector2(0.45f, 4.8f * Size));
            Float(f, "bodySpacing", 1.0f * Size);

            Colour(f, "strikeTrailColor", new Color(0.45f, 1f, 0.75f, 0.4f));
            Int(f, "strikeTrailFrames", 8);

            // K, K, K: jab, cross, hook (the hook finishes the chain: heavier, and it shoves).
            Float(f, "attackDamage", 5f);
            Float(f, "comboFinisherBonus", 1.5f);
            Vector(f, "finisherKnock", new Vector2(8f, 2.5f));

            // W + K: flying knee, the launcher. Its clip leaps well forward (rendered in place, so the measured knee
            // sits almost over his feet): give it the reach of the leap.
            Float(f, "uppercutDamage", 9f);
            Float(f, "uppercutReach", 1.6f);
            Vector(f, "uppercutKnock", new Vector2(1.5f, 10f));

            // A / D + K: hurricane kick. The spin drives forward too (also rendered in place): a longer reach than the
            // measured foot, like SENTRY's MMA kick.
            Float(f, "kickDamage", 10f);
            Float(f, "kickReach", 2.2f);
            Vector(f, "kickKnock", new Vector2(11f, 1f));

            // S + K: leg sweep, low along the floor: trips the target up.
            Float(f, "sweepDamage", 8f);
            Vector(f, "sweepKnock", new Vector2(3f, 7f));

            // Reads the opponent: easier parries, and the counter stays ready longer.
            Float(f, "parryWindow", 0.24f);
            Float(f, "counterWindow", 2.2f);

            // L: Soul Rush (SoulRush), a dash through the target. Half a bar, so two rushes back to back can cross the
            // stage and back. The hit staggers the target back the way he came (he ends up behind them).
            Float(f, "specialCost", 50f);
            Float(f, "specialDamage", 18f);
            Float(f, "specialCooldown", 2f);
            Float(f, "energyRegen", 6f);
            Vector(f, "laserKnock", new Vector2(-4f, 3f));      // the special's knockback (named for SENTRY's laser)
        }

        /// <summary>
        /// LANKYLEGS: fights only with long cyborg legs. His reach and where his kicks land are measured from his
        /// animations (Tools/make_fighter2_arena_frames.py writes them to Arena.json); this sets damage and feel.
        /// Set a reach here (e.g. Float(f, "kickReach", 4f)) only to override the measured one.
        /// </summary>
        private static void LankyLegs(SerializedObject f)
        {
            // K, K, K: kick 1, kick 2, kick 3 (the third is the heavy finisher).
            Float(f, "attackDamage", 5f);
            Vector(f, "punchKnock", new Vector2(3f, 0f));
            Vector(f, "finisherKnock", new Vector2(10f, 3.5f));
            Float(f, "comboFinisherBonus", 1.6f);

            // W + K: up kick (launches).
            Float(f, "uppercutDamage", 8f);
            Vector(f, "uppercutKnock", new Vector2(1.5f, 10f));

            // A / D + K: forward kick.
            Float(f, "kickDamage", 9f);
            Vector(f, "kickKnock", new Vector2(13f, 0f));

            // S + K: down kick (a spinning kick that drops into a crouch).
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
        /// SENTRY's; A / D + J is a point-blank pistol shot; S + J is LANKYLEGS' down kick; L fires a bullet (PistolShot).
        /// Her reach and where each hit lands are measured from her animations (Tools/make_fighter4_arena_frames.py
        /// writes them to Arena.json); this sets damage and feel. These numbers are a first pass to playtest.
        /// </summary>
        private static void AquaStar(SerializedObject f)
        {
            // J, J, J: pistol whip, punch, MMA kick (the finisher).
            Float(f, "attackDamage", 4f);
            Vector(f, "punchKnock", new Vector2(2.5f, 0f));
            Float(f, "comboFinisherBonus", 1.5f);

            // W + J: uppercut (launches).
            Float(f, "uppercutDamage", 7f);

            // A / D + J: point-blank pistol shot (pushes back, light damage).
            Float(f, "kickDamage", 7f);
            Vector(f, "kickKnock", new Vector2(11f, 0f));

            // S + J: down kick.
            Vector(f, "sweepKnock", new Vector2(5f, 4.5f));

            // L: Pistol Shot, a bullet (see PistolShot). Gun-heavy playstyle: light, fast shots off a bar that is
            // always reloading. A shot costs a tenth of the bar and it refills at 20 / s (full in 5 s, so about two
            // shots a second sustained, or a ten-shot burst from full); the short cooldown sets the fire rate.
            Float(f, "specialDamage", 5f);
            Vector(f, "laserKnock", new Vector2(3f, 0.5f));
            Float(f, "specialCost", 10f);
            Float(f, "specialCooldown", 0.25f);
            Float(f, "energyRegen", 20f);

            Float(f, "bodySpacing", 1.2f);
            Float(f, "jumpVelocity", 14f);
        }

        private static void Float(SerializedObject so, string field, float value) => Prop(so, field).floatValue = value;
        private static void Vector(SerializedObject so, string field, Vector2 value) => Prop(so, field).vector2Value = value;
        private static void Int(SerializedObject so, string field, int value) => Prop(so, field).intValue = value;
        private static void Colour(SerializedObject so, string field, Color value) => Prop(so, field).colorValue = value;

        private static SerializedProperty Prop(SerializedObject so, string field) =>
            so.FindProperty(field) ?? throw new System.ArgumentException($"{so.targetObject.GetType().Name} has no field '{field}'.");
    }
}
