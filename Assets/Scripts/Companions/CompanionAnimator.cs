using UnityEngine;
using BlockFall.Boxes;
using BlockFall.Effects;
using BlockFall.Gameplay;

namespace BlockFall.Companions
{
    /// <summary>
    /// Procedural animation for Rusty and Bolts — no Animator Controller,
    /// no clips. Poses whichever builder is on the same object
    /// (ICompanionVisual) the same way SorterAnimator poses the Sorter.
    ///
    /// Automatic: idle bob/breathe, blink, pupil look-at toward the player
    /// (and up at the carried box), anticipation bounce when the player is
    /// carrying a box meant for this companion, chest gear spin / gauge
    /// needle wiggle, antenna wobble and bulb pulse.
    /// Triggers (called by CompanionBase):
    ///   PlayExcited()  - correct delivery: hop, arm wave, brows up
    ///   PlayWrong()    - wrong delivery: head shake, brows down
    ///   PlayHurt(dir)  - recoil away from the hit, eye X, red flash
    ///   SetOffline(b)  - slump: head droop, eye dark, colours drain,
    ///                    occasional spark from the antenna
    ///   PlayReboot()   - shake, eye flicker + spiral, wake-up hop
    /// </summary>
    public class CompanionAnimator : MonoBehaviour
    {
        [Header("Feel")]
        public float blinkInterval = 3.4f;
        public float idleBobAmount = 0.035f;

        ICompanionVisual visual;
        CompanionBase companion;
        Transform player;
        PlayerInteractor interactor;
        float playerSearchTimer;

        // Cached rest pose (filled in Start, after the builder's Awake).
        Vector3 headBasePos;
        Vector3 pupilBasePos;
        Vector3 browLBasePos, browRBasePos;
        float browLBaseRotZ, browRBaseRotZ;
        float antennaBaseRotZ;
        bool cached;

        float phase;                 // desyncs the two companions
        float blinkTimer;
        float blinkAmount;
        bool offline;
        float offlineAmount;         // 0 awake .. 1 fully slumped (lerped)
        float sparkTimer;
        float flashAmount;
        float gearAngle;
        float hurtDir = 1f;
        bool eyeXShown;
        bool spiralShown;

        // One-shot timers: <0 = inactive, else seconds elapsed.
        float excitedT = -1f;
        float wrongT = -1f;
        float hurtT = -1f;
        float rebootT = -1f;
        const float ExcitedDuration = 0.75f;
        const float WrongDuration = 0.70f;
        const float HurtDuration = 0.60f;
        const float RebootDuration = 0.90f;

        MaterialPropertyBlock mpb;
        Color[] baseColors;

        void Awake()
        {
            visual = GetComponent<ICompanionVisual>();
            companion = GetComponent<CompanionBase>();
            mpb = new MaterialPropertyBlock();
            phase = Random.Range(0f, 10f);
            blinkTimer = blinkInterval * Random.Range(0.4f, 1.2f);
        }

        void Start()
        {
            if (visual == null || visual.Parts == null) return;
            CompanionVisualParts p = visual.Parts;
            headBasePos = p.HeadGroup.localPosition;
            pupilBasePos = p.Pupil.localPosition;
            browLBasePos = p.BrowL.localPosition;
            browRBasePos = p.BrowR.localPosition;
            browLBaseRotZ = p.BrowL.localEulerAngles.z;
            if (browLBaseRotZ > 180f) browLBaseRotZ -= 360f;
            browRBaseRotZ = p.BrowR.localEulerAngles.z;
            if (browRBaseRotZ > 180f) browRBaseRotZ -= 360f;
            antennaBaseRotZ = p.Antenna.localEulerAngles.z;
            if (antennaBaseRotZ > 180f) antennaBaseRotZ -= 360f;

            if (p.AllRenderers != null)
            {
                baseColors = new Color[p.AllRenderers.Length];
                for (int i = 0; i < baseColors.Length; i++)
                    baseColors[i] = p.AllRenderers[i].sharedMaterial != null
                        ? p.AllRenderers[i].sharedMaterial.color
                        : Color.white;
            }
            cached = true;
            FindPlayer();
        }

        void FindPlayer()
        {
            GameObject go = GameObject.FindGameObjectWithTag("Player");
            if (go == null) return;
            player = go.transform;
            interactor = go.GetComponent<PlayerInteractor>();
        }

        // ---------- public triggers ----------

        public void PlayExcited()
        {
            if (offline) return;
            excitedT = 0f;
            wrongT = -1f;
        }

        public void PlayWrong()
        {
            if (offline) return;
            wrongT = 0f;
            excitedT = -1f;
        }

        public void PlayHurt(float fromDirection)
        {
            hurtT = 0f;
            hurtDir = fromDirection == 0f ? 1f : Mathf.Sign(fromDirection);
            flashAmount = 1f;
        }

        public void SetOffline(bool isOffline)
        {
            offline = isOffline;
            if (isOffline)
            {
                excitedT = -1f;
                wrongT = -1f;
                sparkTimer = Random.Range(0.5f, 1.2f);
            }
        }

        public void PlayReboot()
        {
            rebootT = 0f;
        }

        // ---------- per-frame pose ----------

        void Update()
        {
            if (!cached || visual.Parts == null) return;
            CompanionVisualParts p = visual.Parts;
            float dt = Time.deltaTime;
            float time = Time.time + phase;

            if (player == null)
            {
                playerSearchTimer -= dt;
                if (playerSearchTimer <= 0f) { playerSearchTimer = 1f; FindPlayer(); }
            }

            excitedT = Advance(excitedT, ExcitedDuration, dt);
            wrongT = Advance(wrongT, WrongDuration, dt);
            hurtT = Advance(hurtT, HurtDuration, dt);
            rebootT = Advance(rebootT, RebootDuration, dt);
            flashAmount = Mathf.Max(0f, flashAmount - dt * 3f);
            offlineAmount = Mathf.MoveTowards(offlineAmount, offline ? 1f : 0f, dt * 2.2f);

            // Blink (only while awake and not mid-hurt/reboot).
            if (!offline && hurtT < 0f && rebootT < 0f)
            {
                blinkTimer -= dt;
                if (blinkTimer <= 0f)
                {
                    blinkTimer = blinkInterval * Random.Range(0.7f, 1.3f);
                    blinkAmount = 1f;
                }
            }
            blinkAmount = Mathf.Max(0f, blinkAmount - dt * 8f);

            // Is the player carrying a box meant for me? Get hopeful.
            bool anticipating = false;
            bool carrying = interactor != null && interactor.IsCarrying;
            if (carrying && companion != null && !offline)
            {
                bool hazard = BoxTypes.Get(interactor.CarriedType.Value).isHazard;
                anticipating = hazard == (companion.Side == CompanionSide.Right);
            }

            // ---- compose pose ----
            float awake = 1f - offlineAmount;
            float bobSpeed = anticipating ? 7f : 2.4f;
            float bobAmp = (anticipating ? idleBobAmount * 2.2f : idleBobAmount) * awake;
            float bodyY = Mathf.Abs(Mathf.Sin(time * bobSpeed)) * bobAmp;
            float bodyX = 0f;
            float squashY = 1f + Mathf.Sin(time * 2.4f) * 0.018f * awake;
            float stretchX = 1f;
            float leanZ = Mathf.Sin(time * 1.1f) * 1.6f * awake;
            float headYaw = 0f;
            float headTiltZ = Mathf.Sin(time * 0.9f) * 2.5f * awake;
            float headOffsetY = 0f;
            float armPose = anticipating ? 68f + Mathf.Sin(time * 7f) * 10f : 10f;
            float armLz = armPose;
            float armRz = -armPose;
            float browRaise = anticipating ? 0.035f : 0f;
            float browAngle = anticipating ? -10f : 0f; // negative = friendlier
            float antennaWobble = Mathf.Sin(time * 3.1f) * 4f * awake;

            if (excitedT >= 0f)
            {
                float t = excitedT / ExcitedDuration;
                float hop = Mathf.Sin(t * Mathf.PI);
                bodyY += hop * 0.30f;
                squashY *= 1f + hop * 0.10f - Mathf.Sin(t * Mathf.PI * 2f) * 0.06f;
                stretchX *= 1f - hop * 0.05f;
                float wave = Mathf.Sin(time * 20f) * 26f;
                armLz = 152f + wave;
                armRz = -152f - wave;
                headTiltZ += Mathf.Sin(time * 14f) * 6f;
                browRaise += 0.05f;
                browAngle -= 14f;
                antennaWobble += Mathf.Sin(time * 18f) * 12f;
            }

            if (wrongT >= 0f)
            {
                float t = wrongT / WrongDuration;
                float decay = 1f - t;
                headYaw = Mathf.Sin(t * Mathf.PI * 5f) * 24f * decay;
                browRaise -= 0.03f;
                browAngle += 18f;              // brows down/in: "nope"
                armLz = 38f;                   // shrug
                armRz = -38f;
                leanZ += -4f * decay;
                headOffsetY -= 0.02f * decay;
            }

            if (hurtT >= 0f)
            {
                float t = hurtT / HurtDuration;
                float k = 1f - t;
                leanZ += hurtDir * 15f * k;    // recoil away from the hit
                bodyX += Mathf.Sin(time * 55f) * 0.035f * k;
                squashY *= 1f - 0.12f * k;
                headTiltZ += -hurtDir * 10f * k;
                armLz = Mathf.Lerp(armLz, 125f, k);
                armRz = Mathf.Lerp(armRz, -125f, k);
                browAngle += 22f * k;
                antennaWobble += Mathf.Sin(time * 30f) * 16f * k;
            }

            if (rebootT >= 0f)
            {
                float t = rebootT / RebootDuration;
                bodyX += Mathf.Sin(time * 60f) * 0.03f * t;      // shake awake
                if (t > 0.78f) bodyY += Mathf.Sin((t - 0.78f) / 0.22f * Mathf.PI) * 0.16f;
                headTiltZ += Mathf.Sin(time * 24f) * 7f * (1f - t);
                antennaWobble += Mathf.Sin(time * 34f) * 14f;
            }

            // Offline slump blends over everything else.
            if (offlineAmount > 0f)
            {
                float a = offlineAmount;
                squashY = Mathf.Lerp(squashY, 0.84f, a);
                stretchX = Mathf.Lerp(stretchX, 1.07f, a);
                bodyY = Mathf.Lerp(bodyY, 0f, a);
                leanZ = Mathf.Lerp(leanZ, 5f, a);
                headOffsetY = Mathf.Lerp(headOffsetY, -0.09f, a);
                headTiltZ = Mathf.Lerp(headTiltZ, 9f, a);
                armLz = Mathf.Lerp(armLz, 4f, a);   // arms hang dead
                armRz = Mathf.Lerp(armRz, -4f, a);
                browRaise = Mathf.Lerp(browRaise, -0.04f, a);
                browAngle = Mathf.Lerp(browAngle, 12f, a);
                antennaWobble = Mathf.Lerp(antennaWobble, 16f, a); // drooped

                // Occasional spark while down.
                if (offline && a > 0.8f)
                {
                    sparkTimer -= dt;
                    if (sparkTimer <= 0f)
                    {
                        sparkTimer = Random.Range(0.7f, 1.8f);
                        if (p.AntennaTipRenderer != null)
                            BlockFallEffects.HeadbuttBurst(
                                p.AntennaTipRenderer.transform.position);
                    }
                }
            }

            // ---- apply ----
            p.Body.localPosition = new Vector3(bodyX, bodyY, 0f);
            p.Body.localScale = Vector3.one; // aspect locked: no thin/fat squash
            p.Body.localRotation = Quaternion.Euler(0f, 0f, leanZ);

            float headPitch = -19f * offlineAmount; // face droops down
            p.HeadGroup.localPosition = headBasePos + new Vector3(0f, headOffsetY, 0f);
            p.HeadGroup.localRotation = Quaternion.Euler(headPitch, headYaw, headTiltZ);

            p.ArmL.localRotation = Quaternion.Euler(0f, 0f, armLz);
            p.ArmR.localRotation = Quaternion.Euler(0f, 0f, armRz);

            p.BrowL.localPosition = browLBasePos + Vector3.up * browRaise;
            p.BrowR.localPosition = browRBasePos + Vector3.up * browRaise;
            p.BrowL.localRotation = Quaternion.Euler(0f, 0f, browLBaseRotZ - browAngle);
            p.BrowR.localRotation = Quaternion.Euler(0f, 0f, browRBaseRotZ + browAngle);

            p.Antenna.localRotation = Quaternion.Euler(0f, 0f, antennaBaseRotZ + antennaWobble);

            // Eye: blink / hurt X / offline dark / reboot flicker + spiral.
            float eyeY = 1f - blinkAmount * 0.92f;
            if (hurtT >= 0f) eyeY = Mathf.Min(eyeY, 0.25f);
            eyeY = Mathf.Lerp(eyeY, 0.06f, offlineAmount);
            if (rebootT >= 0f)
                eyeY = Mathf.Sin(time * 42f) > 0f ? 1f : 0.12f; // flickering on
            p.EyeGroup.localScale = new Vector3(1f, Mathf.Max(0.05f, eyeY), 1f);

            bool showX = hurtT >= 0f || (offline && rebootT < 0f);
            if (showX != eyeXShown) { eyeXShown = showX; p.EyeX.gameObject.SetActive(showX); }
            bool showSpiral = rebootT >= 0f;
            if (showSpiral != spiralShown)
            {
                spiralShown = showSpiral;
                p.EyeSpiral.gameObject.SetActive(showSpiral);
            }
            if (showSpiral) p.EyeSpiral.Rotate(0f, 0f, -380f * dt);

            // Pupil look-at: player, or up at the carried box.
            Vector3 pupilTarget = pupilBasePos;
            if (player != null && awake > 0.3f && hurtT < 0f)
            {
                Vector3 lookAt = player.position + Vector3.up * (carrying ? 1.85f : 1.25f);
                Vector3 dir = lookAt - p.EyeGroup.position;
                pupilTarget.x += Mathf.Clamp(dir.x * 0.028f, -0.055f, 0.055f);
                pupilTarget.y += Mathf.Clamp(dir.y * 0.022f, -0.045f, 0.05f);
            }
            p.Pupil.localPosition = Vector3.Lerp(p.Pupil.localPosition, pupilTarget, dt * 10f);

            // Chest accent: Bolts' gear spins, Rusty's gauge needle wiggles.
            if (p.AccentPivot != null)
            {
                if (p.AccentSpins)
                {
                    float speed = excitedT >= 0f ? 560f : 95f;
                    gearAngle -= speed * awake * dt;
                    p.AccentPivot.localRotation = Quaternion.Euler(0f, 0f, gearAngle);
                }
                else
                {
                    float needle = Mathf.Sin(time * 2.3f) * 20f
                                 + (excitedT >= 0f ? Mathf.Sin(time * 16f) * 30f : 0f)
                                 + (anticipating ? 24f : 0f);
                    needle = Mathf.Lerp(needle, -52f, offlineAmount); // pressure gone
                    p.AccentPivot.localRotation = Quaternion.Euler(0f, 0f, needle);
                }
            }

            ApplyColours(p, time);
        }

        static float Advance(float t, float duration, float dt)
        {
            if (t < 0f) return -1f;
            t += dt;
            return t >= duration ? -1f : t;
        }

        void ApplyColours(CompanionVisualParts p, float time)
        {
            if (p.AllRenderers == null || baseColors == null) return;
            for (int i = 0; i < p.AllRenderers.Length; i++)
            {
                Renderer r = p.AllRenderers[i];
                if (r == null) continue;
                Color c = baseColors[i];

                if (r == p.AntennaTipRenderer)
                {
                    // Bulb pulses while awake, dies offline, flares on reboot.
                    float pulse = 0.85f + Mathf.Sin(time * 4f) * 0.3f;
                    c = baseColors[i] * Mathf.Lerp(pulse, 0.18f, offlineAmount);
                    if (rebootT >= 0f) c = Color.Lerp(c, Color.white, 0.7f);
                    c.a = baseColors[i].a;
                }
                else if (offlineAmount > 0f)
                {
                    float grey = (c.r + c.g + c.b) / 3f;
                    Color drained = new Color(grey, grey, grey, c.a) * 0.55f;
                    drained.a = c.a;
                    c = Color.Lerp(c, drained, offlineAmount * 0.85f);
                }

                if (flashAmount > 0f)
                    c = Color.Lerp(c, new Color(1f, 0.25f, 0.2f), flashAmount * 0.75f);

                mpb.Clear();
                mpb.SetColor("_BaseColor", c);
                mpb.SetColor("_Color", c);
                r.SetPropertyBlock(mpb);
            }
        }
    }
}
