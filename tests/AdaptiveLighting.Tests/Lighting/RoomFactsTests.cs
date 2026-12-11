using System.Text.RegularExpressions;

using AdaptiveLighting.Abstractions;
using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using AdaptiveLighting.Web.Services;

namespace AdaptiveLighting.Tests.Lighting;

/// <summary>What the room page says a room is doing, and what the engine measured to decide it.</summary>
[TestClass]
public sealed class RoomFactsTests
{
	private static readonly DateTimeOffset Now = new(2026, 7, 27, 21, 40, 0, TimeSpan.FromHours(2));

	private static AreaSnapshot Report(
		AreaState state = AreaState.AutoVacant,
		bool killSwitch = false,
		bool? isDark = true,
		double? brightness = null,
		int? kelvin = null,
		DateTimeOffset? lastCommand = null,
		DateTimeOffset? lastMotion = null,
		DateTimeOffset? nextChange = null,
		DateTimeOffset? nextFrom = null,
		string? darknessDetail = null,
		AutoOnBlock? blockedBy = null,
		string? blockingEntity = null,
		string? houseModeValue = null,
		bool? isAnyoneHome = null,
		ForcedMode? forced = null,
		bool? isHeldLit = null,
		string? heldLitBy = null,
		string? sceneApplied = null,
		string? testingPeriodId = null,
		DateTimeOffset? testEndsAt = null,
		bool? measured = true) =>
		new AreaSnapshot(
			"Stue",
			state,
			TransitionReason.CircadianTick,
			ModeKind.Normal,
			killSwitch,
			isDark,
			"evening",
			brightness,
			kelvin,
			Now.AddMinutes(-1),
			lastCommand,
			lastMotion,
			nextChange,
			nextFrom,
			houseModeValue,
			darknessDetail,
			"stue",
			blockedBy,
			blockingEntity,
			null,
			isAnyoneHome,
			forced,
			isHeldLit,
			heldLitBy,
			sceneApplied,
			testingPeriodId,
			testEndsAt) { DarknessMeasured = measured };

	private static string ValueOf(IReadOnlyList<RoomFact> facts, string label) =>
		facts.Single(fact => fact.Label == label).Value;

	// ===================== the table =====================

	[TestMethod]
	public void The_Table_Leads_With_Darkness_And_Never_Repeats_The_State_Chip()
	{
		IReadOnlyList<RoomFact> facts = RoomFacts.For(Report(), Now);

		CollectionAssert.AreEqual(
			new[] { "Dark enough?", "Lights", "Last movement", "Last changed", "Time of day" },
			facts.Select(fact => fact.Label).ToArray());
	}

	/// <summary>While the master switch is off the engine commands nothing anywhere, so no room-level row means much.</summary>
	[TestMethod]
	public void The_Master_Switch_Leads_When_It_Is_Off()
	{
		IReadOnlyList<RoomFact> facts = RoomFacts.For(Report(killSwitch: true), Now);

		Assert.AreEqual("Master switch", facts[0].Label);
		StringAssert.Contains(facts[0].Value, "nothing will change");
	}

	/// <summary>The detail line is the gate's own reading; it is the only thing that knows which source it consulted.</summary>
	[TestMethod]
	public void Darkness_Answers_First_And_Shows_The_Engines_Reading_Beneath()
	{
		IReadOnlyList<RoomFact> facts = RoomFacts.For(Report(isDark: false, darknessDetail: "lux 86, dark below 40"), Now);
		RoomFact darkness = facts.Single(fact => fact.Label == "Dark enough?");

		Assert.AreEqual("no — too bright", darkness.Value);
		Assert.AreEqual("lux 86, dark below 40", darkness.Detail);

		RoomFact lit = RoomFacts.For(Report(isDark: true, darknessDetail: "lux 4, dark below 40"), Now)
			.Single(fact => fact.Label == "Dark enough?");

		Assert.AreEqual("yes", lit.Value);
	}

	[TestMethod]
	[DataRow(true, true, true, DisplayName = "a reading, dark")]
	[DataRow(false, true, true, DisplayName = "a reading, bright")]
	[DataRow(true, false, false, DisplayName = "dark by default")]
	[DataRow(false, false, false, DisplayName = "bright by default")]
	[DataRow(true, null, false, DisplayName = "a report that cannot say")]
	[DataRow(null, null, false, DisplayName = "never checked")]
	public void The_Darkness_Row_Needs_Something_Measured(bool? isDark, bool? measured, bool shown)
	{
		IReadOnlyList<RoomFact> facts = RoomFacts.For(Report(isDark: isDark, measured: measured), Now);

		Assert.AreEqual(shown, facts.Any(fact => fact.Label == "Dark enough?"));
	}

	[TestMethod]
	public void Each_Light_Group_Has_A_Row_Of_Its_Own_After_The_Lights()
	{
		AreaSnapshot grouped = Report() with
		{
			Groups =
			[
				new LightGroupSnapshot("group_001", "Reading", AreaState.AutoActive, true, null,
					[new LightStanding("light.a", 40, 2700), new LightStanding("light.b", null, null)]),
				new LightGroupSnapshot("group_002", "Door", AreaState.AutoVacant, false, null,
					[new LightStanding("light.c", null, null)])
			]
		};

		IReadOnlyList<RoomFact> facts = RoomFacts.For(grouped, Now, entity => entity.Replace("light.", "Lamp ", StringComparison.Ordinal));

		CollectionAssert.AreEqual(
			new[] { "Dark enough?", "Lights", "Reading", "Door", "Last movement", "Last changed", "Time of day" },
			facts.Select(fact => fact.Label).ToArray());
		Assert.AreEqual("lit", ValueOf(facts, "Reading"));
		Assert.AreEqual("Lamp a 40 %, 2700 K · Lamp b off", facts.Single(fact => fact.Label == "Reading").Detail);
		Assert.AreEqual("off", ValueOf(facts, "Door"));
		Assert.AreEqual("Lamp c off", facts.Single(fact => fact.Label == "Door").Detail);
	}

	// ===================== the two status lines =====================

	private static IEnumerable<object[]> StatusCases()
	{
		DateTimeOffset due = Now.AddMinutes(5);

		yield return ["off, waiting for movement", Report(), false];
		yield return ["off, too bright by a reading", Report(isDark: false), false];
		yield return ["lit, no countdown", Report(state: AreaState.AutoActive, brightness: 70, lastCommand: Now), false];
		yield return ["switched off for the room", Report(state: AreaState.Disabled), false];
		yield return ["test already over", Report(testEndsAt: Now.AddSeconds(-1)), false];
		yield return ["counting down", Report(state: AreaState.AutoActive, nextChange: due), true];
		yield return ["dimmed before off", Report(state: AreaState.PreOff), true];
		yield return ["held by hand", Report(state: AreaState.OverriddenOn), true];
		yield return ["switched off by hand", Report(state: AreaState.SuppressedOff), true];
		yield return ["held by a scene", Report(state: AreaState.SceneHold), true];
		yield return ["away", Report(state: AreaState.Away), true];
		yield return ["held lit", Report(state: AreaState.AutoActive, isHeldLit: true), true];
		yield return ["on the room's scene", Report(state: AreaState.AutoActive, sceneApplied: "scene.evening"), true];
		yield return ["house asleep", Report(blockedBy: AutoOnBlock.Sleep), true];
		yield return ["something blocking", Report(blockedBy: AutoOnBlock.EntityOn), true];
		yield return ["bright with nothing measured", Report(isDark: false, measured: false), true];
		yield return ["master switch off", Report(killSwitch: true), true];
		yield return ["update overdue", Report(nextChange: Now.AddMinutes(-5)), true];
		yield return ["test running", Report(testEndsAt: Now.AddSeconds(3)), true];
	}

	[TestMethod]
	[DynamicData(nameof(StatusCases), DynamicDataSourceType.Method)]
	public void The_Status_Lines_Show_Only_When_Something_Happens(string situation, AreaSnapshot snapshot, bool shown)
	{
		Assert.AreEqual(shown, RoomFacts.HasNews(snapshot, Now), situation);
	}

	/// <summary>The clock half is asserted by shape: <c>RoomFacts.Stamp</c> renders through <c>ToLocalTime()</c>, so a pinned wall clock fails on a UTC build agent.</summary>
	[TestMethod]
	public void A_Stamp_Leads_With_The_Age_And_Drops_The_Seconds()
	{
		IReadOnlyList<RoomFact> facts = RoomFacts.For(Report(lastMotion: Now.AddMinutes(-2).AddSeconds(-10)), Now);
		string stamp = ValueOf(facts, "Last movement");

		StringAssert.StartsWith(stamp, "2 min ago · ", "the age is the fact, so it comes first");
		StringAssert.Matches(stamp, new Regex(@"^2 min ago · \d{2}:\d{2}$"),
			"hours and minutes only — 17:42:10 asks to be compared digit by digit with the row below it");
	}

	/// <summary>After a restart no command has been sent while the ceiling light may well be on.</summary>
	[TestMethod]
	public void An_Uncommanded_Room_Is_Not_Reported_As_Off()
	{
		Assert.AreEqual("not commanded yet", ValueOf(RoomFacts.For(Report(), Now), "Lights"));

		Assert.AreEqual("off", ValueOf(RoomFacts.For(Report(lastCommand: Now.AddHours(-1)), Now), "Lights"));

		// The warmth is named in the value and numbered in the hover.
		RoomFact lit = RoomFacts.For(Report(state: AreaState.AutoActive, brightness: 70, kelvin: 2700, lastCommand: Now), Now)
			.Single(fact => fact.Label == "Lights");

		Assert.AreEqual("70 % · warm white", lit.Value);
		StringAssert.Contains(lit.Title!, "2700 K");
	}

	[TestMethod]
	public void A_Room_Lit_At_The_Lowest_Step_Reads_One_Percent()
	{
		Assert.AreEqual("1 %", ValueOf(RoomFacts.For(Report(state: AreaState.AutoActive, brightness: 0.39, lastCommand: Now), Now), "Lights"));
	}

	// Named apart exactly when the two readouts print different numbers.
	[TestMethod]
	[DataRow(0.4, 0.6, false)]
	[DataRow(62.5, 63.4, false)]
	[DataRow(1.5, 2.5, true)]
	public void A_Light_Is_Named_Apart_Only_When_It_Prints_A_Different_Level_From_The_Room(double light, double room, bool namedApart)
	{
		AreaSnapshot snapshot = Report(state: AreaState.AutoActive, brightness: room, lastCommand: Now)
			with { LightLevels = [new LightStanding("light.lamp", light, null)] };

		Assert.AreEqual(namedApart, LightReadout.Line(snapshot) is not null);
	}

	// ===================== would movement light this room? =====================

	/// <summary>A bedroom that will not light itself while the house sleeps sits in the same state as one waiting for movement, so the state alone cannot answer.</summary>
	[TestMethod]
	public void A_Sleeping_House_Is_Not_Promised_A_Light()
	{
		AreaSnapshot asleep = Report(blockedBy: AutoOnBlock.Sleep);

		Assert.AreEqual("Asleep — movement won't light it", RoomFacts.AutoOnNote(asleep));
		Assert.AreEqual("Asleep — movement won't light it", RoomFacts.NextLine(asleep, Now));

		StringAssert.Contains(ValueOf(RoomFacts.For(asleep, Now), "If someone walks in"), "won't light it");
	}

	[TestMethod]
	public void A_Blocking_Entity_Is_Named()
	{
		AreaSnapshot blocked = Report(blockedBy: AutoOnBlock.EntityOn, blockingEntity: "media_player.tv");

		Assert.AreEqual("media_player.tv is on — won't light", RoomFacts.AutoOnNote(blocked));

		AreaSnapshot unnamed = Report(blockedBy: AutoOnBlock.EntityOn);
		StringAssert.StartsWith(RoomFacts.AutoOnNote(unnamed)!, "Something here is on");
	}

	// ===================== away =====================

	[TestMethod]
	public void An_Away_Mode_Names_What_Is_Forcing_It()
	{
		ForcedMode forced = new(
			ModeKind.Away, "Borte", ModeForceSource.WhileEntityOn, "input_boolean.occupancy", "on");

		AreaSnapshot held = Report(
			state: AreaState.Away, blockedBy: AutoOnBlock.Away, isAnyoneHome: true, forced: forced);

		// ForcedMode.Describe is the single wording; the log reads the same one. Never re-word it here.
		Assert.AreEqual(forced.Describe(), RoomFacts.AutoOnNote(held));
		Assert.AreEqual(forced.Describe(), ValueOf(RoomFacts.For(held, Now), "If someone walks in"));

		Assert.AreEqual("Away", RoomFacts.Headline(held));
		Assert.AreEqual("Wakes when away mode ends", RoomFacts.NextLine(held, Now));
	}

	[TestMethod]
	public void An_Away_Mode_Nobody_Forced_Names_The_Option_Instead()
	{
		AreaSnapshot chosen = Report(
			state: AreaState.Away, blockedBy: AutoOnBlock.Away, isAnyoneHome: true, houseModeValue: "Borte");

		Assert.AreEqual("The house mode is set to Borte.", RoomFacts.AutoOnNote(chosen));

		AreaSnapshot nameless = Report(state: AreaState.Away, blockedBy: AutoOnBlock.Away, isAnyoneHome: true);

		Assert.AreEqual("The house is in away mode.", RoomFacts.AutoOnNote(nameless));
	}

	/// <summary>The house mode is the whole answer, so the words do not move with the trackers.</summary>
	// A null IsAnyoneHome is a report from a build that predates the field, and reads the same as the other two.
	[TestMethod]
	public void The_Away_Words_Do_Not_Depend_On_Who_Is_Home()
	{
		foreach (bool? whoIsHome in new bool?[] { true, false, null })
		{
			AreaSnapshot away = Report(state: AreaState.Away, blockedBy: AutoOnBlock.Away, isAnyoneHome: whoIsHome);

			Assert.AreEqual("Away", RoomFacts.Headline(away));
			Assert.AreEqual("Wakes when away mode ends", RoomFacts.NextLine(away, Now));
			Assert.AreEqual("The house is in away mode.", RoomFacts.AutoOnNote(away));

			Assert.AreEqual(
				"Away — kept on",
				RoomFacts.Headline(Report(state: AreaState.Away, isAnyoneHome: whoIsHome, brightness: 20)));
		}
	}

	/// <summary>A null <c>BlockedBy</c> is a report from a build that predates the verdict.</summary>
	[TestMethod]
	public void An_Older_Report_Claims_Nothing_About_The_Gate()
	{
		AreaSnapshot older = Report(blockedBy: null);

		Assert.IsNull(RoomFacts.AutoOnNote(older));
		Assert.IsFalse(RoomFacts.For(older, Now).Any(fact => fact.Label == "If someone walks in"));
		Assert.AreEqual("Awaiting movement", RoomFacts.NextLine(older, Now));
	}

	[TestMethod]
	public void The_Gates_That_Are_Already_Visible_Are_Not_Repeated()
	{
		foreach (AutoOnBlock quiet in new[] { AutoOnBlock.None, AutoOnBlock.NotDark, AutoOnBlock.Disabled, AutoOnBlock.KillSwitch })
		{
			Assert.IsNull(RoomFacts.AutoOnNote(Report(blockedBy: quiet)), $"{quiet} is already stated elsewhere on the page");
		}

		Assert.AreEqual("Awaiting movement", RoomFacts.NextLine(Report(blockedBy: AutoOnBlock.None), Now));
	}

	// ===================== the countdown =====================

	/// <summary>The ring needs both ends: an armed instant and the deadline it was armed from.</summary>
	[TestMethod]
	public void The_Countdown_Is_Absent_Rather_Than_Invented()
	{
		Assert.IsNull(RoomFacts.Countdown(Report(nextChange: Now.AddMinutes(5)), Now), "no armed instant, no ring");
		Assert.IsNull(RoomFacts.Countdown(Report(nextFrom: Now.AddMinutes(-5)), Now), "no deadline, no ring");

		Assert.AreEqual(
			0.5,
			RoomFacts.Countdown(Report(nextChange: Now.AddMinutes(5), nextFrom: Now.AddMinutes(-5)), Now)!.Value,
			0.001);
	}

	[TestMethod]
	public void An_Overdue_Deadline_Says_So_Rather_Than_Counting_Down()
	{
		AreaSnapshot stale = Report(state: AreaState.AutoActive, nextChange: Now.AddMinutes(-10), nextFrom: Now.AddMinutes(-20));

		Assert.IsTrue(RoomFacts.IsOverdue(stale, Now));
		Assert.IsNull(RoomFacts.Countdown(stale, Now));
		StringAssert.Contains(RoomFacts.NextLine(stale, Now)!, "Update overdue");

		Assert.IsFalse(RoomFacts.IsOverdue(Report(nextChange: Now.AddSeconds(-30)), Now),
			"a deadline a moment past is a report in flight, not a broken connection");
	}

	// ===================== a running level test, read off the report alone =====================
	//
	// The room page's own local click state is not exercised here: these two functions are what a freshly
	// created component falls back to, carrying none of it, the same as navigating away and back inside
	// the seconds a test runs. Without AreaSnapshot's TestingPeriodId and TestEndsAt a fresh page has
	// nothing to redraw the countdown from and shows plain Test buttons while the engine's return is still
	// pending.

	[TestMethod]
	public void A_Running_Test_Is_Read_Off_The_Report_With_No_Local_State_At_All()
	{
		AreaSnapshot report = Report(testingPeriodId: "day", testEndsAt: Now.AddSeconds(4));

		Assert.AreEqual("day", RoomFacts.TestingPeriod(report, Now),
			"a fresh component has no click of its own to remember; the report is the only source left");
		Assert.AreEqual(4, RoomFacts.TestSecondsLeft(report, Now));
	}

	[TestMethod]
	public void A_Running_Tests_Countdown_Is_Absent_Once_Its_Own_Deadline_Has_Passed()
	{
		AreaSnapshot report = Report(testingPeriodId: "day", testEndsAt: Now.AddSeconds(-1));

		Assert.IsNull(RoomFacts.TestingPeriod(report, Now), "the return already ran; nothing is left to count down");
		Assert.AreEqual(0, RoomFacts.TestSecondsLeft(report, Now));
	}

	[TestMethod]
	public void No_Running_Test_Reports_No_Period_And_No_Seconds()
	{
		AreaSnapshot report = Report();

		Assert.IsNull(RoomFacts.TestingPeriod(report, Now));
		Assert.AreEqual(0, RoomFacts.TestSecondsLeft(report, Now));
	}

	// ===================== the present tense =====================

	/// <summary>Lights the engine adopted at start-up have no command behind them; brightness without one is adopted.</summary>
	[TestMethod]
	public void An_Adopted_Room_Does_Not_Claim_Its_Levels()
	{
		StringAssert.Contains(
			RoomFacts.Headline(Report(state: AreaState.AutoActive, brightness: 100)),
			"On at start-up");

		StringAssert.StartsWith(
			RoomFacts.Headline(Report(state: AreaState.AutoActive, brightness: 70, kelvin: 2700, lastCommand: Now)),
			"Lit at 70 %");
	}

	[TestMethod]
	public void A_Paused_House_Says_So_Before_Anything_Else()
	{
		StringAssert.StartsWith(
			RoomFacts.Headline(Report(state: AreaState.AutoActive, killSwitch: true, brightness: 70, lastCommand: Now)),
			"Paused by the master switch");
	}

	[TestMethod]
	public void A_Switched_Off_Room_Says_It_Never_Changes_By_Itself()
	{
		Assert.AreEqual("Never changes by itself", RoomFacts.Headline(Report(state: AreaState.Disabled)));
	}

	// ===================== relative time =====================

	[TestMethod]
	public void Ages_Are_Written_In_The_Largest_Unit_That_Stays_Useful()
	{
		Assert.AreEqual("just now", RoomFacts.Ago(Now.AddSeconds(-3), Now));
		Assert.AreEqual("42 s ago", RoomFacts.Ago(Now.AddSeconds(-42), Now));
		Assert.AreEqual("5 min ago", RoomFacts.Ago(Now.AddMinutes(-5), Now));
		Assert.AreEqual("2 h ago", RoomFacts.Ago(Now.AddHours(-2), Now));
		Assert.AreEqual("2 h 30 min ago", RoomFacts.Ago(Now.AddMinutes(-150), Now));
		Assert.AreEqual("3 d ago", RoomFacts.Ago(Now.AddDays(-3), Now));
	}

	[TestMethod]
	public void A_Countdown_Never_Reads_As_Negative()
	{
		Assert.AreEqual("any moment now", RoomFacts.In(Now.AddSeconds(-1), Now));
		Assert.AreEqual("in 45 s", RoomFacts.In(Now.AddSeconds(45), Now));
		Assert.AreEqual("in 12 min", RoomFacts.In(Now.AddMinutes(12), Now));
		Assert.AreEqual("in 1 h", RoomFacts.In(Now.AddHours(1), Now));
	}

	// ===================== a KeepLitWhenOn hold =====================

	// Lit and dimmed-as-a-warning are the two states a hold can refuse an off from, and both null NextChangeAt.
	[TestMethod]
	[DataRow(AreaState.AutoActive, 62d)]
	[DataRow(AreaState.PreOff, 25d)]
	public void A_Held_Room_Names_What_Is_Holding_It_Instead_Of_Falling_Silent(AreaState state, double brightness)
	{
		AreaSnapshot held = Report(state, brightness: brightness, isHeldLit: true, heldLitBy: "media_player.stue_tv");

		Assert.AreEqual(
			"Held on by the television",
			RoomFacts.NextLine(held, Now, _ => "the television"));
	}

	[TestMethod]
	public void An_Unresolvable_Holder_Falls_Back_To_The_Entity_Id_Then_To_Prose()
	{
		AreaSnapshot named = Report(AreaState.AutoActive, isHeldLit: true, heldLitBy: "media_player.stue_tv");
		StringAssert.Contains(RoomFacts.NextLine(named, Now), "media_player.stue_tv", StringComparison.Ordinal);

		// An older engine reports the hold without naming it, so the sentence must still parse.
		AreaSnapshot anonymous = Report(AreaState.AutoActive, isHeldLit: true);
		Assert.AreEqual(
			"Held on by something in this room",
			RoomFacts.NextLine(anonymous, Now));
	}

	[TestMethod]
	public void The_Table_Gains_A_Held_On_By_Row_Only_While_The_Hold_Applies()
	{
		IReadOnlyList<RoomFact> held = RoomFacts.For(
			Report(AreaState.AutoActive, brightness: 62, isHeldLit: true, heldLitBy: "media_player.stue_tv"),
			Now,
			_ => "the television");

		Assert.AreEqual("the television", ValueOf(held, "Held on by"));

		// false is "nothing is holding it"; null is a build that cannot say. Neither earns a row.
		Assert.IsFalse(RoomFacts.For(Report(AreaState.AutoActive, isHeldLit: false), Now).Any(fact => fact.Label == "Held on by"));
		Assert.IsFalse(RoomFacts.For(Report(AreaState.AutoActive), Now).Any(fact => fact.Label == "Held on by"));
	}

	[TestMethod]
	public void A_Hold_Does_Not_Displace_The_Overdue_Warning()
	{
		// Overdue means the connection is suspect, which outranks anything the last snapshot claimed.
		AreaSnapshot stale = Report(
			AreaState.AutoActive,
			nextChange: Now.AddSeconds(-(int)RoomFacts.OverdueAfter.TotalSeconds - 30),
			isHeldLit: true,
			heldLitBy: "media_player.stue_tv");

		StringAssert.Contains(RoomFacts.NextLine(stale, Now), "Update overdue", StringComparison.Ordinal);
	}

	// ===================== the room's own scene =====================

	[TestMethod]
	public void The_Table_Names_The_Scene_The_Room_Is_Sitting_On()
	{
		IReadOnlyList<RoomFact> scened = RoomFacts.For(
			Report(AreaState.AutoActive, sceneApplied: "scene.stue_kveld"),
			Now,
			_ => "Kveldsstemning");

		Assert.AreEqual("Kveldsstemning", ValueOf(scened, "Scene"));

		// No scene stands, so nothing to name.
		Assert.IsFalse(RoomFacts.For(Report(AreaState.AutoActive), Now).Any(fact => fact.Label == "Scene"));
	}

	[TestMethod]
	public void An_Unresolvable_Scene_Falls_Back_To_Its_Entity_Id()
	{
		IReadOnlyList<RoomFact> scened = RoomFacts.For(Report(AreaState.AutoActive, sceneApplied: "scene.stue_kveld"), Now);

		Assert.AreEqual("scene.stue_kveld", ValueOf(scened, "Scene"));
	}

	/// <summary>A scene nulls both levels, and the engine has commanded, so the row would otherwise read "off".</summary>
	[TestMethod]
	public void A_Scened_Room_Does_Not_Report_Its_Lights_Off()
	{
		IReadOnlyList<RoomFact> scened = RoomFacts.For(
			Report(AreaState.AutoActive, lastCommand: Now.AddMinutes(-3), sceneApplied: "scene.stue_kveld"),
			Now);

		Assert.AreEqual("set by a scene", ValueOf(scened, "Lights"));

		// Without a scene the same nulls still mean off, which is the reading this must not have taken away.
		Assert.AreEqual("off", ValueOf(RoomFacts.For(Report(AreaState.AutoActive, lastCommand: Now.AddMinutes(-3)), Now), "Lights"));
	}

	// AutoVacant is the SceneWhenEmpty room, which would otherwise read as off while its scene is standing.
	[TestMethod]
	[DataRow(AreaState.AutoActive)]
	[DataRow(AreaState.AutoVacant)]
	public void The_Headline_Does_Not_Quote_Levels_A_Scene_Took_Away(AreaState state)
	{
		string headline = RoomFacts.Headline(Report(state, sceneApplied: "scene.stue_kveld"));

		StringAssert.Contains(headline, "own scene", StringComparison.Ordinal);
		StringAssert.DoesNotMatch(headline, new Regex("level unknown|watching for movement"));
	}

	/// <summary>A level that comes to 0 % goes out as an off, so the headline and the badge must say off, not lit.</summary>
	[TestMethod]
	public void A_Room_Switched_Off_By_A_Zero_Level_Reads_Off_In_The_Headline_And_The_Badge()
	{
		AreaSnapshot off = Report(AreaState.AutoActive, lastCommand: Now.AddMinutes(-3));

		string headline = RoomFacts.Headline(off);
		StringAssert.StartsWith(headline, "Off", StringComparison.Ordinal);
		StringAssert.DoesNotMatch(headline, new Regex("level unknown|Lit at"));
		Assert.AreEqual("off · auto", StateGlyph.For(off).Word);

		// The same state with a level still reads lit.
		Assert.AreEqual("lit · auto", StateGlyph.For(Report(AreaState.AutoActive, brightness: 40, lastCommand: Now.AddMinutes(-3))).Word);
	}

	/// <summary>The engine did not put the scene there once a hand has been at the switch, so it must not be named.</summary>
	[TestMethod]
	public void A_Standing_Scene_Does_Not_Displace_The_Manual_Override_Headline()
	{
		StringAssert.Contains(
			RoomFacts.Headline(Report(AreaState.OverriddenOn, sceneApplied: "scene.stue_kveld")),
			"Set by hand",
			StringComparison.Ordinal);
	}

	/// <summary>The headline and the evidence table read the same snapshot, so they must answer "did a scene set these lights" alike.</summary>
	[TestMethod]
	[DataRow(AreaState.OverriddenOn)]
	[DataRow(AreaState.SuppressedOff)]
	[DataRow(AreaState.SceneHold)]
	[DataRow(AreaState.PreOff)]
	[DataRow(AreaState.Away)]
	[DataRow(AreaState.Disabled)]
	public void The_Table_Never_Credits_A_Scene_The_Headline_Says_Is_Not_Holding_These_Lights(AreaState state)
	{
		AreaSnapshot snapshot = Report(state, lastCommand: Now.AddMinutes(-3), sceneApplied: "scene.stue_kveld");
		RoomFact lights = RoomFacts.For(snapshot, Now).Single(fact => fact.Label == "Lights");

		Assert.IsFalse(RoomFacts.Headline(snapshot).Contains("own scene", StringComparison.Ordinal), state.ToString());
		Assert.AreNotEqual("set by a scene", lights.Value, state.ToString());
		Assert.IsFalse(lights.Title!.Contains("The scene decides", StringComparison.Ordinal), state.ToString());
	}

	/// <summary>A hand at the switch, then a house scene: the table must credit neither the scene nor the engine.</summary>
	// The scene moves LastCommandAt past the person's own change without the engine having decided anything about
	// this room, so a plain newer-wins comparison would hand the row to the engine.
	[TestMethod]
	public void A_House_Scene_After_A_Manual_Override_Credits_Neither_The_Scene_Nor_The_Engine()
	{
		AreaSnapshot overridden = Report(
			AreaState.OverriddenOn,
			lastCommand: Now.AddMinutes(-1),
			sceneApplied: "scene.natt") with
		{
			ChangedBy = "Espen",
			ChangedAt = Now.AddMinutes(-4)
		};

		IReadOnlyList<RoomFact> facts = RoomFacts.For(overridden, Now);

		Assert.IsFalse(facts.Any(fact => fact.Label == "Scene"),
			"the engine did not put that scene on a room a hand is holding");
		Assert.AreEqual("Espen", facts.Single(fact => fact.Label == "Last changed").Detail,
			"the person's change is the newest word on these lights, whatever the scene's timestamp says");
	}

	/// <summary>The control: where the engine is aiming, its own newer command still wins the row.</summary>
	[TestMethod]
	public void An_Engine_Command_After_A_Manual_Change_Still_Wins_While_The_Engine_Is_Aiming()
	{
		AreaSnapshot aiming = Report(AreaState.AutoActive, brightness: 40, lastCommand: Now.AddMinutes(-1)) with
		{
			ChangedBy = "Espen",
			ChangedAt = Now.AddMinutes(-4)
		};

		Assert.AreEqual(
			ChangeOriginNames.ByTheEngine,
			RoomFacts.For(aiming, Now).Single(fact => fact.Label == "Last changed").Detail);
	}

	/// <summary>The other direction: the two states the engine does scene must still say so on both surfaces.</summary>
	[TestMethod]
	[DataRow(AreaState.AutoActive)]
	[DataRow(AreaState.AutoVacant)]
	public void The_Table_And_The_Headline_Both_Credit_The_Scene_The_Engine_Applied(AreaState state)
	{
		AreaSnapshot snapshot = Report(state, lastCommand: Now.AddMinutes(-3), sceneApplied: "scene.stue_kveld");
		RoomFact lights = RoomFacts.For(snapshot, Now).Single(fact => fact.Label == "Lights");

		StringAssert.Contains(RoomFacts.Headline(snapshot), "own scene", StringComparison.Ordinal);
		Assert.AreEqual("set by a scene", lights.Value);
		StringAssert.Contains(lights.Title!, "The scene decides", StringComparison.Ordinal);
	}
}
