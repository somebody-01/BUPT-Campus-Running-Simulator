// .NET Framework x64, from the repository root:
// csc /nologo /codepage:65001 /platform:x64 /out:RunWindowTests.exe tests\RunWindowTests.cs
// RunWindowTests.exe <path-to-built-app.exe>
// Keep the form hidden. No app entry point, saved profile, live device portal,
// Windows location provider or WeChat window is used.
using System;
using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class RunWindowTests
{
	private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
	private static readonly Color Alert = Color.FromArgb(248, 199, 206);
	private static readonly Color Primary = Color.FromArgb(78, 50, 130);
	private static Assembly app;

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

	private static void Click(Button button)
	{
		Require(button.Enabled, "Disabled action: " + button.Text);
		// PerformClick requires a visible form. Showing it would start a real session.
		Call(button, "OnClick", EventArgs.Empty);
	}

	private static void ExpectButton(Button button, string text, bool enabled = true)
	{
		Require(button.Text == text && button.Enabled == enabled,
			button.Name + " expected " + text + " (enabled=" + enabled + "), got " +
			button.Text + " (enabled=" + button.Enabled + ")");
	}

	private static void SetPhase(Form form, string name)
	{
		Set(form, "phase", Enum.Parse(Get(form, "phase").GetType(), name));
		Call(form, "UpdateRunButton");
	}

	private static bool Refreshing(Form form)
	{
		var sampler = Get(form, "sampler");
		return (bool)sampler.GetType().GetProperty("Running", Instance).GetValue(sampler, null);
	}

	private static int ButtonCount(Control parent)
	{
		int count = parent is Button ? 1 : 0;
		foreach (Control child in parent.Controls) count += ButtonCount(child);
		return count;
	}

	private static void CheckControls(Form form)
	{
		var controls = form.Controls.Find("RunToggle", true);
		// One run action plus setup, advanced settings and help.
		Require(controls.Length == 1 && controls[0] == Get(form, "start") && ButtonCount(form) == 4,
			"Expected a single run toggle");
		Require(form.BackColor == Color.FromArgb(30, 30, 30), "Dark window background");
		foreach (string name in new[] { "WeChatAutoPause", "WeChatDistanceStatus" })
			Require(form.Controls.Find(name, true).Length == 0, "Unexpected control " + name);
		foreach (string name in new[] { "stop", "sample", "autoPause", "distanceStatus", "distanceGuard",
			"runGuard", "distanceRead", "pauseRequest", "recognitionStartKm", "missingCheckpointNotice",
			"nextDistanceRead", "elapsedBeforeResume", "autoPauseUsed", "ToggleAutoPause", "CheckAutoPause",
			"UpdateAutoPauseButton", "DisableAutoPause", "RecognitionThreshold", "DistanceMessage",
			"ApplyDistance", "PauseRun", "ResumeRun", "PauseMiniProgram" })
			Require(form.GetType().GetMember(name, Instance).Length == 0, "Unexpected run member " + name);
		Require(!Enum.IsDefined(Get(form, "phase").GetType(), "Paused"), "Unexpected run phase");
		foreach (string name in new[] { "BinhaiRun.WeChatDistanceReader", "BinhaiRun.WeChatPauseGuard" })
			Require(app.GetType(name) == null, "Unexpected type " + name);
		foreach (string name in new[] { "BinhaiRun.HomeSampler", "BinhaiRun.HomeTarget" })
			Require(app.GetType(name, true).GetMember("MatchesWindow", Instance).Length == 0, "Unexpected window matcher");
		var parameters = app.GetType("BinhaiRun.HomeSampler", true).GetMethod("Start", Instance).GetParameters();
		Require(parameters.Length == 1 && parameters[0].IsOut && parameters[0].ParameterType == typeof(string).MakeByRefType(),
			"Expected Start(out string)");
		// Check for the former input entry points even if moved to another class.
		foreach (Type type in app.GetTypes())
			foreach (MethodInfo method in type.GetMethods(Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
				Require(method.Name != "HoldOnce" && method.Name != "PauseAsync" && method.Name != "Press" &&
					method.Name != "PauseMiniProgram", "Unexpected input method " + type.Name + "." + method.Name);
		Console.WriteLine("PASS single run action and compiled interface");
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
			Require(((Label)Get(form, "courseSummary")).Text.Contains("每圈 400 米"), "Lap distance");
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

	private static void CheckPreview(Form form)
	{
		var run = (Button)Get(form, "start");
		var picker = (ComboBox)Get(form, "coursePicker");
		var timer = (Timer)Get(form, "timer");
		var clock = (Stopwatch)Get(form, "clock");
		var map = (Control)Get(form, "map");
		// Reserve the port without listening so even the initial preview fix
		// cannot reach a local NMEA client.
		int port = (int)app.GetType("BinhaiRun.NmeaFeed", true)
			.GetField("Port", BindingFlags.NonPublic | BindingFlags.Static).GetRawConstantValue();
		using (var reservation = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
		{
			reservation.ExclusiveAddressUse = true;
			reservation.Bind(new IPEndPoint(IPAddress.Loopback, port));
			for (int i = 0; i < 2; ++i)
			{
				ExpectButton(run, "只看路线");
				Require(run.BackColor == Primary && run.ForeColor == Color.White, "Idle action color");
				Click(run);
				ExpectButton(run, "停止预览");
				Require(((Label)Get(form, "sampleResult")).Text.Contains("端口不可用"), "Expected map-only preview");
				Require(run.BackColor == Alert && Get(form, "phase").ToString() == "Running" && timer.Enabled &&
					clock.IsRunning && (int)Get(form, "current") == 0 && Get(form, "portal") == null &&
					Get(form, "windowsConnection") == null && !Refreshing(form), "Preview startup");
				picker.SelectedIndex = 2;
				Require(!picker.Enabled && picker.SelectedIndex == 0, "Running course lock");
				var first = (ICollection)Get(form, "lapFixes");
				((Task)Call(form, "TickAt", 2.0)).GetAwaiter().GetResult();
				Require((int)Get(map, "Current") == 2 && ((Label)Get(form, "elapsed")).Text == "00:02", "Preview time");
				((Task)Call(form, "TickAt", (double)first.Count)).GetAwaiter().GetResult();
				Require(object.ReferenceEquals(first, Get(map, "PreviousLap")) && (int)Get(map, "Current") == 1 &&
					((Label)Get(form, "lap")).Text == "第 2 圈" && ((Label)Get(form, "previousLapTime")).Text != "—" &&
					!Refreshing(form), "Continuous laps in offline preview");
				Click(run);
				Require(Get(form, "phase").ToString() == "Stopped" && !timer.Enabled && !clock.IsRunning && picker.Enabled &&
					Get(form, "feed") == null && !Refreshing(form), "Preview stop/reset");
				ExpectButton(run, "只看路线");
			}
		}
		Console.WriteLine("PASS offline preview, continuous laps, course lock and restart");
	}

	private static void CheckRestore(Form form, object options)
	{
		var run = (Button)Get(form, "start");
		var picker = (ComboBox)Get(form, "coursePicker");
		Set(options, "Enabled", true);
		SetPhase(form, "Connecting");
		ExpectButton(run, "正在启动…", false);
		SetPhase(form, "Stopping");
		ExpectButton(run, "正在恢复定位…", false);
		// Simulate a failed release. Retry with no live session.
		((Button)Get(form, "setup")).Enabled = false;
		SetPhase(form, "RestorePending");
		ExpectButton(run, "重试恢复");
		Require(run.BackColor == Color.FromArgb(250, 230, 214) && !picker.Enabled, "Restore warning and course lock");
		Click(run);
		Require(Get(form, "phase").ToString() == "Stopped" && picker.Enabled && !Refreshing(form), "Retry to idle");
		ExpectButton(run, "先登录门户");

		// Check the configured restart caption only. Never click with dummy credentials.
		int http = (int)app.GetType("BinhaiRun.PortalEndpoint", true)
			.GetProperty("HttpPort", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null, null);
		Set(options, "ManualAddress", true);
		Set(options, "Address", http == 65535 ? "https://localhost:65534" : "https://localhost:65535");
		Set(options, "User", "offline");
		Set(options, "Password", "offline");
		Call(form, "ShowConfiguration", "");
		ExpectButton(run, "开始模拟");
		Require(run.BackColor == Primary && run.ForeColor == Color.White, "Restart color");
		Set(options, "Password", "");
		Set(options, "User", "");
		Set(options, "Address", "");
		Set(options, "ManualAddress", false);
		Console.WriteLine("PASS restore retry and login transitions");
	}

	private static void CheckRefresh(Form form)
	{
		var run = (Button)Get(form, "start");
		var status = (Label)Get(form, "sampleResult");
		((Button)Get(form, "setup")).Enabled = false;
		SetPhase(form, "Running");
		ExpectButton(run, "停止并恢复定位");
		Require(run.BackColor == Alert, "Running stop color");
		using (var feed = (IDisposable)Create("BinhaiRun.NmeaFeed"))
		{
			Set(form, "feed", feed);
			Call(form, "BeginRefresh");
			Require(!Refreshing(form), "Refresh without a portal");
			// Mark the connection as present only for the refresh gate. No
			// timer, location delivery or UIA worker runs in this test.
			Set(form, "portal", FormatterServices.GetUninitializedObject(app.GetType("TrackSystem.PortalSession", true)));
			try
			{
				Call(form, "BeginRefresh");
				Call(form, "BeginRefresh");
				Require(Refreshing(form) && (bool)Get(form, "samplingRequested") &&
					status.Text.Contains("等待微信") && status.Text.Contains("跑步") && status.Text.Contains("自动刷新"),
					"Expected one session waiting for the running page");
			}
			finally { Set(form, "portal", null); }
			Click(run);
			ExpectButton(run, "先登录门户");
			Require(Get(form, "phase").ToString() == "Stopped" && Get(form, "feed") == null &&
				!Refreshing(form) && status.Text.Contains("已停止刷新") && ((ComboBox)Get(form, "coursePicker")).Enabled,
				"Stop must reset the form and end refresh");
		}
		Console.WriteLine("PASS waiting for a running page and stopping automatic refresh");
	}

	[STAThread]
	public static int Main(string[] args)
	{
		try
		{
			if (args.Length != 1) throw new ArgumentException("Usage: RunWindowTests.exe <path-to-built-app.exe>");
			app = Assembly.LoadFrom(args[0]);
			var options = Create("BinhaiRun.PortalOptions", false);
			using (var form = (Form)Create("BinhaiRun.RunWindow", options, false))
			{
				CheckControls(form);
				CheckCourses(form);
				CheckPreview(form);
				CheckRestore(form, options);
				CheckRefresh(form);
			}
			Console.WriteLine("PASS run window, four courses, preview, restore and refresh");
			return 0;
		}
		catch (Exception e)
		{
			Console.Error.WriteLine(e);
			return 1;
		}
	}
}
