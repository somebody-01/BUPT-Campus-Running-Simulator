using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace BinhaiRun;

// One instance per sampler session, used by one worker at a time.
internal sealed class HomeTarget
{
	private const string WaitWindow = "请打开或还原唯一的「BUPT智慧体育」窗口";
	private const string WaitPage = "等待微信开始或继续跑步，随后自动刷新";
	private const string WaitHover = "请将鼠标停在小程序左上角的小房子上约 5 秒";
	private const string WrongIcon = "位置不符，请避开返回键和标题，移到小房子中心";
	private const string Hold = "长按暂停";

	private IntPtr window;
	private uint pid;
	private volatile bool bound;
	private double xDip, yDip;
	private byte[] signature;
	private readonly Stopwatch hover = new Stopwatch();
	private Point hoverPoint;
	private uint hoverDpi;
	private long lastHover;
	private bool prompted;
	private Point? parked;

	// Publish the immutable pair only after both fields have been set by the worker.
	internal bool MatchesWindow(IntPtr handle) => !bound || (handle == window &&
		Native.GetWindowThreadProcessId(handle, out uint owner) != 0 && owner == pid);

	internal (bool Clicked, string Message, int RetrySeconds) Refresh(Func<bool> current)
	{
		if (!current()) return Wait(WaitPage);
		using var dpi = new PhysicalCoordinates();
		var candidate = FindSportsWindow();
		if (candidate.Handle == IntPtr.Zero) return Wait(WaitWindow);
		if (bound && candidate != (window, pid))
			return Wait("小程序窗口已更换，等待原窗口恢复");

		var page = RunningPage(candidate.Handle);
		if (page == null || !current()) return Wait(WaitPage);
		// No binding at all until the unique window has a live run action.
		if (!bound)
		{
			(window, pid) = candidate;
			bound = true;
		}

		uint scale = Native.GetDpiForWindow(window);
		if (scale == 0) return Wait(WaitWindow);
		Point point = default;
		InvokePattern invoke = null;
		var home = FindHome();
		if (!current() || (home != null && !home.Current.IsEnabled)) return Wait(WaitPage);
		if (home != null && !HomePoint(home, out point)) home = null;
		if (home != null)
		{
			ResetHover();
			signature = null;
			// A named home icon may expose bounds but no InvokePattern.
			if (home.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern))
				invoke = pattern as InvokePattern;
		}
		else if (signature == null)
		{
			return BindOnHover(page, current);
		}
		else if (!SameIcon(out point))
		{
			signature = null;
			return Wait("小房子图案已变化，等待重新识别", 1);
		}

		if (invoke == null && !ManualTarget(point))
		{
			signature = null;
			return Wait(WrongIcon, 1);
		}
		// Recheck the document after any potentially slow UIA/image work.
		// Never reuse an InvokePattern, page or child HWND on the next tick.
		if (!StillRunning(page) || Native.GetDpiForWindow(window) != scale || !current()) return Wait(WaitPage);
		if (home != null && (!HomePoint(home, out var checkedPoint) || checkedPoint != point))
			return Wait(WaitPage);
		if (invoke != null)
		{
			if (!Available() || !current()) return Wait(WaitPage);
			invoke.Invoke();
		}
		else if (!SendClick(point, current)) return Wait("等待小程序窗口恢复响应");
		return (true, null, 0);
	}

	private (bool, string, int) Wait(string message, int retry = 3)
	{
		ResetHover();
		return (false, message, retry);
	}

	private static (IntPtr Handle, uint Pid) FindSportsWindow()
	{
		var allowed = new HashSet<uint>();
		foreach (var process in Process.GetProcessesByName("WeChatAppEx"))
		{
			using (process) allowed.Add((uint)process.Id);
		}
		if (allowed.Count == 0) return default;
		(IntPtr Handle, uint Pid) found = default;
		bool complete = Native.EnumWindows((handle, _) =>
		{
			if (!Native.IsWindowVisible(handle) || Native.GetWindowThreadProcessId(handle, out uint owner) == 0 ||
				!allowed.Contains(owner) || !SportsTitle(handle)) return true;
			if (found.Handle != IntPtr.Zero) return false;
			found = (handle, owner);
			return true;
		}, IntPtr.Zero);
		return complete && found.Handle != IntPtr.Zero && !Native.IsIconic(found.Handle) &&
			Native.IsWindowEnabled(found.Handle) ? found : default;
	}

	private static bool SportsTitle(IntPtr handle)
	{
		var title = new StringBuilder(128);
		Native.GetWindowText(handle, title, title.Capacity);
		return title.ToString().Replace(" ", "").Equals("BUPT智慧体育", StringComparison.OrdinalIgnoreCase);
	}

	private bool Available() => Native.IsWindowVisible(window) && !Native.IsIconic(window) &&
		Native.IsWindowEnabled(window) && Native.GetWindowThreadProcessId(window, out uint owner) != 0 &&
		owner == pid && SportsTitle(window);

	// Filter by action name inside the provider. Do not collect the page's
	// text, distance, timer or checkpoint rows to decide whether to refresh.
	private static readonly string[] Actions =
	{
		Hold, "已暂停", "暂停中", "跑步提示", "切换跑区", "成绩合格标准", "跑步记录", "历史记录",
		"开始", "开始跑步", "开始乐跑", "开始运动", "继续", "继续跑步", "继续乐跑", "继续运动",
		"结束", "结束跑步", "结束乐跑", "结束运动", "确认结束", "结束并提交",
		"提交", "提交成绩", "提交记录", "确认提交"
	};

	private static AutomationElement RunningPage(IntPtr handle)
	{
		var root = AutomationElement.FromHandle(handle);
		if (root == null) return null;
		var visible = new PropertyCondition(AutomationElement.IsOffscreenProperty, false);
		var namedActions = new OrCondition(Array.ConvertAll(Actions,
			label => new PropertyCondition(AutomationElement.NameProperty, label)));
		var actions = root.FindAll(TreeScope.Descendants, new AndCondition(visible, namedActions));
		if (actions.Count != 1) return null;
		var hold = actions[0];
		var state = hold.Current;
		if (state.Name != Hold || !state.IsEnabled || state.IsOffscreen ||
			(state.ControlType != ControlType.Text && state.ControlType != ControlType.Button)) return null;

		var frames = root.FindAll(TreeScope.Descendants, new AndCondition(visible,
			new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
			new PropertyCondition(AutomationElement.NameProperty, "Page-Frame")));
		if (frames.Count == 0) return null;
		// Nested Page-Frame documents may all enclose the same action.
		// A second independent visible document makes the page ambiguous.
		var holdName = new PropertyCondition(AutomationElement.NameProperty, Hold);
		foreach (AutomationElement frame in frames)
		{
			var inside = frame.FindFirst(TreeScope.Descendants, new AndCondition(visible, holdName));
			if (inside == null || !Automation.Compare(inside, hold)) return null;
		}
		return frames[frames.Count - 1];
	}

	private bool StillRunning(AutomationElement original)
	{
		if (!Available()) return false;
		var page = RunningPage(window);
		return page != null && Automation.Compare(original, page) && FindSportsWindow() == (window, pid);
	}

	private AutomationElement FindHome()
	{
		var root = AutomationElement.FromHandle(window);
		var homes = root.FindAll(TreeScope.Descendants, new AndCondition(
			new PropertyCondition(AutomationElement.ClassNameProperty, "home"),
			new PropertyCondition(AutomationElement.IsOffscreenProperty, false)));
		if (homes.Count > 1) throw new InvalidOperationException("小房子图标不唯一。");
		return homes.Count == 1 ? homes[0] : null;
	}

	private bool HomePoint(AutomationElement home, out Point point)
	{
		point = default;
		var state = home.Current;
		var rect = state.BoundingRectangle;
		double scale = Native.GetDpiForWindow(window) / 96.0;
		if (state.ClassName != "home" || !AllowsIcon(state.Name, state.ClassName, state.AutomationId) || state.IsOffscreen || !state.IsEnabled || rect.IsEmpty ||
			rect.Width <= 0 || rect.Height <= 0 || rect.Width > 100 * scale || rect.Height > 72 * scale)
			return false;
		point = new Point((int)(rect.Left + rect.Width / 2), (int)(rect.Top + rect.Height / 2));
		return Native.ScreenToClient(window, ref point) && IsHeaderPoint(point);
	}

	private bool IsHeaderPoint(Point point)
	{
		if (!Native.GetClientRect(window, out var size)) return false;
		double scale = Native.GetDpiForWindow(window) / 96.0;
		return point.X >= 0 && point.Y >= 0 && point.X < Math.Min(size.Right / 2, 160 * scale) &&
			point.Y < Math.Min(size.Bottom / 3, 72 * scale);
	}

	// The icon is about 20 x 17 DIP, centered at (23, 22) in the 44 DIP
	// navigation bar. A manual selection has no trusted "home" class.
	internal static bool ManualArea(Point point, uint dpi)
	{
		if (dpi == 0) return false;
		double x = point.X * 96.0 / dpi, y = point.Y * 96.0 / dpi;
		return x >= 12 && x <= 34 && y >= 12 && y <= 32;
	}

	internal static bool AllowsIcon(string name, string className, string id)
	{
		string label = (name ?? "").Trim().ToLowerInvariant();
		if (label != "" && label != "主页" && label != "首页" && label != "返回首页" &&
			label != "小房子" && label != "home") return false;
		string role = (className + " " + id).ToLowerInvariant();
		return !role.Contains("back") && !role.Contains("return") && !role.Contains("返回") &&
			!role.Contains("close") && !role.Contains("menu") && !role.Contains("title");
	}

	private bool ManualTarget(Point point)
	{
		uint dpi = Native.GetDpiForWindow(window);
		if (!ManualArea(point, dpi) || !Native.ClientToScreen(window, ref point)) return false;
		// Only inspect labels of controls covering this spot in the target
		// window. The foreground application may cover the entire icon.
		var root = AutomationElement.FromHandle(window);
		var cache = new CacheRequest();
		cache.Add(AutomationElement.BoundingRectangleProperty);
		using (cache.Activate())
		{
			var visible = new PropertyCondition(AutomationElement.IsOffscreenProperty, false);
			foreach (AutomationElement item in root.FindAll(TreeScope.Descendants, visible))
			{
				var bounds = item.Cached.BoundingRectangle;
				if (!bounds.Contains(point.X, point.Y)) continue;
				var state = item.Current;
				var type = state.ControlType;
				if (type == ControlType.Edit || type == ControlType.MenuItem || type == ControlType.CheckBox)
					return false;
				if (type != ControlType.Button && type != ControlType.Hyperlink && type != ControlType.Text &&
					(bounds.Width > 80 * dpi / 96.0 || bounds.Height > 50 * dpi / 96.0)) continue;
				if (!state.IsEnabled || !AllowsIcon(state.Name, state.ClassName, state.AutomationId)) return false;
			}
		}
		return true;
	}

	private void ResetHover()
	{
		hover.Reset();
		prompted = false;
		parked = null;
	}

	private bool AtHeader(out Point point)
	{
		if (!Native.GetCursorPos(out point)) return false;
		Point screen = point;
		return Native.ScreenToClient(window, ref point) && IsHeaderPoint(point) &&
			Native.GetAncestor(Native.WindowFromPoint(screen), 2u) == window;
	}

	private (bool, string, int) BindOnHover(AutomationElement page, Func<bool> current)
	{
		bool over = AtHeader(out var point);
		bool valid = over && ManualTarget(point);
		// Do not silently bind a cursor already parked in the header when
		// the prompt first appears. Require an intentional move onto the icon.
		if (!prompted || !valid)
		{
			prompted = true;
			parked = valid ? point : null;
			hover.Reset();
			return (false, over && !valid ? WrongIcon : WaitHover, 1);
		}
		uint dpi = Native.GetDpiForWindow(window);
		if (dpi == 0) return Wait(WaitWindow);
		bool Near(Point other) => Math.Abs(point.X - other.X) <= 3 * dpi / 96 &&
			Math.Abs(point.Y - other.Y) <= 3 * dpi / 96;
		if (parked.HasValue && Near(parked.Value)) return (false, "请先移开鼠标，再悬停在小房子上约 5 秒", 1);
		parked = null;
		if (!hover.IsRunning || !Near(hoverPoint) || hoverDpi != dpi || hover.ElapsedMilliseconds - lastHover > 1800)
		{
			hoverPoint = point;
			hoverDpi = dpi;
			hover.Restart();
		}
		lastHover = hover.ElapsedMilliseconds;
		if (lastHover < 5000) return (false, "请停在左上角的小房子上，" + (5 - lastHover / 1000) + " 秒后绑定", 1);

		byte[] icon;
		try { icon = ReadIcon(hoverPoint); }
		catch (InvalidOperationException) { return Wait("图标识别失败，请移到小房子图案上重试", 1); }
		if (!StillRunning(page) || !AtHeader(out var latest) || !Near(latest) ||
			Native.GetDpiForWindow(window) != dpi || !current()) return Wait(WaitPage);
		if (!ManualTarget(hoverPoint) || !current()) return Wait(WrongIcon, 1);
		xDip = hoverPoint.X * 96.0 / dpi;
		yDip = hoverPoint.Y * 96.0 / dpi;
		signature = icon;
		return Wait("小房子已绑定，可移开鼠标，等待新定位点", 1);
	}

	private bool SameIcon(out Point point)
	{
		double scale = Native.GetDpiForWindow(window) / 96.0;
		point = new Point((int)Math.Round(xDip * scale), (int)Math.Round(yDip * scale));
		if (!ManualArea(point, Native.GetDpiForWindow(window))) return false;
		byte[] icon;
		try { icon = ReadIcon(point); }
		catch (InvalidOperationException) { return false; }
		int difference = 0;
		for (int i = 0; i < icon.Length; i++) difference += Math.Abs(icon[i] - signature[i]);
		return difference <= icon.Length * 24;
	}

	// Only sample the small header icon chosen by the user. PrintWindow
	// addresses this window directly even when another application covers it.
	// In the pointer fallback, a plain back chevron can have the same
	// bounds and contrast as the home outline. Require a roof above two
	// separated walls before accepting the manually selected image.
	internal static bool LooksLikeHome(byte[] icon)
	{
		if (icon == null || icon.Length != 400) return false;
		int corners = icon[0] + icon[19] + icon[380] + icon[399];
		bool Ink(int x, int y) => corners >= 510 ? icon[y * 20 + x] < 145 : icon[y * 20 + x] > 110;

		int left = 20, right = -1, top = 20, bottom = -1;
		for (int y = 0; y < 20; ++y)
		for (int x = 0; x < 20; ++x)
		{
			if (!Ink(x, y)) continue;
			left = Math.Min(left, x);
			right = Math.Max(right, x);
			top = Math.Min(top, y);
			bottom = Math.Max(bottom, y);
		}
		int width = right - left + 1, height = bottom - top + 1;
		if (width < 10 || height < 9 || width < height * .75 || width > height * 1.65) return false;
		bool roof = false;
		for (int y = top; y <= top + 2; ++y)
		for (int x = left + width / 3; x <= right - width / 3; ++x)
			roof |= Ink(x, y);
		if (!roof) return false;

		int pairs = 0;
		for (int y = top + height / 2; y <= bottom; ++y)
		{
			bool a = false, b = false;
			for (int x = 0; x < width / 3; ++x)
			{
				a |= Ink(left + x, y);
				b |= Ink(right - x, y);
			}
			if (a && b) ++pairs;
		}
		return pairs >= 3;
	}

	private byte[] ReadIcon(Point center)
	{
		int radius = Math.Max(8, (int)Math.Round(12 * Native.GetDpiForWindow(window) / 96.0));
		int left = Math.Max(0, center.X - radius), top = Math.Max(0, center.Y - radius);
		using var bitmap = new Bitmap(center.X + radius + 1, center.Y + radius + 1);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			IntPtr hdc = graphics.GetHdc();
			try
			{
				if (!Native.PrintWindow(window, hdc, 3u))
					throw new InvalidOperationException("未能读取选中图标。");
			}
			finally { graphics.ReleaseHdc(hdc); }
		}

		const int side = 20;
		var pixels = new byte[side * side];
		int min = 255, max = 0;
		for (int row = 0; row < side; row++)
		{
			for (int col = 0; col < side; col++)
			{
				Color pixel = bitmap.GetPixel(left + (bitmap.Width - left - 1) * col / (side - 1),
					top + (bitmap.Height - top - 1) * row / (side - 1));
				int grey = (77 * pixel.R + 150 * pixel.G + 29 * pixel.B) >> 8;
				pixels[row * side + col] = (byte)grey;
				min = Math.Min(min, grey);
				max = Math.Max(max, grey);
			}
		}
		if (max - min < 35) throw new InvalidOperationException("未检测到图标。");
		for (int i = 0; i < pixels.Length; i++)
			pixels[i] = (byte)((pixels[i] - min) * 255 / (max - min));
		if (!LooksLikeHome(pixels)) throw new InvalidOperationException("未确认小房子图案。");
		return pixels;
	}

	// Map a physical point into the target's own child hierarchy. A global
	// hit-test here would send input to a foreground window covering WeChat.
	private (IntPtr Handle, Point Local) Receiver(Point point)
	{
		if (!Native.ClientToScreen(window, ref point)) return default;
		IntPtr receiver = window;
		const uint skipHiddenDisabledTransparent = 1u | 2u | 4u;
		for (int i = 0; i < 16; i++)
		{
			Point local = point;
			if (!Owns(receiver) || !Native.ScreenToClient(receiver, ref local) ||
				!Native.GetClientRect(receiver, out var area) || local.X < 0 || local.Y < 0 ||
				local.X >= area.Right || local.Y >= area.Bottom || local.X > short.MaxValue || local.Y > short.MaxValue)
				return default;
			IntPtr child = Native.ChildWindowFromPointEx(receiver, local, skipHiddenDisabledTransparent);
			if (child == receiver) return (receiver, local);
			receiver = child;
		}
		return default;
	}

	private bool Owns(IntPtr receiver) => receiver != IntPtr.Zero && Native.GetAncestor(receiver, 2u) == window &&
		Native.GetWindowThreadProcessId(receiver, out uint owner) != 0 && owner == pid;

	private bool SendClick(Point point, Func<bool> current)
	{
		var receiver = Receiver(point);
		if (receiver.Handle == IntPtr.Zero || !Available() || !current()) return false;
		var coords = new IntPtr(receiver.Local.X | (receiver.Local.Y << 16));
		bool down = Native.SendMessageTimeout(receiver.Handle, 0x201, new IntPtr(1), coords, 3u, 180u, out _) != IntPtr.Zero;
		// Pair even a timed-out press. If the target changed, release outside
		// the client area instead of activating a replacement control.
		if (!Owns(receiver.Handle)) return false;
		bool finish = down && Available() && Receiver(point) == receiver && current();
		bool up = Native.SendMessageTimeout(receiver.Handle, 0x202, IntPtr.Zero,
			finish ? coords : new IntPtr(-1), 3u, 180u, out _) != IntPtr.Zero;
		return finish && up;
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
		[DllImport("user32")] internal static extern IntPtr WindowFromPoint(Point point);
		[DllImport("user32")] internal static extern bool GetCursorPos(out Point point);
		[DllImport("user32")] internal static extern bool ScreenToClient(IntPtr h, ref Point point);
		[DllImport("user32")] internal static extern bool ClientToScreen(IntPtr h, ref Point point);
		[DllImport("user32")] internal static extern bool GetClientRect(IntPtr h, out Rect rect);
		[DllImport("user32")] internal static extern uint GetDpiForWindow(IntPtr h);
		[DllImport("user32")] internal static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
		[DllImport("user32")] internal static extern IntPtr ChildWindowFromPointEx(IntPtr h, Point point, uint flags);
		[DllImport("user32")] internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
		[DllImport("user32")] internal static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr wp, IntPtr lp,
			uint flags, uint timeout, out IntPtr result);
	}
}
