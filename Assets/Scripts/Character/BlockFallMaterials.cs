using UnityEngine;

/// <summary>
/// Shared helper: creates simple coloured materials in code so the character,
/// boxes and effects need no material assets in the project.
/// Project uses Renderer2D, so materials must use the 2D lit shader
/// (URP Lit would be invisible); falls back to URP Unlit, then Standard.
/// </summary>
public static class BlockFallMaterials
{
    public static Material Make(Color color, float smoothness = 0.25f)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/2D/Mesh2D-Lit-Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Standard");
        Material mat = new Material(shader);
        mat.color = color;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        return mat;
    }

    public static Material MakeEmissive(Color color, Color emission, float intensity = 1.5f)
    {
        Material mat = Make(color, 0.4f);
        // 2D/Unlit shaders may have no _EmissionColor: bake the glow into
        // the base colour so emissive parts still read bright.
        Color boosted = Color.Lerp(color, emission, 0.6f) * Mathf.Min(intensity, 1.4f);
        boosted.a = color.a;
        mat.color = boosted;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", boosted);
        mat.EnableKeyword("_EMISSION");
        Color e = emission * intensity;
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", e);
        return mat;
    }

    public static Material MakeTransparent(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        Material mat = new Material(shader);
        mat.color = color;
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
