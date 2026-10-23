using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;
using Unity.Netcode;

namespace Friendslop.Player
{
    // Visuals on every peer: cat color, mud, held item, shovel glow, stun stars
    public partial class ShovelController
    {
        // Five little stars circling over a stunned cat's head
        private void UpdateStunStars()
        {
            bool stunned = IsStunned;
            if (stunned && stunStars == null)
            {
                stunStars = new GameObject("StunStars").transform;
                stunStars.SetParent(transform, false);
                for (int i = 0; i < 5; i++)
                {
                    float a = i * Mathf.PI * 2f / 5f;
                    var star = ProceduralPrimitives.Part(stunStars, PrimitiveType.Cube, new Color(1f, 0.9f, 0.25f), ProceduralPrimitives.Look.Glow,
                        new Vector3(Mathf.Cos(a) * 0.35f, 0f, Mathf.Sin(a) * 0.35f), new Vector3(0f, 0f, 45f), Vector3.one * 0.09f);
                    star.name = "Star";
                }
            }
            if (stunStars == null) return;
            var view = IsMine && UnityEngine.Camera.main != null ? UnityEngine.Camera.main.GetComponent<Friendslop.Camera.FirstPersonCamera>() : null;
            stunStars.gameObject.SetActive(stunned && !(view != null && view.IsFirstPerson)); // not in your own face
            if (!stunned) return;
            stunStars.localPosition = new Vector3(0f, bodyHeight + 0.25f + Mathf.Sin(Time.time * 6f) * 0.05f, 0f);
            stunStars.Rotate(0f, 360f * Time.deltaTime, 0f, Space.Self);
        }

        // --- Visuals, on every peer ---

        private GameObject mudVisual;
        private bool glowApplied;
        private ModelLocomotion locomotion;

        // The owner picked a new cat color or outfit in the lobby: rebuild the model in it
        private void UpdateCatColor()
        {
            if (modelGen == null || modelGen.ModelRoot == null || shovelType == null) return;
            var tint = Game.PlayerColors.TintFor(PlayerId);
            var look = Boss == null ? Game.Cosmetics.LookFor(PlayerId) : default; // bosses wear nothing
            if (tint == modelGen.customModelTint && look.Equals(modelGen.look)) return;
            modelGen.customModelTint = tint;
            modelGen.look = look;
            RebuildModel();
        }

        // Fresh cat model (new color, or back from being a ghost)
        private void RebuildModel()
        {
            if (modelGen == null || shovelType == null) return;
            modelGen.BuildModel();
            modelGen.ModelRoot.localScale = Vector3.one * (bodyHeight / 2f);
            locomotion = null;
            glowApplied = false;
            heldShown = ShovelMeshBuilder.Held.Shovel;
            // Your own body stays hidden (shadow only) in first person
            var view = UnityEngine.Camera.main != null ? UnityEngine.Camera.main.GetComponent<Friendslop.Camera.FirstPersonCamera>() : null;
            if (IsMine && view != null && view.IsFirstPerson) SetBodyVisible(false);
        }

        private void UpdateEffectVisuals()
        {
            UpdateGhost();
            UpdateCatColor();
            UpdateMeowPop();

            // Slow Trap: a mud puddle clings to the feet and the walk drags
            bool slowed = HasEffect(Game.PowerUpType.SlowTrap);
            if (slowed && mudVisual == null) mudVisual = CreateMud();
            if (mudVisual != null)
            {
                mudVisual.SetActive(slowed);
                if (slowed)
                {
                    float wobble = 1f + Mathf.Sin(Time.time * 6f) * 0.08f;
                    mudVisual.transform.localScale = new Vector3(1.1f * wobble, 0.08f, 1.1f / wobble);
                }
            }
            if (locomotion == null && modelGen != null && modelGen.ModelRoot != null)
                locomotion = modelGen.ModelRoot.GetComponentInChildren<ModelLocomotion>();
            if (locomotion != null) locomotion.rateScale = slowed ? 0.45f : 1f;

            // What's in the cat's mouth (carried and first-person): a shop weapon for a moment after
            // swinging it, the bat for as long as the Bat lasts, otherwise the shovel. Rechecked
            // now and then: the first-person shovel can be rebuilt while something else is out.
            var held = Time.time < weaponShownUntil ? weaponShown
                : HasEffect(Game.PowerUpType.Bat) ? ShovelMeshBuilder.Held.Bat
                : ShovelMeshBuilder.Held.Shovel;
            if (held != heldShown)
            {
                // Glow comes off what's showing now and goes back on (below) to whatever replaces it
                if (glowApplied) SetShovelGlow(false);
                glowApplied = false;
                foreach (var root in ShovelRoots()) ShovelMeshBuilder.ShowHeld(root, held);
                heldShown = held;
            }
            else if (held != ShovelMeshBuilder.Held.Shovel && Time.frameCount % 30 == 0)
            {
                foreach (var root in ShovelRoots()) ShovelMeshBuilder.ShowHeld(root, held);
            }

            UpdateStunStars();

            // Big Dig / Long Shovel / Bat: the carried shovel (and the first-person one) glows in that power-up's color
            bool glowing = false;
            foreach (var type in GlowingEffects)
            {
                if (!HasEffect(type)) continue;
                glowing = true;
                glowColor = Game.PowerUps.Get(type).color;
                break;
            }
            if (glowing != glowApplied)
            {
                SetShovelGlow(glowing);
                glowApplied = glowing;
            }
            if (glowing) PulseShovelGlow();
        }

        private GameObject CreateMud()
        {
            var mud = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mud.name = "MudPuddle";
            DestroyImmediate(mud.GetComponent<Collider>());
            mud.transform.SetParent(transform, false);
            mud.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            var r = mud.GetComponent<Renderer>();
            r.sharedMaterial = MaterialFactory.Standard(new Color(0.3f, 0.19f, 0.08f), 0.75f); // glossy: wet look
            return mud;
        }

        private readonly List<Renderer> glowRenderers = new();
        private static readonly Game.PowerUpType[] GlowingEffects = { Game.PowerUpType.Bat, Game.PowerUpType.LongShovel, Game.PowerUpType.BigDig };
        private Color glowColor = new Color(1f, 0.8f, 0.2f);

        private ShovelMeshBuilder.Held heldShown = ShovelMeshBuilder.Held.Shovel;

        // The carried shovel and, for your own cat, the first-person one
        private List<Transform> ShovelRoots()
        {
            var roots = new List<Transform>();
            if (modelGen != null && modelGen.ModelRoot != null)
                foreach (var t in modelGen.ModelRoot.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Shovel") roots.Add(t);
            if (IsMine && UnityEngine.Camera.main != null)
            {
                var view = UnityEngine.Camera.main.transform.Find("ViewModel");
                if (view != null)
                    foreach (var t in view.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Shovel") roots.Add(t);
            }
            return roots;
        }

        private void SetShovelGlow(bool on)
        {
            glowRenderers.Clear();
            if (modelGen != null && modelGen.ModelRoot != null)
            {
                foreach (var t in modelGen.ModelRoot.GetComponentsInChildren<Transform>())
                    if (t.name == "Shovel") glowRenderers.AddRange(t.GetComponentsInChildren<Renderer>());
            }
            if (IsMine && UnityEngine.Camera.main != null)
            {
                var view = UnityEngine.Camera.main.transform.Find("ViewModel");
                if (view != null) glowRenderers.AddRange(view.GetComponentsInChildren<Renderer>());
            }

            foreach (var r in glowRenderers)
            {
                var mat = r.material;
                if (on)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", glowColor * 3f);
                }
                else
                {
                    mat.SetColor("_EmissionColor", Color.black);
                    mat.DisableKeyword("_EMISSION");
                }
            }
        }

        private void PulseShovelGlow()
        {
            float pulse = 2.5f + Mathf.Sin(Time.time * 8f) * 1f;
            foreach (var r in glowRenderers)
                if (r != null) r.material.SetColor("_EmissionColor", glowColor * pulse);
        }
    }
}
