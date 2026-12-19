using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Devices.Geolocation;

namespace TrackSystem;

internal sealed class WindowsConnection : IDisposable
{
	private static readonly SemaphoreSlim windowsReader = new SemaphoreSlim(1, 1);

	private readonly Func<DateTimeOffset, ReferenceFix> nearest;

	private readonly Func<CancellationToken, Task<ReferenceFix>> read;

	private readonly Stopwatch clock = new Stopwatch();

	private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer
	{
		Interval = 200
	};

	private readonly WindowsConnectionEvidence evidence = new WindowsConnectionEvidence();

	private Geolocator locator;

	private Task<ReferenceFix> pending;

	private CancellationTokenSource cancellation;

	private long nextRead;

	private long requestStarted;

	private bool disposed;

	public bool Connected
	{
		get
		{
			if (!disposed)
			{
				return evidence.IsConnected(DateTimeOffset.UtcNow);
			}
			return false;
		}
	}

	public WindowsConnection(Func<DateTimeOffset, ReferenceFix> nearest)
		: this(nearest, null)
	{
	}

	internal WindowsConnection(Func<DateTimeOffset, ReferenceFix> nearest, Func<CancellationToken, Task<ReferenceFix>> reader)
	{
		if (nearest == null)
		{
			throw new ArgumentNullException("nearest");
		}
		this.nearest = nearest;
		read = reader ?? new Func<CancellationToken, Task<ReferenceFix>>(ReadWindows);
		timer.Tick += Tick;
	}

	public void Start()
	{
		if (disposed)
		{
			throw new ObjectDisposedException("WindowsConnection");
		}
		if (!clock.IsRunning)
		{
			evidence.Begin(DateTimeOffset.UtcNow);
			clock.Start();
			timer.Start();
			Tick(this, EventArgs.Empty);
		}
	}

	private async Task<ReferenceFix> ReadWindows(CancellationToken token)
	{
		await windowsReader.WaitAsync(token).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			int num = default(int);
			_ = num;
			_ = 1;
			try
			{
				token.ThrowIfCancellationRequested();
				if (locator == null)
				{
					WindowsConnection windowsConnection = this;
					Geolocator val = new Geolocator();
					val.DesiredAccuracy = (PositionAccuracy)1;
					windowsConnection.locator = val;
				}
				Geocoordinate coordinate = (await locator.GetGeopositionAsync(TimeSpan.Zero, TimeSpan.FromSeconds(4.0)).AsTask<Geoposition>(token).ConfigureAwait(continueOnCapturedContext: false)).Coordinate;
				BasicGeoposition p = coordinate.Point.Position;
				return new ReferenceFix(p.Latitude, p.Longitude, coordinate.Timestamp);
			}
			catch
			{
				locator = null;
				throw;
			}
		}
		finally
		{
			windowsReader.Release();
		}
	}

	private void Tick(object sender, EventArgs args)
	{
		if (disposed)
		{
			return;
		}
		if (pending != null)
		{
			if (!pending.IsCompleted)
			{
				if (clock.ElapsedMilliseconds - requestStarted >= 5000 && !cancellation.IsCancellationRequested)
				{
					evidence.Reset();
					cancellation.Cancel();
				}
				return;
			}
			try
			{
				ReferenceFix result = pending.GetAwaiter().GetResult();
				if (!cancellation.IsCancellationRequested)
				{
					evidence.Observe(result, DateTimeOffset.UtcNow, nearest);
				}
			}
			catch (Exception)
			{
				evidence.Reset();
			}
			finally
			{
				pending = null;
				cancellation.Dispose();
				cancellation = null;
			}
		}
		if (clock.ElapsedMilliseconds < nextRead)
		{
			return;
		}
		requestStarted = clock.ElapsedMilliseconds;
		nextRead = requestStarted + 2000;
		cancellation = new CancellationTokenSource();
		try
		{
			pending = read(cancellation.Token);
		}
		catch (Exception)
		{
			evidence.Reset();
			cancellation.Dispose();
			cancellation = null;
		}
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}
		disposed = true;
		timer.Stop();
		timer.Dispose();
		clock.Stop();
		evidence.Reset();
		if (pending == null)
		{
			return;
		}
		CancellationTokenSource source = cancellation;
		source.Cancel();
		pending.ContinueWith(delegate(Task<ReferenceFix> task)
		{
			if (task.IsFaulted)
			{
				GC.KeepAlive(task.Exception);
			}
			source.Dispose();
		}, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		pending = null;
		cancellation = null;
	}
}
