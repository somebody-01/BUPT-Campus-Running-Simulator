// Compile with HomeSampler.cs and HomeTarget.cs using the desktop references.
// No window, cursor, location provider or UI Automation client is contacted.
using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Threading;
using BinhaiRun;

internal static class HomeSamplerTests
{
	private static void Check(bool ok, string reason)
	{
		if (!ok) throw new Exception(reason);
	}

	// Keep completion separate from the worker, as in the WinForms event loop.
	private sealed class Pump : SynchronizationContext
	{
		private readonly BlockingCollection<Action> callbacks = new BlockingCollection<Action>();

		public override void Post(SendOrPostCallback callback, object state) =>
			callbacks.Add(() => callback(state));

		internal void Next()
		{
			Check(callbacks.TryTake(out var work, 5000), "missing completion");
			work();
		}
	}

	private static void ManualBinding()
	{
		var home = new byte[400];
		var back = new byte[400];
		for (int y = 2; y <= 17; ++y)
		{
			int dx = Math.Min(7, y - 2);
			home[y * 20 + 10 - dx] = home[y * 20 + 10 + dx] = 255;
			back[y * 20 + 5 + Math.Abs(10 - y)] = 255;
		}
		Check(HomeTarget.LooksLikeHome(home), "roof and walls");
		Check(!HomeTarget.LooksLikeHome(back) && !HomeTarget.LooksLikeHome(new byte[400]), "back or blank");
		for (int i = 0; i < home.Length; ++i) home[i] = (byte)(255 - home[i]);
		Check(HomeTarget.LooksLikeHome(home), "light background");
		Check(HomeTarget.ManualArea(new Point(46, 44), 192), "200% home center");
		Check(HomeTarget.ManualArea(new Point(23, 22), 96), "100% home center");
		Check(HomeTarget.ManualArea(new Point(35, 33), 144), "150% home center");
		Check(!HomeTarget.ManualArea(new Point(23, 22), 0), "missing DPI");
		foreach (var point in new[] { new Point(5, 22), new Point(95, 22), new Point(23, 4), new Point(23, 53) })
			Check(!HomeTarget.ManualArea(point, 96), "not an icon " + point);
		Check(HomeTarget.AllowsIcon("", "Image", ""), "unlabelled icon");
		Check(HomeTarget.AllowsIcon("首页", "", "home"), "home label");
		foreach (string label in new[] { "返回", "上一步", "关闭", "BUPT智慧体育", "菜单", "开始乐跑" })
			Check(!HomeTarget.AllowsIcon(label, "", ""), "non-home label " + label);
		Check(!HomeTarget.AllowsIcon("", "NavBackButton", ""), "back class");
		Check(!HomeTarget.AllowsIcon("", "", "wx-title"), "title id");
	}

	private static int Main()
	{
		ManualBinding();
		Check(!new HomeTarget().Refresh(() => false).Clicked, "expired work");
		var pump = new Pump();
		SynchronizationContext.SetSynchronizationContext(pump);
		using var entered = new ManualResetEventSlim();
		using var proceed = new ManualResetEventSlim();
		int calls = 0, clicks = 0, sessions = 0;
		bool running = false, valid = false;
		HomeSampler.Probe Create()
		{
			sessions++;
			return current =>
			{
				Interlocked.Increment(ref calls);
				entered.Set();
				if (!proceed.Wait(5000)) throw new TimeoutException();
				valid = current();
				if (valid && running) Interlocked.Increment(ref clicks);
				return valid && running ? (true, null, 0) : (false, "waiting", 3);
			};
		}

		using var sampler = new HomeSampler(Create);
		void Begin(long position)
		{
			entered.Reset();
			proceed.Reset();
			sampler.PositionReady(position);
			Check(entered.Wait(5000), "no probe at position " + position);
		}
		void Finish()
		{
			proceed.Set();
			pump.Next();
		}

		Check(sampler.Start(out string waiting) && sampler.Running && !sampler.Start(out _), "single start");
		Check(calls == 0 && sessions == 1 && sampler.Status == waiting && waiting.Contains("等待微信") &&
			waiting.Contains("跑步") && waiting.Contains("自动刷新"), "wait for first fix");
		Begin(1);
		Finish();
		Check(sampler.Running && clicks == 0 && sampler.Status == "waiting", "wait for running page");
		sampler.PositionReady(1);
		sampler.PositionReady(2);
		Check(calls == 1, "duplicate or early position");
		running = true;
		Thread.Sleep(3000);
		Begin(4);
		Finish();
		Check(clicks == 1 && sampler.ClickCount == 1, "refresh when the running page becomes available");
		sampler.PositionReady(5);
		sampler.PositionReady(6);
		Check(calls == 2, "respect refresh interval");

		sampler.Stop();
		sampler.PositionReady(7);
		Check(!sampler.Running && calls == 2 && sampler.ClickCount == 1, "stop cancels scheduling and keeps total");
		Check(sampler.Start(out string initial) && sampler.ClickCount == 0, "new run");
		Begin(1);
		sampler.PositionReady(2);
		Finish();
		Check(!valid && calls == 3 && clicks == 1 && sampler.Status == initial, "stale location");

		sampler.Stop();
		sampler.Start(out _);
		Begin(1);
		sampler.Stop();
		sampler.Start(out string latest);
		Finish();
		Check(!valid && clicks == 1 && sampler.ClickCount == 0 && sampler.Status == latest,
			"old work cannot click or change a restarted session");
		Begin(1);
		Finish();
		Check(sessions == 4 && clicks == 2 && sampler.ClickCount == 1, "independent new binding");
		sampler.Stop();
		Check(sampler.Start(out string fresh) && fresh == waiting && sampler.ClickCount == 0, "reset for next run");
		Begin(1);
		Finish();
		Check(sessions == 5 && clicks == 3 && sampler.ClickCount == 1, "count only the new run");
		Console.WriteLine("PASS automatic refresh, waiting, cancellation and stale results");
		return 0;
	}
}
