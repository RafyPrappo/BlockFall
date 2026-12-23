using BlockFall.Audio;
using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Effects;
using BlockFall.Feel;
using BlockFall.Input;
using UnityEngine;

namespace BlockFall.Gameplay
{

    /// <summary>
    /// A falling/stacked box. Owns the fall, type damage, and the contact
    /// decision: headbutt (player rising into it from below) vs catch
    /// (catchable box landing on the hat while grounded) vs damage.
    /// Landed boxes are inert on contact: standing near a landed
    /// elemental box is PlayerStatus's proximity hazard, and lifting a
    /// landed stack-top into carry is PlayerInteractor's Catch press
    /// (ConsumeForPickup below). Before the fall, a spawner box is
    /// Held: the delivery drone flies it in gripped under its hull
    /// (row already reserved, collider off, no contact logic), then
    /// ReleaseHeld starts the normal fall at the target column.
    /// Grid bookkeeping (collapse after removal) lives in GridManager.
    /// Playfield sizing (single source = GridManager): 11 cols x 0.95
    /// wide, blockHeight 0.95, maxRows 7, block visual 0.88.
    /// </summary>
    public class Block : MonoBehaviour
    {
        [HideInInspector] public int column;
        [HideInInspector] public int row;
        [HideInInspector] public bool isLanded = false;
        [HideInInspector] public BoxType boxType = BoxType.Medium;

        public int damageToPlayer = 1; // kept for Inspector compatibility; type data wins

        enum State { Falling, Landed, Launched, Sliding, Gone, Held }
        State state = State.Falling;

        float fallSpeed = 8.5f; // snappy arcade fall (was 5.5, felt floaty)
        float targetY;
        float fallStartY;   // for landing thud weight + near-miss fall check
        bool warnedTick;    // warning tick played for this fall
        static Transform cachedPlayer;
        bool hasDealtDamage = false;
        float landedAge; // anti-flood decay
        Vector3 launchVelocity;
        float launchAge;
        Vector3 slideFrom, slideTo;
        float slideT = 1f;
        Transform visual;

        public BoxTypeData Data { get { return BoxTypes.Get(boxType); } }

        /// <summary>Still gripped by the delivery drone, not yet
        /// falling. Systems scanning for falling boxes must skip it.</summary>
        public bool IsHeld { get { return state == State.Held; } }

        public void Initialize(int col, int r, float targetYPos)
        {
            Initialize(col, r, targetYPos, BoxType.Medium);
        }

        public void Initialize(int col, int r, float targetYPos, BoxType type)
        {
            column = col;
            row = r;
            targetY = targetYPos;
            boxType = type;
            damageToPlayer = Data.fallingDamage;
            state = State.Falling;
            isLanded = false;
            fallStartY = transform.position.y;
            warnedTick = false;

            Vector3 pos = transform.position;
            pos.x = GridManager.Instance.GetColumnX(col);
            transform.position = pos;
            // Register immediately so collapse/push see falling blocks too.
            GridManager.Instance.RegisterBlock(column, row, this);
        }

        /// <summary>Spawner/drone path: reserve + register this box in
        /// its column while the delivery drone flies it in. The row
        /// can still shift under it (collapse below), exactly like a
        /// falling box, so the drop column/row can never go stale.</summary>
        public void InitializeHeld(int col, int r, BoxType type)
        {
            column = col;
            row = r;
            boxType = type;
            damageToPlayer = Data.fallingDamage;
            state = State.Held;
            isLanded = false;
            hasDealtDamage = false;
            targetY = GridManager.Instance.GetStackY(row);
            Collider heldCollider = GetComponent<Collider>();
            if (heldCollider != null) heldCollider.enabled = false;
            GridManager.Instance.RegisterBlock(column, row, this);
        }

        /// <summary>The drone lets go over the target column: start
        /// the ordinary fall from wherever the grip held the box
        /// (the spawner places it exactly at spawn height first).</summary>
        public void ReleaseHeld()
        {
            if (state != State.Held) return;
            state = State.Falling;
            isLanded = false;
            hasDealtDamage = false;
            fallStartY = transform.position.y;
            warnedTick = false;
            targetY = GridManager.Instance.GetStackY(row);
            Collider col = GetComponent<Collider>();
            if (col != null) col.enabled = true;
            GridManager.Instance.RegisterBlock(column, row, this);
        }

        void OnEnable(){ BlockRegistry.Register(this); GameEvents.RaiseBlockSpawned(this); }
        void OnDisable(){ BlockRegistry.Unregister(this); GameEvents.RaiseBlockRemoved(this); }
        void Start()
        {
            foreach (Transform child in transform)
                if (child.name.StartsWith("BoxVisual")) visual = child;
        }

        void Update()
        {
            switch (state)
            {
                case State.Held:
                    break; // the delivery drone moves the transform
                case State.Falling:
                    transform.position += Vector3.down * fallSpeed * Time.deltaTime;
                    MaybeWarningTick();
                    if (transform.position.y <= targetY)
                    {
                        Vector3 pos = transform.position;
                        pos.y = targetY;
                        transform.position = pos;
                        isLanded = true;
                        landedAge = 0f;
                        state = State.Landed;
                        GridManager.Instance.RegisterBlock(column, row, this);
                        // Thud by weight + near-miss (real falls only; the
                        // director ignores one-row collapse settles).
                        FeelDirector.Ensure().OnBoxLanded(this, fallStartY - targetY);
                        GridManager.Instance.CheckFullRows();
                    }
                    break;

                case State.Launched:
                    launchAge += Time.deltaTime;
                    launchVelocity += Vector3.down * 14f * Time.deltaTime;
                    transform.position += launchVelocity * Time.deltaTime;
                    if (visual != null) visual.Rotate(0f, 0f, -420f * Time.deltaTime);
                    if (launchAge > 3f || Mathf.Abs(transform.position.x) > 12f
                        || transform.position.y < -2f)
                        Destroy(gameObject);
                    break;

                case State.Landed:
                    landedAge += Time.deltaTime;
                    if (landedAge > 27f && visual != null) { float s=1f+Mathf.Sin(Time.time*14f)*0.04f; visual.localScale=new Vector3(s,s,s); }
                    if (landedAge >= 30f) { BlockFallEffects.FloatingText(transform.position+Vector3.up*0.8f,"CLEARED",new Color(0.7f,0.9f,1f),0.8f); BreakBlock(false); }
                    break;
                case State.Sliding:
                    slideT += Time.deltaTime / 0.22f;
                    float t = Mathf.Clamp01(slideT);
                    transform.position = Vector3.Lerp(slideFrom, slideTo,
                        t * t * (3f - 2f * t)); // smoothstep
                    if (t >= 1f) { state = State.Landed; isLanded = true; }
                    break;
            }
        }

        // ---------- grid callbacks ----------

        /// <summary>A block below was removed: drop one row.</summary>
        public void OnRowShifted(int newRow, float newTargetY)
        {
            row = newRow;
            targetY = newTargetY;
            if (state == State.Sliding) slideTo.y = newTargetY;
            if (state == State.Landed)
            {
                state = State.Falling;
                isLanded = false;
                hasDealtDamage = false;
                fallStartY = transform.position.y;
                warnedTick = false;
            }
        }

        /// <summary>Pushed sideways into another column.</summary>
        public void OnPushed(int newColumn, int newRow, float targetX, float newTargetY)
        {
            column = newColumn;
            row = newRow;
            targetY = newTargetY;
            slideFrom = transform.position;
            slideTo = new Vector3(targetX, newTargetY, transform.position.z);
            slideT = 0f;
            state = State.Sliding;
            isLanded = false;
        }

        // ---------- removal paths ----------

        void RemoveFromGrid()
        {
            if (GridManager.Instance != null)
                GridManager.Instance.RemoveBlockAndCollapse(this);
        }

        public void BreakBlock(bool awardScore)
        {
            if (state == State.Gone) return;
            state = State.Gone;
            RemoveFromGrid();
            BlockFallEffects.HeadbuttBurst(transform.position);
            BlockFallEffects.LandingDust(transform.position);
            if (awardScore)
            {
                AudioManager.SfxAt(SfxId.BlockBreak, transform.position, 0.95f);
                CameraShake.AddTrauma(0.10f); // on top of the headbutt shake
                HitStop.Freeze(0.07f, 0.05f);
                int pts = ComboTracker.Ensure().RegisterAndApply(5, transform.position);
                GameManager.Ensure().AddScore(pts, transform.position);
                BlockFallEffects.FloatingText(transform.position + Vector3.up * 0.8f,
                    "+" + pts, new Color(1f, 0.85f, 0.25f), 1f);
            }
            Destroy(gameObject);
        }

        /// <summary>PlayerInteractor lifts this landed box into carry:
        /// leave the grid (column above collapses via RemoveFromGrid,
        /// though only stack-tops are liftable so nothing is above) and
        /// despawn; the carried visual replaces it. False if not landed
        /// (falling/sliding/launched boxes keep their own catch path).</summary>
        public bool ConsumeForPickup()
        {
            if (state != State.Landed) return false;
            state = State.Gone;
            isLanded = false;
            RemoveFromGrid();
            Destroy(gameObject);
            return true;
        }

        public void Launch(Vector3 velocity)
        {
            if (state == State.Gone || state == State.Launched
                || state == State.Held) return;
            RemoveFromGrid();
            state = State.Launched;
            isLanded = false;
            launchVelocity = velocity;
            launchAge = 0f;
            Collider col = GetComponent<Collider>();
            if (col != null) col.enabled = false;
            BoxFallAnimator anim = GetComponent<BoxFallAnimator>();
            if (anim != null) anim.PlayLand(); // kills telegraph/speed lines
        }

        // ---------- contact decision ----------

        void OnTriggerEnter(Collider other)
        {
            if (state == State.Gone || state == State.Launched
                || state == State.Sliding || state == State.Held) return;
            if (!other.CompareTag("Player")) return;

            Collider myCol = GetComponent<Collider>();
            float blockBottom = myCol != null ? myCol.bounds.min.y : transform.position.y - 0.44f;
            float playerCenter = other.bounds.center.y;
            float playerTop = other.bounds.max.y;
            if (blockBottom < playerCenter) return; // sideways brush: nothing

            Rigidbody rb = other.GetComponent<Rigidbody>();
            float playerVelY = rb != null ? rb.linearVelocity.y : 0f;
            PlayerController controller = other.GetComponent<PlayerController>();
            bool grounded = controller != null && controller.IsGrounded;
            SorterAnimator animator = other.GetComponent<SorterAnimator>();
            PlayerHealth health = other.GetComponent<PlayerHealth>();
            PlayerStatus status = other.GetComponent<PlayerStatus>();
            PlayerInteractor interactor = other.GetComponent<PlayerInteractor>();
            BoxTypeData data = Data;

            // HEADBUTT: player rising, hat meets the underside.
            if (playerVelY > 1.2f && blockBottom > playerTop - 0.55f)
            {
                if (animator != null) animator.PlayHeadbutt();
                ComboTracker.Ensure().CountHeadbutt();
                AudioManager.SfxAt(SfxId.HeadbuttBonk, transform.position, 1f);
                CameraShake.AddTrauma(0.28f);
                HitStop.Freeze(0.045f, 0.05f);
                PlayerInputReader.RumbleNow(0.35f, 0.60f, 0.12f);
                BlockFallEffects.HeadbuttBurst(
                    new Vector3(transform.position.x, blockBottom, transform.position.z - 0.2f));
                float input = controller != null ? controller.HorizontalInput : 0f;
                float dir = Mathf.Abs(input) > 0.2f ? Mathf.Sign(input)
                    : (transform.position.x >= other.transform.position.x ? 1f : -1f);

                if (data.headbuttSelfDamage > 0 && health != null)
                    health.TakeDamage(data.headbuttSelfDamage);

                if (data.headbutt == HeadbuttResult.Break)
                {
                    BreakBlock(true);
                }
                else
                {
                    int pts = ComboTracker.Ensure().RegisterAndApply(3, transform.position);
                    GameManager.Ensure().AddScore(pts, transform.position);
                    BlockFallEffects.FloatingText(transform.position + Vector3.up * 0.8f,
                        "+" + pts, new Color(1f, 0.85f, 0.25f), 0.9f);
                    Launch(new Vector3(dir * 6.5f, 8.5f, 0f));
                    // Bullet-cam highlight (cooldown-gated in the director).
                    CameraDirector.HeadbuttLaunch(transform);
                }
                if (rb != null)
                {
                    Vector3 v = rb.linearVelocity;
                    v.y = Mathf.Min(v.y, -1.5f); // bonk recoil
                    rb.linearVelocity = v;
                }
                return;
            }

            if (state != State.Falling) return; // landed: no contact hurt/catch (proximity + lift handle it)

            // CATCH: grounded, not already carrying. Useful/Light safe;
            // hazards catchable for Gears but bite while carried;
            // Heavy Iron cannot be caught (stun + full damage below).
            bool catchable = boxType != BoxType.HeavyIron && (!data.isHazard || (readerActiveCatch(other)));
            // Holding Catch is an active snatch: it also works mid-hop
            // (rising slower than a full jump), not only while grounded.
            PlayerInputReader reader = other.GetComponent<PlayerInputReader>();
            bool activeCatch = reader != null && reader.CatchHeld && playerVelY < 2.5f;
            bool canCatch = grounded ? playerVelY < 1f : activeCatch;
            if (catchable && canCatch
                && interactor != null && !interactor.IsCarrying)
            {
                if (interactor.TryCatch(boxType))
                {
                    state = State.Gone;
                    RemoveFromGrid();
                    Destroy(gameObject);
                    return;
                }
            }

            // DAMAGE: it lands on the Sorter.
            if (hasDealtDamage) return;
            hasDealtDamage = true;
            if (data.fallingDamage > 0 && health != null)
                health.TakeDamage(data.fallingDamage);
            if (status != null) status.ApplyCatchEffect(boxType);
            if (data.fallingDamage == 0 && interactor != null && interactor.IsCarrying)
                BlockFallEffects.FloatingText(transform.position + Vector3.up * 0.8f,
                    "HANDS FULL!", new Color(1f, 0.8f, 0.4f), 0.8f);
        }
        bool readerActiveCatch(Collider other){ PlayerInputReader r=other.GetComponent<PlayerInputReader>(); return r!=null && r.CatchHeld; }
        void OnTriggerStay(Collider other){ if(state==State.Falling && !hasDealtDamage) OnTriggerEnter(other); }
        /// <summary>One quiet tick as a real fall nears the player's column,
        /// timed with the telegraph turning red. Collapse settles skip it.</summary>
        void MaybeWarningTick()
        {
            if (warnedTick) return;
            if (fallStartY - targetY < 1.8f) return;          // not a real fall
            if (transform.position.y - targetY > 1.6f) return; // not imminent yet
            warnedTick = true;
            if (cachedPlayer == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) cachedPlayer = p.transform;
            }
            if (cachedPlayer == null) return;
            float dx = Mathf.Abs(cachedPlayer.position.x - transform.position.x);
            if (dx > 2.4f) return; // only tick for boxes threatening the Sorter
            AudioManager.SfxAt(SfxId.WarningTick, transform.position,
                               Mathf.Lerp(0.85f, 0.35f, dx / 2.4f), 1f);
        }
    }
}
