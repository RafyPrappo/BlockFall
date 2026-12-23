using System.Collections.Generic;
using UnityEngine;
using BlockFall.Gameplay;

namespace BlockFall.Companions
{
    /// <summary>
    /// The delivery-drone fleet. BlockSpawner owns spawn logic and
    /// timing; this owns the couriers:
    ///   BeginDelivery  -> a drone flies in from far off-screen (the
    ///                     side nearest the target column) gripping
    ///                     the real next box under its hull — claw
    ///                     arms, grip pads and front cables on the
    ///                     box — and settles over the target column
    ///   NotifyReleased -> claws open, recoil, drone flies away to
    ///                     the far side and returns to the pool
    /// One drone per box, pooled: at the fastest spawn interval the
    /// next drone is already inbound while the previous flies away,
    /// so delivery theatre never gates spawn pacing. If anti-flood
    /// delays a release, the drone hovers gripping its box, warning
    /// dome blinking faster/redder, until the spawner lets go.
    /// The scene BF_Drone object is this fleet (its old patrol visual
    /// is hidden); EnsureFleet creates it if setup was never run.
    /// </summary>
    public class DroneController : MonoBehaviour
    {
        public static DroneController Instance { get; private set; }

        [Header("Flight")]
        [Tooltip("Off-screen entry/exit distance. Camera design half-width is 8.0, so 8.7 starts just off-screen.")]
        public float entryDistance = 8.7f;
        [Tooltip("Grip drop: box centre hangs this far under the hull, " +
                 "so hull hover = spawnY + gripDrop.")]
        public float gripDrop = 0.62f;
        public float exitSpeed = 10f;

        [Header("Feel")]
        public float tiltPerVelocity = 2.4f;  // degrees of bank per unit/s
        public float rotorSpeedInbound = 1150f;
        public float rotorSpeedHover = 780f;

        readonly List<DeliveryDrone> pool = new List<DeliveryDrone>();
        bool alternateEntry; // centre-column entries alternate sides
        int laneCounter;     // slight z lanes so overlapping drones read apart

        public static DroneController EnsureFleet()
        {
            if (Instance != null) return Instance;
            DroneController found = FindAnyObjectByType<DroneController>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_DroneFleet");
            return go.AddComponent<DroneController>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        void Start()
        {
            // The old single patrol drone's visual (scene BF_Drone)
            // is retired: couriers are pooled per delivery now.
            DroneVisualBuilder visual = GetComponent<DroneVisualBuilder>();
            if (visual != null && visual.Parts != null
                && visual.Parts.Root != null)
                visual.Parts.Root.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Pure entry-side choice (EditMode-testable): enter
        /// from far off-screen on the side nearest the target column
        /// (shortest readable flight); centre columns alternate.</summary>
        public static float EntryXForTarget(float targetX,
                                            bool alternatePositive,
                                            float entryDistance = 8.7f)
        {
            if (targetX > 0.3f) return entryDistance;
            if (targetX < -0.3f) return -entryDistance;
            return alternatePositive ? entryDistance : -entryDistance;
        }

        /// <summary>Pure flight easing (EditMode-testable): smoothstep
        /// in/out so the drone accelerates in and settles over the
        /// column instead of stopping dead.</summary>
        public static float DeliveryEase(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Send a courier in gripping heldBlock. leadSeconds
        /// is the spawner's time-to-release; the drone arrives just
        /// before it and hovers if release is delayed.</summary>
        /// Entry side the next delivery will use (spawner builds the
        /// held box there, so box and drone must agree).
        public float PeekEntryX(float targetX)
        {
            return EntryXForTarget(targetX, alternateEntry, entryDistance);
        }

        public void BeginDelivery(Block heldBlock, float targetX,
                                  float releaseY, float leadSeconds)
        {
            if (heldBlock == null) return;
            DeliveryDrone drone = GetDrone();
            float entryX = EntryXForTarget(targetX, alternateEntry,
                                           entryDistance);
            alternateEntry = !alternateEntry;
            float laneZ = -0.55f - (laneCounter++ % 3) * 0.08f; // in front of boxes, clearly visible
            drone.Begin(this, heldBlock, entryX, -entryX, targetX,
                        releaseY, leadSeconds, laneZ);
        }

        /// <summary>The spawner dropped this box: its drone opens the
        /// grip and flies away.</summary>
        public void NotifyReleased(Block releasedBlock)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null && pool[i].CarriedBlock == releasedBlock)
                {
                    pool[i].OnReleased();
                    return;
                }
            }
        }

        DeliveryDrone GetDrone()
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null && !pool[i].gameObject.activeSelf)
                    return pool[i];
            }
            GameObject go = new GameObject("BF_DeliveryDrone");
            go.SetActive(false);
            go.AddComponent<DroneVisualBuilder>();
            DeliveryDrone drone = go.AddComponent<DeliveryDrone>();
            pool.Add(drone);
            return drone;
        }
    }

    /// <summary>
    /// One courier flight: far entry gripping the box, settle/hover
    /// over the target column, release, far exit, pool. Created and
    /// pooled by DroneController; not placed in scenes directly.
    /// </summary>
    public class DeliveryDrone : MonoBehaviour
    {
        enum State { Inbound, Hover, ReleasePause, Exit }

        DroneController fleet;
        DroneVisualBuilder visual;
        State state = State.Inbound;
        Block carriedBlock;
        float entryX, exitX, targetX, releaseY, hoverY, laneZ;
        float leadSeconds = 1f;
        float flightDuration = 1f;
        float stateTimer;
        float elapsed;
        float exitDuration = 1f;
        Vector3 exitFrom;
        Vector3 prevPosition;
        Vector3 velocity;
        float clawOpen;            // 0 closed/gripping .. 1 open
        float clawTarget;
        float recoil;              // upward pop after release, decays
        bool aborting;             // game over: leave still gripping
        MaterialPropertyBlock mpb;
        readonly Color warningBaseColor = new Color(1f, 0.62f, 0.10f);

        public Block CarriedBlock { get { return carriedBlock; } }

        void Awake()
        {
            visual = GetComponent<DroneVisualBuilder>();
            mpb = new MaterialPropertyBlock();
        }

        public void Begin(DroneController owner, Block block,
                          float fromX, float toExitX, float columnX,
                          float dropY, float lead, float z)
        {
            fleet = owner;
            carriedBlock = block;
            entryX = fromX;
            exitX = toExitX;
            targetX = columnX;
            releaseY = dropY;
            hoverY = dropY + owner.gripDrop;
            laneZ = z;
            leadSeconds = Mathf.Max(0.35f, lead);
            // Arrive with a beat to settle before the drop.
            flightDuration = Mathf.Max(0.3f, leadSeconds * 0.92f);
            elapsed = 0f;
            stateTimer = 0f;
            state = State.Inbound;
            aborting = false;
            clawOpen = 0f;
            clawTarget = 0f;
            recoil = 0f;
            transform.position = new Vector3(entryX, hoverY + 0.35f, laneZ);
            prevPosition = transform.position;
            velocity = Vector3.zero;
            gameObject.SetActive(true);
            PlaceCarriedBox(0f);
        }

        public void OnReleased()
        {
            carriedBlock = null; // the box is falling on its own now
            clawTarget = 1f;
            recoil = 1f;
            state = State.ReleasePause;
            stateTimer = 0f;
        }

        void Update()
        {
            if (visual == null) visual = GetComponent<DroneVisualBuilder>();
            if (visual == null || visual.Parts == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return; // paused: freeze mid-flight
            float time = Time.time;
            elapsed += dt;
            stateTimer += dt;

            // Box destroyed under the grip (or run over): leave empty,
            // or on game over leave still gripping the undelivered box.
            GameManager gm = GameManager.Instance;
            if ((state == State.Inbound || state == State.Hover)
                && gm != null && gm.IsGameOver)
            {
                aborting = carriedBlock != null;
                clawTarget = aborting ? 0f : 1f;
                StartExit();
            }
            else if ((state == State.Inbound || state == State.Hover)
                     && carriedBlock == null)
            {
                clawTarget = 1f;
                StartExit();
            }

            Vector3 pos = transform.position;
            switch (state)
            {
                case State.Inbound:
                {
                    float t = Mathf.Clamp01(stateTimer / flightDuration);
                    float e = DroneController.DeliveryEase(t);
                    pos.x = Mathf.Lerp(entryX, targetX, e);
                    pos.y = Mathf.Lerp(hoverY + 0.35f, hoverY, e)
                          + Mathf.Sin(e * Mathf.PI) * 0.12f;
                    if (t >= 1f)
                    {
                        state = State.Hover;
                        stateTimer = 0f;
                    }
                    break;
                }
                case State.Hover:
                    // Gripping over the column, waiting out anti-flood
                    // or the last beat of the lead. Small bob only;
                    // the box itself stays pinned to the drop point.
                    pos.x = targetX;
                    pos.y = hoverY + Mathf.Sin(time * 2.6f) * 0.035f;
                    break;
                case State.ReleasePause:
                    pos.x = targetX;
                    pos.y = hoverY + recoil * 0.22f;
                    if (stateTimer >= 0.22f) StartExit();
                    break;
                case State.Exit:
                {
                    float t = Mathf.Clamp01(stateTimer / exitDuration);
                    float e = t * t; // accelerate away
                    pos.x = Mathf.Lerp(exitFrom.x, exitX, e);
                    pos.y = Mathf.Lerp(exitFrom.y, hoverY + 0.45f, e)
                          + Mathf.Sin(e * Mathf.PI) * 0.15f;
                    if (t >= 1f)
                    {
                        FinishFlight();
                        return;
                    }
                    break;
                }
            }
            pos.z = laneZ;
            transform.position = pos;
            velocity = (pos - prevPosition) / dt;
            prevPosition = pos;
            recoil = Mathf.Max(0f, recoil - dt * 2.6f);

            PlaceCarriedBox(dt);
            AnimateVisual(time, dt);
        }

        void StartExit()
        {
            state = State.Exit;
            stateTimer = 0f;
            exitFrom = transform.position;
            float speed = fleet != null ? fleet.exitSpeed : 10f;
            exitDuration = Mathf.Max(0.7f,
                Mathf.Abs(exitX - exitFrom.x) / Mathf.Max(1f, speed));
        }

        void FinishFlight()
        {
            if (aborting && carriedBlock != null)
            {
                // Undelivered box leaves with the drone; free its row.
                Block block = carriedBlock;
                carriedBlock = null;
                if (GridManager.Instance != null)
                    GridManager.Instance.RemoveBlockAndCollapse(block);
                Destroy(block.gameObject);
            }
            carriedBlock = null;
            gameObject.SetActive(false); // back to the pool
        }

        /// <summary>The gripped box hangs under the hull with a cable
        /// pendulum lag against travel; in the hover it settles
        /// exactly onto the drop point so release has no snap.</summary>
        void PlaceCarriedBox(float dt)
        {
            if (carriedBlock == null) return;
            if (state == State.Hover)
            {
                Vector3 drop = new Vector3(targetX, releaseY, 0f);
                carriedBlock.transform.position = dt > 0f
                    ? Vector3.Lerp(carriedBlock.transform.position, drop,
                                   Mathf.Clamp01(dt * 10f))
                    : drop;
                carriedBlock.transform.rotation = Quaternion.Slerp(
                    carriedBlock.transform.rotation, Quaternion.identity,
                    dt > 0f ? Mathf.Clamp01(dt * 10f) : 1f);
                return;
            }
            float pendulumX = Mathf.Clamp(-velocity.x * 0.045f,
                                          -0.38f, 0.38f);
            float gripDrop = fleet != null ? fleet.gripDrop : 0.62f;
            carriedBlock.transform.position = new Vector3(
                transform.position.x + pendulumX,
                transform.position.y - gripDrop, 0f);
            float sway = Mathf.Clamp(-velocity.x * 1.6f, -18f, 18f)
                       + Mathf.Sin(Time.time * 5f) * 2f;
            carriedBlock.transform.rotation =
                Quaternion.Euler(0f, 0f, sway);
        }

        void AnimateVisual(float time, float dt)
        {
            DroneVisualParts p = visual.Parts;
            float tiltPerVelocity = fleet != null
                ? fleet.tiltPerVelocity : 2.4f;

            // Body tilt into motion + gentle yaw toward travel.
            float bank = Mathf.Clamp(-velocity.x * tiltPerVelocity,
                                     -24f, 24f);
            float yaw = Mathf.Clamp(velocity.x * 1.6f, -18f, 18f);
            p.Body.localRotation = Quaternion.Euler(
                Mathf.Sin(time * 3.1f) * 2f, yaw, bank);

            // Rotors (counter-rotating), working harder inbound/exit.
            float rotorSpeed = state == State.Hover
                ? (fleet != null ? fleet.rotorSpeedHover : 780f)
                : (fleet != null ? fleet.rotorSpeedInbound : 1150f);
            p.RotorL.Rotate(0f, rotorSpeed * dt, 0f);
            p.RotorR.Rotate(0f, -rotorSpeed * dt, 0f);

            // Grip claws: closed on the box until release/exit.
            clawOpen = Mathf.MoveTowards(clawOpen, clawTarget, dt * 5f);
            float clawAngle = Mathf.Lerp(2f, 32f, clawOpen);
            p.ClawL.localRotation = Quaternion.Euler(0f, 0f, -clawAngle);
            p.ClawR.localRotation = Quaternion.Euler(0f, 0f, clawAngle);

            // Eye tracks the target column while delivering.
            Vector3 pupilOffset = new Vector3(
                Mathf.Clamp((targetX - transform.position.x) * 0.05f,
                            -0.05f, 0.05f),
                state == State.Inbound || state == State.Hover
                    ? -0.035f
                    : Mathf.Sin(time * 0.8f) * 0.02f,
                0f);
            p.Pupil.localPosition = Vector3.Lerp(
                p.Pupil.localPosition,
                new Vector3(0f, 0.04f, -0.36f) + pupilOffset, dt * 8f);

            UpdateWarningLight(p, time);
        }

        void UpdateWarningLight(DroneVisualParts p, float time)
        {
            if (p.WarningLightRenderer == null) return;
            Color c;
            float scalePulse = 1f;
            if (state == State.Inbound || state == State.Hover)
            {
                // Blink faster + shift amber -> red as release nears.
                float urgency = Mathf.Clamp01(elapsed / leadSeconds);
                float freq = Mathf.Lerp(2.5f, 11f, urgency);
                float blink = Mathf.Sin(time * freq * Mathf.PI * 2f) > 0f
                    ? 1f : 0.15f;
                Color hot = Color.Lerp(warningBaseColor,
                    new Color(1f, 0.15f, 0.1f), urgency);
                c = hot * (blink * 1.5f);
                scalePulse = 1f + urgency * 0.35f * blink;
            }
            else if (state == State.ReleasePause)
            {
                c = Color.white * 1.4f; // release flash
                scalePulse = 1.3f;
            }
            else
            {
                float pulse = 0.55f + Mathf.Sin(time * 2.2f) * 0.25f;
                c = warningBaseColor * pulse;
            }
            c.a = 1f;
            mpb.Clear();
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            p.WarningLightRenderer.SetPropertyBlock(mpb);
            p.WarningLightRenderer.transform.localScale =
                new Vector3(0.19f, 0.15f, 0.19f) * scalePulse;
        }
    }
}
