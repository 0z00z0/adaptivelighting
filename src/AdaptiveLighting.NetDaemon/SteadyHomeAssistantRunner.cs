using System.Reactive.Subjects;

using Adaptive.Settings;

using Microsoft.Extensions.Logging;

using NetDaemon.Client;
using NetDaemon.Client.Exceptions;

namespace AdaptiveLighting.NetDaemon;

/// <summary>Keeps the Home Assistant connection, trying again every 5 s where NetDaemon's own runner backs off to 80 s.</summary>
// One OnConnect per connection: the runtime reads the house and constructs the apps on each.
internal sealed class SteadyHomeAssistantRunner : IHomeAssistantRunner
{
	public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

	// ws.ConnectAsync inside the client has no timeout of its own; a dropped VPN holds it for the TCP timeout.
	public static readonly TimeSpan AttemptCap = TimeSpan.FromSeconds(15);

	private readonly IHomeAssistantClient _client;
	private readonly LightingEngineHost _engine;
	private readonly ILogger<SteadyHomeAssistantRunner> _logger;
	private readonly TimeSpan _interval;
	private readonly TimeSpan _attemptCap;
	private readonly CancellationTokenSource _disposing = new();
	private readonly Subject<IHomeAssistantConnection> _onConnect = new();
	private readonly Subject<DisconnectReason> _onDisconnect = new();
	private Task? _run;
	private bool _disposed;

	public SteadyHomeAssistantRunner(IHomeAssistantClient client, LightingEngineHost engine, ILogger<SteadyHomeAssistantRunner> logger)
		: this(client, engine, logger, Interval, AttemptCap)
	{
	}

	internal SteadyHomeAssistantRunner(
		IHomeAssistantClient client,
		LightingEngineHost engine,
		ILogger<SteadyHomeAssistantRunner> logger,
		TimeSpan interval,
		TimeSpan attemptCap)
	{
		_client = client ?? throw new ArgumentNullException(nameof(client));
		_engine = engine ?? throw new ArgumentNullException(nameof(engine));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
		_interval = interval;
		_attemptCap = attemptCap;
	}

	public IObservable<IHomeAssistantConnection> OnConnect => _onConnect;

	public IObservable<DisconnectReason> OnDisconnect => _onDisconnect;

	public IHomeAssistantConnection? CurrentConnection { get; private set; }

	public Task RunAsync(string host, int port, bool ssl, string token, TimeSpan timeout, CancellationToken cancelToken) =>
		RunAsync(host, port, ssl, token, "api/websocket", timeout, cancelToken);

	/// <remarks><paramref name="timeout"/> is ignored: the wait between attempts is always <see cref="Interval"/>.</remarks>
	public Task RunAsync(string host, int port, bool ssl, string token, string websocketPath, TimeSpan timeout, CancellationToken cancelToken)
	{
		_run = RunLoopAsync(host, port, ssl, token, websocketPath, cancelToken);
		return _run;
	}

	private async Task RunLoopAsync(string host, int port, bool ssl, string token, string websocketPath, CancellationToken cancelToken)
	{
		using CancellationTokenSource stopping = CancellationTokenSource.CreateLinkedTokenSource(_disposing.Token, cancelToken);

		// Set from the first failure until the next connection, so this runner logs an outage once.
		bool down = false;

		while (!stopping.IsCancellationRequested)
		{
			DisconnectReason reason;

			try
			{
				IHomeAssistantConnection connection = await ConnectOnceAsync(host, port, ssl, token, websocketPath, stopping.Token)
					.ConfigureAwait(false);

				CurrentConnection = connection;
				down = false;

				Task closed = connection.WaitForConnectionToCloseAsync(stopping.Token);
				_onConnect.OnNext(connection);
				await closed.ConfigureAwait(false);
				reason = DisconnectReason.Remote;
			}
			catch (HomeAssistantConnectionException exception) when (exception.Reason == DisconnectReason.Unauthorized)
			{
				_logger.LogError("Home Assistant refused the token, so the connection is not tried again.");
				await DisposeConnectionAsync().ConfigureAwait(false);
				_onDisconnect.OnNext(DisconnectReason.Unauthorized);
				break;
			}
			catch (HomeAssistantConnectionException exception) when (exception.Reason == DisconnectReason.NotReady)
			{
				reason = DisconnectReason.NotReady;
			}
			catch (OperationCanceledException) when (stopping.IsCancellationRequested)
			{
				await DisposeConnectionAsync().ConfigureAwait(false);

				if (!_disposing.IsCancellationRequested)
					_onDisconnect.OnNext(DisconnectReason.Client);

				break;
			}
			catch (OperationCanceledException)
			{
				// The connection's own close, or an attempt that ran out its cap.
				reason = CurrentConnection is null ? DisconnectReason.Error : DisconnectReason.Remote;
			}
			catch (Exception exception)
			{
				_logger.LogDebug(exception, "Connecting to Home Assistant failed.");
				reason = DisconnectReason.Error;
			}

			await DisposeConnectionAsync().ConfigureAwait(false);
			_engine.ReportHomeAssistantStarting(reason == DisconnectReason.NotReady);

			if (!down)
			{
				down = true;
				_logger.LogDebug("Home Assistant is not answering ({Reason}); trying again every {Seconds} s.", reason, _interval.TotalSeconds);
			}

			// Every attempt: the runtime disposes only apps already loaded, so apps that finish loading after the
			// close are taken down by a later one. The runtime logs one Info line per call.
			_onDisconnect.OnNext(reason);

			try
			{
				await Task.Delay(_interval, stopping.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				break;
			}
		}
	}

	private async Task<IHomeAssistantConnection> ConnectOnceAsync(
		string host, int port, bool ssl, string token, string websocketPath, CancellationToken stopping)
	{
		using CancellationTokenSource attempt = CancellationTokenSource.CreateLinkedTokenSource(stopping);
		attempt.CancelAfter(_attemptCap);

		return await _client.ConnectAsync(host, port, ssl, token, websocketPath, attempt.Token).ConfigureAwait(false);
	}

	private async Task DisposeConnectionAsync()
	{
		if (CurrentConnection is not { } connection)
			return;

		CurrentConnection = null;
		await connection.DisposeAsync().ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		if (_disposed)
			return;

		_disposed = true;
		await _disposing.CancelAsync().ConfigureAwait(false);

		if (_run is { IsCompleted: false } run)
			await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(5))).ConfigureAwait(false);

		_onConnect.Dispose();
		_onDisconnect.Dispose();
		_disposing.Dispose();
	}
}
