using AdaptiveLighting.Configuration;
using AdaptiveLighting.Engine;
using AdaptiveLighting.Tests.Common;

namespace AdaptiveLighting.Tests.Lighting;

public sealed partial class AreaControllerTests
{
	private static AreaFixture DarkRoom(double? minimumPct = null)
	{
		AreaFixture t = new AreaTestBuilder()
			.Settings(s => s.Darkness = DarknessSource.Always)
			.Shape(area => minimumPct is { } minimum
				? area with { MinimumPct = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { [Light] = minimum } }
				: area)
			.Build();

		t.Actuator.EchoInto(t.Ha);
		return t;
	}

	// A dimmed lamp fading up from zero stays dark for most of a 15 s night fade.
	[TestMethod]
	public void A_Lamp_Switched_On_From_Off_In_A_Dark_Room_Is_Sent_No_Fade()
	{
		AreaFixture t = DarkRoom();

		t.Ha.Trigger(Motion, "on");

		Assert.AreEqual(1, t.Actuator.Applied.Count);
		Assert.IsTrue(t.Actuator.Last is { On: true, BrightnessPct: 70 });
		Assert.AreEqual(0d, t.Actuator.Last!.TransitionSeconds, "sent as 0, never omitted");
	}

	[TestMethod]
	public void A_Scene_Run_On_A_Room_That_Is_All_Off_Is_Sent_No_Fade()
	{
		AreaFixture t = Build(s => s.Darkness = DarknessSource.Always, sceneOnMotion: "scene.evening");

		t.Ha.Trigger(Motion, "on");

		Assert.AreEqual(0d, t.Actuator.SceneTransitions.Single());
	}

	[TestMethod]
	public void A_Lamp_Already_On_Keeps_The_Night_Fade_And_Switching_Off_Keeps_It_Too()
	{
		AreaFixture t = DarkRoom();
		t.Ha.Trigger(Motion, "on");
		t.Ha.Trigger(Motion, "off");
		t.Actuator.Clear();

		Advance(t, TimeSpan.FromMinutes(10));
		Assert.IsTrue(t.Actuator.Last is { On: true, BrightnessPct: 35 }, "the dim warning");
		Assert.AreEqual(15d, t.Actuator.Last!.TransitionSeconds, "a lamp already on fades");

		Advance(t, TimeSpan.FromSeconds(30));
		Assert.IsTrue(t.Actuator.Last is { On: false });
		Assert.AreEqual(15d, t.Actuator.Last!.TransitionSeconds, "switching off fades");
	}

	[TestMethod]
	public void A_Lamp_With_A_Minimum_Starts_There_At_Once_Then_Fades_To_The_Target_As_The_Engines_Own_Work()
	{
		AreaFixture t = DarkRoom(minimumPct: 5);

		t.Ha.Trigger(Motion, "on");

		Assert.AreEqual(1, t.Actuator.Applied.Count, "the second step waits");
		Assert.IsTrue(t.Actuator.Applied[0].Command is { On: true, BrightnessPct: 5 }, "the minimum first");
		Assert.AreEqual(0d, t.Actuator.Applied[0].Command.TransitionSeconds);

		Advance(t, CommandFanOut.SoftStartGap);

		Assert.AreEqual(2, t.Actuator.Applied.Count);
		Assert.IsTrue(t.Actuator.Applied[1].Command is { On: true, BrightnessPct: 70 });
		Assert.AreEqual(15d, t.Actuator.Applied[1].Command.TransitionSeconds, "the room's fade from the minimum");

		Advance(t, TimeSpan.FromSeconds(10));
		Assert.AreEqual(AreaState.AutoActive, t.Area.State, "neither step reads as a hand at the switch");
	}

	[TestMethod]
	public void A_Soft_Start_Switched_Off_By_Hand_In_The_Gap_Sends_No_Second_Step()
	{
		AreaFixture t = DarkRoom(minimumPct: 5);
		t.Ha.Trigger(Motion, "on");

		t.Ha.Trigger(Light, "off", null, PhysicalDevice());
		Advance(t, CommandFanOut.SoftStartGap + TimeSpan.FromSeconds(1));

		Assert.AreEqual(1, t.Actuator.Applied.Count, "the lamp must not come back on");
	}

	[TestMethod]
	public void A_Target_Below_The_Minimum_Is_Raised_And_Off_Is_Never_Raised()
	{
		AreaFixture t = DarkRoom(minimumPct: 80);

		t.Ha.Trigger(Motion, "on");
		Advance(t, CommandFanOut.SoftStartGap);

		Assert.AreEqual(1, t.Actuator.Applied.Count, "a target at or below the minimum is one command");
		Assert.IsTrue(t.Actuator.Last is { On: true, BrightnessPct: 80 });
		Assert.AreEqual(0d, t.Actuator.Last!.TransitionSeconds);

		t.Ha.Trigger(Motion, "off");
		Advance(t, TimeSpan.FromMinutes(10));
		Assert.IsTrue(t.Actuator.Last is { On: true, BrightnessPct: 80 }, "the 35 % dim warning is floored");

		Advance(t, TimeSpan.FromSeconds(30));
		Assert.IsTrue(t.Actuator.Last is { On: false, BrightnessPct: null }, "off stays off");
	}

	[TestMethod]
	public void The_Level_Shown_Beside_Test_Is_The_Floored_Level_Test_Sends()
	{
		AreaFixture t = DarkRoom(minimumPct: 80);
		t.Ha.SetState(Light, "on", new() { ["brightness"] = 25 });

		LevelTestLevels shown = t.Area.TestLevels(["evening"])!["evening"];
		Assert.AreEqual(80d, shown.Room.BrightnessPct, "the room's figure");
		Assert.AreEqual(80d, shown.Lights[Light].Command.BrightnessPct, "the lamp's figure");

		t.Actuator.Clear();
		Assert.IsNull(t.Area.TestPeriod("evening"));
		Assert.AreEqual(80d, t.Actuator.Last!.BrightnessPct);
		t.Area.EndTest();

		t.Actuator.Clear();
		Assert.IsNull(t.Area.TestLight(Light, "evening"));
		Assert.AreEqual(80d, t.Actuator.Last!.BrightnessPct);
	}
}
