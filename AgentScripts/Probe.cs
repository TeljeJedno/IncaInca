using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public static class Probe
{
    public static string All()
    {
        var sb = new System.Text.StringBuilder();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var r in scene.GetRootGameObjects())
            sb.AppendLine("root: " + r.name + " active=" + r.activeSelf + " comps=" + string.Join(",", r.GetComponents<Component>().Select(c => c.GetType().Name)));

        foreach (var v in Object.FindObjectsByType<Volume>())
            sb.AppendLine("Volume: " + v.name + " global=" + v.isGlobal + " profile=" + (v.sharedProfile != null ? AssetDatabase.GetAssetPath(v.sharedProfile) : "null"));

        var light = Object.FindAnyObjectByType<Light>(FindObjectsInactive.Include);
        sb.AppendLine("light: " + light.name + " type=" + light.type + " int=" + light.intensity + " rot=" + light.transform.eulerAngles + " active=" + light.gameObject.activeSelf);

        var asset = (HDRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
        var s = asset.currentPlatformRenderPipelineSettings;
        sb.AppendLine("hdrp asset=" + asset.name + " volumetrics=" + s.supportVolumetrics + " clouds=" + s.supportVolumetricClouds + " ssr=" + s.supportSSR + " ssao=" + s.supportSSAO + " water=" + s.supportWater);
        var gp = VolumeManager.instance.globalDefaultProfile;
        sb.AppendLine("global default profile=" + (gp != null ? gp.name + " [" + string.Join(",", gp.components.Select(c => c.GetType().Name)) + "]" : "none"));
        var cam = Object.FindAnyObjectByType<Camera>();
        sb.AppendLine("cam far=" + cam.farClipPlane + " near=" + cam.nearClipPlane + " tag=" + cam.tag);
        var plane = GameObject.Find("Plane");
        sb.AppendLine("plane mat=" + plane.GetComponent<Renderer>().sharedMaterial.name + " shader=" + plane.GetComponent<Renderer>().sharedMaterial.shader.name);
        return sb.ToString();
    }
}
