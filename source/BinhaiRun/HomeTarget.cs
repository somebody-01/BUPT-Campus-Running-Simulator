using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;

namespace BinhaiRun;

internal sealed class HomeTarget
{
	private static class Native
	{
		internal struct Rect
		{
			internal int Left;

			internal int Top;

			internal int Right;

			internal int Bottom;

			internal bool Contains(System.Drawing.Point p)
			{
				if (p.X >= Left && p.Y >= Top && p.X < Right)
				{
					return p.Y < Bottom;
				}
				return false;
			}
		}

		internal delegate bool Visit(IntPtr handle, IntPtr data);

		internal sealed class PhysicalCoordinates : IDisposable
		{
			private readonly IntPtr previous;

			internal PhysicalCoordinates()
			{
				previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
			}

			public void Dispose()
			{
				if (previous != IntPtr.Zero)
				{
					SetThreadDpiAwarenessContext(previous);
				}
			}
		}

		[DllImport("user32")]
		internal static extern bool EnumWindows(Visit callback, IntPtr data);

		[DllImport("user32")]
		internal static extern bool EnumChildWindows(IntPtr h, Visit callback, IntPtr data);

		[DllImport("user32")]
		internal static extern bool IsWindow(IntPtr h);

		[DllImport("user32")]
		internal static extern bool IsWindowVisible(IntPtr h);

		[DllImport("user32")]
		internal static extern bool IsWindowEnabled(IntPtr h);

		[DllImport("user32")]
		internal static extern bool IsIconic(IntPtr h);

		[DllImport("user32")]
		internal static extern bool IsChild(IntPtr parent, IntPtr child);

		[DllImport("user32")]
		internal static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

		[DllImport("user32", CharSet = CharSet.Unicode)]
		private static extern int GetWindowText(IntPtr h, StringBuilder s, int capacity);

		[DllImport("user32", CharSet = CharSet.Unicode)]
		private static extern int GetClassName(IntPtr h, StringBuilder s, int capacity);

		[DllImport("user32")]
		internal static extern IntPtr GetAncestor(IntPtr h, uint flag);

		[DllImport("user32")]
		internal static extern IntPtr WindowFromPoint(System.Drawing.Point p);

		[DllImport("user32")]
		internal static extern bool GetCursorPos(out System.Drawing.Point p);

		[DllImport("user32")]
		internal static extern bool ScreenToClient(IntPtr h, ref System.Drawing.Point p);

		[DllImport("user32")]
		internal static extern bool ClientToScreen(IntPtr h, ref System.Drawing.Point p);

		[DllImport("user32")]
		internal static extern bool GetWindowRect(IntPtr h, out Rect r);

		[DllImport("user32")]
		internal static extern bool GetClientRect(IntPtr h, out Rect r);

		[DllImport("user32")]
		internal static extern uint GetDpiForWindow(IntPtr h);

		[DllImport("user32")]
		internal static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);

		[DllImport("user32")]
		internal static extern IntPtr ChildWindowFromPointEx(IntPtr h, System.Drawing.Point p, uint flags);

		[DllImport("user32")]
		private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

		[DllImport("user32", SetLastError = true)]
		private static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr wp, IntPtr lp, uint flags, uint timeout, out IntPtr result);

		internal static string Title(IntPtr handle)
		{
			StringBuilder stringBuilder = new StringBuilder(256);
			GetWindowText(handle, stringBuilder, stringBuilder.Capacity);
			return stringBuilder.ToString();
		}

		internal static string Class(IntPtr handle)
		{
			StringBuilder stringBuilder = new StringBuilder(256);
			GetClassName(handle, stringBuilder, stringBuilder.Capacity);
			return stringBuilder.ToString();
		}

		internal static bool IsMiniProgram(IntPtr handle)
		{
			if (handle == IntPtr.Zero || GetWindowThreadProcessId(handle, out var pid) == 0)
			{
				return false;
			}
			try
			{
				using Process process = Process.GetProcessById((int)pid);
				return process.ProcessName.Equals("WeChatAppEx", StringComparison.OrdinalIgnoreCase);
			}
			catch (ArgumentException)
			{
				return false;
			}
			catch (InvalidOperationException)
			{
				return false;
			}
		}

		internal static void Click(IntPtr receiver, System.Drawing.Point point)
		{
			IntPtr lp = new IntPtr((point.X & 0xFFFF) | (point.Y << 16));
			IntPtr result;
			bool flag = SendMessageTimeout(receiver, 513u, new IntPtr(1), lp, 3u, 180u, out result) != IntPtr.Zero;
			bool flag2 = SendMessageTimeout(receiver, 514u, IntPtr.Zero, lp, 3u, 180u, out result) != IntPtr.Zero;
			if (!flag || !flag2)
			{
				throw new InvalidOperationException("小程序未响应图标点击。");
			}
		}
	}

	private readonly IntPtr window;

	private readonly uint pid;

	private readonly string title;

	private double xDip;

	private double yDip;

	private byte[] signature;

	private HomeTarget(IntPtr handle)
	{
		window = handle;
		Native.GetWindowThreadProcessId(window, out pid);
		title = Native.Title(window);
	}

	internal static HomeTarget FindSportsWindow()
	{
		IntPtr found = IntPtr.Zero;
		bool multiple = false;
		Native.EnumWindows(delegate(IntPtr h, IntPtr ignored)
		{
			if (!Native.IsWindowVisible(h) || !Native.Title(h).Replace(" ", "").Equals("BUPT智慧体育", StringComparison.OrdinalIgnoreCase) || !Native.IsMiniProgram(h))
			{
				return true;
			}
			if (found != IntPtr.Zero)
			{
				multiple = true;
				return false;
			}
			found = h;
			return true;
		}, IntPtr.Zero);
		if (multiple || found == IntPtr.Zero)
		{
			return null;
		}
		HomeTarget homeTarget = new HomeTarget(found);
		if (!homeTarget.Available())
		{
			throw new InvalidOperationException("请先还原微信小程序窗口，再点按钮开始刷新。");
		}
		return homeTarget;
	}

	internal bool Available()
	{
		if (Native.IsWindow(window) && Native.IsWindowVisible(window) && !Native.IsIconic(window) && Native.IsWindowEnabled(window) && Native.GetWindowThreadProcessId(window, out var num) != 0 && num == pid)
		{
			return Native.Title(window) == title;
		}
		return false;
	}

	internal InvokePattern FindHome()
	{
		if (!Available())
		{
			return null;
		}
		using (new Native.PhysicalCoordinates())
		{
			try
			{
				AutomationElement automationElement = AutomationElement.FromHandle(window);
				AutomationElementCollection automationElementCollection = automationElement.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "home"));
				foreach (AutomationElement item in automationElementCollection)
				{
					Rect boundingRectangle = item.Current.BoundingRectangle;
					if (!boundingRectangle.IsEmpty && !(boundingRectangle.Width <= 0.0) && !(boundingRectangle.Height <= 0.0) && item.Current.IsEnabled && !item.Current.IsOffscreen)
					{
						System.Drawing.Point p = new System.Drawing.Point((int)(boundingRectangle.Left + boundingRectangle.Width / 2.0), (int)(boundingRectangle.Top + boundingRectangle.Height / 2.0));
						if (Native.ScreenToClient(window, ref p) && IsHeaderPoint(p) && item.TryGetCurrentPattern(InvokePattern.Pattern, out var patternObject))
						{
							return (InvokePattern)patternObject;
						}
					}
				}
			}
			catch (ElementNotAvailableException)
			{
			}
			catch (COMException)
			{
			}
			return null;
		}
	}

	internal static HomeTarget PickUnderPointer()
	{
		using (new Native.PhysicalCoordinates())
		{
			if (!Native.GetCursorPos(out var p))
			{
				throw new InvalidOperationException("无法读取鼠标位置。");
			}
			IntPtr ancestor = Native.GetAncestor(Native.WindowFromPoint(p), 2u);
			if (!Native.IsMiniProgram(ancestor) || !Native.ScreenToClient(ancestor, ref p))
			{
				throw new InvalidOperationException("鼠标未指向微信小程序。再次点击刷新按钮可以重新选择。");
			}
			return BindManual(ancestor, p);
		}
	}

	internal static HomeTarget BindManual(IntPtr top, System.Drawing.Point client)
	{
		HomeTarget homeTarget = new HomeTarget(top);
		if (!homeTarget.Available() || !homeTarget.IsHeaderPoint(client))
		{
			throw new InvalidOperationException("请悬停在微信小程序左上角的小房子上。");
		}
		uint dpiForWindow = Native.GetDpiForWindow(top);
		homeTarget.xDip = (double)client.X * 96.0 / (double)dpiForWindow;
		homeTarget.yDip = (double)client.Y * 96.0 / (double)dpiForWindow;
		homeTarget.signature = homeTarget.ReadIcon(client);
		return homeTarget;
	}

	private bool IsHeaderPoint(System.Drawing.Point point)
	{
		if (!Native.GetClientRect(window, out var r))
		{
			return false;
		}
		double num = (double)Native.GetDpiForWindow(window) / 96.0;
		if (point.X >= 0 && point.Y >= 0 && (double)point.X < Math.Min(r.Right / 2, 160.0 * num))
		{
			return (double)point.Y < Math.Min(r.Bottom / 3, 72.0 * num);
		}
		return false;
	}

	private byte[] ReadIcon(System.Drawing.Point center)
	{
		int num = Math.Max(8, (int)Math.Round((double)(12 * Native.GetDpiForWindow(window)) / 96.0));
		int num2 = Math.Max(0, center.X - num);
		int num3 = Math.Max(0, center.Y - num);
		using Bitmap bitmap = new Bitmap(center.X + num + 1, center.Y + num + 1);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			IntPtr hdc = graphics.GetHdc();
			try
			{
				if (!Native.PrintWindow(window, hdc, 3u))
				{
					throw new InvalidOperationException("未能读取选中图标，请还原小程序窗口后重试。");
				}
			}
			finally
			{
				graphics.ReleaseHdc(hdc);
			}
		}
		byte[] array = new byte[400];
		int num4 = 255;
		int num5 = 0;
		for (int i = 0; i < 20; i++)
		{
			for (int j = 0; j < 20; j++)
			{
				Color pixel = bitmap.GetPixel(num2 + (bitmap.Width - num2 - 1) * j / 19, num3 + (bitmap.Height - num3 - 1) * i / 19);
				int num6 = 77 * pixel.R + 150 * pixel.G + 29 * pixel.B >> 8;
				array[i * 20 + j] = (byte)num6;
				num4 = Math.Min(num4, num6);
				num5 = Math.Max(num5, num6);
			}
		}
		if (num5 - num4 < 35)
		{
			throw new InvalidOperationException("选中位置未检测到图标，请把鼠标放在小房子的图案上。");
		}
		for (int k = 0; k < array.Length; k++)
		{
			array[k] = (byte)((array[k] - num4) * 255 / (num5 - num4));
		}
		return array;
	}

	internal Action PrepareManualClick()
	{
		using (new Native.PhysicalCoordinates())
		{
			if (!Available())
			{
				throw new InvalidOperationException("已绑定的小程序窗口不可用。");
			}
			double num = (double)Native.GetDpiForWindow(window) / 96.0;
			System.Drawing.Point point = new System.Drawing.Point((int)Math.Round(xDip * num), (int)Math.Round(yDip * num));
			if (!IsHeaderPoint(point))
			{
				throw new InvalidOperationException("已选图标的位置发生变化。");
			}
			byte[] array = ReadIcon(point);
			int num2 = 0;
			for (int i = 0; i < array.Length; i++)
			{
				num2 += Math.Abs(array[i] - signature[i]);
			}
			if (num2 > array.Length * 24)
			{
				throw new InvalidOperationException("已选图标发生变化，请重新绑定小房子。");
			}
			System.Drawing.Point screen = point;
			if (!Native.ClientToScreen(window, ref screen))
			{
				throw new InvalidOperationException("小程序窗口已关闭。");
			}
			if (Native.GetAncestor(Native.WindowFromPoint(screen), 2u) == window)
			{
				try
				{
					AutomationElement automationElement = AutomationElement.FromPoint(new System.Windows.Point(screen.X, screen.Y));
					int num3 = 0;
					while (automationElement != null && num3 < 4)
					{
						Rect boundingRectangle = automationElement.Current.BoundingRectangle;
						if (boundingRectangle.IsEmpty || boundingRectangle.Width > 100.0 * num || boundingRectangle.Height > 72.0 * num || automationElement.Current.ProcessId != (int)pid)
						{
							break;
						}
						if (automationElement.TryGetCurrentPattern(InvokePattern.Pattern, out var patternObject))
						{
							InvokePattern invoke = (InvokePattern)patternObject;
							return delegate
							{
								if (!Available())
								{
									throw new InvalidOperationException("已绑定的小程序窗口不可用。");
								}
								invoke.Invoke();
							};
						}
						num3++;
						automationElement = TreeWalker.ControlViewWalker.GetParent(automationElement);
					}
				}
				catch (ElementNotAvailableException)
				{
				}
				catch (COMException)
				{
				}
			}
			IntPtr receiver = IntPtr.Zero;
			Native.EnumChildWindows(window, delegate(IntPtr h, IntPtr ignored)
			{
				if (Native.IsWindowVisible(h) && Native.Class(h) == "Chrome_RenderWidgetHostHWND" && Native.GetWindowRect(h, out var r) && r.Contains(screen))
				{
					receiver = h;
					return false;
				}
				return true;
			}, IntPtr.Zero);
			if (receiver == IntPtr.Zero)
			{
				receiver = Native.ChildWindowFromPointEx(window, point, 7u);
				if (receiver == IntPtr.Zero)
				{
					receiver = window;
				}
			}
			System.Drawing.Point local = screen;
			if (!Native.ScreenToClient(receiver, ref local))
			{
				throw new InvalidOperationException("无法绑定小程序图标所在窗口。");
			}
			return delegate
			{
				if (!Available() || (receiver != window && !Native.IsChild(window, receiver)))
				{
					throw new InvalidOperationException("图标所在窗口已更换。");
				}
				Native.Click(receiver, local);
			};
		}
	}
}
