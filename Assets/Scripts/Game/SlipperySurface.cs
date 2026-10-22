using UnityEngine;

namespace Friendslop.Game
{
    // Marks a collider players can't stand on: the Funnel's slopes. ShovelController sees it
    // under your feet, takes away your grip and jumping, and slides you downhill.
    public class SlipperySurface : MonoBehaviour
    {
        [Tooltip("Extra downhill push (m/s^2) on top of gravity, so nobody can cling to the slope")]
        public float slideAcceleration = 28f;
    }
}
