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
    /// Shared flight for the rogue drone variants: hover movement with
    /// banking, rotor spin, eye tracking, and the launched-box counter-
    /// play (one headbutt-launched box shoots either drone down for
    /// score + gears). Subclasses own their attack pattern. Drops go
    /// through EnemyBoxDropper (see its integration note); each drop is
    /// telegraphed with a warning disc at the landing cell.
    /// </summary>
    public abstract class EnemyDroneBase : MonoBehaviour, IEnemyMachine
    {
        public bool IsFinished { get; private set; }
        public Action OnFinished;

        protected EnemyDroneParts parts;
        protected EnemyFlash flash;
        protected MaterialPropertyBlock mpb;
        protected Vector3 pupilRest;
        protected float bobPhase;
        protected bool shotDown;
        float fallSpin;
        Vector3 velocity;

        protected const float HoverY = 8.55f;

        protected abstract EnemyDroneParts BuildVisual();
        protected abstract void Tick(float dt);
        protected abstract string DownLabel { get; }

        protected virtual void Awake()
        {
            parts = BuildVisual();
            flash = gameObject.AddComponent<EnemyFlash>();
            flash.Register(parts.AllRenderers);
            mpb = new MaterialPropertyBlock();
            pupilRest = parts.Pupil.localPosition;
        }

        protected void Finish()
        {
            if (IsFinished) return;
            IsFinished = true;
            if (OnFinished != null) OnFinished();
            Destroy(gameObject);
        }

        public virtual void Dismiss(bool instant)
        {
            if (instant) Finish();
            else Exiting = true;
        }

        protected bool Exiting { get; set; }

        void Update()
        {
            if (IsFinished || !EnemyContext.GameRunning) return;
            float dt = Time.deltaTime;
            bobPhase += dt;

            if (shotDown)
            {
                TickShotDown(dt);
                return;
            }

            CheckLaunchedHit();
            if (IsFinished || shotDown) return;

            Tick(dt);
            Animate(dt);
        }

        /// <summary>Smooth hover toward a target point; returns distance.</summary>
        protected float FlyTowards(Vector3 target, float maxSpeed, float dt)
        {
            target.y += Mathf.Sin(bobPhase * 3.4f) * 0.06f;
            transform.position = Vector3.SmoothDamp(transform.position,
                target, ref velocity, 0.30f, maxSpeed, dt);
            return Vector3.Distance(transform.position, target);
        }

        protected Vector3 Velocity { get { return velocity; } }

        void CheckLaunchedHit()
        {
            BoxType type;
            if (!LaunchedBoxTracker.TryConsumeHit(transform.position, 0.85f,
                                                  out type))
                return;
            shotDown = true;
            fallSpin = UnityEngine.Random.Range(240f, 420f)
                       * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
            flash.Flash(Color.white, 0.3f);
            BlockFallEffects.HeadbuttBurst(transform.position);
            BlockFallEffects.HurtBurst(transform.position);
            EnemyAudio.Play(SfxId.BlockBreak, transform.position, 0.9f, 1.2f);
            EnemyAudio.Play(SfxId.CompanionSad, transform.position, 0.8f, 0.6f);
            CameraShake.AddTrauma(0.22f);
            int pts = ComboTracker.Ensure().RegisterAndApply(25, transform.position);
            GameManager.Ensure().AddScore(pts, transform.position);
            GameManager.Ensure().AddGears(2);
            EnemyAnim.Label(transform.position + Vector3.up * 0.8f,
                DownLabel + " +" + pts, new Color(1f, 0.85f, 0.3f), 1f);
        }

        void TickShotDown(float dt)
        {
            Vector3 pos = transform.position;
            pos.y -= 6.5f * dt;
            pos.x += velocity.x * 0.4f * dt;
            transform.position = pos;
            parts.Body.Rotate(0f, 0f, fallSpin * dt);
            if (UnityEngine.Random.value < dt * 10f)
                BlockFallEffects.LandingDust(pos);
            if (pos.y < 0.5f)
            {
                BlockFallEffects.LandingDust(pos);
                EnemyAudio.Play(SfxId.BoxLandMedium, pos, 0.8f, 0.8f);
                Finish();
            }
        }

        protected virtual void Animate(float dt)
        {
            float bank = Mathf.Clamp(-velocity.x * 3.2f, -26f, 26f);
            parts.Body.localRotation = Quaternion.Euler(
                Mathf.Sin(bobPhase * 3.1f) * 2f,
                Mathf.Clamp(velocity.x * 1.8f, -18f, 18f), bank);
            parts.RotorL.Rotate(0f, 1250f * dt, 0f);
            parts.RotorR.Rotate(0f, -1250f * dt, 0f);
            EnemyAnim.TrackPupil(parts.Pupil, pupilRest, transform.position,
                                 EnemyContext.PlayerPos, 0.045f, dt);
        }

        /// <summary>Telegraph disc at the top of a column.</summary>
        protected WarningTelegraph DiscAt(int column)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null || column < 0) return null;
            int row = Mathf.Min(grid.GetColumnHeight(column), grid.maxRows - 1);
            return BlockFallEffects.CreateWarningShadow(new Vector3(
                grid.GetColumnX(column), grid.GetStackY(row), -0.2f));
        }
    }

    /// <summary>
    /// Fast dropper: small orange dart that zips across the drop zone
    /// dropping three quick light boxes at spaced columns, each with a
    /// short warning disc. Pressure, not precision — it fills columns
    /// you were about to use. Shoot it down with a launched box.
    /// </summary>
    public class FastDropperDrone : EnemyDroneBase
    {
        [Header("Tuning (director scales via Configure)")]
        public float flySpeed = 8.5f;
        public int dropsTotal = 3;
        public float dropGapSeconds = 0.85f;

        enum State { Enter, Run, Exit }
        State state = State.Enter;
        float dir = 1f;
        int dropsDone;
        float dropTimer;
        int nextColumn = -1;
        WarningTelegraph disc;
        float discAge;

        protected override string DownLabel { get { return "DROPPER DOWN!"; } }
        protected override EnemyDroneParts BuildVisual()
        { return EnemyDroneVisualBuilder.BuildFast(transform); }

        public void Configure(float difficulty01)
        {
            flySpeed = Mathf.Lerp(7.8f, 9.6f, difficulty01);
            dropsTotal = difficulty01 > 0.65f ? 4 : 3;
            dropGapSeconds = Mathf.Lerp(0.95f, 0.7f, difficulty01);
        }

        public void Begin(int fromSide)
        {
            dir = fromSide < 0 ? 1f : -1f;
            transform.position = new Vector3(fromSide * 8.4f, HoverY, 0.25f);
            state = State.Enter;
            EnemyAudio.Horn(transform.position, 1.25f);
        }

        public override void Dismiss(bool instant)
        {
            if (instant) { Finish(); return; }
            ClearDisc();
            state = State.Exit;
            Exiting = true;
        }

        void OnDestroy() { ClearDisc(); }

        protected override void Tick(float dt)
        {
            GridManager grid = GridManager.Instance;
            switch (state)
            {
                case State.Enter:
                {
                    float wantX = dir * -4.75f; // start of the run
                    float d = FlyTowards(new Vector3(wantX, HoverY, 0.25f),
                                         flySpeed, dt);
                    if (d < 0.5f)
                    {
                        state = State.Run;
                        dropTimer = 0.25f;
                        PlanNextDrop();
                    }
                    break;
                }
                case State.Run:
                {
                    if (grid == null || nextColumn < 0) { state = State.Exit; break; }
                    float wantX = grid.GetColumnX(nextColumn);
                    FlyTowards(new Vector3(wantX, HoverY, 0.25f), flySpeed, dt);
                    dropTimer -= dt;
                    discAge += dt;
                    if (disc != null)
                        disc.SetProgress(Mathf.Clamp01(discAge / dropGapSeconds));
                    bool overColumn = Mathf.Abs(transform.position.x - wantX) < 0.45f;
                    if (dropTimer <= 0f && overColumn)
                    {
                        BoxType type = dropsDone % 3 == 2
                            ? BoxType.Useful : BoxType.Light;
                        if (EnemyBoxDropper.DropBox(type, nextColumn,
                                                    HoverY - 0.55f) != null)
                            EnemyAudio.Play(SfxId.CatchPop, transform.position,
                                            0.6f, 1.3f);
                        dropsDone++;
                        ClearDisc();
                        if (dropsDone >= dropsTotal)
                        {
                            state = State.Exit;
                        }
                        else
                        {
                            dropTimer = dropGapSeconds;
                            PlanNextDrop();
                        }
                    }
                    break;
                }
                case State.Exit:
                {
                    float d = FlyTowards(new Vector3(dir * 8.8f, HoverY + 0.3f, 0.25f),
                                         flySpeed * 1.15f, dt);
                    if (Mathf.Abs(transform.position.x) > 8.5f || d < 0.3f)
                        Finish();
                    break;
                }
            }
            EnemyAnim.BlinkBeacon(parts.BeaconRenderer,
                state == State.Run ? 6f : 2f,
                state == State.Run ? 0.6f : 0f, mpb);
        }

        void PlanNextDrop()
        {
            // March across the zone in the run direction, skipping
            // columns already used this pass and full columns.
            GridManager grid = GridManager.Instance;
            if (grid == null) { nextColumn = -1; return; }
            int current = grid.NearestColumn(transform.position.x);
            int candidate = current;
            for (int i = 0; i < grid.columns; i++)
            {
                candidate += (int)dir;
                if (candidate < 0 || candidate >= grid.columns)
                {
                    candidate = EnemyBoxDropper.RandomOpenColumn();
                    break;
                }
                if (!grid.IsColumnFull(candidate)) break;
            }
            nextColumn = (candidate >= 0 && !grid.IsColumnFull(candidate))
                ? candidate : EnemyBoxDropper.RandomOpenColumn();
            ClearDisc();
            discAge = 0f;
            if (nextColumn >= 0) disc = DiscAt(nextColumn);
        }

        void ClearDisc()
        {
            if (disc != null) Destroy(disc.gameObject);
            disc = null;
        }
    }

    /// <summary>
    /// Sniper drone: big dark hull with a lens barrel. It tracks the
    /// player's column through a long, loud telegraph (beam + disc +
    /// accelerating ticks), locks for the last fraction, and drops a
    /// Heavy Iron (Radiation at high difficulty) exactly there. The
    /// counterplay is simply to keep moving — or shoot it down with a
    /// launched box during the long aim. If the aimed column fills up,
    /// it retargets the nearest open column at lock time.
    /// </summary>
    public class SniperDrone : EnemyDroneBase
    {
        [Header("Tuning (director scales via Configure)")]
        public float aimSeconds = 1.7f;
        public float lockSeconds = 0.38f;   // fixed aim at the end
        public bool dropRadiation;

        enum State { Enter, Aim, Lock, Exit }
        State state = State.Enter;
        float stateTimer;
        float tickTimer;
        int lockedColumn = -1;
        EnemyTelegraph beam;
        WarningTelegraph disc;

        protected override string DownLabel { get { return "SNIPER DOWN!"; } }
        protected override EnemyDroneParts BuildVisual()
        { return EnemyDroneVisualBuilder.BuildSniper(transform); }

        public void Configure(float difficulty01)
        {
            aimSeconds = Mathf.Lerp(1.9f, 1.45f, difficulty01);
            dropRadiation = difficulty01 > 0.7f;
        }

        public void Begin(int fromSide)
        {
            transform.position = new Vector3(fromSide * 8.4f, HoverY + 0.15f, 0.25f);
            state = State.Enter;
            EnemyAudio.Horn(transform.position, 0.7f);
        }

        public override void Dismiss(bool instant)
        {
            if (instant) { Finish(); return; }
            ClearTelegraphs();
            state = State.Exit;
            Exiting = true;
        }

        void OnDestroy() { ClearTelegraphs(); }

        protected override void Tick(float dt)
        {
            GridManager grid = GridManager.Instance;
            switch (state)
            {
                case State.Enter:
                {
                    float wantX = Mathf.Clamp(EnemyContext.PlayerPos.x, -4.75f, 4.75f);
                    float d = FlyTowards(new Vector3(wantX, HoverY + 0.15f, 0.25f),
                                         7.5f, dt);
                    if (d < 0.6f)
                    {
                        state = State.Aim;
                        stateTimer = aimSeconds;
                        tickTimer = 0f;
                        EnemyAnim.Label(transform.position + Vector3.down * 1.1f,
                            "SNIPER AIMING!", new Color(1f, 0.4f, 0.35f), 1f);
                    }
                    break;
                }
                case State.Aim:
                {
                    int col = EnemyBoxDropper.PlayerColumn();
                    float wantX = grid != null && col >= 0
                        ? grid.GetColumnX(col) : EnemyContext.PlayerPos.x;
                    FlyTowards(new Vector3(wantX, HoverY + 0.15f, 0.25f), 6.2f, dt);
                    UpdateTelegraph(wantX, 1f - stateTimer / aimSeconds);
                    TickSound(dt, 1f - stateTimer / aimSeconds);
                    stateTimer -= dt;
                    if (stateTimer <= 0f)
                    {
                        lockedColumn = EnemyBoxDropper.NearestOpenColumn(col);
                        state = State.Lock;
                        stateTimer = lockSeconds;
                        EnemyAudio.Play(SfxId.WarningTick, transform.position,
                                        0.9f, 1.5f);
                    }
                    break;
                }
                case State.Lock:
                {
                    float wantX = grid != null && lockedColumn >= 0
                        ? grid.GetColumnX(lockedColumn) : transform.position.x;
                    FlyTowards(new Vector3(wantX, HoverY + 0.15f, 0.25f), 9f, dt);
                    UpdateTelegraph(wantX, 1f);
                    TickSound(dt, 1f);
                    stateTimer -= dt;
                    if (stateTimer <= 0f)
                    {
                        ClearTelegraphs();
                        if (lockedColumn >= 0)
                        {
                            BoxType type = dropRadiation
                                ? BoxType.Radiation : BoxType.HeavyIron;
                            EnemyBoxDropper.DropBox(type, lockedColumn,
                                                    HoverY - 0.75f);
                            EnemyAudio.Play(SfxId.BoxLandHeavy,
                                transform.position, 0.7f, 1.4f);
                        }
                        state = State.Exit;
                    }
                    break;
                }
                case State.Exit:
                {
                    float exitX = transform.position.x >= 0f ? 8.8f : -8.8f;
                    FlyTowards(new Vector3(exitX, HoverY + 0.45f, 0.25f), 8.5f, dt);
                    if (Mathf.Abs(transform.position.x) > 8.5f) Finish();
                    break;
                }
            }

            float urgency = state == State.Lock ? 1f
                          : state == State.Aim
                            ? 1f - Mathf.Clamp01(stateTimer / aimSeconds) : 0f;
            EnemyAnim.BlinkBeacon(parts.BeaconRenderer,
                state == State.Aim || state == State.Lock ? 8f : 2f,
                urgency, mpb);
        }

        void UpdateTelegraph(float x, float urgency)
        {
            if (beam == null)
                beam = EnemyTelegraph.ColumnBeam(x, HoverY - 0.6f,
                    new Color(1f, 0.3f, 0.25f, 0.28f));
            Vector3 bp = beam.transform.position;
            bp.x = x;
            beam.transform.position = bp;
            beam.SetUrgency(urgency);

            int col = EnemyBoxDropper.NearestOpenColumn(
                GridManager.Instance != null
                    ? GridManager.Instance.NearestColumn(x) : -1);
            if (disc == null && col >= 0) disc = DiscAt(col);
            if (disc != null)
            {
                Vector3 dp = disc.transform.position;
                dp.x = x;
                disc.transform.position = dp;
                disc.SetProgress(urgency);
            }
        }

        void TickSound(float dt, float urgency)
        {
            tickTimer -= dt;
            if (tickTimer > 0f) return;
            tickTimer = Mathf.Lerp(0.30f, 0.08f, urgency);
            EnemyAudio.Play(SfxId.WarningTick, transform.position, 0.5f,
                            Mathf.Lerp(0.9f, 1.5f, urgency));
        }

        void ClearTelegraphs()
        {
            if (beam != null) Destroy(beam.gameObject);
            beam = null;
            if (disc != null) Destroy(disc.gameObject);
            disc = null;
        }
    }
}
