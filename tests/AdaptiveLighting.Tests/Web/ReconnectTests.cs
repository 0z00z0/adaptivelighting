using AdaptiveLighting.Configuration;
using AdaptiveLighting.Hosting;
using AdaptiveLighting.Web.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Reactive.Testing;

using NetDaemon.HassModel;

namespace AdaptiveLighting.Tests.Web;

/// <summary>An open page after Home Assistant comes back: the banner clears and the pickers fill without a reload.</summary>
[TestClass]
public sealed class ReconnectTests
{
	private const string AreaId = "test_area";

	private string _directory = "";
	private FakeHaContext _ha = new();
	private ServiceProvider? _provider;
	private AreaSnapshotCache? _cache;
	private LightingEngineHost? _host;

	[TestInitialize]
	public void Setup()
	{
		_directory = Path.Combine(Path.GetTempPath(), $"lighting-tests-{Guid.NewGuid():N}");
		Directory.CreateDirectory(_directory);
		_ha = new FakeHaContext();
		_ha.SetState("light.test_light", "off");
		_provider = new ServiceCollection().AddSingleton<IHaContext>(_ha).BuildServiceProvider();
		_cache = new AreaSnapshotCache(
			_provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<AreaSnapshotCache>.Instance, new ActivityLog());

		_host = new LightingEngineHost(
			new LightingConfigStore(Path.Combine(_directory, "AdaptiveLighting.yaml"), NullLogger<LightingConfigStore>.Instance),
			NullLoggerFactory.Instance);

		AdaptiveLightingConfig document = new()
		{
			Periods = [new TimePeriodConfig { Id = "evening-test", Name = "evening", Start = "18:00", BrightnessPct = 70, ColorTempKelvin = 2700 }],
			Areas = [new AreaConfig { AreaId = AreaId, Name = "Test room", Lights = ["light.test_light"] }]
		};
		Assert.IsTrue(_host.Save(document).Written);
	}

	[TestCleanup]
	public void Cleanup()
	{
		_cache?.DisposeAsync().AsTask().GetAwaiter().GetResult();
		_host?.Dispose();
		_provider?.Dispose();

		if (Directory.Exists(_directory))
			Directory.Delete(_directory, recursive: true);
	}

	[TestMethod]
	public void An_Open_Room_Page_Reads_Home_Assistant_Again_When_The_House_Is_Read()
	{
		RoomPageModel model = new(_host!, Catalog(), _cache!, new ActivityLog(), NullLogger.Instance, Inline);
		model.Start();
		model.Show(AreaId);

		Assert.IsFalse(model.HomeAssistantIsAnswering, "nothing but one light has come back yet");

		_ha.SetState("switch.test_switch", "off");
		_host!.Attach(_ha, new FakeHaRegistry(), new TestScheduler());

		Assert.IsTrue(model.HomeAssistantIsAnswering, "the reconnect has to reach a page that is already open");

		model.Dispose();
	}

	[TestMethod]
	public void The_House_Page_Says_Home_Assistant_Is_Starting_Only_While_It_Says_So()
	{
		HousePageModel model = House();
		model.Start(null);

		Assert.IsFalse(model.HomeAssistantIsAnswering);
		Assert.AreEqual("Waiting for Home Assistant", model.WaitingTitle);

		_host!.ReportHomeAssistantStarting(true);
		Assert.AreEqual("Home Assistant is starting", model.WaitingTitle);

		_ha.SetState("switch.test_switch", "off");
		_host.Attach(_ha, new FakeHaRegistry(), new TestScheduler());
		model.RefreshCatalog();

		Assert.AreEqual("Waiting for Home Assistant", model.WaitingTitle, "a read house is no longer starting");
		Assert.IsTrue(model.HomeAssistantIsAnswering, "and the banner goes once the pickers are read again");
	}

	[TestMethod]
	public void The_House_Page_Reads_The_Pickers_Again_When_Home_Assistant_Connects()
	{
		HousePageModel model = House();
		model.Start(null);
		Assert.IsFalse(model.HomeAssistantIsAnswering);

		_ha.SetState("switch.test_switch", "off");
		_host!.Attach(_ha, new FakeHaRegistry(), new TestScheduler());

		Assert.IsTrue(model.HomeAssistantIsAnswering, "the connection alone clears the banner, with no page wiring");
		Assert.IsTrue(model.ActivationEntities.Any(option => option.EntityId == "switch.test_switch"), "and the pickers are read again");
		model.Dispose();
	}

	private HaCatalog Catalog() => new(_ha, new FakeHaRegistry(), NullLoggerFactory.Instance);

	private HousePageModel House()
	{
		HaCatalog catalog = Catalog();
		ModeService modes = new(_ha, new FakeAppConfig(new AdaptiveLightingConfig()), catalog, _host!, NullLogger<ModeService>.Instance);

		return new HousePageModel(
			_host!,
			catalog,
			new ConfigLocation(_host!.Store.FilePath, ConfigLocationSource.External, null),
			new HomeLocation(_ha),
			_cache!,
			modes,
			NullLogger<HousePageModel>.Instance);
	}

	private static Task Inline(Action work)
	{
		work();

		return Task.CompletedTask;
	}
}
