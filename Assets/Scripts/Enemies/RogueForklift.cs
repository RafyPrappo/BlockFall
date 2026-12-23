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
    /// Rogue forklift: the Optimizer floors it across the warehouse.
    ///
    /// Behaviour: telegraphed entry from one side (horn blasts, beacon,
    /// full-width floor lane), then a fast charge across the floor.
    /// Contact at floor level is 2 damage + a heavy knockback — jump
    /// clean over it (forks and body top out ~2.15) or be on a pad.
    /// It crashes into the first stack of 3+ boxes in its path, or the
    /// far wall, and stalls there vulnerable: headbutt-launched boxes
    /// into the stalled forklift score and damage it (2 hits wreck it
    /// for a gear bonus). After the stall it reverses out the way it
    /// came, slower, forks raised — still solid, still jumpable.
    /// One pass per spawn; EnemyDirector owns the schedule.
    /// </summary>
    public class RogueForklift : MonoBehaviour, IEnemyMachine
    {
        [Header("Tuning (director scales via Configure)")]
        public float chargeSpeed = 9.5f;
        public float telegraphSeconds = 1.25f;
        public float stallSeconds = 3.6f;
        public int hitPoints = 2;

        public bool IsFinished { get; private set; }
        public bool IsStalled { get { return state == State.Stalled; } }
        public Action OnFinished;

        enum State { Telegraph, Charge, Stalled, Reverse, Wrecked }
        State state = State.Telegraph;

        ForkliftParts parts;
        EnemyFlash flash;
        MaterialPropertyBlock mpb;
        Vector3 pupilRest;

        float dir = 1f;
        float stateTimer;
        float hornTimer;
        float forkY;                 // 0 lowered .. 1 raised
        bool chargeHitDone;
        bool reverseHitDone;
        float crashX;
        EnemyTelegraph lane;
        float bobPhase;

        const float FloorZ = 0.30f;  // behind play plane, in front of pads
        const float EntryX = 8.35f;
        const float WallX = 7.55f;

        public void Configure(float difficulty01)
        {
            chargeSpeed = Mathf.Lerp(8.8f, 11.0f, difficulty01);
            telegraphSeconds = Mathf.Lerp(1.35f, 1.05f, difficulty01);
            stallSeconds = Mathf.Lerp(4.0f, 3.2f, difficulty01);
        }

        /// <summary>Spawn entry: charge in from the given side (-1/+1).</summary>
        public void Begin(int fromSide)
        {
            dir = fromSide < 0 ? 1f : -1f;
            transform.position = new Vector3(fromSide * EntryX,
                                             EnemyContext.GroundY, FloorZ);
            parts.Root.localScale = new Vector3(dir, 1f, 1f); // forks lead
            state = State.Telegraph;
            stateTimer = telegraphSeconds;
            hornTimer = 0f;
            lane = EnemyTelegraph.FloorLane(fromSide * WallX, -fromSide * WallX,
                new Color(1f, 0.72f, 0.15f, 0.30f), 0.55f);
            EnemyAnim.Label(new Vector3(fromSide * 6.6f, 3.1f, 0f),
                "FORKLIFT!", new Color(1f, 0.62f, 0.25f), 1.1f);
        }

        void Awake()
        {
            parts = ForkliftVisualBuilder.Build(transform);
            flash = gameObject.AddComponent<EnemyFlash>();
            flash.Register(parts.AllRenderers);
            mpb = new MaterialPropertyBlock();
            pupilRest = parts.Pupil.localPosition;
        }

        void OnDestroy()
        {
            if (lane != null) Destroy(lane.gameObject);
        }

        void Finish()
        {
            if (IsFinished) return;
            IsFinished = true;
            if (lane != null) Destroy(lane.gameObject);
            if (OnFinished != null) OnFinished();
            Destroy(gameObject);
        }

        public void Dismiss(bool instant)
        {
            if (instant) { Finish(); return; }
            if (state == State.Telegraph || state == State.Charge)
            {
                // Called off mid-charge: brake into the stall, then reverse.
                state = State.Stalled;
                stateTimer = 0.6f;
                if (lane != null) Destroy(lane.gameObject);
                lane = null;
            }
        }

        void Update()
        {
            if (IsFinished || !EnemyContext.GameRunning) return;
            float dt = Time.deltaTime;
            bobPhase += dt;
            stateTimer -= dt;

            CheckLaunchedHit();
            if (IsFinished) return;

            switch (state)
            {
                case State.Telegraph: TickTelegraph(dt); break;
                case State.Charge: TickCharge(dt); break;
                case State.Stalled: TickStalled(dt); break;
                case State.Reverse: TickReverse(dt); break;
                case State.Wrecked: TickWrecked(dt); break;
            }

            Animate(dt);
        }

        void TickTelegraph(float dt)
        {
            // Creep in from the edge, horn blasting, forks dropping.
            Vector3 pos = transform.position;
            pos.x = Mathf.MoveTowards(pos.x,
                (dir > 0f ? -1f : 1f) * (WallX + 0.35f), 1.1f * dt);
            transform.position = pos;
            forkY = Mathf.MoveTowards(forkY, 0f, dt * 2f);
            if (lane != null)
                lane.SetUrgency(1f - stateTimer / telegraphSeconds);
            hornTimer -= dt;
            if (hornTimer <= 0f)
            {
                hornTimer = 0.42f;
                EnemyAudio.Horn(transform.position, 0.5f);
            }
            if (stateTimer <= 0f)
            {
                if (lane != null) Destroy(lane.gameObject);
                lane = null;
                chargeHitDone = false;
                state = State.Charge;
                EnemyAudio.Play(SfxId.PushScrape, transform.position, 1f, 0.7f);
            }
        }

        void TickCharge(float dt)
        {
            Vector3 pos = transform.position;
            pos.x += dir * chargeSpeed * dt;
            transform.position = pos;

            // Dust trail off the wheels.
            if (UnityEngine.Random.value < dt * 14f)
                BlockFallEffects.LandingDust(pos + new Vector3(-dir * 0.8f, 0.15f, -0.2f));

            if (!chargeHitDone
                && EnemyContext.TryHitPlayer(pos.x + dir * 0.7f, 1.05f,
                                             2.02f, 2, dir * 8.5f, 4.2f))
            {
                chargeHitDone = true;
                EnemyAnim.Label(pos + Vector3.up * 2.7f, "RUN OVER!",
                    new Color(1f, 0.45f, 0.3f), 1.05f);
            }

            // Crash into the first tall stack ahead, else the far wall.
            float forksX = pos.x + dir * 1.95f;
            GridManager grid = GridManager.Instance;
            bool crashed = false;
            if (grid != null)
            {
                int col = grid.NearestColumn(forksX);
                if (col >= 0 && Mathf.Abs(grid.GetColumnX(col) - forksX) < 0.55f
                    && grid.GetColumnHeight(col) >= 3)
                {
                    crashX = grid.GetColumnX(col) - dir * 1.95f;
                    crashed = true;
                }
            }
            if (!crashed && Mathf.Abs(pos.x) >= WallX - 0.4f)
            {
                crashX = dir * (WallX - 0.4f);
                crashed = true;
            }
            if (crashed) Crash();
        }

        void Crash()
        {
            Vector3 pos = transform.position;
            pos.x = crashX;
            transform.position = pos;
            state = State.Stalled;
            stateTimer = stallSeconds;
            if (parts.EyeX != null) parts.EyeX.gameObject.SetActive(true);
            flash.Flash(Color.white, 0.3f);
            CameraShake.AddTrauma(0.5f);
            HitStop.Freeze(0.05f, 0.08f);
            EnemyAudio.Play(SfxId.BoxLandHeavy, pos, 1f, 0.55f);
            EnemyAudio.Play(SfxId.HeadbuttBonk, pos, 0.9f, 0.45f);
            BlockFallEffects.LandingDust(pos + new Vector3(dir * 1.6f, 0.4f, -0.2f));
            BlockFallEffects.HurtBurst(pos + Vector3.up * 1.6f);
            EnemyAnim.Label(pos + Vector3.up * 2.9f, "STALLED!",
                new Color(1f, 0.85f, 0.3f), 1.1f);
        }

        void TickStalled(float dt)
        {
            // Smoke puffs from the exhaust while it cranks.
            if (UnityEngine.Random.value < dt * 5f)
                BlockFallEffects.LandingDust(transform.position
                    + new Vector3(-dir * 0.92f, 2.15f, -0.1f));
            if (stateTimer > 0f) return;
            if (parts.EyeX != null) parts.EyeX.gameObject.SetActive(false);
            reverseHitDone = false;
            state = State.Reverse;
            EnemyAudio.Horn(transform.position, 0.65f);
        }

        void TickReverse(float dt)
        {
            forkY = Mathf.MoveTowards(forkY, 1f, dt * 1.6f);
            Vector3 pos = transform.position;
            pos.x -= dir * chargeSpeed * 0.42f * dt;
            transform.position = pos;

            if (!reverseHitDone
                && EnemyContext.TryHitPlayer(pos.x, 1.15f, 2.02f, 1,
                                             -dir * 5.5f, 3.4f))
                reverseHitDone = true;

            if (Mathf.Abs(pos.x) > EntryX + 0.5f) Finish();
        }

        void TickWrecked(float dt)
        {
            // Sink and fade out via scale; bursts handled at wreck time.
            Vector3 scale = parts.Root.localScale;
            scale.y = Mathf.Max(0.05f, scale.y - dt * 0.55f);
            parts.Root.localScale = scale;
            if (stateTimer <= 0f) Finish();
        }

        void CheckLaunchedHit()
        {
            if (state != State.Stalled) return; // only vulnerable stalled
            BoxType type;
            Vector3 centre = transform.position + Vector3.up * 1.15f;
            if (!LaunchedBoxTracker.TryConsumeHit(centre, 1.25f, out type))
                return;

            hitPoints -= type == BoxType.HeavyIron ? 2 : 1;
            flash.Flash(Color.white, 0.28f);
            BlockFallEffects.HeadbuttBurst(centre);
            EnemyAudio.Play(SfxId.HeadbuttBonk, centre, 1f, 0.55f);
            CameraShake.AddTrauma(0.3f);

            if (hitPoints <= 0)
            {
                state = State.Wrecked;
                stateTimer = 1.1f;
                BlockFallEffects.HurtBurst(centre);
                BlockFallEffects.DeliverSparkle(centre);
                EnemyAudio.Play(SfxId.BlockBreak, centre, 1f, 0.6f);
                int pts = ComboTracker.Ensure().RegisterAndApply(40, centre);
                GameManager.Ensure().AddScore(pts, centre);
                GameManager.Ensure().AddGears(4);
                EnemyAnim.Label(centre + Vector3.up * 1.6f,
                    "FORKLIFT WRECKED +" + pts + " +4 GEARS",
                    new Color(1f, 0.85f, 0.3f), 1.05f);
            }
            else
            {
                int pts = ComboTracker.Ensure().RegisterAndApply(20, centre);
                GameManager.Ensure().AddScore(pts, centre);
                GameManager.Ensure().AddGears(2);
                EnemyAnim.Label(centre + Vector3.up * 1.6f,
                    "HIT! +" + pts, new Color(1f, 0.85f, 0.3f), 1f);
                stateTimer = Mathf.Max(stateTimer, 1.6f); // keep it vulnerable
            }
        }

        void Animate(float dt)
        {
            float speed01 = state == State.Charge ? 1f
                          : state == State.Reverse ? 0.42f
                          : state == State.Telegraph ? 0.15f : 0f;
            float shake = state == State.Stalled
                ? Mathf.Sin(Time.time * 26f) * 0.02f : 0f;
            Vector3 bodyPos = parts.Body.localPosition;
            bodyPos.y = Mathf.Abs(Mathf.Sin(bobPhase * 16f)) * 0.03f * speed01
                        + shake;
            parts.Body.localPosition = bodyPos;
            float lean = state == State.Charge ? -6f
                       : state == State.Stalled ? 3.5f : 0f;
            parts.Body.localRotation = Quaternion.Euler(0f, 0f, lean);

            float wheelSpin = -speed01 * 620f * dt
                * (state == State.Reverse ? -1f : 1f);
            parts.WheelFront.Rotate(0f, 0f, wheelSpin);
            parts.WheelRear.Rotate(0f, 0f, wheelSpin * 1.25f);

            Vector3 forkPos = parts.ForkGroup.localPosition;
            forkPos.y = forkY * 0.85f;
            parts.ForkGroup.localPosition = forkPos;

            EnemyAnim.TrackPupil(parts.Pupil, pupilRest,
                transform.position + Vector3.up * 1.64f,
                EnemyContext.PlayerPos, 0.06f, dt);

            float urgency = state == State.Telegraph
                ? 1f - Mathf.Clamp01(stateTimer / telegraphSeconds)
                : state == State.Charge ? 0.8f : 0f;
            float rate = state == State.Telegraph ? 6f
                       : state == State.Stalled ? 1f : 3.5f;
            EnemyAnim.BlinkBeacon(parts.BeaconRenderer, rate, urgency, mpb);
        }
    }
}
