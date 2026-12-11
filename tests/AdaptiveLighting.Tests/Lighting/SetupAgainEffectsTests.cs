using System.Collections;
using System.Reflection;

using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;

using Microsoft.Extensions.Logging.Abstractions;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>The lists the "set up again" confirmation shows, held against what the rebuild really does.</summary>
[TestClass]
public sealed class SetupAgainEffectsTests
{
	private static IReadOnlyList<PropertyInfo> RoomProperties { get; } =
	[.. typeof(AreaConfig)
		.GetProperties(BindingFlags.Public | BindingFlags.Instance)
		.Where(property => property.CanWrite)
		.Where(property => property.Name is not (nameof(AreaConfig.AreaId) or nameof(AreaConfig.Id)))];

	private static IEnumerable<SetupAgainEffect> Every => SetupAgainEffects.Reset.Concat(SetupAgainEffects.Unchanged);

	[TestMethod]
	public void Every_Line_Names_Real_Properties_And_No_Property_Is_Named_Twice()
	{
		HashSet<string> known = new(RoomProperties.Select(property => property.Name), StringComparer.Ordinal);
		List<string> named = [.. Every.SelectMany(effect => effect.RoomFields)];

		CollectionAssert.IsSubsetOf(named, known.ToList(), "a line names a property the model does not have");
		Assert.AreEqual(named.Count, named.Distinct(StringComparer.Ordinal).Count(), "one property on two lines");
		Assert.AreEqual(1, Every.Count(effect => effect.CoversTheRest));
		Assert.IsTrue(SetupAgainEffects.Reset.Single(effect => effect.CoversTheRest).RoomFields.Count == 0);
	}

	// Fails when Apply starts keeping a property listed as reset, or stops keeping one listed as unchanged.
	[TestMethod]
	public void A_Rebuild_Resets_And_Keeps_Exactly_What_The_Lists_Say()
	{
		AreaConfig before = new() { AreaId = "stue" };

		foreach (PropertyInfo property in RoomProperties)
			property.SetValue(before, Filled(property.PropertyType));

		AdaptiveLightingConfig config = Document(before);
		AreaSetupService.Apply(config, PlanFor(config, "stue"));
		AreaConfig after = config.Areas.Single();

		HashSet<string> kept = new(SetupAgainEffects.Unchanged.SelectMany(effect => effect.RoomFields), StringComparer.Ordinal);

		// 'stue' names no role, so nothing is guessed back in and a reset property reads null.
		foreach (PropertyInfo property in RoomProperties)
		{
			if (kept.Contains(property.Name))
				Assert.AreEqual(property.GetValue(before), property.GetValue(after), $"{property.Name} is listed as unchanged");
			else
				Assert.IsNull(property.GetValue(after), $"{property.Name} is listed as reset");
		}
	}

	[TestMethod]
	public void A_Rebuild_Leaves_Lamp_Minimums_Unticked_Rooms_Periods_And_The_House_Alone()
	{
		AreaConfig unticked = new() { AreaId = "gang", Name = "Hall", VacancyTimeoutSeconds = 900 };
		AdaptiveLightingConfig config = Document(new AreaConfig { AreaId = "stue", Name = "Lounge" }, unticked);
		config.Lamps = new Dictionary<string, LampConfig> { ["light.stue_tak"] = new LampConfig { MinimumPct = 12 } };

		Dictionary<string, LampConfig> lamps = config.Lamps;
		List<TimePeriodConfig> periods = config.Periods;
		GlobalConfig global = config.Global;
		AreaSettings defaults = config.Defaults;
		string periodsText = LightingConfigDocument.Serialize(new AdaptiveLightingConfig { Periods = periods, Global = global, Defaults = defaults });

		AreaSetupService.Apply(config, PlanFor(config, "stue"));

		Assert.IsNull(config.Areas[0].Name, "the ticked room was rebuilt");
		Assert.AreSame(lamps, config.Lamps);
		Assert.AreEqual(12d, config.Lamps["light.stue_tak"].MinimumPct);
		Assert.AreSame(unticked, config.Areas[1]);
		Assert.AreEqual("Hall", unticked.Name);
		Assert.AreSame(periods, config.Periods);
		Assert.AreSame(global, config.Global);
		Assert.AreSame(defaults, config.Defaults);
		Assert.AreEqual(periodsText,
			LightingConfigDocument.Serialize(new AdaptiveLightingConfig { Periods = periods, Global = global, Defaults = defaults }));
	}

	private static AdaptiveLightingConfig Document(params AreaConfig[] areas) => new()
	{
		Periods = [new TimePeriodConfig { Id = "day", Name = "day", Start = "06:00", BrightnessPct = 80, ColorTempKelvin = 3500 }],
		Areas = [.. areas]
	};

	private static SetupPlan PlanFor(AdaptiveLightingConfig config, params string[] ticked)
	{
		FakeHaContext ha = new();
		FakeAreaRegistry registry = new();

		foreach (string areaId in config.Areas.Select(area => area.AreaId!))
		{
			ha.SetState($"light.{areaId}_tak", "off");
			registry.Areas[areaId] = [$"light.{areaId}_tak"];
		}

		AreaEntityResolver resolver = new(ha, registry, new GlobalConfig(), NullLogger.Instance);
		return AreaSetupService.Plan(config, registry, resolver, ticked);
	}

	/// <summary>Any non-null value of the type; a shape nothing here can fill throws instead of being skipped.</summary>
	private static object Filled(Type declared)
	{
		Type type = Nullable.GetUnderlyingType(declared) ?? declared;

		if (type == typeof(string))
			return "light.one";

		if (type.IsEnum)
			return Enum.GetValues(type).GetValue(0)!;

		if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
		{
			IList list = (IList)Activator.CreateInstance(type)!;
			Type element = type.GetGenericArguments()[0];
			list.Add(element == typeof(string) ? "light.one" : Activator.CreateInstance(element));
			return list;
		}

		return Convert.ChangeType(1, type, System.Globalization.CultureInfo.InvariantCulture);
	}
}
