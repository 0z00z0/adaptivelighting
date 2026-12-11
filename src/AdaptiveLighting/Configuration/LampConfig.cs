namespace AdaptiveLighting.Configuration;

/// <summary>What belongs to one physical lamp, whichever room or group reaches it.</summary>
public class LampConfig
{
	/// <summary>The lowest brightness, 1 to 100 %, the engine sends this lamp while it is on; <c>null</c> for none.</summary>
	public double? MinimumPct { get; set; }
}
