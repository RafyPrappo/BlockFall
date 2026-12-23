using System;
using BlockFall.Audio;
using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Effects;
using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Enemies
{
    /// <summary>
    /// Magnet crane: ceiling-rail thief that steals the box you are
    /// carrying and drops it into a random column, undoing your walk to
    /// Rusty/Bolts.
    ///
    /// Behaviour: trolley slides in along the rail, shadows the player,
    /// and only starts a lock while the player is carrying. The lock is
    /// a loud telegraph (column beam, warning disc, rising ticks,
    /// beacon) lasting ~1.1s; then the magnet dives, takes the box via
    /// PlayerInteractor.TryStealCarried, carries it to a random open
    /// column (never the player's), telegraphs the landing and drops it
    /// as a real falling box. If the player never carries, it gives up
    /// and leaves — it never steals from the stacks.
    ///
    /// Counterplay (documented): there is no dash verb in the game, so
    /// the lock breaks if the player CROUCHES (PlayerController.
    /// IsCrouching) or RUNS (IsRunning while moving) during the
    /// telegraph, delivers the box, or breaks line by sprinting out of
    /// the beam. A headbutt-launched box into the trolley also cancels
    /// the lock and sends the crane home. Breaking the lock earns a
    /// small score reward and the crane retreats.
    /// </summary>
    public class MagnetCrane : MonoBehaviour, IEnemyMachine
    {
        [Header("Tuning (director scales via Configure)")]
        public float trolleySpeed = 5.2f;
        public float lockSeconds = 1.1f;
        public float huntSeconds = 13f;   // give up if never carrying

        public bool IsFinished { get; private set; }
        public Action OnFinished;

        enum State { Enter, Hunt, Lock, Dive, Rise, Carry, DropTelegraph,
                     Exit, Repelled }
        State state = State.Enter;

        MagnetCraneParts parts;
        EnemyFlash flash;
        MaterialPropertyBlock mpb;
        Vector3 pupilRest;

        float trolleyX;
        float magnetY = -1.55f;        // local Y under trolley (rest)
        float stateTimer;
        float tickTimer;
        float lockAnchorX;             // where the lock started
        int dropColumn = -1;
        BoxType stolenType;
        GameObject stolenVisual;
        EnemyTelegraph beam;
        WarningTelegraph disc;
        float bobPhase;

        const float RailY = 8.95f;
        const float RailZ = 0.30f;
        const float MagnetRestY = -1.55f;

        public void Configure(float difficulty01)
        {
            trolleySpeed = Mathf.Lerp(4.8f, 6.4f, difficulty01);
            lockSeconds = Mathf.Lerp(1.25f, 0.9f, difficulty01);
            huntSeconds = Mathf.Lerp(12f, 15f, difficulty01);
        }

        public void Begin(int fromSide)
        {
            transform.position = new Vector3(0f, RailY, RailZ);
            trolleyX = fromSide * 8.3f;
            state = State.Enter;
            stateTimer = huntSeconds;
            EnemyAudio.Horn(new Vector3(trolleyX, RailY, 0f), 0.95f);
        }

        void Awake()
        {
            parts = MagnetCraneVisualBuilder.Build(transform);
            flash = gameObject.AddComponent<EnemyFlash>();
            flash.Register(parts.AllRenderers);
            mpb = new MaterialPropertyBlock();
            pupilRest = parts.Pupil.localPosition;
            transform.position = new Vector3(0f, RailY, RailZ);
            trolleyX = 8.3f;
            stateTimer = huntSeconds;
        }

        void OnDestroy() { ClearTelegraphs(); }

        void Finish()
        {
            if (IsFinished) return;
            IsFinished = true;
            ClearTelegraphs();
            if (OnFinished != null) OnFinished();
            Destroy(gameObject);
        }

        public void Dismiss(bool instant)
        {
            if (instant) { Finish(); return; }
            if (state != State.Exit)
            {
                // If mid-theft, drop the box where we are rather than
                // deleting the player's cargo from the game.
                if (stolenVisual != null) DropStolenHere();
                state = State.Exit;
                ClearTelegraphs();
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
                case State.Enter: TickEnter(dt); break;
                case State.Hunt: TickHunt(dt); break;
                case State.Lock: TickLock(dt); break;
                case State.Dive: TickDive(dt); break;
                case State.Rise: TickRise(dt); break;
                case State.Carry: TickCarry(dt); break;
                case State.DropTelegraph: TickDropTelegraph(dt); break;
                case State.Exit:
                case State.Repelled: TickExit(dt); break;
            }

            Animate(dt);
        }

        // ---------- states ----------

        void TickEnter(float dt)
        {
            float want = Mathf.Clamp(EnemyContext.PlayerPos.x, -6.8f, 6.8f);
            trolleyX = Mathf.MoveTowards(trolleyX, want, trolleySpeed * dt);
            if (Mathf.Abs(trolleyX - want) < 0.15f) state = State.Hunt;
        }

        void TickHunt(float dt)
        {
            Vector3 player = EnemyContext.PlayerPos;
            float want = Mathf.Clamp(player.x, -6.8f, 6.8f);
            trolleyX = Mathf.MoveTowards(trolleyX, want,
                                         trolleySpeed * 0.82f * dt);

            PlayerInteractor interactor = EnemyContext.Interactor;
            bool carrying = interactor != null && interactor.IsCarrying;
            if (carrying && Mathf.Abs(trolleyX - player.x) < 0.55f)
            {
                state = State.Lock;
                stateTimer = lockSeconds;
                lockAnchorX = player.x;
                tickTimer = 0f;
                beam = EnemyTelegraph.ColumnBeam(player.x, RailY - 1.4f,
                    new Color(0.72f, 0.35f, 1f, 0.30f));
                disc = BlockFallEffects.CreateWarningShadow(
                    new Vector3(player.x, EnemyContext.GroundY + 0.75f, -0.2f));
                EnemyAudio.Play(SfxId.WarningTick, transform.position, 0.8f, 0.8f);
                EnemyAnim.Label(new Vector3(player.x, player.y + 2.6f, 0f),
                    "MAGNET LOCK!", new Color(0.85f, 0.55f, 1f), 0.95f);
                return;
            }
            if (stateTimer <= 0f) state = State.Exit; // never carried: bored
        }

        void TickLock(float dt)
        {
            Vector3 player = EnemyContext.PlayerPos;
            // Trolley tracks slowly; a moving player stretches the lock.
            trolleyX = Mathf.MoveTowards(trolleyX,
                Mathf.Clamp(player.x, -6.8f, 6.8f), trolleySpeed * 0.45f * dt);
            if (beam != null)
            {
                Vector3 bp = beam.transform.position;
                bp.x = trolleyX;
                beam.transform.position = bp;
                beam.SetUrgency(1f - stateTimer / lockSeconds);
            }
            if (disc != null)
            {
                disc.transform.position = new Vector3(trolleyX,
                    EnemyContext.GroundY + 0.75f, -0.2f);
                disc.SetProgress(1f - stateTimer / lockSeconds);
            }
            tickTimer -= dt;
            if (tickTimer <= 0f)
            {
                tickTimer = Mathf.Lerp(0.28f, 0.09f,
                                       1f - stateTimer / lockSeconds);
                EnemyAudio.Play(SfxId.WarningTick,
                    new Vector3(trolleyX, RailY - 1f, 0f), 0.55f, 1.15f);
            }

            if (LockBroken(player)) { Repel("LOCK BROKEN!"); return; }
            if (stateTimer <= 0f)
            {
                ClearTelegraphs();
                state = State.Dive;
            }
        }

        bool LockBroken(Vector3 player)
        {
            PlayerInteractor interactor = EnemyContext.Interactor;
            if (interactor == null || !interactor.IsCarrying) return true;
            PlayerController controller = EnemyContext.Controller;
            if (controller != null)
            {
                if (controller.IsCrouching) return true;      // duck the magnet
                if (controller.IsRunning
                    && Mathf.Abs(controller.HorizontalInput) > 0.4f)
                    return true;                              // sprint out (no dash verb)
            }
            // Walked far from where the lock started: beam can't hold.
            if (Mathf.Abs(player.x - lockAnchorX) > 2.6f) return true;
            return false;
        }

        void Repel(string label)
        {
            ClearTelegraphs();
            state = State.Repelled;
            if (parts.EyeX != null) parts.EyeX.gameObject.SetActive(true);
            flash.Flash(new Color(0.85f, 0.6f, 1f), 0.25f);
            EnemyAudio.Play(SfxId.CompanionSad,
                new Vector3(trolleyX, RailY, 0f), 0.8f, 0.8f);
            int pts = ComboTrackerScore(10, EnemyContext.PlayerPos
                                          + Vector3.up * 2.2f);
            EnemyAnim.Label(EnemyContext.PlayerPos + Vector3.up * 2.4f,
                label + " +" + pts, new Color(0.85f, 0.65f, 1f), 0.95f);
        }

        void TickDive(float dt)
        {
            Vector3 player = EnemyContext.PlayerPos;
            trolleyX = Mathf.MoveTowards(trolleyX, player.x,
                                         trolleySpeed * 1.2f * dt);
            // Magnet dives to just above the carried box (hat height).
            float wantY = (player.y + 2.05f) - RailY;
            magnetY = Mathf.MoveTowards(magnetY, wantY, 9f * dt);
            if (Mathf.Abs(magnetY - wantY) > 0.08f) return;

            PlayerInteractor interactor = EnemyContext.Interactor;
            BoxType stolen;
            if (interactor != null && interactor.TryStealCarried(out stolen))
            {
                stolenType = stolen;
                stolenVisual = BoxVisualBuilder.Build(stolenType,
                                                      parts.CarryAnchor, 0.80f);
                stolenVisual.name = "BF_StolenBox";
                stolenVisual.transform.localPosition = Vector3.zero;
                EnemyAudio.Play(SfxId.CatchPop, player + Vector3.up * 1.8f,
                                0.9f, 0.6f);
                EnemyAnim.Label(player + Vector3.up * 2.6f, "STOLEN!",
                    new Color(0.85f, 0.55f, 1f), 1.05f);
                BlockFallEffects.HurtBurst(player + Vector3.up * 1.8f);
                dropColumn = EnemyBoxDropper.RandomOpenColumn(
                    EnemyBoxDropper.PlayerColumn());
                state = State.Rise;
            }
            else
            {
                // Delivered/dropped at the last instant: whiff.
                EnemyAnim.Label(player + Vector3.up * 2.6f, "TOO SLOW!",
                    new Color(0.7f, 0.95f, 0.75f), 0.9f);
                state = State.Rise;
                dropColumn = -2; // marker: nothing stolen, then exit
            }
        }

        void TickRise(float dt)
        {
            magnetY = Mathf.MoveTowards(magnetY, MagnetRestY, 7f * dt);
            if (Mathf.Abs(magnetY - MagnetRestY) > 0.05f) return;
            state = dropColumn == -2 ? State.Exit : State.Carry;
            stateTimer = 8f; // patience while finding a drop column
        }

        void TickCarry(float dt)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) { state = State.Exit; return; }
            if (dropColumn < 0 || grid.IsColumnFull(dropColumn))
                dropColumn = EnemyBoxDropper.RandomOpenColumn(
                    EnemyBoxDropper.PlayerColumn());
            if (dropColumn < 0)
            {
                // Grid full: hold the box and keep circling briefly,
                // then drop it wherever there is room (or exit holding
                // nothing — DropStolenHere retries open columns).
                stateTimer -= dt;
                if (stateTimer <= -6f) { DropStolenHere(); state = State.Exit; }
                return;
            }
            float wantX = grid.GetColumnX(dropColumn);
            trolleyX = Mathf.MoveTowards(trolleyX, wantX, trolleySpeed * dt);
            if (Mathf.Abs(trolleyX - wantX) < 0.08f)
            {
                state = State.DropTelegraph;
                stateTimer = 0.7f;
                int row = grid.GetColumnHeight(dropColumn);
                disc = BlockFallEffects.CreateWarningShadow(new Vector3(
                    wantX, grid.GetStackY(row), -0.2f));
                EnemyAudio.Play(SfxId.WarningTick,
                    new Vector3(wantX, RailY - 1f, 0f), 0.7f, 0.9f);
            }
        }

        void TickDropTelegraph(float dt)
        {
            if (disc != null) disc.SetProgress(1f - stateTimer / 0.7f);
            if (stateTimer > 0f) return;
            ClearTelegraphs();
            DropStolenHere();
            state = State.Exit;
        }

        void TickExit(float dt)
        {
            magnetY = Mathf.MoveTowards(magnetY, MagnetRestY, 7f * dt);
            float exitX = trolleyX >= 0f ? 8.6f : -8.6f;
            trolleyX = Mathf.MoveTowards(trolleyX, exitX,
                                         trolleySpeed * 1.25f * dt);
            if (Mathf.Abs(trolleyX) > 8.4f) Finish();
        }

        // ---------- helpers ----------

        void DropStolenHere()
        {
            if (stolenVisual == null) return;
            Destroy(stolenVisual);
            stolenVisual = null;
            int column = dropColumn;
            GridManager grid = GridManager.Instance;
            if (grid == null || column < 0 || grid.IsColumnFull(column))
                column = EnemyBoxDropper.RandomOpenColumn();
            if (column >= 0)
            {
                float fromY = RailY + magnetY - 1.05f;
                EnemyBoxDropper.DropBox(stolenType, column, fromY);
                EnemyAudio.Play(SfxId.PushScrape,
                    new Vector3(trolleyX, RailY - 2f, 0f), 0.6f, 1.4f);
            }
            // Whole grid full: the box is lost to the Optimizer. Rare,
            // and the stacks being full is already the bigger problem.
        }

        void CheckLaunchedHit()
        {
            if (state == State.Exit || state == State.Repelled) return;
            BoxType type;
            Vector3 centre = new Vector3(trolleyX, RailY - 0.2f, 0f);
            if (!LaunchedBoxTracker.TryConsumeHit(centre, 1.0f, out type))
                return;
            flash.Flash(Color.white, 0.25f);
            BlockFallEffects.HeadbuttBurst(centre);
            CameraShakeAdd(0.15f);
            EnemyAudio.Play(SfxId.HeadbuttBonk, centre, 1f, 0.7f);
            if (stolenVisual != null) DropStolenHere();
            Repel("CRANE REPELLED!");
        }

        int ComboTrackerScore(int basePts, Vector3 at)
        {
            int pts = BlockFall.Feel.ComboTracker.Ensure()
                .RegisterAndApply(basePts, at);
            GameManager.Ensure().AddScore(pts, at);
            return pts;
        }

        void CameraShakeAdd(float amount)
        {
            BlockFall.Feel.CameraShake.AddTrauma(amount);
        }

        void ClearTelegraphs()
        {
            if (beam != null) Destroy(beam.gameObject);
            beam = null;
            if (disc != null) Destroy(disc.gameObject);
            disc = null;
        }

        void Animate(float dt)
        {
            float bob = Mathf.Sin(bobPhase * 2.4f) * 0.05f;
            parts.Trolley.localPosition = new Vector3(trolleyX, bob, 0f);
            float sway = Mathf.Sin(bobPhase * 3.1f) * 2.5f
                + (state == State.Lock ? Mathf.Sin(Time.time * 30f) * 1.5f : 0f);
            parts.Trolley.localRotation = Quaternion.Euler(0f, 0f, sway * 0.4f);

            parts.Magnet.localPosition = new Vector3(0f, magnetY, 0f);
            parts.Magnet.localRotation = Quaternion.Euler(0f, 0f, sway);
            // Cable stretches from trolley underside to magnet top.
            float cableLen = Mathf.Max(0.1f, -0.54f - (magnetY + 0.37f));
            parts.Cable.localPosition = new Vector3(0f,
                -0.54f - cableLen * 0.5f, 0f);
            parts.Cable.localScale = new Vector3(0.07f, cableLen, 0.07f);

            EnemyAnim.TrackPupil(parts.Pupil, pupilRest,
                new Vector3(trolleyX, RailY, 0f),
                EnemyContext.PlayerPos, 0.06f, dt);

            float urgency = state == State.Lock
                ? 1f - Mathf.Clamp01(stateTimer / lockSeconds) : 0f;
            float rate = state == State.Lock ? 8f : 1.8f;
            EnemyAnim.BlinkBeacon(parts.BeaconRenderer, rate, urgency, mpb);
        }
    }
}
