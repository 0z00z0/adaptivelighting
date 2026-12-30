using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

namespace AdaptiveLighting.Engine;

/// <summary>Finds the batteries Home Assistant adds to a motion sensor's device after the rooms were built.</summary>
// One per house: a listener on every state change costs that change once per listener.
internal static class BatteryListener
{
	public static IDisposable Listen(
		IHaContext ha,
		IAreaRegistry registry,
		IReadOnlyDictionary<string, List<AreaController>> roomsByMotionSensor,
		ILogger logger) =>
		ha.StateAllChanges()
			.Where(change => AreaEntityResolver.CouldBeBattery(change.New))
			.SubscribeSafe((StateChange change) =>
			{
				// Read on every report: a new entity's state can arrive before its registry entry names the device.
				if (change.EntityId() is not { } battery || registry.DeviceOf(battery) is not { } device)
					return;

				foreach (AreaController room in registry.EntitiesOnDevice(device)
					.SelectMany(entity => roomsByMotionSensor.GetValueOrDefault(entity) ?? [])
					.Distinct())
					room.OnPossibleBattery(battery);
			}, logger);
}
