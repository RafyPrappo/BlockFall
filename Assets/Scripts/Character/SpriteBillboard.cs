using UnityEngine;

namespace BlockFall.Character
{
    /// <summary>
    /// Generated-sprite billboard replacing the primitive character rigs.
    /// Frames live in Assets/Resources/Sprites/&lt;Folder&gt;/&lt;prefix&gt;_NN.png
    /// (transparent PNGs sliced from generated sprite sheets). One quad,
    /// texture swapped per frame, aspect preserved, feet anchored.
    /// Sorter frames: idle 0-3, run 4-11, jump 12-16, headbutt 17-20,
    /// carry 21-24. Companion frames: idle/wave 0-3.
    /// Falls back to invisible (primitive rig stays visible) if the
    /// textures are missing, so a bad import can never blank a character.
    /// </summary>
    public class SpriteBillboard : MonoBehaviour
    {
        Texture2D[] frames;
        Material mat;
        Transform quad;
        float height;
        float feetY;
        int current = -1;
        public bool Ready { get; private set; }

        public static SpriteBillboard Create(Transform parent, string folder,
            string prefix, int count, float height, float feetY, float z,
            int sortingOrder)
        {
            var go = new GameObject("SpriteBillboard");
            go.transform.SetParent(parent, false);
            var bb = go.AddComponent<SpriteBillboard>();
            bb.height = height;
            bb.feetY = feetY;
            bb.frames = new Texture2D[count];
            for (int i = 0; i < count; i++)
                bb.frames[i] = Resources.Load<Texture2D>(
                    "Sprites/" + folder + "/" + prefix + "_" + i.ToString("00"));
            if (bb.frames[0] == null) { Destroy(go); return null; }

            var quadGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quadGo.name = "SpriteQuad";
            quadGo.transform.SetParent(go.transform, false);
            Collider col = quadGo.GetComponent<Collider>();
            if (col != null) Destroy(col);
            bb.quad = quadGo.transform;
            bb.mat = BlockFallMaterials.MakeTransparentUnique(new Color(0.93f, 0.89f, 0.85f)); // warm-dim: sit in scene light, not pasted
            if (bb.mat.HasProperty("_Cull")) bb.mat.SetFloat("_Cull", 0f);
            if (bb.mat.HasProperty("_Cutoff")) bb.mat.SetFloat("_Cutoff", 0.35f);
            bb.mat.EnableKeyword("_ALPHATEST_ON");
            Renderer r = quadGo.GetComponent<Renderer>();
            r.sharedMaterial = bb.mat;
            r.sortingOrder = sortingOrder;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.transform.localPosition = new Vector3(0f, 0f, z);
            bb.Ready = true;
            bb.SetFrame(0, 1f);
            return bb;
        }

        public void SetFrame(int index, float facing)
        {
            if (!Ready || frames == null || frames.Length == 0) return;
            index = Mathf.Clamp(index, 0, frames.Length - 1);
            Texture2D tex = frames[index];
            if (tex == null) return;
            if (index != current)
            {
                current = index;
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
                mat.mainTexture = tex;
            }
            // Aspect locked to frame 0: all frames share one canvas,
            // so per-frame aspect changes can never stretch/thin-fat.
            Texture2D refTex = frames[0] != null ? frames[0] : tex;
            float aspect = (float)refTex.width / Mathf.Max(1, refTex.height);
            float w = height * aspect;
            quad.localScale = new Vector3(w * Mathf.Sign(facing == 0f ? 1f : facing),
                height, 1f);
            quad.localPosition = new Vector3(0f, feetY + height * 0.5f, 0f);
        }

        public void SetTint(Color tint)
        {
            if (mat == null) return;
            mat.color = tint;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
        }
    }
}

namespace BlockFall.Companions
{
    using BlockFall.Character;

    /// <summary>Idle/wave frame cycle + gentle bob for companion billboards.</summary>
    public class CompanionSpriteIdle : MonoBehaviour
    {
        SpriteBillboard bb;
        float phase;
        Vector3 basePos;

        void Awake()
        {
            bb = GetComponent<SpriteBillboard>();
            phase = Random.Range(0f, 10f);
            basePos = transform.localPosition;
        }

        void Update()
        {
            if (bb == null) return;
            float t = Time.time + phase;
            int frame = (int)(t * 1.4f) % 4;
            bb.SetFrame(frame, 1f);
            Vector3 p = basePos;
            p.y += Mathf.Abs(Mathf.Sin(t * 2.2f)) * 0.05f;
            transform.localPosition = p;
        }
    }
}
