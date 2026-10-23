using System.Collections.Generic;
using UnityEngine;
using Friendslop.Game;

namespace Friendslop.Player
{
    // Drives one bot cat on the host (added by ShovelController to bots only). It only fills in
    // the cat's controls (botMove / botJump / botDig / botYaw / botPitch); ShovelController then
    // moves and digs exactly as it would for a person, so every rule and server check applies.
    //   - Picks a target: the nearest living cat, preferring its own floor
    //   - Walks over and digs the block under (or in front of) them; chases down holes
    //   - Grabs nearby orbs, passes the Hot Potato on, runs from whoever holds it
    //   - Looks before stepping: jumps small gaps, turns away from big drops (skill permitting)
    //   - Meows now and then
    // Difficulty (0 Easy, 1 Normal, 2 Hard) sets how fast it thinks, how well it aims and moves,
    // how often it actually digs, and how careful it is near holes. Every difficulty puts staying
    // up first; what changes is how hard it goes after you:
    //   Easy:   careful, barely digs (mostly wanders, digs you out only now and then)
    //   Normal: just as careful, hunts the nearest cat and digs at them most of the time
    //   Hard:   never stops watching its feet, locks onto one cat and chases it relentlessly
    public class BotBrain : MonoBehaviour
    {
        static readonly float[] ThinkSeconds = { 0.5f, 0.25f, 0.1f };
        static readonly float[] AimError = { 0.7f, 0.3f, 0.05f };   // meters off the target block
        static readonly float[] MoveSpeed = { 0.65f, 0.9f, 1f };
        static readonly float[] Hunt = { 0.35f, 0.85f, 1f };        // chance per think to go after a cat instead of wandering
        static readonly float[] DigChance = { 0.25f, 0.95f, 1f };   // chance to dig while it's on a cat
        static readonly float[] Lead = { 0f, 0.2f, 0.35f };         // seconds ahead it predicts where a target is going
        static readonly float[] Dodge = { 0.6f, 0.65f, 0.97f };     // chance to juke when someone's digging at it
        static readonly float[] Caution = { 0.9f, 0.9f, 1f };       // chance to watch its feet (holes, crumbling floor)
        static readonly float[] ChaseDrops = { 0f, 0.5f, 0.95f };   // chance to dig down after a target below
        static readonly float[] Stick = { 0f, 1f, 5f };             // meters of preference for the cat it was already after
        static readonly float[] OrbRange = { 7f, 6f, 3.5f };        // how close an orb must be to pull it off a target

        private ShovelController me;
        private float nextThink, nextMeow, stuckSince = -1f;
        private Vector3 goal, aimPoint, wanderDir, lastPos;
        private bool hasGoal, wantDig, dropDig, followTarget, seesDrops = true, dodges;
        private float dodgeSide = 1f, nextSideSwap;
        // Bosses' double jump: the second jump of a gap hop, and saving itself from a dug-out floor
        private float airJumpAt = -1f, selfJumpAt = -100f, rescueNextAt;
        private int rescueStage; // 0 not saving itself, 1 after the first save jump, +1 per air jump after
        private float groundY;              // height it last stood at: the floor it's trying to stay on
        private float dropOnPurposeUntil;   // dug its own floor out to chase a cat below: let it fall
        private Vector3 rescueDir;
        private bool wasGrounded;
        private readonly List<Vector3> orbs = new();
        private static readonly Collider[] blockHits = new Collider[8];

        // The cat it's digging out, tracked every frame so the aim follows them between thinks
        private ShovelController digTarget;
        private Vector2 miss;
        private Vector3 targetVel, targetLastPos;

        // A non-digging boss (Cheetah) laps this cat instead, crumbling the floor around them
        private ShovelController runTarget;
        // The cat it's after (bosses keep the same one; the stun goes to them)
        private ShovelController focus;
        private float orbitRadius = 1.5f, orbitSide = 1f;

        private void Awake()
        {
            me = GetComponent<ShovelController>();
            nextMeow = Time.time + Random.Range(12f, 25f);
            wanderDir = Random.insideUnitSphere;
        }

        private void Update()
        {
            if (me == null || !me.IsSpawned || !me.IsServer) return;
            me.botMove = Vector2.zero;
            me.botDig = false;

            var gm = GameManager.Instance;
            var arena = ArenaManager.Instance;
            if (gm == null || !gm.IsSpawned || arena == null) return;

            bool alive = gm.IsPlayerAlive(me.PlayerId);
            var state = gm.CurrentState;
            me.BotHold(!alive && (state == GameState.Playing || state == GameState.RoundOver));
            if (Time.time >= nextMeow)
            {
                // Cat bots meow every 12-25s, anywhere (lobby included). Bosses only make noise once
                // a round is on (countdown onward), and more often: grunts and chirps, plus more
                // roars and snarls.
                bool isBoss = me.Boss != null;
                bool inRound = state == GameState.Starting || state == GameState.Playing || state == GameState.RoundOver;
                nextMeow = Time.time + (isBoss ? Random.Range(6f, 16f) : Random.Range(12f, 25f));
                if (!isBoss || inRound) me.BotMeow(Random.value < (isBoss ? 0.4f : 0.15f));
            }
            if (!alive || !gm.DiggingAllowed) return;

            // A boss plays one difficulty up (an Easy gorilla thinks like a Normal cat) and always
            // watches its feet: it's big, slow to turn, and its crater is huge
            bool boss = me.Boss != null;
            int d = Mathf.Clamp(me.BotDifficulty + (boss ? 1 : 0), 0, 2);
            if (Time.time >= nextThink)
            {
                // Whether it's watching its feet until the next think (Easy bots sometimes aren't)
                seesDrops = boss || Random.value < Caution[d];
                dodges = Random.value < Dodge[d];
                Think(d, gm, arena);
                nextThink = Time.time + ThinkSeconds[d] * Random.Range(0.8f, 1.25f);
            }
            Steer(d, arena);
        }

        // ===================== Deciding =====================

        private void Think(int d, GameManager gm, ArenaManager arena)
        {
            Vector3 pos = transform.position;
            int myLayer = arena.LayerAt(pos);

            // Hot Potato: holding it, chase someone to pass it; someone else has it, keep away
            ShovelController potato = arena.PotatoActive ? ShovelController.ById(arena.PotatoHolder) : null;

            // Target: the nearest living cat, strongly preferring this floor. A boss never goes
            // after another boss, and leans toward real players (counts them a few meters closer).
            ShovelController target = null;
            float best = float.MaxValue;
            foreach (var other in ShovelController.All)
            {
                if (other == null || other == me || !gm.IsPlayerAlive(other.PlayerId)) continue;
                if (me.Boss != null && other.Boss != null) continue;
                float score = Vector3.Distance(pos, other.transform.position) + Mathf.Abs(arena.LayerAt(other.transform.position) - myLayer) * 12f;
                if (me.Boss != null)
                {
                    if (!other.IsBot) score -= 4f;
                    if (other == focus) score -= 6f; // a boss hunts one cat at a time
                }
                else if (other == focus) score -= Stick[d]; // Hard keeps after the same cat
                if (score < best) { best = score; target = other; }
            }
            focus = target;

            wantDig = false;
            dropDig = false;
            hasGoal = false;
            ShovelController lastDigTarget = digTarget;
            followTarget = false;
            runTarget = null;
            digTarget = null;

            if (potato == me && target != null)
            {
                goal = target.transform.position; // tag! you're it
                hasGoal = true;
                return;
            }
            if (potato != null && potato != me && Vector3.Distance(pos, potato.transform.position) < 5f)
            {
                Vector3 away = pos - potato.transform.position;
                goal = pos + new Vector3(away.x, 0f, away.z).normalized * 4f;
                hasGoal = true;
                return;
            }

            // A nearby orb on this floor beats a far-off target
            arena.GetOrbPositions(orbs);
            foreach (var orb in orbs)
            {
                if (arena.LayerAt(orb) != myLayer) continue;
                float dist = Vector3.Distance(pos, orb);
                if (dist < OrbRange[d] && (target == null || dist < Vector3.Distance(pos, target.transform.position)))
                {
                    goal = orb;
                    hasGoal = true;
                    break;
                }
            }

            // Not in the mood to hunt this time (Easy mostly isn't): wander instead. Bosses always hunt.
            if (target != null && me.Boss == null && Random.value >= Hunt[d]) target = null;
            int targetLayer = target != null ? arena.LayerAt(target.transform.position) : -1; // -1: no target, so none of the chases below

            if (targetLayer == myLayer && !me.CanDig)
            {
                // No shovel (Cheetah): run rings around them so the floor crumbles all around,
                // now and then straight across the block they're on; flip direction sometimes
                runTarget = target;
                // Pounce ready: run straight through them (contact stuns). A stunned cat gets tight
                // laps so its floor goes while it's frozen.
                orbitRadius = me.BossStunReady ? 0.2f
                    : target.IsStunned ? 1.1f
                    : Random.value < 0.3f ? 0.3f : Random.Range(1.1f, 2f);
                if (Random.value < 0.15f) orbitSide = -orbitSide;
                hasGoal = true;
            }
            else if (targetLayer == myLayer)
            {
                if (!hasGoal) { goal = target.transform.position; hasGoal = true; followTarget = true; }
                // Dig them out until the next think; Steer picks the block every frame
                if (target != lastDigTarget) { targetVel = Vector3.zero; targetLastPos = target.transform.position; }
                digTarget = Random.value < DigChance[d] ? target : null;
                miss = Random.insideUnitCircle * AimError[d];
                wantDig = digTarget != null;
            }
            else if (targetLayer > myLayer && me.CanDig && myLayer < arena.floorCount - 1 && Random.value < ChaseDrops[d]
                     && BlockAt(arena.CellCenter(pos) + Vector3.down * arena.floorGap))
            {
                // They're below: dig the floor out from under ourselves and drop after them
                // (never on the bottom floor, where the only thing below is lava, and only with a
                // block right below to land on, not a hole down to the floor under that)
                aimPoint = arena.CellCenter(pos) + Vector3.up * (arena.blockHeight * 0.45f);
                wantDig = true;
                dropDig = true;
            }
            else if (!hasGoal && me.Boss != null && target != null)
            {
                // A boss whose cat is on another floor stalks right above / below them instead of
                // wandering off: there when they come back, and over them to drop down after them
                goal = target.transform.position;
                hasGoal = true;
            }
            else if (!hasGoal)
            {
                // Nobody to chase on this floor: wander, digging whatever's in front now and then
                if (Random.value < 0.25f) wanderDir = Random.insideUnitSphere;
                goal = pos + new Vector3(wanderDir.x, 0f, wanderDir.z).normalized * 3f;
                hasGoal = true;
                if (me.CanDig && Random.value < 0.3f * DigChance[d])
                {
                    aimPoint = arena.CellCenter(pos + new Vector3(wanderDir.x, 0f, wanderDir.z).normalized * (SafeDigDistance(arena) + 1f)) + Vector3.up * (arena.blockHeight * 0.45f);
                    wantDig = SafeToDig(aimPoint, arena);
                }
            }
        }

        // ===================== Moving and aiming (every frame) =====================

        private void Steer(int d, ArenaManager arena)
        {
            Vector3 pos = transform.position;
            Vector3 dir = Vector3.zero;

            // Track the dig target's velocity (smoothed) to lead them
            if (digTarget != null)
            {
                Vector3 tp = digTarget.transform.position;
                if (Time.deltaTime > 0f)
                {
                    Vector3 v = (tp - targetLastPos) / Time.deltaTime;
                    v.y = 0f;
                    targetVel = Vector3.Lerp(targetVel, Vector3.ClampMagnitude(v, 12f), Mathf.Clamp01(Time.deltaTime * 10f));
                }
                targetLastPos = tp;
                if (followTarget) goal = tp; // keep circling them, not where they were
            }

            // Boss stun (Gorilla slam, Cheetah pounce): the moment its target is in reach and the
            // cooldown is up. The server-side call checks everything again.
            if (focus != null && me.BossStunReady && me.ServerBossStun(focus))
            {
                if (runTarget != null) orbitRadius = 1.1f; // lap the frozen cat
                rescueStage = 0;
            }

            if (runTarget != null)
            {
                // Cheetah: close in, then lap them at orbitRadius (steering back onto the circle)
                Vector3 from = pos - runTarget.transform.position;
                from.y = 0f;
                float dist = from.magnitude;
                Vector3 radial = dist > 0.05f ? from / dist : transform.forward;
                if (dist > orbitRadius + 3f) dir = -radial;
                else dir = (Vector3.Cross(Vector3.up, radial) * orbitSide + radial * Mathf.Clamp(orbitRadius - dist, -1f, 1f)).normalized;
            }
            else if (hasGoal)
            {
                Vector3 to = goal - pos;
                to.y = 0f;
                // Close enough to dig them out: hover just outside our own crater instead of
                // walking into them (and onto the blocks we're about to dig)
                float keep = HoverDistance(arena);
                // A boss with its slam ready charges in to slam range instead of hanging back
                if (followTarget && me.BossStunReady) keep = Mathf.Min(keep, me.Boss.stunReach * 0.6f);
                if (to.magnitude > keep) dir = to.normalized;
                else if (to.magnitude < keep - 0.6f) dir = -to.normalized * 0.6f; // too close: back up
                else dir = Quaternion.Euler(0f, 90f, 0f) * to.normalized * 0.4f; // circle a little
            }

            // Someone in reach is facing us and digging: juke sideways (and a little away) so their
            // dig lands on an empty block. Zigzags by flipping sides at random; Hard also hops.
            // It keeps aiming and digging while it strafes.
            // Bosses don't bother: the Gorilla keeps coming (it can save itself with its air
            // jumps), and the Cheetah is too fast to hit and its laps are its attack.
            var threat = dodges && me.Boss == null ? FindThreat(d, arena) : null;
            if (threat != null)
            {
                Vector3 from = pos - threat.transform.position;
                from.y = 0f;
                from = from.sqrMagnitude > 0.0001f ? from.normalized : transform.right;
                if (Time.time >= nextSideSwap)
                {
                    if (Random.value < 0.6f) dodgeSide = -dodgeSide;
                    nextSideSwap = Time.time + Random.Range(0.3f, 0.7f);
                }
                dir = (Vector3.Cross(Vector3.up, from) * dodgeSide + from * 0.35f).normalized;
                if (d == 2 && me.IsGrounded && Random.value < Time.deltaTime * 1.2f) me.botJump = true;
            }

            // The block underfoot is well on its way to crumbling: step off onto the nearest solid
            // floor, leaning toward where it was headed (bosses, and any bot watching its feet)
            if ((me.Boss != null || seesDrops) && me.IsGrounded && arena.IsCrumbling(pos, 0.55f))
            {
                Vector3 off = NearestSolidDirection(pos, dir, arena);
                if (off.sqrMagnitude > 0.01f) dir = off;
            }

            // Look before stepping: a hole ahead. Hop a one-block gap only at a full run (slower
            // hops fall short); otherwise steer around it, or stop if there's nowhere to go.
            if (dir.sqrMagnitude > 0.01f && me.IsGrounded && seesDrops && !ClearPath(pos, dir.normalized))
            {
                Vector3 flat = dir.normalized;
                bool fullRun = dir.magnitude > 0.95f && MoveSpeed[d] > 0.8f;
                bool canDouble = me.shovelType != null && me.shovelType.airJumps > 0;
                float leap = me.shovelType != null ? me.shovelType.airSpeedMultiplier : 1f; // leapers clear wider gaps
                // Only a real gap is worth a hop; floor that's merely crumbling gets steered around.
                // A runner (Cheetah) stays on the floor whenever it can: every block it touches
                // crumbles, and a jump touches none. It hops only when there's no way around.
                bool realHole = !ClearPath(pos, flat, avoidCrumbling: false);
                bool hopper = me.CanDig;
                if (hopper && realHole && fullRun && HasGround(pos + flat * 2.2f) && HasGround(pos + flat * 2.8f)) me.botJump = true;
                else if (hopper && realHole && canDouble && HasGround(pos + flat * 3.6f * leap) && HasGround(pos + flat * 4.2f * leap))
                {
                    // A boss clears a wider gap with its double jump: jump, then jump again near the top
                    me.botJump = true;
                    airJumpAt = Time.time + 0.3f;
                }
                else
                {
                    Vector3 around = SafeDirection(pos, dir);
                    if (around.sqrMagnitude < 0.01f && realHole && HasGround(pos + flat * 2.2f) && HasGround(pos + flat * 2.8f))
                        me.botJump = true; // boxed in: the hop is the only way out
                    else dir = around;
                }
            }

            // Bosses (anything with a double jump): the second jump of a gap hop, and saving itself
            // from any fall with no floor under it at the height it left from (dug out, a hop that
            // came up short, knocked off, the floor crumbling mid-jump). The moment the floor drops
            // out it jumps (coyote time still allows a ground jump); on the way down it spends its
            // air jumps one at a time, always steering for the nearest solid floor.
            bool canDoubleJump = me.shovelType != null && me.shovelType.airJumps > 0;
            if (me.IsGrounded) { rescueStage = 0; groundY = pos.y; }

            // On a Funnel slope it's a slide, not a fall: ride it down toward the middle (the next
            // floor) and never jump. Jumping there sent big bosses back up into the wedge under
            // the floor above, where they got stuck.
            bool sliding = me.OnSlope;
            if (sliding)
            {
                Vector3 inward = new Vector3(-pos.x, 0f, -pos.z);
                if (inward.sqrMagnitude > 0.01f) dir = inward.normalized;
                rescueStage = 0;
                airJumpAt = -1f;
                stuckSince = -1f;
            }
            else if (airJumpAt > 0f && Time.time >= airJumpAt)
            {
                airJumpAt = -1f;
                if (!me.IsGrounded) me.botJump = true;
            }
            else if (canDoubleJump && seesDrops && !me.IsGrounded && airJumpAt < 0f && Time.time >= dropOnPurposeUntil)
            {
                // Nothing to land on down to just below the floor it left: this fall ends a floor
                // down, or in the lava
                float depth = Mathf.Max(0f, pos.y - groundY) + 1.5f;
                bool noFloor = !FloorBelow(pos, depth);
                float sinking = Time.deltaTime > 0f ? (lastPos.y - pos.y) / Time.deltaTime : 0f;
                if (noFloor)
                {
                    rescueDir = NearestFloorDirection(pos, depth, arena);
                    if (rescueStage == 0 && wasGrounded && Time.time - selfJumpAt > 0.3f)
                    {
                        me.botJump = true;                // dropped out: the coyote-time ground jump
                        rescueStage = 1;
                        rescueNextAt = Time.time + 0.28f; // then the air jumps, near the top
                    }
                    else if (sinking > 0.5f && Time.time >= rescueNextAt && me.AirJumpsLeft > 0)
                    {
                        me.botJump = true;                // on the way down: the next air jump
                        rescueStage++;
                        rescueNextAt = Time.time + 0.28f;
                    }
                    else if (rescueStage == 0) rescueStage = 1; // out of jumps: still steer for floor
                }
                if (rescueStage > 0 && rescueDir.sqrMagnitude > 0.01f) dir = rescueDir; // full speed for the edge
            }
            wasGrounded = me.IsGrounded || sliding; // sliding off a slope isn't the floor dropping out

            // Stuck against something: jump and pick a new way
            if (dir.sqrMagnitude > 0.01f && !sliding)
            {
                if ((pos - lastPos).sqrMagnitude < 0.0004f)
                {
                    if (stuckSince < 0f) stuckSince = Time.time;
                    else if (Time.time - stuckSince > 0.8f)
                    {
                        if (me.CanDig) me.botJump = true;
                        else orbitSide = -orbitSide; // a runner turns back the other way instead
                        wanderDir = Random.insideUnitSphere;
                        stuckSince = -1f;
                    }
                }
                else stuckSince = -1f;
            }
            lastPos = pos;

            // Spin Cycle: hop now and then to clear the sweepers (careful bots more often)
            if (arena.CurrentMap == MapType.SpinCycle && me.IsGrounded && Random.value < Time.deltaTime * 0.9f * Caution[d])
                me.botJump = true;

            // Digging someone out: pick the block every frame so the aim keeps up with them
            bool digNow = wantDig;
            if (digTarget != null)
                digNow = PickTrapBlock(d, arena, out aimPoint);

            // Aim: at the block to dig, otherwise where it's walking, a little downward
            Vector3 look = digNow ? aimPoint - me.EyePosition : (dir.sqrMagnitude > 0.01f ? dir + Vector3.down * 0.3f : transform.forward);
            if (look.sqrMagnitude > 0.0001f)
            {
                look.Normalize();
                me.botYaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
                me.botPitch = -Mathf.Asin(Mathf.Clamp(look.y, -1f, 1f)) * Mathf.Rad2Deg;
            }
            // Re-checked every frame: it may have walked up to the aim point since it last thought
            me.botDig = digNow && (dropDig || SafeToDig(aimPoint, arena));
            if (me.botDig && dropDig) dropOnPurposeUntil = Time.time + 1.5f;

            // Walk, as stick input relative to where it's facing
            if (dir.sqrMagnitude > 0.0001f)
            {
                Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, me.botYaw, 0f)) * dir;
                me.botMove = new Vector2(local.x, local.z) * (rescueStage > 0 ? 1f : MoveSpeed[d]);
            }

            // Its own jumps (hops, dodges, unsticking) aren't falls to save itself from
            if (me.botJump && rescueStage == 0) selfJumpAt = Time.time;
        }

        // The best block to dig out from under the target right now: where they're headed
        // (Normal/Hard lead them), then the one they're on, then (Hard) the blocks around them
        // in the direction they're moving, so a dodge still lands on a hole. Only intact blocks
        // in reach that won't take our own floor with them.
        private bool PickTrapBlock(int d, ArenaManager arena, out Vector3 aim)
        {
            Vector3 tp = digTarget.transform.position, off = new Vector3(miss.x, 0f, miss.y);
            Vector3 lift = Vector3.up * (arena.blockHeight * 0.45f);
            aim = Vector3.zero;

            if (TryTrapCell(arena.CellCenter(tp + targetVel * Lead[d] + off), lift, ref aim)) return true;
            if (TryTrapCell(arena.CellCenter(tp + off), lift, ref aim)) return true;
            if (d < 2) return false;

            Vector3 heading = targetVel.sqrMagnitude > 0.25f ? targetVel.normalized : (tp - transform.position).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, heading);
            float s = arena.blockSize;
            return TryTrapCell(arena.CellCenter(tp + heading * s), lift, ref aim)
                || TryTrapCell(arena.CellCenter(tp + side * s), lift, ref aim)
                || TryTrapCell(arena.CellCenter(tp - side * s), lift, ref aim)
                || TryTrapCell(arena.CellCenter(tp - heading * s), lift, ref aim);
        }

        // Dig so this cell goes. With a wide crater (3x3, 5x5) it doesn't have to be the dug block
        // itself: if that's too close to us, dig a block further away whose crater still
        // swallows the cell, so the floor under our own feet stays put.
        private bool TryTrapCell(Vector3 cell, Vector3 lift, ref Vector3 aim)
        {
            var arena = ArenaManager.Instance;
            int spread = DigRadius() - 1; // blocks the crater reaches past the dug one
            Vector3 away = cell - transform.position;
            away.y = 0f;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : transform.forward;
            for (int k = 0; k <= spread; k++)
            {
                Vector3 c = k == 0 ? cell : arena.CellCenter(cell + away * (k * arena.blockSize));
                if (Mathf.Max(Mathf.Abs(c.x - cell.x), Mathf.Abs(c.z - cell.z)) > spread * arena.blockSize + 0.01f) break; // crater would miss it
                Vector3 p = c + lift;
                if (Vector3.Distance(me.EyePosition, p) > me.DigReach * 0.95f) break; // further only gets worse
                if (!SafeToDig(p, arena) || !BlockAt(c)) continue;
                aim = p;
                return true;
            }
            return false;
        }

        // An unbroken block in this cell
        private static bool BlockAt(Vector3 cell)
        {
            int n = Physics.OverlapSphereNonAlloc(cell, 0.3f, blockHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var block = blockHits[i].GetComponent<BreakableBlock>();
                if (block != null && !block.IsBroken) return true;
            }
            return false;
        }

        // The nearest living cat on this floor that could be digging us out: within its reach,
        // facing us (the host only knows which way a cat faces, not exactly where it aims), and
        // swinging. Hard bots don't wait for the swing.
        private ShovelController FindThreat(int d, ArenaManager arena)
        {
            var gm = GameManager.Instance;
            Vector3 pos = transform.position;
            int myLayer = arena.LayerAt(pos);
            ShovelController nearest = null;
            float best = float.MaxValue;
            foreach (var other in ShovelController.All)
            {
                if (other == null || other == me || !gm.IsPlayerAlive(other.PlayerId)) continue;
                if (arena.LayerAt(other.transform.position) != myLayer) continue;
                if (d < 2 && !other.IsDigging) continue;
                Vector3 toMe = pos - other.transform.position;
                toMe.y = 0f;
                float dist = toMe.magnitude;
                if (dist > other.DigReach + 0.5f || dist < 0.01f) continue;
                Vector3 facing = other.transform.forward;
                facing.y = 0f;
                if (Vector3.Dot(facing.normalized, toMe / dist) < 0.8f) continue; // not pointed our way
                if (dist < best) { best = dist; nearest = other; }
            }
            return nearest;
        }

        // How far (in x or z) a dug block's center must be from us so the crater can't reach
        // the block we're standing on: half the crater, half a block, plus room for our feet
        private float SafeDigDistance(ArenaManager arena)
        {
            return (DigRadius() - 0.5f) * arena.blockSize + 0.6f;
        }

        // Crater size the server will use: 1 = one block, 2 = 3x3, 3 = 5x5
        private int DigRadius()
        {
            int radius = (me.shovelType != null ? me.shovelType.digRadius : 1) + (me.HasEffect(PowerUpType.BigDig) ? PowerUps.BigDigRadiusBonus : 0);
            return Mathf.Clamp(radius, 1, PowerUps.MaxDigRadius);
        }

        // How far from its target to stand. A wide crater still swallows the target when it's
        // dug a block or two past them (TryTrapCell), so wide diggers can stand closer than
        // SafeDigDistance; never further than it can actually reach.
        private float HoverDistance(ArenaManager arena)
        {
            float keep = Mathf.Max(1.1f, SafeDigDistance(arena) - (DigRadius() - 1) * arena.blockSize) + 1f;
            float eyeUp = me.EyePosition.y - transform.position.y + arena.blockHeight * 0.05f;
            float flatReach = Mathf.Sqrt(Mathf.Max(0f, me.DigReach * me.DigReach * 0.9f - eyeUp * eyeUp));
            return Mathf.Clamp(keep, 1.6f, Mathf.Max(1.6f, flatReach - 0.3f));
        }

        private bool SafeToDig(Vector3 aim, ArenaManager arena)
        {
            Vector3 cell = arena.CellCenter(aim), pos = transform.position;
            return Mathf.Max(Mathf.Abs(cell.x - pos.x), Mathf.Abs(cell.z - pos.z)) >= SafeDigDistance(arena);
        }

        // Something to stand on just below this point (a block, a pillar, a bridge)
        private static bool HasGround(Vector3 at)
        {
            return Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, 1.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        // Anything to land on within depth below (a normal jump's floor, not the next layer down)
        private static bool FloorBelow(Vector3 at, float depth)
        {
            return Physics.Raycast(at + Vector3.up * 0.2f, Vector3.down, depth, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        // Mid-air over a hole: which way (of 16) has floor closest, within `depth` below (the floor
        // it left, not the one under that) and within a few air jumps' reach. Floor that isn't
        // crumbling wins over closer floor that is.
        private static Vector3 NearestFloorDirection(Vector3 pos, float depth, ArenaManager arena)
        {
            Vector3 fallback = Vector3.zero;
            for (float r = 1f; r <= 4.5f; r += 0.75f)
            {
                for (int i = 0; i < 16; i++)
                {
                    Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                    if (!Physics.Raycast(pos + dir * r + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, depth,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (!arena.IsCrumbling(hit.point, 0.3f)) return dir;
                    if (fallback == Vector3.zero) fallback = dir;
                }
            }
            return fallback;
        }

        // Of 8 directions, the one with solid, not-crumbling floor a step or two away that's closest
        // to `want` (any, if it isn't moving); zero if there's none
        private static Vector3 NearestSolidDirection(Vector3 pos, Vector3 want, ArenaManager arena)
        {
            Vector3 heading = want.sqrMagnitude > 0.01f ? want.normalized : Vector3.zero;
            foreach (float r in new[] { 0.8f, 1.4f })
            {
                Vector3 best = Vector3.zero;
                float bestDot = float.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 d = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                    Vector3 p = pos + d * r;
                    if (!HasGround(p) || arena.IsCrumbling(p, 0.3f)) continue;
                    float dot = Vector3.Dot(d, heading);
                    if (dot > bestDot) { bestDot = dot; best = d; }
                }
                if (best != Vector3.zero) return best;
            }
            return Vector3.zero;
        }

        // Floor all the way along the next couple of steps (at a run it covers ~1.5m before it can
        // stop; a sprinter like the Cheetah looks further), and none of it about to crumble away
        private bool ClearPath(Vector3 pos, Vector3 flatDir, bool avoidCrumbling = true)
        {
            var arena = ArenaManager.Instance;
            float far = me.shovelType != null && me.shovelType.moveSpeed > 9f ? 2.4f : 1.6f;
            foreach (float d in new[] { 0.6f, 1.1f, far })
            {
                Vector3 p = pos + flatDir * d;
                if (!HasGround(p)) return false;
                if (avoidCrumbling && arena != null && arena.IsCrumbling(p)) return false;
            }
            return true;
        }

        // The direction closest to the one it wanted that has a clear path, fanning out 30
        // degrees at a time to each side (random side first so it doesn't always go left).
        // Crumbling floor everywhere: take one that's at least still there. Nowhere: stand still.
        private Vector3 SafeDirection(Vector3 pos, Vector3 dir)
        {
            float speed = dir.magnitude, side = Random.value < 0.5f ? 1f : -1f;
            Vector3 flat = dir / speed;
            foreach (bool strict in new[] { true, false })
            {
                for (int step = 30; step <= 180; step += 30)
                {
                    foreach (float sign in new[] { side, -side })
                    {
                        Vector3 tryDir = Quaternion.Euler(0f, step * sign, 0f) * flat;
                        if (ClearPath(pos, tryDir, strict)) return tryDir * speed;
                    }
                }
            }
            return Vector3.zero;
        }
    }
}
