using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;
using Unity.Netcode;

namespace Friendslop.Player
{
    // Movement (owner-authoritative): look, walk, jump, slopes, landing squash, wobble
    public partial class ShovelController
    {
        private static bool LookActive => Cursor.lockState == CursorLockMode.Locked;

        private void HandleLook()
        {
            if (IsBot) { yaw = botYaw; pitch = Mathf.Clamp(botPitch, -85f, 85f); return; } // BotBrain aims
            if (!LookActive) return;
            // Mouse or right stick (GameInput)
            Vector2 look = GameInput.LookDegrees(mouseSensitivity, Game.GameSettings.MouseSensitivity);
            yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
        }

        private void GatherInput()
        {
            // Paused (your menu, or someone else paused everyone): your cat stands still
            if ((!IsBot && UI.PauseMenu.IsOpen) || (gameManager != null && gameManager.IsPaused))
            {
                moveInput = Vector3.zero;
                return;
            }

            // Watching another cat (ghost follow-cam): your ghost waits where it is
            if (!IsBot && Friendslop.Camera.FirstPersonCamera.Following)
            {
                moveInput = Vector3.zero;
                return;
            }

            // WASD / arrows / left stick
            Vector2 stick = IsBot ? Vector2.ClampMagnitude(botMove, 1f) : GameInput.Move;
            float h = stick.x, v = stick.y;
            if (HasEffect(Game.PowerUpType.ReverseControls)) h = -h;
            moveInput = Vector3.ClampMagnitude(Quaternion.Euler(0f, yaw, 0f) * new Vector3(h, 0f, v), 1f);

            // Forgiving jumps: still works just after the floor crumbles away (coyote time), and a
            // press just before landing goes off on landing (jump buffer)
            if (IsBot ? botJump : GameInput.JumpPressed) jumpPressedAt = Time.time;
            botJump = false;
            if (isGrounded) { lastGroundedAt = Time.time; airJumpsLeft = (shovelType != null ? shovelType.airJumps : 0) + (IsPoweredUp ? 1 : 0); }
            bool wantsJump = Time.time - jumpPressedAt <= JumpBufferSeconds;
            bool canJump = Time.time - lastGroundedAt <= CoyoteSeconds && Time.time - lastJumpAt > 0.25f;
            // Double jump (bosses): a jump in mid-air, once the first one has had a moment
            // (never off a Funnel slope: air jumps were how bosses climbed back up and got stuck)
            bool airJump = !canJump && !isGrounded && slippery == null && airJumpsLeft > 0 && Time.time - lastJumpAt > 0.2f;
            if (wantsJump && (canJump || airJump) && !IsStunned && !IsGhost)
            {
                if (!canJump) airJumpsLeft--;
                jumpPressedAt = lastGroundedAt = -100f;
                lastJumpAt = Time.time;
                float jumpForce = (shovelType != null ? shovelType.jumpForce : 6f) * JumpUpgradeMultiplier * (IsPoweredUp ? Boss.powerUpJump : 1f);
                if (HasEffect(Game.PowerUpType.SuperJump))
                {
                    jumpForce *= Game.PowerUps.SuperJumpMultiplier;
                    Audio.SoundFx.Play2D(Audio.Sound.SuperJump, 0.5f, Random.Range(0.95f, 1.1f));
                }
                // Already dropping (a coyote jump): start from level so the jump isn't eaten
                var fall = rb.linearVelocity;
                // (an air jump always starts from level, so it's the same height every time)
                if (fall.y < 0f || !canJump) rb.linearVelocity = new Vector3(fall.x, 0f, fall.z);
                rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
            }

            // A press that ran out its buffer without jumping: log why, so "my jump didn't work"
            // reports can be checked against Player.log
            if (!IsBot && !IsGhost && jumpPressedAt > 0f && Time.time - jumpPressedAt > JumpBufferSeconds)
            {
                Debug.Log($"[Friendslop] Jump press missed: grounded={isGrounded}, {Time.time - lastGroundedAt:F2}s since ground, " +
                          $"{Time.time - lastJumpAt:F2}s since last jump, slope={slippery != null}, stunned={IsStunned}, ghost={IsGhost}, airJumps={airJumpsLeft}");
                jumpPressedAt = -100f;
            }
        }

        private const float CoyoteSeconds = 0.12f, JumpBufferSeconds = 0.12f;
        private float lastGroundedAt = -100f, jumpPressedAt = -100f, lastJumpAt = -100f;
        private int airJumpsLeft;
        public int AirJumpsLeft => airJumpsLeft; // the owner's count (bots: the host)

        private void ApplyMovement()
        {
            // Just got batted: no steering for a moment, or the launch would be cancelled instantly
            if (Time.time < launchedUntil) return;

            // Sword stun: rooted to the spot (still falls if the floor goes)
            if (IsStunned)
            {
                rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
                return;
            }

            float speed = (shovelType != null ? shovelType.moveSpeed : 6f) * speedMultiplier * CurrentBuffMultiplier;
            // Leapers (the Gorilla) carry more speed through the air, so their jumps go further
            if (!isGrounded && shovelType != null) speed *= shovelType.airSpeedMultiplier;
            if (IsPoweredUp) speed *= Boss.powerUpSpeed; // a boss just landed a stun
            Vector3 targetVelocity = moveInput * speed;
            Vector3 velocityChange = targetVelocity - new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

            // On a Funnel slope: barely any steering, and a push downhill on top of gravity
            if (slippery != null)
            {
                velocityChange = Vector3.ClampMagnitude(velocityChange, 0.8f * Time.fixedDeltaTime);
                Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, slopeNormal).normalized;
                rb.AddForce(downhill * slippery.slideAcceleration, ForceMode.Acceleration);
                rb.AddForce(velocityChange, ForceMode.VelocityChange);
                return;
            }

            // Ice Floor: almost no traction, so you keep sliding and turn slowly
            if (HasEffect(Game.PowerUpType.IceFloor) || OnEnemyIcePatch)
                velocityChange = Vector3.ClampMagnitude(velocityChange, iceAcceleration * Time.fixedDeltaTime);

            rb.AddForce(velocityChange, ForceMode.VelocityChange);
        }

        private Game.SlipperySurface slippery; // the slope under our feet, if any
        private Vector3 slopeNormal = Vector3.up;

        // A slippery surface just under the feet? (A longer ray than the ground check: on a steep
        // slope the capsule's side touches first, so the surface sits further below its center.)
        private void CheckSlippery()
        {
            slippery = null;
            if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, 1f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                slippery = hit.collider.GetComponent<Game.SlipperySurface>();
                slopeNormal = hit.normal;
            }
        }

        // A sphere nearly as wide as the body, not a single ray from its center: a ray missed the
        // floor whenever the center hung over a dug hole or a block edge, and the jump was eaten.
        // (The cast starts inside our own capsule, and casts ignore colliders they start inside.)
        private void CheckGrounded()
        {
            bool wasGrounded = isGrounded;
            float probe = bodyRadius * 0.9f;
            isGrounded = Physics.SphereCast(transform.position + Vector3.up * (probe + 0.1f), probe, Vector3.down, out _, 0.3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && slippery == null; // no jumping back up a slope

            if (!wasGrounded && isGrounded && shovelType != null && !HasFeatherFall)
            {
                transform.localScale = new Vector3(1.2f, 0.8f, 1.2f);
                StartCoroutine(BounceBack());
            }
        }

        private System.Collections.IEnumerator BounceBack()
        {
            float t = 0f;
            while (t < 0.2f)
            {
                t += Time.deltaTime;
                float progress = t / 0.2f;
                float scaleX = Mathf.Lerp(1.2f, 1f, progress);
                float scaleY = Mathf.Lerp(0.8f, 1f, progress);
                transform.localScale = new Vector3(scaleX, scaleY, scaleX);
                yield return null;
            }
            transform.localScale = Vector3.one;
        }

        // Body faces where you look; wobble is a side-to-side roll others can see
        private void HandleWobble()
        {
            float wobble = shovelType != null ? shovelType.wobbleFactor : 0f;
            if (IsMoving)
            {
                wobbleTimer += Time.deltaTime * 10f;
                tilt = Mathf.Sin(wobbleTimer) * wobble * 15f;
            }
            else
            {
                wobbleTimer = 0f;
                tilt = Mathf.Lerp(tilt, 0f, Time.deltaTime * 8f);
            }

            Quaternion rotation = Quaternion.Euler(0f, yaw, tilt);
            rb.rotation = rotation;
            transform.rotation = rotation;
        }
    }
}
