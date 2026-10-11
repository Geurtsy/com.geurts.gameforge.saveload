using System;
using System.IO;
using System.Linq;
using Geurts.GameForge.God.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Explicit batch build entry for the isolated Git-resolved fixture; never runs during consumer package import.</summary>
public static class SaveLoadPlayerBuild
{
    /// <summary>Uses God's actual bootstrap setup, adds a private probe to its content scene and builds a Windows x64 Mono player.</summary>
    public static void Build()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        if (!string.Equals(root, @"C:\Dev\SLTest", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("This private validation builder refuses any other project.");
        var foundation = CommandmentsIntegration.InspectLocalFoundation(); if (!foundation.Ready) throw new InvalidOperationException(foundation.Reason);
        BuildForgeSetup.SetupScenesAsync().GetAwaiter().GetResult();
        var scene = EditorSceneManager.OpenScene(BuildForgeSetup.DevelopmentScenePath, OpenSceneMode.Single);
        var probes = scene.GetRootGameObjects().Where(value => value.name == "GO_SaveLoad_PlayerProbe").ToArray();
        if (probes.Any(value => !value.GetComponent<SaveLoadPlayerProbe>())) throw new InvalidOperationException("An unexpected object occupies the private probe name; inspect it before building.");
        // This exact fixture owns these probe objects. Repeated builds retain one and remove only duplicate private probes.
        var probe = probes.Length == 0 ? new GameObject("GO_SaveLoad_PlayerProbe").AddComponent<SaveLoadPlayerProbe>() : probes[0].GetComponent<SaveLoadPlayerProbe>();
        probe.enabled = true;
        foreach (var duplicate in probes.Skip(1)) UnityEngine.Object.DestroyImmediate(duplicate);
        EditorSceneManager.MarkSceneDirty(scene); if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Probe scene was not saved.");
        PlayerSettings.companyName = "GeurtsValidation"; PlayerSettings.productName = "SaveLoad400";
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        PlayerSettings.SetApiCompatibilityLevel(NamedBuildTarget.Standalone, ApiCompatibilityLevel.NET_Standard);
        string output = Path.Combine(root, "Builds", "WinMono", "SaveLoadProbe.exe"); Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { BuildForgeSetup.BootScenePath, BuildForgeSetup.DevelopmentScenePath }, locationPathName = output, target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
        File.WriteAllText(Path.Combine(root, "Evidence", "WindowsBuild.json"), JsonUtility.ToJson(new BuildReceipt { success = report.summary.result == BuildResult.Succeeded, errors = report.summary.totalErrors, warnings = report.summary.totalWarnings, unityVersion = Application.unityVersion }, true));
        if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Windows build failed: " + report.summary.result);
    }
    [Serializable] private sealed class BuildReceipt { public bool success; public int errors, warnings; public string unityVersion; }
}
