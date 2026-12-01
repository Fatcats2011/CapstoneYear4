using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// The PlayerAvatar prefab's handling as a hand-built ScooterTuning, so scooter-model tests never load the prefab.
    /// Values read from the prefab: the sphere Rigidbody's drag (1.4) and boostingDrag (0.86); boostingSteerModifier is
    /// 0.6 there (the script's default is 0.4). Scales are 1 (no mutator, no golden order, no Mother Lode)
    /// </summary>
    public static class ScooterTestTuning
    {
        public static ScooterTuning Prefab()
        {
            return new ScooterTuning
            {
                AccelerationPower = 47f,
                SteeringPower = 170f,
                BoostingSteerModifier = 0.6f,
                BoostPower = 60f,
                BoostDuration = 1.6f,
                BoostRecharge = 3f,
                DriftTurnScalar = 1.4f,
                DriftTurnMinimum = 0.3f,
                DriftSidewaysScalar = 3f,
                DriftBoostThreshold = 30f,
                DriftBoostMode = 0.4f,
                DriftBoost1 = 800f,
                DriftBoost2 = 1200f,
                DriftBoost3 = 1600f,
                Drag = 1.4f,
                BoostingDrag = 0.86f,
                SpeedScale = 1f,
                ForceScale = 1f,
                TurnScale = 1f,
            };
        }
    }
}
