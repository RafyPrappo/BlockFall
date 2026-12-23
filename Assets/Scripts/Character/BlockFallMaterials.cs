using System.Collections.Generic;
using UnityEngine;

namespace BlockFall.Character
{

    /// <summary>
    /// Shared helper: creates simple coloured materials in code so the character,
    /// boxes and effects need no material assets in the project.
    /// Everything is UNLIT with colours capped below white: flat capped
    /// colour is the art direction (fake shading is painted per-part),
    /// and nothing can blow out to white under any lighting setup.
    ///
    /// Materials are CACHED by (kind, colour, params) and shared: callers
    /// must treat returned materials as read-only (never mutate colour at
    /// runtime, or every user of that cache entry changes). The one place
    /// that animates material colour (WarningTelegraph) uses
    /// MakeTransparentUnique instead. Cached materials intentionally live
    /// for the session; the palette is small and bounded.
    /// </summary>
    public static class BlockFallMaterials
    {
        static readonly Dictionary<string, Material> Cache =
            new Dictionary<string, Material>();

        /// <summary>Darken (f&lt;1) or lighten (f&gt;1) a colour, capped
        /// below white. The fake-shading workhorse: top faces Shade(c,1.25),
        /// side/bottom faces Shade(c,0.7).</summary>
        public static Color Shade(Color c, float f)
        {
            return Clamp(new Color(c.r * f, c.g * f, c.b * f, c.a));
        }

        /// <summary>Cap every channel at 0.94 so unlit parts never blow
        /// out to pure white (the old warehouse-white bug).</summary>
        public static Color Clamp(Color c)
        {
            return new Color(Mathf.Min(c.r, 0.94f), Mathf.Min(c.g, 0.94f),
                             Mathf.Min(c.b, 0.94f), c.a);
        }

        static string Key(string kind, Color c, float a, float b, Color e)
        {
            return kind + "|" + c.r.ToString("F4") + "," + c.g.ToString("F4")
                + "," + c.b.ToString("F4") + "," + c.a.ToString("F4")
                + "|" + a.ToString("F4") + "|" + b.ToString("F4")
                + "|" + e.r.ToString("F4") + "," + e.g.ToString("F4")
                + "," + e.b.ToString("F4") + "," + e.a.ToString("F4");
        }

        public static Material Make(Color color, float smoothness = 0.25f)
        {
            string key = Key("lit", color, smoothness, 0f, Color.clear);
            Material cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            Material mat = MakeUncached(color, smoothness);
            Cache[key] = mat;
            return mat;
        }

        static Material MakeUncached(Color color, float smoothness)
        {
            // URP Unlit first: these are MeshRenderers (cubes/spheres).
            // NEVER Sprites/Default on meshes: it ignores material colour
            // there and rendered the whole warehouse white (2026-12-23);
            // 2D-Lit also whites out without correct Light2D setup.
            // Unlit tints by _BaseColor in any renderer, no lighting.
            color = Clamp(color);
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");
            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            return mat;
        }

        public static Material MakeEmissive(Color color, Color emission, float intensity = 1.5f)
        {
            string key = Key("emissive", color, 0.4f, intensity, emission);
            Material cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            // Uncached base: the emissive bake below mutates it, so it must
            // not be the shared lit material for the same colour.
            Material mat = MakeUncached(color, 0.4f);
            // 2D/Unlit shaders may have no _EmissionColor: bake the glow into
            // the base colour so emissive parts still read bright.
            Color boosted = Color.Lerp(color, emission, 0.6f) * Mathf.Min(intensity, 1.12f);
            boosted = Clamp(boosted);
            boosted.a = color.a;
            mat.color = boosted;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", boosted);
            mat.EnableKeyword("_EMISSION");
            Color e = Clamp(emission * Mathf.Min(intensity, 1.3f));
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", e);
            Cache[key] = mat;
            return mat;
        }

        public static Material MakeTransparent(Color color)
        {
            string key = Key("transparent", color, 0f, 0f, Color.clear);
            Material cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            Material mat = MakeTransparentUncached(color);
            Cache[key] = mat;
            return mat;
        }

        /// <summary>
        /// Uncached transparent material for the rare caller that animates
        /// material colour per instance (WarningTelegraph). Caller owns it.
        /// </summary>
        public static Material MakeTransparentUnique(Color color)
        {
            return MakeTransparentUncached(color);
        }

        static Material MakeTransparentUncached(Color color)
        {
            color = Clamp(color);
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");
            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            // URP transparent setup (harmless if the properties do not exist).
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // 1 = Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);     // Alpha blend
            if (mat.HasProperty("_SrcBlend"))
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return mat;
        }
    }
}
