using Adaptive.Engine;

using AdaptiveLighting.Configuration;

namespace AdaptiveLighting.Web.Presentation;

/// <summary>Where one kind of entity in a room comes from.</summary>
public enum SensorChoice
{
	None,
	Detected,
	Specific
}

public sealed partial class RoomPageModel
{
	// Specific with nothing picked yet stores the same as Detected, so the page holds the choice until a pick lands.
	private bool _lightsSpecific;
	private bool _motionSpecific;
	private bool _luxSpecific;

	/// <summary>Where the room's lamps come from; a room always has lamps, so never <see cref="SensorChoice.None"/>.</summary>
	public SensorChoice LightsChoice =>
		Area?.Lights is { Count: > 0 } || _lightsSpecific ? SensorChoice.Specific : SensorChoice.Detected;

	/// <summary>Where the room's motion sensors come from.</summary>
	public SensorChoice MotionChoice =>
		Area?.NoMotionSensors == true ? SensorChoice.None
		: Area?.MotionSensors is { Count: > 0 } || _motionSpecific ? SensorChoice.Specific
		: SensorChoice.Detected;

	/// <summary>Where the room's light-level sensor comes from.</summary>
	public SensorChoice LuxChoice =>
		Area?.NoLuxSensor == true ? SensorChoice.None
		: Area?.LuxSensor is { Length: > 0 } || _luxSpecific ? SensorChoice.Specific
		: SensorChoice.Detected;

	/// <summary>Whether any kind is on Specific, which is when the pickers' scope is worth offering.</summary>
	public bool AnySpecific =>
		LightsChoice is SensorChoice.Specific || MotionChoice is SensorChoice.Specific || LuxChoice is SensorChoice.Specific;

	/// <summary>Lamps left out of discovery by hand.</summary>
	public IReadOnlyList<string> LeftOutLights => [.. Excluded.Where(IsLamp)];

	/// <summary>Motion sensors left out of discovery by hand: everything left out that is neither a lamp nor a light-level sensor.</summary>
	public IReadOnlyList<string> LeftOutMotion => [.. Excluded.Where(entityId => !IsLamp(entityId) && !IsLightLevel(entityId))];

	/// <summary>Light-level sensors left out of discovery by hand.</summary>
	public IReadOnlyList<string> LeftOutLux => [.. Excluded.Where(IsLightLevel)];

	private void ForgetSensorChoices() => _lightsSpecific = _motionSpecific = _luxSpecific = false;

	private static bool IsLamp(string entityId) => entityId.HasDomain("light");

	private static bool IsLightLevel(string entityId) => entityId.HasDomain("sensor");

	/// <summary>Sets where the lamps come from. Specific starts from what the room uses now.</summary>
	public Task SetLightsChoice(SensorChoice choice)
	{
		if (Area is not { } room || choice == LightsChoice || choice is SensorChoice.None)
			return Task.CompletedTask;

		_lightsSpecific = choice is SensorChoice.Specific;
		room.Lights = _lightsSpecific && Resolved?.Lights is { Count: > 0 } found ? [.. found] : null;

		return MarkDirty();
	}

	/// <summary>Sets where the motion sensors come from. Specific starts from what the room uses now.</summary>
	public Task SetMotionChoice(SensorChoice choice)
	{
		if (Area is not { } room || choice == MotionChoice)
			return Task.CompletedTask;

		_motionSpecific = choice is SensorChoice.Specific;
		room.NoMotionSensors = choice is SensorChoice.None ? true : null;
		room.MotionSensors = _motionSpecific && Resolved?.MotionSensors is { Count: > 0 } found ? [.. found] : null;

		return MarkDirty();
	}

	/// <summary>Sets where the light-level sensor comes from. Specific starts from the first one the room uses now.</summary>
	public Task SetLuxChoice(SensorChoice choice)
	{
		if (Area is not { } room || choice == LuxChoice)
			return Task.CompletedTask;

		_luxSpecific = choice is SensorChoice.Specific;
		room.NoLuxSensor = choice is SensorChoice.None ? true : null;
		room.LuxSensor = _luxSpecific ? Resolved?.LuxSensors.FirstOrDefault() : null;

		return MarkDirty();
	}
}
