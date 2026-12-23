using UnityEngine;

/// <summary>
/// Shared helper: creates simple coloured materials in code so the character,
/// boxes and effects need no material assets in the project.
/// Uses URP Lit when available, falls back to Standard.
/// </summary>
public static class BlockFallMaterials
{
    public static Material Make(Color color, float smoothness = 0.25f)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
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
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return mat;
    }
}
