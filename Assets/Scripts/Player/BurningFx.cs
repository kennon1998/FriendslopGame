using UnityEngine;
using Friendslop.Common;

namespace Friendslop.Player
{
    // Flames and an orange glow on a player while they're on fire (Hellfire's fire jets).
    // Every peer, purely visual; ShovelController.IsBurning says when.
    public class BurningFx : MonoBehaviour
    {
        private ShovelController shovel;
        private GameObject fx;
        private ParticleSystem flames;
        private Light glow;

        private void Start()
        {
            shovel = GetComponent<ShovelController>();
        }

        private void Update()
        {
            bool burning = shovel != null && shovel.IsBurning;
            if (burning && fx == null) Build();
            if (fx == null) return;
            if (burning != fx.activeSelf) fx.SetActive(burning);
            if (burning && glow != null) glow.intensity = 1.6f + Mathf.PerlinNoise(Time.time * 9f, 0f) * 1.4f; // flicker
        }

        private void Build()
        {
            fx = new GameObject("Burning");
            fx.transform.SetParent(transform, false);
            fx.transform.localPosition = Vector3.up * (shovel.bodyHeight * 0.5f);
            flames = ProceduralPrimitives.Particles(fx.transform, Vector3.zero, new ProceduralPrimitives.ParticleSettings
            {
                colorA = new Color(1f, 0.85f, 0.2f), colorB = new Color(1f, 0.3f, 0.05f),
                rate = 45f, lifetime = 0.55f, speed = 1.2f, size = 0.35f, radius = 0.3f, gravity = -0.6f, worldSpace = true,
            });
            glow = fx.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.5f, 0.15f);
            glow.range = 4f;
            glow.shadows = LightShadows.None;
        }
    }
}
