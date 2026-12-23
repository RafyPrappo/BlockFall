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
        float facingSign = 1f;
        float bobY;
        float squashX = 1f, squashY = 1f;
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

            // Manual quad: CreatePrimitive(Quad) adds a MeshCollider
            // whose deferred Destroy still trips the concave-collider
            // error under the Player Rigidbody. Never create one.
            var quadGo = new GameObject("SpriteQuad");
            quadGo.transform.SetParent(go.transform, false);
            quadGo.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            quadGo.AddComponent<MeshRenderer>();
            bb.quad = quadGo.transform;
            bb.BuildContactShadow();
            bb.mat = BlockFallMaterials.MakeTransparentUnique(Color.white); // neutral: no dim, no colour cast
            if (bb.mat.HasProperty("_Cull")) bb.mat.SetFloat("_Cull", 0f);
            if (bb.mat.HasProperty("_Cutoff")) bb.mat.SetFloat("_Cutoff", 0.5f);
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

        static Mesh quadMesh;
        static Mesh QuadMesh()
        {
            if (quadMesh != null) return quadMesh;
            quadMesh = new Mesh { name = "BF_SpriteQuad" };
            quadMesh.vertices = new[] {
                new Vector3(-.5f,-.5f,0), new Vector3(.5f,-.5f,0),
                new Vector3(-.5f,.5f,0), new Vector3(.5f,.5f,0) };
            quadMesh.uv = new[] {
                new Vector2(0,0), new Vector2(1,0),
                new Vector2(0,1), new Vector2(1,1) };
            quadMesh.triangles = new[] { 0,2,1, 2,3,1 };
            quadMesh.RecalculateNormals(); quadMesh.RecalculateBounds();
            return quadMesh;
        }
        static Texture2D shadowTex;
        void BuildContactShadow()
        {
            if (shadowTex == null)
            {
                shadowTex = new Texture2D(64,64);
                for(int y=0;y<64;y++) for(int x=0;x<64;x++){
                    float dx=(x-31.5f)/31.5f, dy=(y-31.5f)/31.5f;
                    float a=Mathf.Clamp01(1f-(dx*dx+dy*dy));
                    shadowTex.SetPixel(x,y,new Color(0,0,0,a*a*0.55f)); }
                shadowTex.Apply();
            }
            var s=new GameObject("ContactShadow");
            s.transform.SetParent(transform,false);
            s.AddComponent<MeshFilter>().sharedMesh=QuadMesh();
            var r=s.AddComponent<MeshRenderer>();
            var m=BlockFallMaterials.MakeTransparentUnique(Color.white);
            if(m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap",shadowTex);
            if(m.HasProperty("_MainTex")) m.SetTexture("_MainTex",shadowTex);
            m.mainTexture=shadowTex; r.sharedMaterial=m;
            r.sortingOrder=59; r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            s.transform.localScale=new Vector3(height*0.42f,height*0.07f,1f);
            s.transform.localPosition=new Vector3(0.06f,feetY+0.03f,0.02f);
        }
        // Pelvis bob applied to the quad only, never the root, so
        // the contact shadow stays planted (Gemini Phase 1).
        public void SetBob(float y) { bobY = y; }

        /// <summary>Intentional squash/stretch (jump/land), feet
        /// anchored. Distinct from the aspect guard, which only
        /// cancels accidental parent scale.</summary>
        public void SetSquash(float x, float y)
        {
            squashX = Mathf.Clamp(x, 0.6f, 1.5f);
            squashY = Mathf.Clamp(y, 0.6f, 1.5f);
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
            facingSign = Mathf.Sign(facing == 0f ? 1f : facing);
            float w = height * aspect;
            quad.localScale = new Vector3(w * facingSign * squashX,
                                          height * squashY, 1f);
            quad.localPosition = new Vector3(0f,
                feetY + height * squashY * 0.5f + bobY, 0f);
        }

        // World-aspect guard: parent squash/stretch or non-uniform
        // scale can never thin/fat the sprite.
        void LateUpdate()
        {
            if (!Ready || quad == null || frames[0] == null) return;
            Vector3 lossy = transform.lossyScale;
            float aspect = (float)frames[0].width / Mathf.Max(1, frames[0].height);
            float w = height * aspect / Mathf.Max(0.001f, Mathf.Abs(lossy.x));
            float h = height / Mathf.Max(0.001f, Mathf.Abs(lossy.y));
            quad.localScale = new Vector3(w * facingSign * squashX,
                                          h * squashY, 1f);
            quad.localPosition = new Vector3(0f,
                (feetY + height * squashY * 0.5f + bobY)
                / Mathf.Max(0.001f, Mathf.Abs(lossy.y)), 0f);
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
