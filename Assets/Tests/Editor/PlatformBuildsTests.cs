using NUnit.Framework;
using UnityEditor;

/// <summary>Unity shares one scripting backend between the desktop platforms: the build script picks one per platform</summary>
public class PlatformBuildsTests
{
    [TestCase(BuildTarget.StandaloneWindows64, ScriptingImplementation.IL2CPP)]
    [TestCase(BuildTarget.StandaloneOSX, ScriptingImplementation.Mono2x)]
    [TestCase(BuildTarget.StandaloneLinux64, ScriptingImplementation.Mono2x)]
    public void EachPlatform_BuildsWithItsOwnBackend(BuildTarget target, ScriptingImplementation backend)
    {
        Assert.AreEqual(backend, PlatformBuilds.BackendFor(target));
    }
}
