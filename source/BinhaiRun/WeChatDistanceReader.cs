using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace BinhaiRun;

// Read only accessible text from the running page. No screen capture, network,
// persisted page data, mouse movement or fallback to a simulated distance.
internal static class WeChatDistanceReader
{
	private const string MissingWindow = "请还原「BUPT智慧体育」并只保留一个窗口";
	private const string NoRead = "未读到微信里程，请检查跑步页";
	private const string NotConfirmed = "未确认微信暂停，请手动核实";
	private const string HoldLabel = "长按暂停";
	private static int busy;

	// One scope per simulation. A page refresh may temporarily omit the
	// count or a whole row, but a new run gets a fresh scope.
	internal sealed class PointScope
	{
		private IntPtr owner;
		private int minimum;
		private int? lastSeconds;

		internal bool Enough(IntPtr window, int rows, int states, int bare, int? declared)
		{
			if (window == IntPtr.Zero) return false;
			if (owner == IntPtr.Zero) owner = window;
			if (owner != window) return false;
			int observed = Math.Max(rows + bare, states);
			minimum = Math.Max(minimum, Math.Max(observed, declared.GetValueOrDefault()));
			return rows >= minimum;
		}

		internal bool Advance(IntPtr window, List<string> visible)
		{
			int? current = ElapsedSeconds(visible);
			if (owner != window || owner == IntPtr.Zero || !current.HasValue ||
				(lastSeconds.HasValue && current <= lastSeconds)) return false;
			lastSeconds = current;
			return true;
		}

		// The first verification after the decision may share its second.
		// The next one must still advance before any input can be sent.
		internal bool MatchesClock(IntPtr window, List<string> visible) =>
			owner == window && lastSeconds.HasValue && ElapsedSeconds(visible) >= lastSeconds;
	}

	internal static Task<(IntPtr Window, double? Kilometres, string Message,
		int? RemainingPoints, string CheckpointMessage, string MissingIds, string CheckpointKey)> ReadAsync(CancellationToken token, PointScope scope = null)
	{
		return RunAsync<(IntPtr, double?, string, int?, string, string, string)>(token, 4000,
			(IntPtr.Zero, null, NoRead, null, "", null, null), stop =>
		{
			var target = FindWindow();
			if (target.Handle == IntPtr.Zero)
				return (IntPtr.Zero, null, MissingWindow, null, "", null, null);
			var page = FindPage(target.Handle);
			if (page == null) return (IntPtr.Zero, null, NoRead, null, "", null, null);
			var snapshot = ReadPage(page);
			stop.ThrowIfCancellationRequested();
			double? km = Parse(snapshot.Visible);
			if (FindWindow() != target || !SamePage(target.Handle, page))
				return (IntPtr.Zero, null, MissingWindow, null, "", null, null);
			stop.ThrowIfCancellationRequested();
			var checkpoints = Checkpoints(snapshot.All, scope, target.Handle);
			if (!km.HasValue || (scope != null && !scope.Advance(target.Handle, snapshot.Visible)))
				return (target.Handle, null, km.HasValue ? "微信用时未推进，请核对跑步页" : NoRead, null,
					string.IsNullOrEmpty(checkpoints.MissingIds) ? "" : checkpoints.Message,
					checkpoints.MissingIds, checkpoints.Key);
			return (target.Handle, km, "", checkpoints.RemainingPoints, checkpoints.Message,
				checkpoints.MissingIds, checkpoints.Key);
		});
	}

	internal static Task<(bool Confirmed, string Message)> PauseAsync(IntPtr window,
		double triggerKm, string checkpointKey, CancellationToken token, PointScope scope = null)
	{
		return RunAsync<(bool, string)>(token, 11000, (false, NotConfirmed), stop =>
		{
			var target = FindWindow();
			if (window == IntPtr.Zero || target.Handle != window)
				return (false, MissingWindow);
			var page = FindPage(window);
			if (page == null) return (false, NotConfirmed);

			// Never reuse a prior distance, element or screen position for a press.
			var first = ReadPage(page);
			var button = first.Button;
			if ((scope != null && !scope.MatchesClock(window, first.Visible)) ||
				!CanPause(first.Visible, first.All, triggerKm, checkpointKey) ||
				button == null || !SamePage(window, page))
				return (false, NotConfirmed);
			var rect = button.Current.BoundingRectangle;
			if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0 ||
				rect.Left < target.Bounds.Left || rect.Right > target.Bounds.Right ||
				rect.Top < target.Bounds.Top || rect.Bottom > target.Bounds.Bottom)
				return (false, NotConfirmed);
			var center = new Point((int)(rect.Left + rect.Width / 2), (int)(rect.Top + rect.Height / 2));
			// The pause label lies in the middle of the lower, single action.
			// Never use a guessed coordinate, adjacent icon or alternative button.
			if (Math.Abs(center.X - target.Bounds.Left - target.Bounds.Width * .5) > target.Bounds.Width * .15 ||
				center.Y < target.Bounds.Top + target.Bounds.Height * .55)
				return (false, NotConfirmed);
			// A global hit test could select another application covering the
			// target. Re-read the same document and resolve only its own HWNDs.
			var current = first;
			var freshness = Stopwatch.StartNew();
			while (true)
			{
				stop.ThrowIfCancellationRequested();
				if (freshness.ElapsedMilliseconds >= 2500 || FindWindow() != target || !SamePage(window, page))
					return (false, NotConfirmed);
				double? lastKm = Parse(current.Visible);
				current = ReadPage(page);
				var hit = current.Button;
				if (!CanPause(current.Visible, current.All, triggerKm, checkpointKey, lastKm) ||
					hit == null || !Automation.Compare(hit, button) ||
					hit.Current.IsOffscreen || !hit.Current.IsEnabled || hit.Current.BoundingRectangle != rect ||
					Clean(hit.Current.Name) != HoldLabel || !SamePage(window, page) || FindWindow() != target)
					return (false, NotConfirmed);

				// A stationary distance can be normal. A frozen clock cannot
				// establish that the app is still on a live running page.
				var progress = CompareClocks(first.Visible, current.Visible);
				if (progress == ClockState.Invalid || freshness.ElapsedMilliseconds >= 2500)
					return (false, NotConfirmed);
				if (progress == ClockState.Advanced) break;
				Thread.Sleep(180);
			}

			IntPtr receiver = Receiver(window, center, target.Pid);
			if (!Press(window, receiver, center, target.Pid, stop))
				return (false, NotConfirmed);

			// A delivered message does not mean the mini program paused. Check
			// the original document, without invoking a second action.
			var watch = Stopwatch.StartNew();
			do
			{
				stop.ThrowIfCancellationRequested();
				if (FindWindow() != target || !SamePage(window, page)) break;
				if (IsPaused(ReadPage(page).Visible, Parse(current.Visible)) && FindWindow() == target && SamePage(window, page))
					return (true, "已确认微信暂停");
				Thread.Sleep(200);
			} while (watch.ElapsedMilliseconds < 3000);
			return (false, NotConfirmed);
		});
	}

	private static async Task<T> RunAsync<T>(CancellationToken token, int milliseconds, T failed, Func<CancellationToken, T> work)
	{
		token.ThrowIfCancellationRequested();
		// A slow third-party accessibility provider must not block the UI or
		// accumulate overlapping requests. Expired workers may never press.
		if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return failed;
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
		timeout.CancelAfter(milliseconds);
		CancellationToken stop = timeout.Token;
		var limit = Task.Delay(Timeout.Infinite, stop);
		var job = Task.Run(() =>
		{
			try
			{
				using var dpi = new PhysicalCoordinates();
				stop.ThrowIfCancellationRequested();
				return work(stop);
			}
			catch (Exception) { return failed; }
			finally { Interlocked.Exchange(ref busy, 0); }
		});
		await Task.WhenAny(job, limit).ConfigureAwait(false);
		token.ThrowIfCancellationRequested();
		if (stop.IsCancellationRequested) return failed;
		return await job.ConfigureAwait(false);
	}

	private static readonly Regex Clock = new(@"^(?:[0-9]{1,2}:)?[0-5][0-9]:[0-5][0-9]$");
	private static readonly Regex Number = new(@"^[0-9]{1,2}\.[0-9]{1,2}$");

	internal enum ClockState { Invalid, Unchanged, Advanced }

	private static int? ElapsedSeconds(List<string> labels)
	{
		int index = Unique(labels, "用时");
		if (index <= 0 || !Clock.IsMatch(labels[index - 1])) return null;
		int seconds = 0;
		foreach (string part in labels[index - 1].Split(':'))
			seconds = seconds * 60 + int.Parse(part, CultureInfo.InvariantCulture);
		return seconds;
	}

	internal static ClockState CompareClocks(List<string> first, List<string> current)
	{
		int? delta = ElapsedSeconds(current) - ElapsedSeconds(first);
		if (!delta.HasValue || delta < 0 || delta > 3) return ClockState.Invalid;
		return delta == 0 ? ClockState.Unchanged : ClockState.Advanced;
	}

	private static string Clean(string text) =>
		Regex.Replace((text ?? "").Normalize(NormalizationForm.FormKC), @"[\s\p{Cf}]+", "");

	private static bool Blocked(List<string> labels) =>
		labels.Exists(s => s.Contains("跑步提示") || s.Contains("开始乐跑") || s.Contains("成绩合格标准") ||
			s.Contains("切换跑区") || s.Contains("跑步记录") || s.Contains("历史记录"));

	private static int Unique(List<string> labels, string name)
	{
		int index = labels.IndexOf(name);
		return index == labels.LastIndexOf(name) ? index : -1;
	}

	// The accessible metrics row is a sequence of sibling text fields.
	// Coordinates may be missing when WeChat exposes only the text tree.
	private static double? Distance(List<string> labels)
	{
		int unit = Unique(labels, "公里数");
		if (unit < 4 || Blocked(labels) || Unique(labels, "平均配速") != unit - 4 ||
			Unique(labels, "用时") != unit - 2 || !Clock.IsMatch(labels[unit - 3]) || !Number.IsMatch(labels[unit - 1]))
			return null;
		return double.TryParse(labels[unit - 1], NumberStyles.AllowDecimalPoint,
			CultureInfo.InvariantCulture, out double value) ? value : null;
	}

	internal static double? Parse(List<string> labels)
	{
		if (labels.Contains("结束跑步") || labels.Contains("继续跑步") || labels.Contains("已暂停") ||
			Unique(labels, HoldLabel) <= Unique(labels, "公里数"))
			return null;
		return Distance(labels);
	}

	// Only the final distance suffix has a fixed format. Any earlier brackets
	// are part of the checkpoint name. Numbers are for display only.
	private static readonly Regex PointNumber = new(@"打卡点(?<id>[1-9][0-9]{0,2})$");
	private static readonly Regex PointDistance = new(
		@"\(距你(?<distance>[0-9]{1,5}(?:\.[0-9]{1,2})?)(?<unit>米|公里)\)\z");
	private static readonly Regex PointCount = new(
		@"^(?:打卡[:：](?<count>[0-9]{1,3})次|(?:共|共有|共计)?(?<count>[0-9]{1,3})个打卡点)$");

	internal static (int? RemainingPoints, string Message, string MissingIds, string Key) Checkpoints(
		List<string> labels, PointScope scope = null, IntPtr window = default)
	{
		// Bind by normalized full name. Different spots may share a number.
		var rows = new SortedDictionary<string, (string Name, string Id, string Distance, bool Missing)>(StringComparer.Ordinal);
		var numbers = new HashSet<string>(StringComparer.Ordinal);
		var ambiguous = new HashSet<string>(StringComparer.Ordinal);
		int states = 0, bare = 0;
		int? expected = null;
		bool complete = true;
		for (int i = 0; i < labels.Count; i++)
		{
			string label = Clean(labels[i]);
			var count = PointCount.Match(label);
			if (count.Success)
			{
				int n = int.Parse(count.Groups["count"].Value, CultureInfo.InvariantCulture);
				if (expected.HasValue && expected != n) complete = false;
				expected = Math.Max(expected.GetValueOrDefault(), n);
				continue;
			}
			if (label == "已打卡" || label == "未打卡")
			{
				states++;
				continue;
			}

			var distance = PointDistance.Match(label);
			int nameEnd = distance.Success ? distance.Index : label.LastIndexOf("(距你", StringComparison.Ordinal);
			if (nameEnd < 0)
			{
				// Ignore instructions; a malformed distance or a bare
				// numbered row is not evidence of a successful check-in.
				if (PointNumber.IsMatch(label))
				{
					bare++;
					complete = false;
				}
				else if (label.Contains("距你")) complete = false;
				continue;
			}
			if (nameEnd == 0) { complete = false; continue; }
			string name = label.Substring(0, nameEnd);
			string id = PointNumber.Match(name).Groups["id"].Value;
			if (id.Length != 0 && !numbers.Add(id)) ambiguous.Add(id);
			string sortKey = id.Length == 0 ? "1" + name : "0" + id.PadLeft(3, '0') + name;
			if (rows.ContainsKey(sortKey))
			{
				complete = false;
				rows[sortKey] = (name, id, "", false);
				continue;
			}

			// Only the immediately following, independent text may describe
			// this point. Retain its name even while a status is missing.
			string state = i + 1 < labels.Count ? Clean(labels[i + 1]) : null;
			if (!distance.Success || (state != "已打卡" && state != "未打卡")) complete = false;
			rows.Add(sortKey, (name, id, distance.Groups["distance"].Value + distance.Groups["unit"].Value,
				distance.Success && state == "未打卡"));
		}

		var names = new List<string>();
		var missing = new List<string>();
		var detail = new List<string>();
		foreach (var row in rows)
		{
			names.Add(row.Value.Name);
			if (!row.Value.Missing) continue;
			string id = row.Value.Id;
			bool shortName = id.Length != 0 && !ambiguous.Contains(id);
			missing.Add(shortName ? id : row.Value.Name);
			string display = shortName ? id + "号" : row.Value.Name;
			if (detail.Count < 2) detail.Add(display + "（" + row.Value.Distance + "）");
		}
		string key = names.Count == 0 ? null : string.Join("\n", names);
		if (scope != null && !scope.Enough(window, rows.Count, states, bare, expected)) complete = false;
		if (rows.Count < 2 || rows.Count != states || (expected.HasValue && rows.Count != expected)) complete = false;
		// An incomplete list must block a press without concealing a different
		// point whose own row and explicit "未打卡" state are both available.
		if (!complete && missing.Count == 0)
			return (null, "打卡记录未读全，请核对微信", null, key);

		string message = missing.Count == 0 ? rows.Count + " 个点均已打卡" :
			"未打卡 " + string.Join("、", detail) + (missing.Count > 2 ? "等 " + missing.Count + " 处" : "");
		return (complete ? (int?)missing.Count : null, message, string.Join(",", missing), key);
	}

	internal static bool CanPause(List<string> visible, List<string> all, double triggerKm, string checkpointKey,
		double? firstRead = null)
	{
		// Comparing just the two post-trigger reads would accept a reset
		// between the decision and the first recheck (e.g. 5.90 -> 5.10 -> 5.10).
		double? km = Parse(visible);
		var points = Checkpoints(all);
		return triggerKm > WeChatPauseGuard.PauseKm && triggerKm < WeChatPauseGuard.UpperLimitKm &&
			km >= triggerKm && km - triggerKm <= 0.030001 && km < WeChatPauseGuard.UpperLimitKm &&
			(!firstRead.HasValue || (firstRead >= triggerKm && km >= firstRead)) &&
			points.RemainingPoints == 0 && checkpointKey != null && points.Key == checkpointKey;
	}

	private static bool SameReading(double? prior, double? current) =>
		prior.HasValue && current >= prior && current - prior <= 0.100001;

	internal static bool IsPaused(List<string> labels, double? initial) =>
		SameReading(initial, Distance(labels)) && !labels.Contains(HoldLabel) &&
		Unique(labels, "继续跑步") >= 0 && Unique(labels, "结束跑步") >= 0;

	private static AutomationElement FindPage(IntPtr window)
	{
		var root = AutomationElement.FromHandle(window);
		if (root == null) return null;
		var visible = new PropertyCondition(AutomationElement.IsOffscreenProperty, false);
		if (root.FindFirst(TreeScope.Descendants, new AndCondition(visible,
			new PropertyCondition(AutomationElement.NameProperty, "跑步提示"))) != null)
			return null;
		var pages = root.FindAll(TreeScope.Descendants, new AndCondition(visible,
			new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
			new PropertyCondition(AutomationElement.NameProperty, "Page-Frame")));
		return pages.Count == 1 ? pages[0] : null;
	}

	private static bool SamePage(IntPtr window, AutomationElement page)
	{
		var current = FindPage(window);
		return current != null && Automation.Compare(page, current);
	}

	private static (List<string> Visible, List<string> All, AutomationElement Button) ReadPage(AutomationElement page)
	{
		AutomationElement button = null;
		var visible = new List<string>();
		var all = new List<string>();
		var cache = new CacheRequest();
		cache.Add(AutomationElement.NameProperty);
		cache.Add(AutomationElement.IsOffscreenProperty);
		using (cache.Activate())
		{
			// Use one ordered query for both views so scrolling cannot turn
			// an unread or incomplete row into a successful check-in.
			var textNodes = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
			foreach (AutomationElement item in page.FindAll(TreeScope.Descendants, textNodes))
			{
				string text = Clean(item.Cached.Name);
				if (text.Length == 0) continue;
				all.Add(text);
				if (item.Cached.IsOffscreen) continue;
				visible.Add(text);
				if (text == HoldLabel) button = item;
			}
		}
		return (visible, all, button);
	}

	// UIA returns physical desktop coordinates, including negative ones.
	// Map into each child separately instead of testing the frontmost window.
	private static IntPtr Receiver(IntPtr root, Point center, uint pid)
	{
		const uint skipHiddenDisabledTransparent = 1u | 2u | 4u;
		IntPtr parent = root;
		for (int depth = 0; depth < 16; depth++)
		{
			var point = center;
			if (parent == IntPtr.Zero || Native.GetAncestor(parent, 2u) != root ||
				Native.GetWindowThreadProcessId(parent, out uint owner) == 0 || owner != pid ||
				!Native.ScreenToClient(parent, ref point) || !Native.GetClientRect(parent, out var size) ||
				point.X < 0 || point.X >= size.Right || point.Y < 0 || point.Y >= size.Bottom)
				return IntPtr.Zero;
			IntPtr child = Native.ChildWindowFromPointEx(parent, point, skipHiddenDisabledTransparent);
			if (child == parent) return parent;
			parent = child;
		}
		return IntPtr.Zero;
	}

	private static bool Press(IntPtr root, IntPtr receiver, Point center, uint pid, CancellationToken token)
	{
		if (receiver == IntPtr.Zero || Native.GetAncestor(receiver, 2u) != root ||
			Native.GetWindowThreadProcessId(receiver, out uint owner) == 0 || owner != pid)
			return false;
		var point = center;
		if (!Native.ScreenToClient(receiver, ref point) || point.X < 0 || point.Y < 0 ||
			point.X > short.MaxValue || point.Y > short.MaxValue)
			return false;
		IntPtr coords = new IntPtr(point.X | (point.Y << 16));
		bool StillTarget()
		{
			var local = center;
			return Native.IsWindowVisible(root) && !Native.IsIconic(root) && Native.IsWindowEnabled(root) &&
				Receiver(root, center, pid) == receiver && Native.ScreenToClient(receiver, ref local) && local == point;
		}
		bool Release()
		{
			if (Native.GetWindowThreadProcessId(receiver, out uint current) == 0 || current != owner) return false;
			// The pause screen can replace the pressed control during the hold.
			// Release outside the client, never over Continue, Finish or Submit.
			return Native.PostMessage(receiver, 0x202, IntPtr.Zero, new IntPtr(-1)) ||
				Native.SendMessageTimeout(receiver, 0x202, IntPtr.Zero, new IntPtr(-1), 3u, 180u, out _) != IntPtr.Zero;
		}
		return HoldOnce(StillTarget,
			() => Native.SendMessageTimeout(receiver, 0x201, new IntPtr(1), coords, 3u, 180u, out _) != IntPtr.Zero,
			Release, token);
	}

	internal static bool HoldOnce(Func<bool> stillTarget, Func<bool> down, Func<bool> up, CancellationToken token)
	{
		var gate = new object();
		bool armed = false, released = false;
		void ReleaseOnce()
		{
			lock (gate)
			{
				if (!armed) return;
				armed = false;
				released = up();
			}
		}
		// Register before sending, so cancellation during the bounded send
		// cannot return to a closing form with an unpaired button-down.
		using var releaseOnCancel = token.Register(ReleaseOnce);
		try
		{
			lock (gate)
			{
				if (!stillTarget() || token.IsCancellationRequested) return false;
				armed = true; // Even a timed-out send may have reached the receiver.
				if (!down()) return false;
			}
			var watch = Stopwatch.StartNew();
			while (watch.ElapsedMilliseconds < 2000)
			{
				if (token.IsCancellationRequested || !stillTarget()) return false;
				Thread.Sleep(40);
			}
		}
		finally { ReleaseOnce(); }
		return released && !token.IsCancellationRequested;
	}

	private static (IntPtr Handle, uint Pid, Rectangle Bounds) FindWindow()
	{
		IntPtr handle = IntPtr.Zero;
		uint processId = 0;
		var allowed = new HashSet<uint>();
		foreach (var process in Process.GetProcessesByName("WeChatAppEx"))
		{
			using (process) allowed.Add((uint)process.Id);
		}
		if (allowed.Count == 0) return default;
		bool multiple = false;
		bool complete = Native.EnumWindows((h, _) =>
		{
			if (!Native.IsWindowVisible(h) || Native.GetWindowThreadProcessId(h, out uint pid) == 0 || !allowed.Contains(pid))
				return true;
			var title = new StringBuilder(128);
			Native.GetWindowText(h, title, title.Capacity);
			if (!title.ToString().Replace(" ", "").Equals("BUPT智慧体育", StringComparison.OrdinalIgnoreCase))
				return true;
			if (handle != IntPtr.Zero)
			{
				multiple = true;
				return false;
			}
			handle = h;
			processId = pid;
			return true;
		}, IntPtr.Zero);
		if (!complete || multiple || handle == IntPtr.Zero || Native.IsIconic(handle) || !Native.IsWindowEnabled(handle) ||
			!Native.GetClientRect(handle, out var size) || size.Right < 120 || size.Bottom < 180)
			return default;

		var origin = new Point();
		if (!Native.ClientToScreen(handle, ref origin))
			return default;
		var bounds = new Rectangle(origin, new Size(size.Right, size.Bottom));
		return (handle, processId, bounds);
	}

	private sealed class PhysicalCoordinates : IDisposable
	{
		private readonly IntPtr previous = Native.SetThreadDpiAwarenessContext(new IntPtr(-4));

		public void Dispose()
		{
			if (previous != IntPtr.Zero) Native.SetThreadDpiAwarenessContext(previous);
		}
	}

	private static class Native
	{
		internal struct Rect
		{
			internal int Left, Top, Right, Bottom;
		}

		internal delegate bool Visit(IntPtr handle, IntPtr data);
		[DllImport("user32")] internal static extern bool EnumWindows(Visit callback, IntPtr data);
		[DllImport("user32")] internal static extern bool IsWindowVisible(IntPtr h);
		[DllImport("user32")] internal static extern bool IsWindowEnabled(IntPtr h);
		[DllImport("user32")] internal static extern bool IsIconic(IntPtr h);
		[DllImport("user32")] internal static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
		[DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(IntPtr h, StringBuilder title, int capacity);
		[DllImport("user32")] internal static extern IntPtr GetAncestor(IntPtr h, uint flag);
		[DllImport("user32")] internal static extern IntPtr ChildWindowFromPointEx(IntPtr parent, Point point, uint flags);
		[DllImport("user32")] internal static extern bool ClientToScreen(IntPtr h, ref Point p);
		[DllImport("user32")] internal static extern bool GetClientRect(IntPtr h, out Rect r);
		[DllImport("user32")] internal static extern bool ScreenToClient(IntPtr h, ref Point p);
		[DllImport("user32")] internal static extern bool PostMessage(IntPtr h, uint msg, IntPtr wp, IntPtr lp);
		[DllImport("user32")] internal static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr wp, IntPtr lp, uint flags, uint timeout, out IntPtr result);
		[DllImport("user32")] internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);
	}
}
