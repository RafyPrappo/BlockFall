using UnityEngine;

namespace BlockFall.Environment
{

    [RequireComponent(typeof(Camera))]
    public class CameraFitter : MonoBehaviour
    {
        [Header("Design Rect (world units)")]
        public float designWidth = 18.0f; // arena fills width (was 20.8 spacious, 16.85 before)
        public float designHeight = 10.125f; // 18.0 x 10.125 = exact 16:9

        [Header("Camera Focus Point")]
        public Vector2 focusPoint = new Vector2(0f, 4.8125f); // view y -0.25..9.87: floor lip + drone/conveyor headroom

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
