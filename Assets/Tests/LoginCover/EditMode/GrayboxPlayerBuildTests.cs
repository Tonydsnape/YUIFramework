using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using YUIFramework.Editor;
using YooAsset;
using YooAsset.Editor;

public sealed class GrayboxPlayerBuildTests
{
    [Test, Explicit("Builds the login and lobby development player; set MATH_RUN_SMOKE_DIR to a new absolute directory.")]
    public void BuildLobbyDevelopmentPlayer()
    {
        var root = Environment.GetEnvironmentVariable("MATH_RUN_SMOKE_DIR");
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
            throw new InvalidOperationException("MATH_RUN_SMOKE_DIR must be an absolute path.");
        if (Directory.Exists(root) || File.Exists(root))
            throw new InvalidOperationException("The output directory must not already exist.");
        Directory.CreateDirectory(root);
        var profile = ScriptableObject.CreateInstance<UIBuildProfile>();
        profile.hideFlags = HideFlags.HideAndDontSave;
        profile.Policy = UIBuildPolicy.MinimalDemo;
        profile.Target = BuildTarget.StandaloneWindows64;
        profile.Scenes = new[] { AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/LoadScene.unity") };
        profile.CheckTextContent = false;
        profile.AuditedDemoResourcePaths = AssetDatabase.GetAllAssetPaths()
            .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) &&
                path.Contains("/Resources/") && !AssetDatabase.IsValidFolder(path)).ToArray();
        UnityEditor.Build.Reporting.BuildReport result;
        try
        {
            result = UIBuildGate.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/LoadScene.unity" },
                locationPathName = Path.Combine(root, "MathRunLobby.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            }, profile);
        }
        finally { UnityEngine.Object.DestroyImmediate(profile); }
        Assert.That(result.summary.result, Is.EqualTo(UnityEditor.Build.Reporting.BuildResult.Succeeded));
    }

    [Test]
    public void DependencyAndBundleOverlapIncludesOnlyDistinctProjectPaths()
    {
        var playerPaths = new[] { "Assets/UI/icon.png", "Assets/UI/icon.png", "Assets/OnlyPlayer.prefab", null, "Resources/unity_builtin_extra" };
        var bundlePaths = new[] { "Assets/UI/icon.png", "Assets/UI/icon.png", "Assets/OnlyBundle.prefab", "Resources/unity_builtin_extra" };

        CollectionAssert.AreEqual(new[] { "Assets/UI/icon.png" }, FindSharedProjectAssets(playerPaths, bundlePaths));
    }

    [Test, Explicit("Builds a Windows development player; set MATH_RUN_SMOKE_DIR to a new absolute directory.")]
    public void BuildOfflineDevelopmentPlayer()
    {
        var root = Environment.GetEnvironmentVariable("MATH_RUN_SMOKE_DIR");
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
            throw new InvalidOperationException("MATH_RUN_SMOKE_DIR must be an absolute path.");
        if (Directory.Exists(root) || File.Exists(root))
            throw new InvalidOperationException("The output directory must not already exist.");
        Directory.CreateDirectory(root);

        var executable = Path.Combine(root, "MathRun.exe");
        var profile = ScriptableObject.CreateInstance<UIBuildProfile>();
        profile.hideFlags = HideFlags.HideAndDontSave;
        profile.Policy = UIBuildPolicy.MinimalDemo;
        profile.Target = BuildTarget.StandaloneWindows64;
        profile.Scenes = new[] { AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/MathRunGraybox.unity") };
        profile.CheckTextContent = false;
        profile.AuditedDemoResourcePaths = AssetDatabase.GetAllAssetPaths()
            .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) &&
                path.Contains("/Resources/") && !AssetDatabase.IsValidFolder(path)).ToArray();
        var playerRoots = profile.AuditedDemoResourcePaths
            .Concat(new[] { "Assets/Scenes/MathRunGraybox.unity" })
            .Concat(PlayerSettings.GetPreloadedAssets().Where(asset => asset)
                .Select(AssetDatabase.GetAssetPath))
            .Where(path => !string.IsNullOrEmpty(path)).Distinct().ToArray();
        UnityEditor.Build.Reporting.BuildReport playerResult;
        try
        {
            playerResult = UIBuildGate.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/MathRunGraybox.unity" },
                locationPathName = executable,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            }, profile);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(profile);
        }
        Assert.That(playerResult.summary.result, Is.EqualTo(UnityEditor.Build.Reporting.BuildResult.Succeeded));
        var rootDependencies = playerRoots.ToDictionary(rootPath => rootPath,
            rootPath => new HashSet<string>(AssetDatabase.GetDependencies(rootPath, true), StringComparer.Ordinal),
            StringComparer.Ordinal);
        var playerDependencies = rootDependencies.Values.SelectMany(paths => paths).ToArray();
        Assert.That(playerDependencies.Any(path => path.StartsWith("Assets/Resources/", StringComparison.Ordinal)),
            Is.True, "Player dependency audit must include project Resources assets.");
        var bundledRoot = Path.Combine(root, "MathRun_Data", "StreamingAssets",
            YooAssetConfiguration.GetYooFolderName());
        var parameters = new LegacyBuildParameters
        {
            BuildOutputRoot = Path.Combine(root, "BundleBuild"),
            BundledFileRoot = bundledRoot,
            BuildTarget = BuildTarget.StandaloneWindows64,
            PackageName = "GameContent",
            PackageVersion = "1.0.0",
            BuildPipeline = nameof(LegacyBuildPipeline),
            BuildBundleType = (int)EBundleType.AssetBundle,
            VerifyBuildingResult = true,
            CompressOption = ECompressOption.LZ4,
            BundledCopyOption = EBundledCopyOption.OnlyCopyAll,
            UseAssetDependencyDB = false,
            EnableSharePackRule = true
        };
        var bundleResult = new LegacyBuildPipeline().Run(parameters, true);
        Assert.That(bundleResult.Success, Is.True, bundleResult.FailedTask + ": " + bundleResult.ErrorInfo);
        Assert.That(File.Exists(executable), Is.True);
        Assert.That(Directory.Exists(Path.Combine(bundledRoot, "GameContent")), Is.True);

        var reportFiles = Directory.GetFiles(bundleResult.OutputPackageDirectory, "*.report");
        Assert.That(reportFiles, Has.Length.EqualTo(1));
        var bundleReport = YooAsset.Editor.BuildReport.Deserialize(File.ReadAllText(reportFiles[0]));
        var bundlePaths = bundleReport.BundleInfos.SelectMany(bundle => bundle.BundleContents)
            .Select(asset => asset.AssetPath).ToArray();
        Assert.That(bundlePaths.Any(path => path != null && path.StartsWith("Assets/GameContent/UI/", StringComparison.Ordinal)),
            Is.True, "Bundle build report must include GameContent UI assets for the overlap audit.");
        var sharedPaths = FindSharedProjectAssets(playerDependencies, bundlePaths);
        var overlapReport = Path.Combine(root, "PlayerBundlePotentialOverlap.txt");
        var overlapLines = sharedPaths.SelectMany(path => new[] { path }.Concat(rootDependencies
            .Where(entry => entry.Value.Contains(path)).Select(entry => "  <- " + entry.Key)
            .OrderBy(owner => owner, StringComparer.Ordinal)));
        File.WriteAllLines(overlapReport, overlapLines);
        TestContext.WriteLine("Potential overlap between Player roots/dependencies and GameContent bundles: {0}", sharedPaths.Length);
        TestContext.WriteLine("Potential overlap report: {0}", overlapReport);
    }

    private static string[] FindSharedProjectAssets(IEnumerable<string> playerPaths, IEnumerable<string> bundlePaths)
    {
        return playerPaths.Where(path => path != null && path.StartsWith("Assets/", StringComparison.Ordinal))
            .Intersect(bundlePaths, StringComparer.Ordinal)
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
    }
}
