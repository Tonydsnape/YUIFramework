#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using YUIFramework.Bootstrap;
using YUIFramework.Bootstrap.YooAsset;

namespace YUIFramework.Tests
{
    public sealed class GameContentBootstrapPlayModeTests
    {
        [UnityTest]
        public IEnumerator BootstrapLoadsAndReleasesOptionalPrefab() => UniTask.ToCoroutine(async () =>
        {
            var entry = new LoadEntry();
            var runner = new BootstrapRunner(new YooAssetBootstrapBackend(), entry);
            try
            {
                var profile = new BootstrapProfile(
                    BootstrapMode.EditorSimulate,
                    new[] { new BootstrapPackageProfile("GameContent") },
                    "com.example.mathrun", "test", "1.0.0", null, null);
                var result = await runner.RunAsync(profile);
                Assert.That(result.IsSuccess, Is.True,
                    result.ErrorCode + ": " + result.Failure?.Operation);
                Assert.That(entry.Loaded, Is.True);
            }
            finally
            {
                try
                {
                    if (entry.Composition != null)
                        await entry.Composition.ShutdownResourceServiceAsync();
                }
                finally
                {
                    await runner.ShutdownAsync();
                }
            }
        });

        [UnityTest]
        public IEnumerator FailedEntryReleasesLoadedInstanceAndCanRestart() => UniTask.ToCoroutine(async () =>
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var entry = new FailureRecoveryEntry(attempt == 0);
                var runner = new BootstrapRunner(new YooAssetBootstrapBackend(), entry);
                try
                {
                    var profile = new BootstrapProfile(
                        BootstrapMode.EditorSimulate,
                        new[] { new BootstrapPackageProfile("GameContent") },
                        "com.example.mathrun", "test", "1.0.0", null, null);
                    var result = await runner.RunAsync(profile);
                    Assert.That(entry.Instance, Is.Not.Null, "The arena should load before testing recovery.");
                    if (attempt == 0)
                    {
                        Assert.That(result.IsSuccess, Is.False);
                        Assert.That(result.ErrorCode, Is.EqualTo(BootstrapErrorCode.EnterGameFailed));
                        Assert.That(result.Failure.Operation, Is.EqualTo("enter-game"));
                    }
                    else
                        Assert.That(result.IsSuccess, Is.True, result.ErrorCode.ToString());
                }
                finally
                {
                    try
                    {
                        entry.Instance?.Release();
                        if (entry.Composition != null)
                        {
                            await entry.Composition.ShutdownResourceServiceAsync();
                            var snapshot = entry.Composition.ResourceService.GetDiagnostics();
                            Assert.That(snapshot.IsShutDown, Is.True);
                            Assert.That(snapshot.TotalLeases, Is.Zero);
                            Assert.That(snapshot.LoadingEntryCount, Is.Zero);
                            Assert.That(snapshot.IsNativeBalanced, Is.True, snapshot.ToString());
                        }
                    }
                    finally
                    {
                        await runner.ShutdownAsync();
                    }
                }
                await UniTask.Yield();
                Assert.That(entry.Instance.IsReleased, Is.True);
                Assert.That(!entry.Arena, Is.True, "Released arena instance should be destroyed.");
            }
        });

        private sealed class FailureRecoveryEntry : IBootstrapGameEntry
        {
            private readonly bool _fail;
            public YooAssetBootstrapComposition Composition { get; private set; }
            public IUIInstanceLease Instance { get; private set; }
            public GameObject Arena { get; private set; }

            public FailureRecoveryEntry(bool fail) => _fail = fail;

            public async UniTask EnterAsync(BootstrapReadyContext context, CancellationToken cancellationToken)
            {
                Composition = YooAssetBootstrapComposition.Create(context);
                Instance = await Composition.ResourceService.InstantiateAsync(
                    UIResourceKey.Of<GameObject>("GrayboxArena", "GameContent"),
                    cancellationToken: cancellationToken);
                Arena = Instance.Instance;
                if (_fail)
                    await Composition.ResourceService.LoadAssetAsync<GameObject>(
                        UIResourceKey.Of<GameObject>("Missing", "MissingPackage"),
                        cancellationToken: cancellationToken);
            }
        }

        private sealed class LoadEntry : IBootstrapGameEntry
        {
            public YooAssetBootstrapComposition Composition { get; private set; }
            public bool Loaded { get; private set; }

            public async UniTask EnterAsync(BootstrapReadyContext context, CancellationToken cancellationToken)
            {
                Composition = YooAssetBootstrapComposition.Create(context);
                var shop = await Composition.ResourceService.InstantiateAsync(
                    UIResourceKey.Of<GameObject>("Shop", "GameContent"),
                    cancellationToken: cancellationToken);
                IUIInstanceLease pass = null;
                try
                {
                    pass = await Composition.ResourceService.InstantiateAsync(
                        UIResourceKey.Of<GameObject>("Season_Pass", "GameContent"),
                        cancellationToken: cancellationToken);
                    var status = pass.Instance.GetComponentsInChildren<Image>(true)
                        .FirstOrDefault(image => image.sprite && image.sprite.name == "Status_Frame_Light");
                    Assert.That(status, Is.Not.Null, "Pass should load the shared status sprite.");
                    shop.Release();
                    Composition.ResourceService.TrimUnused();
                    await UniTask.Yield();
                    Assert.That(shop.IsReleased, Is.True);
                    Assert.That(status.sprite, Is.Not.Null, "Releasing Shop must not invalidate the pass sprite.");
                    Loaded = true;
                }
                finally
                {
                    shop.Release();
                    pass?.Release();
                }
                Assert.That(pass.IsReleased, Is.True);
                Composition.ResourceService.TrimUnused();
            }
        }
    }
}
#endif
