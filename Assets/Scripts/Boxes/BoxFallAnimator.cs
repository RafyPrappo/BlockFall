using BlockFall.Character;
using BlockFall.Effects;
using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Boxes
{

    /// <summary>
    /// Falling animation for a block: release wobble that settles upright,
    /// optional speed lines, a warning telegraph at the landing cell that
    /// closes in as the block falls, and squash + dust on landing.
    ///
    /// Attach to a block GameObject (next to the existing Block script).
    /// It finds the visual child built by BoxVisualBuilder ("BoxVisual_*");
    /// if there is none it animates this transform's first child instead.
    /// It never moves the block itself — Block.cs still owns the fall.
    ///
    /// Automatic mode: if a Block component is present, landing is detected
    /// from Block.isLanded and the target height from GridManager.
    /// Manual mode: call BeginFall(landingWorldPos) then PlayLand().
    /// </summary>
    public class BoxFallAnimator : MonoBehaviour
    {
        [Header("Wobble")]
        public float wobbleDegrees = 14f;
        public float wobbleSpeed = 9f;
        public float settleTime = 0.9f;      // wobble decays over this long

        [Header("Extras")]
        public bool showSpeedLines = true;
        public bool showWarningShadow = true;

        Transform visual;
        Vector3 visualBaseScale = Vector3.one;
        Block block;
        Collider blockCollider;
        WarningTelegraph warning;
        Transform speedLineL;
        Transform speedLineR;

        float fallAge;
        float startY;
        float targetY;
        bool falling;
        bool landed;
        float landT = -1f;                   // squash timer
        const float LandDuration = 0.32f;

        void Awake()
        {
            block = GetComponent<Block>();
            blockCollider = GetComponent<Collider>();
            visual = FindVisual();
            if (visual != null) visualBaseScale = visual.localScale;
        }

        Transform FindVisual()
        {
            foreach (Transform child in transform)
            {
                if (child.name.StartsWith("BoxVisual")) return child;
            }
            return transform.childCount > 0 ? transform.GetChild(0) : transform;
        }

        void Start()
        {
            // Visual may have been built after this component was added.
            if (visual == transform)
            {
                visual = FindVisual();
                if (visual != null) visualBaseScale = visual.localScale;
            }
            startY = transform.position.y;
            targetY = startY - 5f; // fallback until GridManager/manual value known
            falling = true;
            if (showSpeedLines) BuildSpeedLines();
            if (showWarningShadow)
            {
                Vector3 landing = new Vector3(transform.position.x, ResolveTargetY(), 0.25f);
                warning = BlockFallEffects.CreateWarningShadow(landing);
            }
        }

        float ResolveTargetY()
        {
            if (block != null && GridManager.Instance != null)
                return GridManager.Instance.GetStackY(block.row);
            return targetY;
        }

        /// <summary>Manual mode: tell the animator where the block will land.</summary>
        public void BeginFall(Vector3 landingWorldPos)
        {
            startY = transform.position.y;
            targetY = landingWorldPos.y;
            fallAge = 0f;
            falling = true;
            landed = false;
            if (warning != null)
                warning.transform.position = new Vector3(landingWorldPos.x, landingWorldPos.y, 0.25f);
        }

        /// <summary>Play the landing squash + dust. Safe to call once.</summary>
        public void PlayLand()
        {
            if (landed) return;
            landed = true;
            falling = false;
            landT = 0f;
            if (visual != null) visual.localRotation = Quaternion.identity;
            SetSpeedLinesVisible(false);
            if (warning != null) { Destroy(warning.gameObject); warning = null; }
            Vector3 dustPos = transform.position + new Vector3(0f, -0.30f, -0.2f);
            BlockFallEffects.LandingDust(dustPos);
        }

        void Update()
        {
            float dt = Time.deltaTime;

            // Re-arm: a landed block that starts moving again (collapse after
            // a removal below it, or a sideways push) falls/slides anew, so
            // the telegraph and wobble must come back. A launched block also
            // clears isLanded, but Launch disables its collider - skip those.
            if (landed && block != null && !block.isLanded
                && (blockCollider == null || blockCollider.enabled))
            {
                landed = false;
                falling = true;
                fallAge = 0f;
                startY = transform.position.y;
                landT = -1f;
                if (visual != null) visual.localScale = visualBaseScale;
                if (showWarningShadow && warning == null)
                {
                    Vector3 landing = new Vector3(transform.position.x, ResolveTargetY(), 0.25f);
                    warning = BlockFallEffects.CreateWarningShadow(landing);
                }
            }

            // Automatic landing detection from the existing Block script.
            if (!landed && block != null && block.isLanded) PlayLand();

            if (falling && !landed)
            {
                fallAge += dt;
                float totalDrop = Mathf.Max(0.01f, startY - ResolveTargetY());
                float progress = Mathf.Clamp01((startY - transform.position.y) / totalDrop);

                // Wobble: strong at release, settles upright, gone before impact.
                float decay = Mathf.Clamp01(1f - fallAge / settleTime) * (1f - progress * progress);
                float wobble = Mathf.Sin(fallAge * wobbleSpeed) * wobbleDegrees * decay;
                if (visual != null)
                    visual.localRotation = Quaternion.Euler(0f, 0f, wobble);

                // Speed lines flicker while falling fast.
                if (speedLineL != null)
                {
                    bool show = progress > 0.15f && progress < 0.95f;
                    SetSpeedLinesVisible(show);
                    if (show)
                    {
                        float flicker = 0.7f + Mathf.PingPong(Time.time * 9f, 0.6f);
                        speedLineL.localScale = new Vector3(0.035f, 0.55f * flicker, 0.02f);
                        speedLineR.localScale = new Vector3(0.035f, 0.55f * (1.3f - flicker * 0.5f), 0.02f);
                    }
                }

                if (warning != null)
                {
                    // Keep the telegraph glued to the landing cell of this column.
                    Vector3 wp = warning.transform.position;
                    wp.x = transform.position.x;
                    wp.y = ResolveTargetY();
                    warning.transform.position = wp;
                    warning.SetProgress(progress);
                }
            }

            if (landT >= 0f && visual != null)
            {
                landT += dt;
                float t = landT / LandDuration;
                if (t >= 1f)
                {
                    landT = -1f;
                    visual.localScale = visualBaseScale;
                }
                else
                {
                    // Squash down, bulge out, spring back with a small overshoot.
                    float squash = Mathf.Sin(t * Mathf.PI) * (1f - t * 0.4f);
                    visual.localScale = new Vector3(
                        visualBaseScale.x * (1f + 0.18f * squash),
                        visualBaseScale.y * (1f - 0.26f * squash),
                        visualBaseScale.z * (1f + 0.10f * squash));
                }
            }
        }

        void BuildSpeedLines()
        {
            Material mat = BlockFallMaterials.MakeTransparent(new Color(1f, 1f, 1f, 0.55f));
            speedLineL = MakeLine("SpeedLineL", -0.42f, mat);
            speedLineR = MakeLine("SpeedLineR", 0.42f, mat);
            SetSpeedLinesVisible(false);
        }

        Transform MakeLine(string name, float x, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(x, 0.55f, 0.1f);
            go.transform.localScale = new Vector3(0.035f, 0.55f, 0.02f);
            Collider col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Destroy(col); }
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        void SetSpeedLinesVisible(bool visible)
        {
            if (speedLineL != null) speedLineL.gameObject.SetActive(visible);
            if (speedLineR != null) speedLineR.gameObject.SetActive(visible);
        }

        void OnDestroy()
        {
            if (warning != null) Destroy(warning.gameObject);
        }
    }
}
