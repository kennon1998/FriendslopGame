using UnityEngine;

namespace Friendslop.Player
{
    // Footsteps, landing thuds and the falling-out whoop for one player. Runs on every peer from
    // the transform alone (remote players are interpolated, not simulated), so everyone hears
    // everyone. Your own sounds are 2D; other players' are positional. Purely cosmetic.
    public class MovementSounds : MonoBehaviour
    {
        [Header("Footsteps")]
        [Tooltip("Meters walked per step; steps speed up as you run faster")]
        public float strideLength = 1.4f;
        public float minSpeedForSteps = 1f;
        public float footstepVolume = 0.3f;

        [Header("Landing")]
        [Tooltip("Air time needed before touching down counts as a landing")]
        public float minAirTime = 0.18f;
        [Tooltip("Fall speed (m/s) that plays the landing at full volume")]
        public float loudLandingSpeed = 12f;

        private ShovelController shovel;
        private Vector3 lastPosition;
        private float strideProgress;
        private bool grounded = true;
        private float airTime;
        private float fallSpeed;
        private bool fellOut;

        private void Start()
        {
            shovel = GetComponent<ShovelController>();
            lastPosition = transform.position;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 pos = transform.position;
            Vector3 velocity = (pos - lastPosition) / dt;
            lastPosition = pos;

            // Teleported (respawn): start fresh instead of "landing" from across the map
            if (velocity.sqrMagnitude > 60f * 60f)
            {
                fellOut = false;
                grounded = true;
                airTime = 0f;
                return;
            }

            bool nowGrounded = Physics.Raycast(pos + Vector3.up * 0.1f, Vector3.down, 0.3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            if (!nowGrounded)
            {
                airTime += dt;
                fallSpeed = Mathf.Max(fallSpeed, -velocity.y);
            }
            else if (!grounded && airTime >= minAirTime)
            {
                float loudness = Mathf.Clamp01(fallSpeed / loudLandingSpeed);
                Play(Audio.Sound.LandingThud, (0.35f + 0.55f * loudness) * Weight.volume, Random.Range(0.9f, 1.1f) * Weight.pitch);
                strideProgress = 0f;
            }
            if (nowGrounded) { airTime = 0f; fallSpeed = 0f; }
            grounded = nowGrounded;

            // One step per stride while moving on the ground
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            if (grounded && speed > minSpeedForSteps)
            {
                strideProgress += speed * dt / strideLength;
                if (strideProgress >= 1f)
                {
                    strideProgress -= 1f;
                    var boss = shovel != null ? shovel.Boss : null;
                    var step = boss != null && boss.body == BossType.Body.Cheetah ? Audio.Sound.Pounce : Audio.Sound.Footstep;
                    Play(step, footstepVolume * Mathf.Clamp(speed / 6f, 0.6f, 1.2f) * Weight.volume, Random.Range(0.85f, 1.15f) * Weight.pitch);
                }
            }
            else
            {
                strideProgress = 0.6f; // the first step comes quickly after you start moving
            }

            // Dropped below the bottom floor: on the way out of the round
            var arena = Game.ArenaManager.Instance;
            if (!fellOut && arena != null && pos.y < arena.SpectateBelowY + 1f && velocity.y < -2f)
            {
                fellOut = true;
                Play(Audio.Sound.EliminationFall, 0.8f, 1f);
            }
            else if (fellOut && arena != null && pos.y > arena.TopSurfaceY - 0.5f)
            {
                fellOut = false; // back on top (new round)
            }
        }

        // How heavy it sounds: a gorilla's steps and landings are deep and loud, a cheetah's light
        private (float volume, float pitch) Weight
        {
            get
            {
                var boss = shovel != null ? shovel.Boss : null;
                if (boss == null) return (1f, 1f);
                return boss.body == BossType.Body.Cheetah ? (0.8f, 1.15f) : (1.6f, 0.6f);
            }
        }

        private void Play(Audio.Sound sound, float volume, float pitch)
        {
            // Bosses stay silent in the lobby (spawn thuds, switching bot <-> boss); they're heard
            // from the countdown on
            if (shovel != null && shovel.Boss != null)
            {
                var gm = Game.GameManager.Instance;
                var state = gm != null && gm.IsSpawned ? gm.CurrentState : Game.GameState.Lobby;
                if (state != Game.GameState.Starting && state != Game.GameState.Playing && state != Game.GameState.RoundOver) return;
            }
            if (shovel != null && shovel.IsMine)
                Audio.SoundFx.Play2D(sound, volume, pitch);
            else
                Audio.SoundFx.PlayAt(sound, transform.position + Vector3.up * 0.3f, volume, pitch);
        }
    }
}
