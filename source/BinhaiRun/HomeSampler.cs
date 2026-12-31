using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace BinhaiRun;

internal sealed class HomeSampler : IDisposable
{
	internal const int SecondsPerRefresh = 4;

	internal delegate (bool Clicked, string Message, int RetrySeconds) Probe(Func<bool> current);

	// A stopped worker may still be inside another process's UIA provider.
	// Its binding, outstanding fix and scheduling state belong to it alone.
	private sealed class Session
	{
		internal readonly HomeTarget Target;
		internal readonly Probe Refresh;
		internal readonly Stopwatch SinceAttempt = new Stopwatch();
		internal long Latest = -1;
		internal long Attempt = -1;
		internal int Interval;
		internal int Balance;
		internal bool Busy;

		internal Session(Func<Probe> createProbe)
		{
			if (createProbe != null) Refresh = createProbe();
			else
			{
				Target = new HomeTarget();
				Refresh = Target.Refresh;
			}
		}
	}

	private readonly Func<Probe> createProbe;
	private readonly Random intervalRandom = new Random();
	private volatile Session session;

	internal HomeSampler() { }

	internal HomeSampler(Func<Probe> createProbe) => this.createProbe = createProbe;

	internal bool Running => session != null;
	internal bool MatchesWindow(IntPtr window) => session?.Target?.MatchesWindow(window) ?? true;
	internal long ClickCount { get; private set; }
	internal string Status { get; private set; }
	internal event Action Changed;

	internal bool Start(out string message, bool resume = false)
	{
		if (Running)
		{
			message = Status;
			return false;
		}
		session = new Session(createProbe);
		if (!resume) ClickCount = 0;
		message = "等待微信开始跑步，随后自动刷新";
		SetStatus(message);
		return true;
	}

	// Only a newly confirmed location can schedule a check. No timer or
	// pending click survives a pause, a stop or a loss of location output.
	internal async void PositionReady(long position)
	{
		var active = session;
		if (active == null || position <= Interlocked.Read(ref active.Latest)) return;
		Interlocked.Exchange(ref active.Latest, position);
		if (active.Busy || (active.Attempt >= 0 &&
			(position - active.Attempt < active.Interval ||
			 active.SinceAttempt.Elapsed.TotalSeconds < active.Interval - 0.35))) return;

		active.Busy = true;
		active.Attempt = position;
		active.SinceAttempt.Restart();
		bool Current() => session == active && Interlocked.Read(ref active.Latest) == position &&
			active.SinceAttempt.ElapsedMilliseconds < 2000;
		(bool Clicked, string Message, int RetrySeconds) result;
		try
		{
			result = await Task.Run(() => active.Refresh(Current));
		}
		catch (Exception)
		{
			// UIA may disappear while WeChat replaces the document.
			result = (false, "暂时无法识别微信跑步页，正在重试", 3);
		}
		if (session != active) return;
		active.Busy = false;
		if (!result.Clicked)
		{
			if (Interlocked.Read(ref active.Latest) != position)
			{
				active.Interval = 1;
				return;
			}
			active.Interval = result.RetrySeconds;
			SetStatus(result.Message);
			return;
		}
		active.SinceAttempt.Restart();
		active.Interval = ChooseNextInterval(active);
		ClickCount++;
		SetStatus("已刷新 " + ClickCount + " 次 · 通常 3–5 秒 · 坐标时刻 " +
			(position / 60).ToString("00") + ":" + (position % 60).ToString("00"));
	}

	private int ChooseNextInterval(Session active)
	{
		int value = intervalRandom.Next(5);
		int delta = value == 0 && active.Balance > -2 ? -1 :
			value == 4 && active.Balance < 2 ? 1 : 0;
		active.Balance += delta;
		return SecondsPerRefresh + delta;
	}

	internal void Stop()
	{
		if (session == null) return;
		session = null;
		SetStatus("已停止刷新 · 共刷新 " + ClickCount + " 次");
	}

	private void SetStatus(string value)
	{
		if (Status == value) return;
		Status = value;
		Changed?.Invoke();
	}

	public void Dispose() => Stop();
}
