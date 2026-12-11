using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using AdaptiveLighting.Tests.Common;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>The planned line on a room tile: what the engine would put on the room at each period start ahead.</summary>
[TestClass]
public sealed class RoomPlanTests
{
	private const string Light = "light.rom";
	private const string Motion = "binary_sensor.rom";
	private const string Select = "input_select.husmodus";

	private static OrchestratorFixture Start(PeriodSelectConfig? periodSelect = null)
	{
		AdaptiveLightingConfig config = new()
		{
			Global = new GlobalConfig
			{
				SmoothTransitions = false,
				PeriodSelect = periodSelect,
				HouseMode = new HouseModeConfig
				{
					Entity = Select,
					Options =
					[
						new() { Value = "Normal", Kind = ModeKind.Normal },
						new() { Value = "Sover", Kind = ModeKind.Sleep, ClampPeriodId = "night" }
					]
				}
			},
			Periods =
			[
				new TimePeriodConfig { Id = "evening", Name = "evening", Start = "18:00", BrightnessPct = 70, ColorTempKelvin = 2700 },
				new TimePeriodConfig { Id = "late", Name = "late", Start = "22:00", BrightnessPct = 60, ColorTempKelvin = 2400, SetsModeId = "Sover" },
				new TimePeriodConfig { Id = "night", Name = "night", Start = "23:30", BrightnessPct = 15, ColorTempKelvin = 2200 }
			],
			Areas = [new AreaConfig { Id = "rom", Name = "Rom", Lights = [Light], MotionSensors = [Motion], RespectSleepMode = true }]
		};

		return new AreaTestBuilder()
			.States(ha =>
			{
				ha.SetState(Light, "off", new() { ["supported_color_modes"] = new List<string> { "color_temp" } });
				ha.SetState(Motion, "off");
				ha.SetState(Select, "Normal");
				ha.SetState("input_select.tid", "Kveld");
			})
			.StartOrchestrator(config);
	}

	[TestMethod]
	public void A_Period_That_Puts_The_House_To_Sleep_Caps_The_Planned_Level_From_Its_Start()
	{
		OrchestratorFixture t = Start();

		RoomPlan plan = t.Room.Plan(AreaTestBuilder.StartsAt.AddHours(6));

		CollectionAssert.AreEqual(new[] { Light }, plan.Lamps.ToArray());
		Assert.IsNotNull(plan.Ahead);
		Assert.AreEqual(AreaTestBuilder.StartsAt, plan.Ahead[0].At, "the first step is the period in force now");
		Assert.AreEqual(70, plan.Ahead[0].BrightnessPct, 0.5);
		Assert.AreEqual(15, plan.Ahead[1].BrightnessPct, 0.5, "22:00 sets Sover, so the room is held to the night's 15 %, not the period's 60 %");
		Assert.AreEqual(2400, plan.Ahead[1].ColorTempKelvin);
	}

	[TestMethod]
	public void Nothing_Is_Planned_Ahead_Where_The_Dropdown_Picks_The_Period()
	{
		OrchestratorFixture t = Start(new PeriodSelectConfig
		{
			Entity = "input_select.tid",
			Authority = PeriodAuthority.HomeAssistant,
			Options = [new PeriodSelectOptionConfig { Value = "Kveld", PeriodId = "evening" }]
		});

		RoomPlan plan = t.Room.Plan(AreaTestBuilder.StartsAt.AddHours(6));

		Assert.IsNull(plan.Ahead, "the dropdown can move at any moment, so no line ahead is drawn");
		Assert.AreEqual(1, plan.Lamps.Count, "the past is still drawn from the lamps");
	}
}
