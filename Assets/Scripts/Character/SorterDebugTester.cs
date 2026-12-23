using BlockFall.Effects;
using UnityEngine;

namespace BlockFall.Character
{

    /// <summary>
    /// Editor/development-only keys to preview the Sorter animations and effects
    /// before real gameplay code triggers them. Attach to the Player.
    ///   H = headbutt (+ burst)   C = toggle carry pose   J = hurt (+ burst)
    ///   V = deliver toss (+ sparkle)   P = pickup sparkle + "+10" popup
    /// Body is editor-only (#if UNITY_EDITOR): the component is an
    /// inert shell in any build, so debug keys can never ship.
    /// </summary>
    public class SorterDebugTester : MonoBehaviour
    {
    #if UNITY_EDITOR
        SorterAnimator animator;
        bool carrying;

        void Awake()
        {
            animator = GetComponent<SorterAnimator>();
        }

        void Update()
        {
            if (animator == null) animator = GetComponent<SorterAnimator>();
            if (animator == null) return;

            Vector3 headPos = transform.position + Vector3.up * 0.95f;

            if (UnityEngine.Input.GetKeyDown(KeyCode.H))
            {
                animator.PlayHeadbutt();
                BlockFallEffects.HeadbuttBurst(headPos + Vector3.up * 0.25f);
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.C))
            {
                carrying = !carrying;
                animator.SetCarrying(carrying);
                if (carrying) BlockFallEffects.PickupSparkle(headPos);
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.J))
            {
                animator.PlayHurt();
                BlockFallEffects.HurtBurst(transform.position + Vector3.up * 0.4f);
                BlockFallEffects.FloatingText(headPos, "-1", new Color(1f, 0.35f, 0.3f));
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.V))
            {
                carrying = false;
                animator.PlayDeliver();
                BlockFallEffects.DeliverSparkle(transform.position + new Vector3(1.2f, 0.3f, 0f));
                BlockFallEffects.FloatingText(headPos, "+10", new Color(0.45f, 1f, 0.55f));
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.P))
            {
                BlockFallEffects.PickupSparkle(headPos);
                BlockFallEffects.FloatingText(headPos, "CAUGHT!", new Color(1f, 0.9f, 0.4f), 0.8f);
            }
        }
    #endif
    }
}
