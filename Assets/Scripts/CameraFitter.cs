using UnityEngine;

namespace BlockFall.Environment
{

    [RequireComponent(typeof(Camera))]
    public class CameraFitter : MonoBehaviour
    {
        [Header("Design Rect (world units)")]
        public float designWidth = 15.2f; // arena fills frame, no dead margins (x +/-7.6)
        public float designHeight = 8.55f; // exact 16:9

        [Header("Camera Focus Point")]
        public Vector2 focusPoint = new Vector2(0f, 4.2f); // view y -0.075..8.475: floor at bottom edge, drone headroom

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

            // Pillarbox/letterbox to exact 16:9 design rect: arena
            // fills frame, bars instead of empty void on wide screens.
            float targetAspect = designWidth / designHeight;
            if (screenAspect > targetAspect)
            {
                float w = targetAspect / screenAspect;
                cam.rect = new Rect((1f - w) / 2f, 0f, w, 1f);
            }
            else
            {
                float h = screenAspect / targetAspect;
                cam.rect = new Rect(0f, (1f - h) / 2f, 1f, h);
            }
            cam.orthographicSize = designHeight / 2f;

            transform.position = new Vector3(focusPoint.x, focusPoint.y, -10f);
        }
    }
}
