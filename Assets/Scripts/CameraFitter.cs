using UnityEngine;

namespace BlockFall.Environment
{

    [RequireComponent(typeof(Camera))]
    public class CameraFitter : MonoBehaviour
    {
        [Header("Design Rect (world units)")]
        public float designWidth = 20.8f; // spacious framing (was 16.85)
        public float designHeight = 11.7f; // 20.8 x 11.7 = exact 16:9

        [Header("Camera Focus Point")]
        public Vector2 focusPoint = new Vector2(0f, 5.35f); // view y -0.5..11.2: floor lip + skylight headroom

        private Camera cam;
        private int lastW, lastH;

        void Awake()
        {
            cam = GetComponent<Camera>();
            cam.orthographic = true;
            cam.backgroundColor = new Color(0.10f, 0.13f, 0.19f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            Apply();
        }

        void Update()
        {
            // Re-apply if window is resized (Editor) or rotated (device)
            if (Screen.width != lastW || Screen.height != lastH)
                Apply();
        }

        void Apply()
        {
            lastW = Screen.width;
            lastH = Screen.height;

            float screenAspect = (float)Screen.width / Screen.height;

            // Ortho size = half the visible vertical world units
            float sizeFromHeight = designHeight / 2f;
            float sizeFromWidth  = designWidth / (2f * screenAspect);

            // Take the larger so BOTH dimensions are guaranteed visible
            cam.orthographicSize = Mathf.Max(sizeFromHeight, sizeFromWidth);

            transform.position = new Vector3(focusPoint.x, focusPoint.y, -10f);
        }
    }
}
