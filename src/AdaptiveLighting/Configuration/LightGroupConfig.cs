namespace Adaptive.Settings;

/// <summary>Lamps inside one room lit by their own motion sensors, apart from the rest of the room.</summary>
public class LightGroupConfig
{
	/// <summary><c>group_001</c>. Issued once, never edited.</summary>
	public string? Id { get; set; }

	public string? Name { get; set; }

	public List<string> Lights { get; set; } = [];

	public List<string> MotionSensors { get; set; } = [];
}
