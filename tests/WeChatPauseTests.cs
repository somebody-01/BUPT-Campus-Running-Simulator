// .NET Framework x64, from the repository root:
// csc /nologo /codepage:65001 /platform:x64 /out:PauseTests.exe tests\WeChatPauseTests.cs
// PauseTests.exe <path-to-built-app.exe>
// Uses the actual compiled form without running its entry point, opening the
// portal, accessing Windows location or needing WeChat or a live sports app.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using CancellationToken = System.Threading.CancellationToken;
using PauseResult = System.ValueTuple<bool, string>;

internal static class WeChatPauseTests
{
	private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
	private const string TwoPoints = "滨海打卡点1\n滨海打卡点2";
	private const string ThreePoints = TwoPoints + "\n滨海打卡点3";
	private static Assembly app;
	private static Type guardType;

	private static object Create(string name, params object[] args)
	{
		return Activator.CreateInstance(app.GetType(name, true), Instance, null, args, null);
	}

	private static object Get(object o, string field) { return o.GetType().GetField(field, Instance).GetValue(o); }
	private static void Set(object o, string field, object value) { o.GetType().GetField(field, Instance).SetValue(o, value); }
	private static object Call(object o, string method, params object[] args)
	{
		return o.GetType().GetMethod(method, Instance).Invoke(o, args);
	}

	private static void Require(bool ok, string message)
	{
		if (!ok) throw new InvalidOperationException(message);
	}

	private static object Read(object guard, double? km, int second, string expected, int window = 123,
		int? remaining = 0, string key = TwoPoints)
	{
		object result = Call(guard, "Observe", new IntPtr(window), km, (double)second, remaining, key);
		Require(result.ToString() == expected, "Expected " + expected + ", got " + result);
		return result;
	}

	private static void CheckLimits()
	{
		var gate = guardType.GetMethod("CanRead", BindingFlags.NonPublic | BindingFlags.Static);
		var draw = guardType.GetMethod("DrawStartKm", BindingFlags.NonPublic | BindingFlags.Static);
		for (int i = 0; i < 250; ++i)
		{
			double start = (double)draw.Invoke(null, null);
			Require(start >= 5.01 && start <= 5.89 && Math.Abs(start * 100 - Math.Round(start * 100)) < 1E-6, "Random range");
			foreach (double estimate in new[] { 0, 5.00, start - 0.001, start, 5.89, 6.10, double.NaN })
				Require((bool)gate.Invoke(null, new object[] { estimate, start }) == (estimate >= start), "Recognition threshold");
		}
		var g = Activator.CreateInstance(guardType, true);
		Read(g, null, 0, "Unreadable");
		Read(g, double.NaN, 1, "Unreadable");
		Read(g, 5.50, 2, "Unreadable", 0);
		Read(g, 5.00, 3, "Tracking");
		Read(g, 5.01, 5, "Confirming");
		Read(g, null, 7, "Unreadable");
		Read(g, 5.02, 9, "Confirming");
		Read(g, 5.02, 21, "Confirming");
		Read(g, 5.03, 23, "MissingPoints", remaining: 1);
		Read(g, 5.03, 25, "UnknownPoints", remaining: null);
		Read(g, 5.03, 27, "Confirming");
		Read(g, 5.04, 29, "Pause");
		g = Activator.CreateInstance(guardType, true);
		Read(g, 5.99, 0, "Confirming");
		Read(g, 6.00, 2, "TooLate");
		Read(Activator.CreateInstance(guardType, true), 6.20, 0, "TooLate");
		g = Activator.CreateInstance(guardType, true);
		Read(g, 5.50, 0, "Confirming");
		Read(g, 5.50, 0, "Confirming");
		Read(g, 5.50, 2, "WindowChanged", 456);
		Read(g, 5.49, 4, "Inconsistent");
		Read(g, 5.85, 6, "Inconsistent");
		g = Activator.CreateInstance(guardType, true);
		Read(g, 5.40, 0, "Confirming");
		Read(g, 5.50, 2, "Confirming");
		Read(g, 5.50, 4, "Pause");
		g = Activator.CreateInstance(guardType, true);
		Read(g, 5.30, 0, "Confirming");
		Read(g, 5.40, 2, "Confirming");
		Read(g, 5.50, 4, "Inconsistent");
		g = Activator.CreateInstance(guardType, true);
		Read(g, 5.20, 0, "Confirming");
		Read(g, 5.21, 2, "Confirming", key: ThreePoints);
		Read(g, 5.22, 4, "IncompleteSet");
		Read(g, 5.23, 6, "IncompleteSet");
		Call(g, "Interrupt");
		Read(g, 5.23, 8, "IncompleteSet");
		Read(g, 5.24, 10, "Confirming", key: ThreePoints);
		Call(g, "Interrupt");
		Read(g, 5.25, 12, "Confirming", key: ThreePoints);
		Read(g, 5.26, 14, "Pause", key: ThreePoints);
		g = Activator.CreateInstance(guardType, true);
		Read(g, 5.20, 0, "UnknownPoints", remaining: null, key: ThreePoints);
		Read(g, 5.21, 2, "IncompleteSet");
		Read(g, 5.22, 4, "IncompleteSet", key: "滨海打卡点1\n滨海打卡点2\n沙河打卡点3");
		Read(g, 5.23, 6, "IncompleteSet", key: null);
		Read(g, 5.24, 8, "WindowChanged", window: 789, key: ThreePoints);
		Console.WriteLine("PASS recognition gate, missing/late/invalid samples, window identity and fresh confirmation");
	}

	private static void CheckCourses(Form form)
	{
		var picker = (ComboBox)Get(form, "coursePicker");
		var map = (Control)Get(form, "map");
		Require(picker.Items.Count == 4 && picker.SelectedIndex == 0, "Default course");
		var names = new[] { "海南滨海体育场", "沙河运动场", "西土城运动场", "海南游泳馆旁田径场" };
		string priorCoordinates = "";
		foreach (int index in new[] { 0, 1, 2, 3, 0 })
		{
			picker.SelectedIndex = index;
			Require(picker.SelectedItem.ToString() == names[index], "Course menu");
			Require((int)Get(form, "current") == 0 && !(bool)Get(map, "HasStarted"), "Course reset");
			Require(object.ReferenceEquals(Get(form, "lapFixes"), Get(map, "Fixes")), "Map/track binding");
			string coordinates = ((Label)Get(form, "coords")).Text;
			Require(coordinates != priorCoordinates, "Coordinates remained unchanged");
			priorCoordinates = coordinates;
			using (var bitmap = new Bitmap(map.Width, map.Height))
				map.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
		}
		Console.WriteLine("PASS four-course picker, map binding and offscreen rendering");
	}

	private static void CheckPause(Form form, object options, string scenario)
	{
		var picker = (ComboBox)Get(form, "coursePicker");
		var button = (Button)Get(form, "autoPause");
		var clock = (Stopwatch)Get(form, "clock");
		var timer = (Timer)Get(form, "timer");
		Require(!button.Enabled, "Idle button");
		Set(form, "phase", Enum.Parse(Get(form, "phase").GetType(), "Running"));
		Call(form, "UpdateAutoPauseButton");
		Require(!button.Enabled, "Preview must not read WeChat");
		((Button)Get(form, "setup")).Enabled = false;
		picker.SelectedIndex = 2;
		Require(!picker.Enabled && picker.SelectedIndex == 0, "Running course lock");
		// Supply inactive objects for rendering the running state. Neither
		// StartAsync nor the local feed's Start method is invoked.
		using (var portal = (IDisposable)Create("TrackSystem.PortalSession", "https://localhost:50443", "", "", "", ""))
		using (var feed = (IDisposable)Create("BinhaiRun.NmeaFeed"))
		{
			Set(form, "portal", portal);
			Set(form, "feed", feed);
			Set(options, "Enabled", true);
			Set(form, "recognitionStartKm", 5.81);
			Call(form, "UpdateAutoPauseButton");
			Require(button.Enabled, "Toggle unavailable");
			var notice = (Label)Get(form, "distanceStatus");
			foreach (string decision in new[] { "TooLate", "Inconsistent" })
			{
				Call(form, "ToggleAutoPause");
				var boundary = Activator.CreateInstance(guardType, true);
				Read(boundary, 5.49, 1, "Confirming");
				double boundaryKm = decision == "TooLate" ? 6.00 : 5.00;
				Call(form, "ApplyDistance", Read(boundary, boundaryKm, 3, decision, remaining: 1), boundaryKm, "", "未打卡 田径场西（12 米）", "田径场西");
				Require(Get(form, "distanceGuard") == null && Get(form, "phase").ToString() == "Running" &&
					notice.Text.Contains("已关闭") && notice.Text.Contains("田径场西") && notice.Text.Contains("手动长按暂停"),
					"Missing checkpoint alert lost at boundary");
			}
			Call(form, "ToggleAutoPause");
			Require(Get(form, "distanceGuard") != null && Get(form, "distanceRead") == null, "Early read");
			var firstGuard = Get(form, "distanceGuard");
			Call(form, "ToggleAutoPause");
			Require(Get(form, "distanceGuard") == null, "Opt out");
			Call(form, "ToggleAutoPause");
			var guard = Get(form, "distanceGuard");
			Require(object.ReferenceEquals(firstGuard, guard), "Switch discarded the window history");
			Require((double)Get(form, "recognitionStartKm") == 5.81, "Threshold redrawn");
			Set(form, "current", 15);
			clock.Start();
			timer.Start();
			Call(form, "ApplyDistance", Read(guard, 5.49, 1, "MissingPoints", remaining: 1), 5.49, "", "缺 2 号点，距离 15 米", "2");
			Require(notice.Text.Contains("2 号点") && notice.Text.Contains("手动") && notice.ForeColor.R > notice.ForeColor.G * 2, "Manual alert");
			Call(form, "ApplyDistance", Read(guard, null, 3, "Unreadable"), null, "微信已暂停", "", null);
			Require(notice.Text.Contains("2 号点") && clock.IsRunning, "Manual checkpoint notice lost");
			Call(form, "ApplyDistance", Read(guard, null, 3, "Unreadable"), null, "未读到里程", "缺田径场西，距离 18 米", "田径场西");
			Require(notice.Text.Contains("田径场西") && !notice.Text.Contains("2 号点") && clock.IsRunning, "Unreadable distance hid a known point");
			Call(form, "ApplyDistance", Read(guard, null, 3, "Unreadable"), null, "未读到里程", "", "");
			Require(!notice.Text.Contains("田径场西") && clock.IsRunning, "Old point retained after fresh checkpoint status");
			Call(form, "ApplyDistance", Read(guard, 5.49, 4, "UnknownPoints", remaining: null), 5.49, "", "缺 1 号点，距离 12 米", "1");
			Require(notice.Text.Contains("1 号点") && notice.Text.Contains("12 米") && !notice.Text.Contains("2 号点") &&
				notice.Text.Contains("手动长按暂停") && notice.ForeColor.R > notice.ForeColor.G * 2 && clock.IsRunning, "Partial row replaced current missing point");
			Call(form, "ApplyDistance", Read(guard, 5.49, 6, "IncompleteSet", remaining: null, key: "滨海打卡点2"), 5.49, "", "缺 2 号点，距离 8 米", "2");
			Require(notice.Text.Contains("2 号点") && !notice.Text.Contains("1 号点") && notice.Text.Contains("继续跑步") &&
				notice.ForeColor.R > notice.ForeColor.G * 2 && clock.IsRunning, "Partial set lost manual guidance");
			Call(form, "ApplyDistance", Read(guard, 5.49, 8, "UnknownPoints", remaining: null), 5.49, "", "记录未读全", null);
			Require(!notice.Text.Contains("2 号点") && !notice.Text.Contains("已全部打卡") && clock.IsRunning, "Stale point reused");
			Call(form, "ApplyDistance", Read(guard, 5.50, 10, "Confirming"), 5.50, "", "已完成", "");
			Require(clock.IsRunning, "Single read triggered pause");
			Call(form, "ApplyDistance", Read(guard, 5.51, 12, "Pause"), 5.51, "", "已完成", "");
			Require(Get(form, "phase").ToString() == "Paused" && !clock.IsRunning && !timer.Enabled, "Pause");
			Require(!button.Enabled && !picker.Enabled && ((Button)Get(form, "start")).Enabled, "Paused controls");
			((Task)Call(form, "TickAt", 9000.0)).GetAwaiter().GetResult();
			Require((int)Get(form, "current") == 15, "Advanced during pause");
			// Controlled result only. No Windows input is sent to any window.
			int attempts = 0;
			var reply = new TaskCompletionSource<PauseResult>();
			CancellationToken observed = CancellationToken.None;
			Func<IntPtr, double, string, CancellationToken, Task<PauseResult>> fake = delegate(IntPtr h, double km, string key, CancellationToken token)
			{
				Require(h == new IntPtr(123) && km == 5.51 && key == TwoPoints &&
					!clock.IsRunning && !timer.Enabled, "Action target/order");
				observed = token;
				attempts++;
				return reply.Task;
			};
			System.Threading.SynchronizationContext.SetSynchronizationContext(null);
			var request = (Task)Call(form, "PauseMiniProgram", new IntPtr(123), 5.51, TwoPoints, fake);
			((Task)Call(form, "PauseMiniProgram", new IntPtr(123), 5.51, TwoPoints, fake)).GetAwaiter().GetResult();
			Require(attempts == 1, "Duplicate pause request");
			var status = (Label)Get(form, "sampleResult");
			if (scenario != "cancel")
			{
				reply.SetResult(new PauseResult(scenario == "confirm", "未确认。"));
				Require(request.Wait(2000), "Pause response timeout");
				Require(status.Text.Contains(scenario == "confirm" ? "已确认" : "手动核对"), "Pause feedback");
			}
			Call(form, "ResumeRun");
			Require((double)Get(form, "elapsedBeforeResume") == 15 && timer.Enabled && clock.IsRunning, "Resume clock");
			Require(!button.Enabled && Get(form, "distanceGuard") == null, "Re-armed on resume");
			timer.Stop();
			if (scenario == "cancel")
			{
				Require(observed.IsCancellationRequested, "Pending action was not cancelled");
				string resumed = status.Text;
				reply.SetResult(new PauseResult(true, "late"));
				Require(request.Wait(2000) && status.Text == resumed, "Late action overwrote resumed UI");
			}
			Set(form, "portal", null);
			Set(options, "Enabled", false);
			((Task)Call(form, "StopRun", (object)null)).GetAwaiter().GetResult();
			Require(!(bool)Get(form, "autoPauseUsed") && !timer.Enabled && picker.Enabled && Get(form, "runGuard") == null, "Stop reset");
		}
		Console.WriteLine("PASS opt in/out, single pause, " + scenario + ", resume without catch-up and stop reset");
	}

	[STAThread]
	public static int Main(string[] args)
	{
		try
		{
			app = Assembly.LoadFrom(args[0]);
			guardType = app.GetType("BinhaiRun.WeChatPauseGuard", true);
			CheckLimits();
			var options = Create("BinhaiRun.PortalOptions", false);
			using (var form = (Form)Create("BinhaiRun.RunWindow", options, false))
			{
				CheckCourses(form);
				CheckPause(form, options, "confirm");
				CheckPause(form, options, "manual");
				CheckPause(form, options, "cancel");
			}
			Console.WriteLine("PASS WeChat pause and course selector");
			return 0;
		}
		catch (Exception e)
		{
			Console.Error.WriteLine(e);
			return 1;
		}
	}
}
