using AdaptiveLighting.Configuration;

namespace Adaptive.UI;

/// <summary>One line in what "set up again" resets or leaves alone.</summary>
// RoomFields is empty for what lives outside a room; CoversTheRest stands for every property no other line names.
public sealed record SetupAgainEffect(string Label, IReadOnlyList<string> RoomFields, bool CoversTheRest = false);

/// <summary>What a rebuild resets and what it leaves alone, shown in the confirmation and in the (i) help.</summary>
// RoomFields pin each line to the model, so a test fails when Apply starts or stops keeping one.
public static class SetupAgainEffects
{
	public static IReadOnlyList<SetupAgainEffect> Reset { get; } =
	[
		new("Chosen lamps and sensors",
		[
			nameof(AreaConfig.Lights), nameof(AreaConfig.MotionSensors), nameof(AreaConfig.NoMotionSensors),
			nameof(AreaConfig.LeadInSensors), nameof(AreaConfig.LuxSensor), nameof(AreaConfig.NoLuxSensor), nameof(AreaConfig.FollowOutdoorLux), nameof(AreaConfig.DaylightSensor)
		]),
		new("Blockers",
		[
			nameof(AreaConfig.IgnoreWhenOn), nameof(AreaConfig.IgnoreWhenOnInverted),
			nameof(AreaConfig.KeepLitWhenOn), nameof(AreaConfig.KeepLitWhenOnInverted)
		]),
		new("Scenes", [nameof(AreaConfig.SceneOnMotion), nameof(AreaConfig.SceneWhenEmpty)]),
		new("Excluded entities", [nameof(AreaConfig.ExcludeEntities)]),
		new("Room name", [nameof(AreaConfig.Name)]),
		new("Room settings", [], CoversTheRest: true)
	];

	public static IReadOnlyList<SetupAgainEffect> Unchanged { get; } =
	[
		new("Room on or off", [nameof(AreaConfig.Enabled)]),
		new("Levels per period and lamp", [nameof(AreaConfig.Levels), nameof(AreaConfig.LightLevels)]),
		new("Light groups", [nameof(AreaConfig.Groups)]),
		new("Lamp minimums", []),
		new("Unticked rooms", []),
		new("Periods and house settings", [])
	];
}
