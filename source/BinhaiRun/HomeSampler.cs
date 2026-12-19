using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace BinhaiRun;

internal sealed class HomeSampler : IDisposable
{
	internal const int SecondsPerRefresh = 4;

	private CancellationTokenSource session;

	private TaskCompletionSource<long> waitingForPosition;

	private long lastClickedPosition;

	private long mostRecentPosition;

	private readonly Stopwatch sinceClick = new Stopwatch();

	private readonly Random intervalRandom = new Random();

	private int nextIntervalSeconds;

	private int intervalBalance;

	internal bool Running => session != null;

	internal long ClickCount { get; private set; }

	internal string Status { get; private set; }

	internal event Action Changed;

	internal bool Start(out string message)
	{
		if (Running)
		{
			message = Status;
			return false;
		}
		CancellationTokenSource active = (session = new CancellationTokenSource());
		ClickCount = 0L;
		lastClickedPosition = -1L;
		mostRecentPosition = -1L;
		sinceClick.Reset();
		intervalBalance = 0;
		message = "正在查找微信小程序的小房子…";
		SetStatus(message);
		Run(active);
		return true;
	}

	private async void Run(CancellationTokenSource active)
	{
		CancellationToken token = active.Token;
		try
		{
			HomeTarget target = await Task.Run(() => HomeTarget.FindSportsWindow());
			token.ThrowIfCancellationRequested();
			InvokePattern invokePattern = ((target == null) ? null : (await FindHomeAfterReload(target, token)));
			InvokePattern first = invokePattern;
			token.ThrowIfCancellationRequested();
			bool manual = first == null;
			if (manual)
			{
				for (int left = 5; left != 0; left--)
				{
					SetStatus("请将鼠标移到微信小程序的小房子上并停住，" + left + " 秒后绑定。");
					await Task.Delay(1000, token);
				}
				target = await Task.Run(() => HomeTarget.PickUnderPointer());
				token.ThrowIfCancellationRequested();
			}
			SetStatus("小房子已绑定，等待新定位点…");
			int staleElements = 0;
			while (true)
			{
				token.ThrowIfCancellationRequested();
				waitingForPosition = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
				long position = await waitingForPosition.Task;
				token.ThrowIfCancellationRequested();
				if (!target.Available())
				{
					throw new InvalidOperationException("小程序窗口已关闭、最小化或切换。");
				}
				Action click;
				if (manual)
				{
					click = await Task.Run(() => target.PrepareManualClick());
					token.ThrowIfCancellationRequested();
				}
				else
				{
					InvokePattern button = await FindHomeAfterReload(target, token);
					token.ThrowIfCancellationRequested();
					if (button == null || !target.Available())
					{
						throw new InvalidOperationException("当前页面找不到已绑定的小房子。");
					}
					click = button.Invoke;
				}
				if (position != mostRecentPosition)
				{
					continue;
				}
				if (!target.Available())
				{
					break;
				}
				try
				{
					click();
				}
				catch (ElementNotAvailableException)
				{
					if (!manual)
					{
						int num;
						staleElements = (num = staleElements + 1);
						if (num <= 2)
						{
							SetStatus("小程序正在刷新页面，等待下一个定位点…");
							continue;
						}
					}
					throw;
				}
				staleElements = 0;
				sinceClick.Restart();
				lastClickedPosition = position;
				nextIntervalSeconds = ChooseNextInterval();
				ClickCount++;
				SetStatus("已刷新 " + ClickCount + " 次 · 通常 3–5 秒 · 坐标时刻 " + (position / 60).ToString("00") + ":" + (position % 60).ToString("00"));
			}
			throw new InvalidOperationException("已绑定的小程序窗口不可用。");
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex3)
		{
			if (session == active)
			{
				session = null;
				SetStatus("采样已停止。" + ex3.GetBaseException().Message);
			}
		}
		finally
		{
			active.Dispose();
		}
	}

	private static async Task<InvokePattern> FindHomeAfterReload(HomeTarget target, CancellationToken token)
	{
		Stopwatch watch = Stopwatch.StartNew();
		while (target.Available())
		{
			token.ThrowIfCancellationRequested();
			InvokePattern button = await Task.Run(() => target.FindHome());
			if (button != null || watch.ElapsedMilliseconds >= 2200)
			{
				return button;
			}
			await Task.Delay(180, token);
		}
		return null;
	}

	private int ChooseNextInterval()
	{
		int num = intervalRandom.Next(5);
		int num2 = 0;
		if (num == 0 && intervalBalance > -2)
		{
			num2 = -1;
		}
		if (num == 4 && intervalBalance < 2)
		{
			num2 = 1;
		}
		intervalBalance += num2;
		return 4 + num2;
	}

	internal void PositionReady(long position)
	{
		if (Running && position > mostRecentPosition)
		{
			TaskCompletionSource<long> taskCompletionSource = waitingForPosition;
			mostRecentPosition = position;
			if (taskCompletionSource != null && (lastClickedPosition < 0 || (position - lastClickedPosition >= nextIntervalSeconds && !(sinceClick.Elapsed.TotalSeconds < (double)nextIntervalSeconds - 0.35))))
			{
				waitingForPosition = null;
				taskCompletionSource.TrySetResult(position);
			}
		}
	}

	internal void Stop()
	{
		CancellationTokenSource cancellationTokenSource = session;
		if (cancellationTokenSource != null)
		{
			session = null;
			cancellationTokenSource.Cancel();
			if (waitingForPosition != null)
			{
				waitingForPosition.TrySetCanceled();
				waitingForPosition = null;
			}
			SetStatus("采样已停止 · 已发送 " + ClickCount + " 次刷新");
		}
	}

	private void SetStatus(string value)
	{
		Status = value;
		this.Changed?.Invoke();
	}

	public void Dispose()
	{
		Stop();
	}
}
