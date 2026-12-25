using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// One-click WebGL2 release optimizer following Unity 6 optimize-web guidelines.
/// Menu: Tools > F1 Hyderabad > Apply WebGL Release Settings
/// </summary>
public static class WebOptimizer
{
    [MenuItem("Tools/F1 Hyderabad/Apply WebGL Release Settings")]
    public static void ApplyWebReleaseSettings()
    {
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.stripEngineCode = true;
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        Application.targetFrameRate = -1;

        AssetDatabase.SaveAssets();
        Debug.Log("[WebOptimizer] Applied WebGL2 release settings: Brotli, DecompressionFallback=false, StripEngineCode=true, ManagedStripping=Medium, Exceptions=ExplicitlyThrownOnly, targetFrameRate=-1.");
    }
}
