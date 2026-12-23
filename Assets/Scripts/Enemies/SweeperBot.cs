using System;
using BlockFall.Audio;
using BlockFall.Boxes;
using BlockFall.Effects;
using BlockFall.Feel;
using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Enemies
{
    /// <summary>
    /// Sweeper bot: floor patrol that tidies the arena against you.
    ///
    /// Behaviour: enters from a side pad, patrols the drop zone, and
    /// periodically shoves the top landed block of a low stack one
    /// column sideways (GridManager.MoveBlock, same rules as the
    /// player's own push: never up into a taller column). Every so
    /// often it telegraphs a charge (lane band + beacon + rev) and
    /// dashes at the player's side of the field, pushing stack tops it
    /// passes and shoving the player (1 damage + knockback; jump to
    /// clear it). Bumping into it on patrol only nudges you.
    ///
    /// Counterplay: a headbutt-launched box hit stuns it for a few
    /// seconds (X eye, small score/gear reward) and it retreats after
    /// its lifetime or a second stun. Spawned/timed by EnemyDirector;
    /// Configure() scales speed/aggression with difficulty.
    /// </summary>
    public class SweeperBot : MonoBehaviour, IEnemyMachine
    {
        [Header("Tuning (director scales via Configure)")]
        public float patrolSpeed = 1.6f;
        public float chargeSpeed = 7.5f;
        public float lifetime = 38f;
        public float stunSeconds = 3.2f;

        public bool IsFinished { get; private set; }
        public bool IsStunned { get { return state == State.Stunned; } }
        public Action OnFinished;

        enum State { Enter, Patrol, PushTelegraph, ChargeTelegraph,
                     Charge, Stunned, Retreat }
        State state = State.Enter;

        SweeperParts parts;
        EnemyFlash flash;
        MaterialPropertyBlock mpb;
        Vector3 pupilRest;

        float dir = 1f;              // patrol / charge direction
        float targetX;
        float stateTimer;
        float pushCooldown = 2.5f;
        float chargeCooldown = 6f;
        float bumpCooldown;
        float lifeLeft;
        int stunCount;
        bool chargeHitDone;
        int pendingPushColumn = -1;
        int pendingPushDir;
        EnemyTelegraph lane;
        float bobPhase;

        const float PatrolHalf = 4.55f;   // inside drop zone edges
        const float FloorZ = 0.22f;       // just behind play plane

        public void Configure(float difficulty01)
        {
            patrolSpeed = Mathf.Lerp(1.5f, 2.3f, difficulty01);
            chargeSpeed = Mathf.Lerp(7.0f, 9.0f, difficulty01);
            chargeCooldown = Mathf.Lerp(7f, 4.5f, difficulty01);
            lifetime = Mathf.Lerp(34f, 44f, difficulty01);
        }

        /// <summary>Spawn entry: come in from the given side (-1/+1).</summary>
        public void Begin(int fromSide)
        {
            dir = fromSide < 0 ? 1f : -1f;
            transform.position = new Vector3(fromSide * 8.1f,
                                             EnemyContext.GroundY, FloorZ);
            targetX = dir * -2.5f; // first patrol leg crosses the zone
            state = State.Enter;
            lifeLeft = lifetime;
        }

        void Awake()
        {
            parts = SweeperVisualBuilder.Build(transform);
            flash = gameObject.AddComponent<EnemyFlash>();
            flash.Register(parts.AllRenderers);
            mpb = new MaterialPropertyBlock();
            pupilRest = parts.Pupil.localPosition;
            lifeLeft = lifetime;
        }

        void OnDestroy()
        {
            if (lane != null) Destroy(lane.gameObject);
        }

        void Finish()
        {
            if (IsFinished) return;
            IsFinished = true;
            if (OnFinished != null) OnFinished();
            Destroy(gameObject);
        }

        /// <summary>Director/boss cleanup: leave without rewards.</summary>
        public void Dismiss(bool instant)
        {
            if (instant) { Finish(); return; }
            if (state != State.Retreat)
            {
                state = State.Retreat;
                dir = transform.position.x >= 0f ? 1f : -1f;
                ClearLane();
            }
        }

        void Update()
        {
            if (IsFinished || !EnemyContext.GameRunning) return;
            float dt = Time.deltaTime;
            bobPhase += dt;

            CheckLaunchedHit();
            if (IsFinished) return;

            lifeLeft -= dt;
            if (lifeLeft <= 0f && state != State.Retreat
                && state != State.Stunned)
                Dismiss(false);

            pushCooldown = Mathf.Max(0f, pushCooldown - dt);
            chargeCooldown = Mathf.Max(0f, chargeCooldown - dt);
            bumpCooldown = Mathf.Max(0f, bumpCooldown - dt);
            stateTimer -= dt;

            switch (state)
            {
                case State.Enter: TickEnter(dt); break;
                case State.Patrol: TickPatrol(dt); break;
                case State.PushTelegraph: TickPushTelegraph(dt); break;
                case State.ChargeTelegraph: TickChargeTelegraph(dt); break;
                case State.Charge: TickCharge(dt); break;
                case State.Stunned: TickStunned(dt); break;
                case State.Retreat: TickRetreat(dt); break;
            }

            Animate(dt);
        }

        // ---------- states ----------

        void TickEnter(float dt)
        {
            MoveTowards(targetX, patrolSpeed * 1.4f, dt);
            if (Mathf.Abs(transform.position.x - targetX) < 0.1f)
                state = State.Patrol;
        }

        void TickPatrol(float dt)
        {
            MoveTowards(targetX, patrolSpeed, dt);
            if (Mathf.Abs(transform.position.x - targetX) < 0.12f)
            {
                dir = -dir;
                targetX = dir * PatrolHalf;
            }

            BumpPlayer();

            // Charge when the player is on the floor in the zone and the
            // cooldown is up; telegraph first, always.
            Vector3 player = EnemyContext.PlayerPos;
            if (chargeCooldown <= 0f
                && Mathf.Abs(player.x) < EnemyContext.DropZoneHalfWidth + 0.6f
                && player.y < 1.9f
                && Mathf.Abs(player.x - transform.position.x) > 1.6f)
            {
                dir = player.x >= transform.position.x ? 1f : -1f;
                targetX = Mathf.Clamp(player.x + dir * 1.4f,
                                      -PatrolHalf - 0.6f, PatrolHalf + 0.6f);
                state = State.ChargeTelegraph;
                stateTimer = 0.75f;
                lane = EnemyTelegraph.FloorLane(transform.position.x, targetX,
                    new Color(1f, 0.72f, 0.15f, 0.3f), 0.5f);
                EnemyAudio.Horn(transform.position, 0.8f);
                return;
            }

            // Tidy a stack: shove a low top block sideways.
            if (pushCooldown <= 0f && TryPlanPush())
            {
                state = State.PushTelegraph;
                stateTimer = 0.45f;
                EnemyAudio.Play(SfxId.WarningTick, transform.position, 0.5f, 0.7f);
            }
        }

        void TickPushTelegraph(float dt)
        {
            // Rev in place, leaning toward the stack.
            transform.position += Vector3.right * dir * 0.25f * dt;
            if (stateTimer > 0f) return;
            DoPush();
            pushCooldown = UnityEngine.Random.Range(2.6f, 4.2f);
            state = State.Patrol;
        }

        void TickChargeTelegraph(float dt)
        {
            if (lane != null) lane.SetUrgency(1f - stateTimer / 0.75f);
            // Shudder while revving.
            Vector3 pos = transform.position;
            pos.x += Mathf.Sin(Time.time * 55f) * 0.012f;
            transform.position = pos;
            if (stateTimer > 0f) return;
            ClearLane();
            chargeHitDone = false;
            state = State.Charge;
            EnemyAudio.Play(SfxId.PushScrape, transform.position, 0.9f, 1.3f);
        }

        void TickCharge(float dt)
        {
            float beforeX = transform.position.x;
            MoveTowards(targetX, chargeSpeed, dt);

            // Shove stack tops in columns we pass (low stacks only).
            GridManager grid = GridManager.Instance;
            if (grid != null)
            {
                int col = grid.NearestColumn(transform.position.x);
                if (col >= 0
                    && Mathf.Abs(grid.GetColumnX(col) - transform.position.x) < 0.35f)
                    TryShoveTop(col, (int)dir);
            }

            if (!chargeHitDone
                && EnemyContext.TryHitPlayer(transform.position.x, 0.85f,
                                             1.78f, 1, dir * 6.5f))
            {
                chargeHitDone = true;
                EnemyAnim.Label(transform.position + Vector3.up * 1.9f,
                    "SHOVED!", new Color(1f, 0.65f, 0.35f), 0.95f);
            }

            if (Mathf.Abs(transform.position.x - targetX) < 0.1f
                || Mathf.Abs(transform.position.x - beforeX) < 0.001f)
            {
                chargeCooldown = UnityEngine.Random.Range(5.5f, 8.5f)
                    / (1f + EnemyContext.Difficulty01 * 0.5f);
                dir = -dir;
                targetX = dir * PatrolHalf;
                state = State.Patrol;
                BlockFallEffects.LandingDust(transform.position);
            }
        }

        void TickStunned(float dt)
        {
            if (stateTimer > 0f) return;
            if (parts.EyeX != null) parts.EyeX.gameObject.SetActive(false);
            if (stunCount >= 2 || lifeLeft <= 0f) { Dismiss(false); return; }
            dir = EnemyContext.PlayerPos.x >= transform.position.x ? -1f : 1f;
            targetX = dir * PatrolHalf;
            chargeCooldown = Mathf.Max(chargeCooldown, 3f);
            state = State.Patrol;
        }

        void TickRetreat(float dt)
        {
            MoveTowards(dir * 8.4f, patrolSpeed * 1.7f, dt);
            if (Mathf.Abs(transform.position.x) > 8.2f) Finish();
        }

        // ---------- stack pushing ----------

        bool TryPlanPush()
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return false;
            int col = grid.NearestColumn(transform.position.x + dir * 0.9f);
            if (col < 0) return false;
            if (!CanShove(col, (int)dir)) return false;
            pendingPushColumn = col;
            pendingPushDir = (int)dir;
            return true;
        }

        bool CanShove(int col, int pushDir)
        {
            GridManager grid = GridManager.Instance;
            int row = grid.GetColumnHeight(col) - 1;
            if (row < 0 || row > 2) return false;      // low stacks only
            Block block = grid.GetBlock(col, row);
            if (block == null || !block.isLanded) return false;
            int target = col + pushDir;
            if (target < 0 || target >= grid.columns) return false;
            // Same rule as the player's push: never shove up a taller wall.
            if (grid.GetColumnHeight(target) > row) return false;
            return !grid.IsColumnFull(target);
        }

        void DoPush()
        {
            if (pendingPushColumn < 0) return;
            TryShoveTop(pendingPushColumn, pendingPushDir);
            pendingPushColumn = -1;
        }

        bool TryShoveTop(int col, int pushDir)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null || !CanShove(col, pushDir)) return false;
            int row = grid.GetColumnHeight(col) - 1;
            Block block = grid.GetBlock(col, row);
            if (!grid.MoveBlock(block, col + pushDir)) return false;
            EnemyAudio.Play(SfxId.PushScrape, block.transform.position, 0.85f, 0.9f);
            BlockFallEffects.LandingDust(block.transform.position
                                         + Vector3.down * 0.4f);
            EnemyAnim.Label(transform.position + Vector3.up * 1.9f,
                "TIDIED.", new Color(0.75f, 0.9f, 0.85f), 0.8f);
            return true;
        }

        // ---------- player contact / stun ----------

        void BumpPlayer()
        {
            if (bumpCooldown > 0f) return;
            Vector3 player = EnemyContext.PlayerPos;
            if (Mathf.Abs(player.x - transform.position.x) > 0.95f) return;
            if (player.y > 1.78f) return;
            float away = player.x >= transform.position.x ? 1f : -1f;
            EnemyKnockback.Apply(EnemyContext.Player.gameObject,
                                 away * 3.2f, 0f);
            bumpCooldown = 0.8f;
        }

        void CheckLaunchedHit()
        {
            if (state == State.Stunned || state == State.Retreat) return;
            BoxType type;
            Vector3 centre = transform.position + Vector3.up * 0.85f;
            if (!LaunchedBoxTracker.TryConsumeHit(centre, 0.95f, out type))
                return;

            stunCount++;
            ClearLane();
            state = State.Stunned;
            stateTimer = stunSeconds;
            if (parts.EyeX != null) parts.EyeX.gameObject.SetActive(true);
            flash.Flash(Color.white, 0.25f);
            EnemyAudio.Play(SfxId.HeadbuttBonk, transform.position, 1f, 0.6f);
            EnemyAudio.Play(SfxId.CompanionSad, transform.position, 0.7f, 0.7f);
            CameraShake.AddTrauma(0.18f);
            BlockFallEffects.HeadbuttBurst(centre);
            int pts = ComboTracker.Ensure().RegisterAndApply(15, centre);
            GameManager.Ensure().AddScore(pts, centre);
            GameManager.Ensure().AddGears(1);
            EnemyAnim.Label(centre + Vector3.up * 0.9f,
                "SWEEPER STUNNED +" + pts, new Color(1f, 0.85f, 0.3f), 0.95f);
        }

        // ---------- movement / animation ----------

        void MoveTowards(float x, float speed, float dt)
        {
            Vector3 pos = transform.position;
            pos.x = Mathf.MoveTowards(pos.x, x, speed * dt);
            pos.y = EnemyContext.GroundY;
            pos.z = FloorZ;
            transform.position = pos;
        }

        void ClearLane()
        {
            if (lane != null) Destroy(lane.gameObject);
            lane = null;
        }

        void Animate(float dt)
        {
            float speed01 = state == State.Charge ? 1f
                          : state == State.Patrol || state == State.Enter
                            || state == State.Retreat ? 0.45f : 0f;
            float bob = Mathf.Abs(Mathf.Sin(bobPhase * (4f + speed01 * 7f)))
                        * 0.045f * (0.4f + speed01);
            Vector3 bodyPos = parts.Body.localPosition;
            bodyPos.y = bob;
            parts.Body.localPosition = bodyPos;

            float tilt = state == State.Charge ? -dir * 9f
                       : state == State.Stunned
                         ? Mathf.Sin(Time.time * 9f) * 6f
                         : -dir * speed01 * 4f;
            parts.Body.localRotation = Quaternion.Euler(0f, 0f, tilt);

            float brushSpin = (state == State.Stunned ? 40f : 420f + speed01 * 700f)
                              * dir * dt;
            parts.BrushL.Rotate(0f, 0f, brushSpin);
            parts.BrushR.Rotate(0f, 0f, brushSpin);
            float wheelSpin = -dir * speed01 * 260f * dt;
            parts.WheelL.Rotate(0f, 0f, wheelSpin);
            parts.WheelR.Rotate(0f, 0f, wheelSpin);

            EnemyAnim.TrackPupil(parts.Pupil, pupilRest,
                transform.position + Vector3.up * 1.14f,
                EnemyContext.PlayerPos, 0.055f, dt);

            float urgency = state == State.ChargeTelegraph ? 1f
                          : state == State.Charge ? 0.7f : 0f;
            float rate = state == State.ChargeTelegraph ? 7f
                       : state == State.Stunned ? 0.7f : 1.6f;
            EnemyAnim.BlinkBeacon(parts.BeaconRenderer, rate, urgency, mpb);
        }
    }
}
