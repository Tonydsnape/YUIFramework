using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using YooAsset;
using YooAsset.Editor;

namespace YUIFramework.Tests
{
    public sealed class GameContentCollectorTests
    {
        [Test]
        public void OptionalPrefabsHaveDistinctAddressesAndBundles()
        {
            var setting = BundleCollectorSettingData.Setting;
            var package = setting.GetPackage("GameContent");
            Assert.That(package.EnableAddressable, Is.True);

            var assets = setting.BeginCollect("GameContent", false, false).CollectAssets
                .Where(asset => asset.CollectorType == ECollectorType.MainAssetCollector).ToArray();
            var addresses = assets.Select(asset => asset.Address).ToArray();
            CollectionAssert.IsSubsetOf(new[]
            {
                "Shop", "Season_Pass", "Popup_AD_Remove", "Popup_Subscribe",
                "Daily_Bonus_7day", "Popup_Reward_Get", "GrayboxArena"
            }, addresses);
            Assert.That(addresses.Distinct().Count(), Is.EqualTo(addresses.Length));
            Assert.That(assets.Select(asset => asset.BundleName).Distinct().Count(), Is.EqualTo(assets.Length));
        }

        [Test, Explicit("Builds real asset bundles and requires the active platform build support.")]
        public void OptionalPrefabsBuildWithYooAsset()
        {
            var root = Path.Combine(Path.GetTempPath(), "yui-build-" + Guid.NewGuid().ToString("N"));
            try
            {
                var parameters = new LegacyBuildParameters
                {
                    BuildOutputRoot = Path.GetFullPath(root),
                    BundledFileRoot = Path.GetFullPath(Path.Combine(root, "bundled")),
                    BuildTarget = EditorUserBuildSettings.activeBuildTarget,
                    PackageName = "GameContent",
                    PackageVersion = "1.0.0",
                    BuildPipeline = nameof(LegacyBuildPipeline),
                    BuildBundleType = (int)EBundleType.AssetBundle,
                    VerifyBuildingResult = true,
                    CompressOption = ECompressOption.LZ4,
                    BundledCopyOption = EBundledCopyOption.None,
                    UseAssetDependencyDB = false,
                    EnableSharePackRule = true
                };
                var result = new LegacyBuildPipeline().Run(parameters, true);
                Assert.That(result.Success, Is.True, result.FailedTask + ": " + result.ErrorInfo);
                var reportFiles = Directory.GetFiles(result.OutputPackageDirectory, "*.report");
                Assert.That(reportFiles, Has.Length.EqualTo(1));
                var report = BuildReport.Deserialize(File.ReadAllText(reportFiles[0]));
                Assert.That(report.Summary.BuildPackageName, Is.EqualTo("GameContent"));
                CollectionAssert.IsSubsetOf(new[]
                {
                    "Shop", "Season_Pass", "Popup_AD_Remove", "Popup_Subscribe",
                    "Daily_Bonus_7day", "Popup_Reward_Get", "GrayboxArena"
                }, report.AssetInfos.Select(asset => asset.Address).ToArray());
                const string textureRoot = "Assets/Art/UI/GUIPro/Sprite/Component/UI_Etc/";
                var shop = report.AssetInfos.Single(asset => asset.Address == "Shop");
                var pass = report.AssetInfos.Single(asset => asset.Address == "Season_Pass");
                var statusTexture = textureRoot + "Status_Frame_Light.png";
                var matchingBundles = report.BundleInfos
                    .Where(bundle => bundle.BundleContents.Any(asset => asset.AssetPath == statusTexture))
                    .ToArray();
                Assert.That(matchingBundles, Has.Length.EqualTo(1), "Shared status texture should not be duplicated.");
                var sharedBundle = matchingBundles[0];
                Assert.That(sharedBundle.BundleContents.Count(asset => asset.AssetPath.StartsWith(textureRoot, StringComparison.Ordinal)),
                    Is.GreaterThan(1), "Referenced status sprites should share their own bundle.");
                CollectionAssert.Contains(shop.DependBundles, sharedBundle.BundleName);
                CollectionAssert.Contains(pass.DependBundles, sharedBundle.BundleName);
                Assert.That(sharedBundle.BundleName, Is.Not.EqualTo(shop.MainBundleName));
                Assert.That(sharedBundle.BundleName, Is.Not.EqualTo(pass.MainBundleName));
                Assert.That(report.AssetInfos.Any(asset => asset.AssetPath.StartsWith(textureRoot, StringComparison.Ordinal)),
                    Is.False, "Dependency sprites must not become directly addressable assets.");
                TestContext.WriteLine("Shared status bundle: {0}, size: {1} bytes, assets: {2}",
                    sharedBundle.BundleName, sharedBundle.FileSize, sharedBundle.BundleContents.Count);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
