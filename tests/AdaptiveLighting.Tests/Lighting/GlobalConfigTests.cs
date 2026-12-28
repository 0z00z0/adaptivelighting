using AdaptiveLighting.Configuration;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>The computed views on <see cref="GlobalConfig"/>: the effective motion device classes.</summary>
[TestClass]
public sealed class GlobalConfigTests
{
	[TestMethod]
	public void EffectiveMotionDeviceClasses_UsesTheConfiguredListWhenPresent()
	{
		GlobalConfig configured = new GlobalConfig { MotionDeviceClasses = ["motion", "vibration"] };
		CollectionAssert.AreEqual(new[] { "motion", "vibration" }, configured.EffectiveMotionDeviceClasses.ToList());
	}

	[TestMethod]
	public void EffectiveMotionDeviceClasses_FallsBackToTheBuiltInSetWhenEmpty()
	{
		GlobalConfig empty = new GlobalConfig { MotionDeviceClasses = [] };
		CollectionAssert.AreEqual(GlobalConfig.DefaultMotionDeviceClasses.ToList(), empty.EffectiveMotionDeviceClasses.ToList());
	}
}
