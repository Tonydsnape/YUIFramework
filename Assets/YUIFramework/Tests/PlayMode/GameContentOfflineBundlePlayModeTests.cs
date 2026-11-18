#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using YooAsset;

namespace YUIFramework.Tests
{
    public sealed class GameContentOfflineBundlePlayModeTests
    {
        [UnityTest, Explicit("Requires the development player built with MATH_RUN_SMOKE_DIR.")]
        public IEnumerator SharedStatusSpritesSurviveOnePageUnloading()
        {
            var root = Environment.GetEnvironmentVariable("MATH_RUN_SMOKE_DIR");
            Assert.That(root, Is.Not.Null.And.Not.Empty);
            var packageRoot = Path.Combine(root, "MathRun_Data", "StreamingAssets",
                YooAssetConfiguration.GetYooFolderName(), "GameContent");
            Assert.That(Directory.Exists(packageRoot), Is.True, packageRoot);
            Assert.That(YooAssets.IsInitialized, Is.False, "This explicit test requires an isolated test run.");
            AssetHandle shop = null;
            AssetHandle pass = null;
            GameObject shopInstance = null;
            GameObject passInstance = null;
            YooAssets.Initialize();
            try
            {
                var package = YooAssets.CreatePackage("GameContent");
                var initialize = package.InitializePackageAsync(new OfflinePlayModeOptions
                {
                    BuiltinFileSystemParameters = FileSystemParameters.CreateDefaultBuiltinFileSystemParameters(packageRoot)
                });
                yield return initialize;
                Assert.That(initialize.Status, Is.EqualTo(EOperationStatus.Succeeded), initialize.Error);
                var version = package.RequestPackageVersionAsync();
                yield return version;
                Assert.That(version.Status, Is.EqualTo(EOperationStatus.Succeeded), version.Error);
                var manifest = package.LoadPackageManifestAsync(new LoadPackageManifestOptions(version.PackageVersion, 60));
                yield return manifest;
                Assert.That(manifest.Status, Is.EqualTo(EOperationStatus.Succeeded), manifest.Error);

                shop = package.LoadAssetAsync<GameObject>("Shop");
                yield return shop;
                Assert.That(shop.Status, Is.EqualTo(EOperationStatus.Succeeded), shop.Error);
                shopInstance = shop.InstantiateSync();
                pass = package.LoadAssetAsync<GameObject>("Season_Pass");
                yield return pass;
                Assert.That(pass.Status, Is.EqualTo(EOperationStatus.Succeeded), pass.Error);
                passInstance = pass.InstantiateSync();
                var status = passInstance.GetComponentsInChildren<Image>(true)
                    .FirstOrDefault(image => image.sprite && image.sprite.name == "Status_Frame_Light");
                Assert.That(status, Is.Not.Null);
                UnityEngine.Object.Destroy(shopInstance);
                shopInstance = null;
                shop.Release();
                shop = null;
                yield return null;
                var unload = package.UnloadUnusedAssetsAsync();
                yield return unload;
                Assert.That(unload.Status, Is.EqualTo(EOperationStatus.Succeeded), unload.Error);
                Assert.That(status.sprite, Is.Not.Null, "The remaining page still needs the shared bundle.");
                Assert.That(status.sprite.texture, Is.Not.Null);
            }
            finally
            {
                if (shopInstance) UnityEngine.Object.Destroy(shopInstance);
                if (passInstance) UnityEngine.Object.Destroy(passInstance);
                shop?.Release();
                pass?.Release();
                YooAssets.Destroy();
            }
        }
    }
}
#endif
