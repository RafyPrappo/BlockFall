using UnityEngine;
namespace BlockFall.Gameplay
{
    /// <summary>Console-grade graphics tiers. No Bloom/Vignette/FXAA/TAA
    /// (Arrafy rule); MSAA + colour-only post via URP asset settings.</summary>
    public class GraphicsSettingsManager : MonoBehaviour
    {
        public enum Tier { Low, Medium, High }
        public Tier tier = Tier.High;
        void Awake(){ Apply(tier); }
        public void Apply(Tier t)
        {
            tier=t;
            QualitySettings.antiAliasing = t==Tier.High?4:(t==Tier.Medium?2:0);
            QualitySettings.vSyncCount = 1;
            QualitySettings.shadowDistance = t==Tier.Low?0f:30f;
            QualitySettings.pixelLightCount = t==Tier.High?4:2;
            Application.targetFrameRate = 60;
            // Ambient gradient: night steel, never pure black.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f,0.20f,0.30f);
            RenderSettings.ambientEquatorColor = new Color(0.13f,0.16f,0.24f);
            RenderSettings.ambientGroundColor = new Color(0.08f,0.09f,0.14f);
        }
    }
}
