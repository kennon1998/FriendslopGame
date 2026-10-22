using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Friendslop.Player
{
    // Blends a model's idle and walk clips from how fast the player is actually moving.
    // Speed comes from position change, so it works the same for the local player and
    // for remote players (whose position arrives over the network).
    public class ModelLocomotion : MonoBehaviour
    {
        public AnimationClip idleClip;
        public AnimationClip walkClip;

        [Tooltip("Ground speed (m/s) at which the walk clip plays at its normal rate")]
        public float walkClipSpeed = 2.5f;
        [Tooltip("Below this speed the model idles")]
        public float walkThreshold = 0.3f;
        public float blendSpeed = 8f;
        public Vector2 playbackRateRange = new Vector2(0.6f, 3f);

        [Tooltip("Set by effects (Slow Trap drags the legs); multiplies the walk playback rate")]
        public float rateScale = 1f;

        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable walkPlayable, idlePlayable;
        private Transform body;
        private Vector3 lastPosition;
        private float speed;
        private float walkWeight;

        private void Start()
        {
            var animator = GetComponentInChildren<Animator>();
            if (animator == null || idleClip == null || walkClip == null)
            {
                enabled = false;
                return;
            }

            // The playable graph replaces the asset's own controller (its demo transitions
            // would otherwise drift into sit/miau on their own)
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // keeps the shadow animating in first person

            graph = PlayableGraph.Create($"{name}.Locomotion");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

            mixer = AnimationMixerPlayable.Create(graph, 2);
            idlePlayable = AnimationClipPlayable.Create(graph, idleClip);
            walkPlayable = AnimationClipPlayable.Create(graph, walkClip);
            graph.Connect(idlePlayable, 0, mixer, 0);
            graph.Connect(walkPlayable, 0, mixer, 1);
            mixer.SetInputWeight(0, 1f);
            mixer.SetInputWeight(1, 0f);

            var output = AnimationPlayableOutput.Create(graph, "Locomotion", animator);
            output.SetSourcePlayable(mixer);
            graph.Play();

            var controller = GetComponentInParent<ShovelController>();
            body = controller != null ? controller.transform : transform.root;
            lastPosition = body.position;
        }

        private void Update()
        {
            if (!graph.IsValid() || Time.deltaTime <= 0f) return;

            Vector3 delta = body.position - lastPosition;
            lastPosition = body.position;
            delta.y = 0f;

            // Teleports (respawn) would read as a sprint for one frame; ignore big jumps
            float instant = delta.magnitude / Time.deltaTime;
            if (instant > 30f) instant = 0f;
            speed = Mathf.Lerp(speed, instant, 1f - Mathf.Exp(-12f * Time.deltaTime));

            float target = speed > walkThreshold ? 1f : 0f;
            walkWeight = Mathf.MoveTowards(walkWeight, target, blendSpeed * Time.deltaTime);
            mixer.SetInputWeight(0, 1f - walkWeight);
            mixer.SetInputWeight(1, walkWeight);

            // Match leg cadence to ground speed so paws don't skate
            float rate = Mathf.Clamp(speed / Mathf.Max(0.01f, walkClipSpeed), playbackRateRange.x, playbackRateRange.y);
            walkPlayable.SetSpeed(rate * rateScale);

            // Clips imported without "Loop Time" (the boss packs) would freeze on their last frame
            Wrap(idlePlayable, idleClip);
            Wrap(walkPlayable, walkClip);
        }

        private static void Wrap(AnimationClipPlayable playable, AnimationClip clip)
        {
            if (clip.isLooping || clip.length <= 0f) return;
            double t = playable.GetTime();
            if (t > clip.length) playable.SetTime(t % clip.length);
        }

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
