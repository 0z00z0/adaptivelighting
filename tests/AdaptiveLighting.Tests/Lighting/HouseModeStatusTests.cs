using AdaptiveLighting.Configuration;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>The house-mode line under "Set by", and the table that decides which settings a kind uses.</summary>
[TestClass]
public sealed class HouseModeStatusTests
{
	private static readonly DateTimeOffset Now = new(2026, 12, 11, 20, 0, 0, TimeSpan.FromHours(1));

	// +01:00 in winter, +02:00 in summer; named so a run in UTC reads the same.
	private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone(
		"Test/Summer",
		TimeSpan.FromHours(1),
		"Test/Summer",
		"Test/Summer",
		"Test/Summer-Summer",
		[
			TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
				new DateTime(2000, 1, 1),
				DateTime.MaxValue.Date,
				TimeSpan.FromHours(1),
				TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday),
				TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 5, DayOfWeek.Sunday))
		]);

	private static HouseModeConfig House(params HouseModeOptionConfig[] options) => new()
	{
		Entity = "input_select.husmodus",
		Options = [new HouseModeOptionConfig { Value = "Hjemme", Kind = ModeKind.Normal }, .. options]
	};

	private static HouseModeStatus Status(HouseModeConfig house, string value, ForcedMode? forced = null, SelectWrite? write = null, IReadOnlyList<TimePeriodConfig>? periods = null) =>
		HouseModeStatus.Of(house, periods ?? [], value, Now.AddMinutes(-30), forced, "Bedside", Now.AddHours(-2), write, Now, Zone)!;

	[TestMethod]
	public void A_Mode_Nothing_Can_End_Is_Flagged()
	{
		HouseModeStatus status = Status(House(new HouseModeOptionConfig { Value = "Borte", Kind = ModeKind.Away }), "Borte");

		Assert.IsTrue(status.Stuck);
		Assert.AreEqual("set in Home Assistant", status.SetBy);
		Assert.AreEqual("since 19:30", status.Since);
	}

	[TestMethod]
	public void A_Movement_Reset_Or_A_Switching_Period_Clears_The_Flag()
	{
		HouseModeConfig resets = House(new HouseModeOptionConfig { Value = "Borte", Kind = ModeKind.Away, ResetOnPresence = true });
		HouseModeConfig plain = House(new HouseModeOptionConfig { Value = "Borte", Kind = ModeKind.Away });
		List<TimePeriodConfig> morning = [new TimePeriodConfig { Id = "Morning", Name = "Morning", Start = "07:00", SetsModeId = "Hjemme" }];

		Assert.IsFalse(Status(resets, "Borte").Stuck);
		Assert.IsFalse(Status(plain, "Borte", periods: morning).Stuck);
	}

	// A reset writes the Normal option; with none it does nothing, so the mode is still stuck.
	[TestMethod]
	public void A_Reset_With_No_Normal_Option_Does_Not_Clear_The_Flag()
	{
		HouseModeConfig house = new()
		{
			Entity = "input_select.husmodus",
			Options = [new HouseModeOptionConfig { Value = "Borte", Kind = ModeKind.Away, ResetOnPresence = true }]
		};

		Assert.IsTrue(Status(house, "Borte").Stuck);
	}

	[TestMethod]
	public void Normal_And_Home_Assistant_Authority_Are_Never_Flagged()
	{
		HouseModeConfig house = House(new HouseModeOptionConfig { Value = "Borte", Kind = ModeKind.Away });

		Assert.IsFalse(Status(house, "Hjemme").Stuck);

		house.Authority = HouseModeAuthority.HomeAssistant;
		Assert.IsFalse(Status(house, "Borte").Stuck);
	}

	[TestMethod]
	public void Says_What_Set_The_Mode()
	{
		HouseModeConfig house = House(new HouseModeOptionConfig { Value = "Natt", Kind = ModeKind.Sleep, ActivateWhileOn = ["input_boolean.sover"] });

		HouseModeStatus held = Status(house, "Hjemme", new ForcedMode(ModeKind.Sleep, "Natt", ModeForceSource.WhileEntityOn, "input_boolean.sover"));
		Assert.AreEqual("Natt", held.Mode);
		Assert.AreEqual("held by Bedside", held.SetBy);
		Assert.AreEqual("since 18:00", held.Since);

		Assert.AreEqual(
			"set by adaptive lighting after no movement",
			Status(house, "Natt", new ForcedMode(ModeKind.Sleep, "Natt", ModeForceSource.NoMotionTimeout)).SetBy);

		Assert.AreEqual("set by adaptive lighting", Status(house, "Natt", write: new SelectWrite("Natt", Now.AddMinutes(-30))).SetBy);
		Assert.AreEqual("set in Home Assistant", Status(house, "Natt", write: new SelectWrite("Natt", Now.AddHours(-3))).SetBy);
		Assert.AreEqual("set in Home Assistant", Status(house, "Natt", write: new SelectWrite("Hjemme", Now.AddMinutes(-30))).SetBy);
	}

	[TestMethod]
	public void A_Change_Before_Today_Carries_Its_Date()
	{
		HouseModeStatus status = HouseModeStatus.Of(House(), [], "Hjemme", Now.AddDays(-1), null, null, null, null, Now, Zone)!;

		Assert.AreEqual("since 2026-12-10 20:00", status.Since);
	}

	[TestMethod]
	public void A_Change_Before_A_Clock_Change_Reads_In_That_Day_Offset()
	{
		DateTimeOffset summerChange = new(2026, 7, 1, 18, 0, 0, TimeSpan.Zero);

		HouseModeStatus status = HouseModeStatus.Of(House(), [], "Hjemme", summerChange, null, null, null, null, Now, Zone)!;

		Assert.AreEqual("since 2026-07-01 20:00", status.Since);
	}

	[TestMethod]
	public void A_Mode_Only_Its_Own_Switch_Selects_Is_Still_Flagged()
	{
		HouseModeConfig house = House(new HouseModeOptionConfig { Value = "Natt", Kind = ModeKind.Sleep, ActivateWhileOn = ["input_boolean.sover"] });

		Assert.IsTrue(Status(house, "Natt").Stuck, "the select stands on the mode and no switch holds it");
		Assert.IsFalse(
			Status(house, "Hjemme", new ForcedMode(ModeKind.Sleep, "Natt", ModeForceSource.WhileEntityOn, "input_boolean.sover")).Stuck,
			"a switch holding the mode ends it when it goes off");
	}

	// ===================== the per-kind table =====================

	[TestMethod]
	public void A_Kind_Never_Runs_A_Setting_It_Does_Not_Use()
	{
		HouseModeOptionConfig normal = new()
		{
			Kind = ModeKind.Normal,
			ResetOnPeriodStartId = "Morning",
			ResetOnPresence = true,
			ActivateAfterNoMotionMinutes = 60,
			ActivateWhileOn = ["input_boolean.x"]
		};

		Assert.IsNull(HouseModeSettings.ResetPeriodOf(normal));
		Assert.IsFalse(HouseModeSettings.ResetsOnMovement(normal));
		Assert.IsNull(HouseModeSettings.NoMovementMinutesOf(normal));
		Assert.AreEqual(0, HouseModeSettings.ForcingEntitiesOf(normal).Count);

		normal.Kind = ModeKind.Away;
		Assert.AreEqual("Morning", HouseModeSettings.ResetPeriodOf(normal));
		Assert.IsTrue(HouseModeSettings.ResetsOnMovement(normal));
		Assert.AreEqual(60, HouseModeSettings.NoMovementMinutesOf(normal));
		Assert.IsFalse(HouseModeSettings.Uses(ModeKind.Away, ModeSetting.SleepPeriod));
		Assert.IsTrue(HouseModeSettings.Uses(ModeKind.Sleep, ModeSetting.SleepPeriod));
	}

	[TestMethod]
	public void Movement_Reset_Choices_Write_The_Stored_Fields()
	{
		HouseModeOptionConfig option = new() { Kind = ModeKind.Away, ResetPresenceSensors = ["binary_sensor.gang"] };
		option.ResetOnPresence = true;

		Assert.AreEqual(MovementReset.SpecificSensors, HouseModeSettings.MovementResetOf(option));

		HouseModeSettings.SetMovementReset(option, MovementReset.AnySensor);
		Assert.IsTrue(option.ResetOnPresence);
		Assert.AreEqual(0, option.ResetPresenceSensors.Count);

		HouseModeSettings.SetMovementReset(option, MovementReset.Never);
		Assert.IsFalse(option.ResetOnPresence);
		Assert.AreEqual(MovementReset.Never, HouseModeSettings.MovementResetOf(option));
	}
}
