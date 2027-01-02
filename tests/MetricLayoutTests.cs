// From the repository root, with the x64 .NET Framework 4.8 compiler:
// csc /nologo /codepage:65001 /platform:x64 /out:MetricLayoutTests.exe tests\MetricLayoutTests.cs
// MetricLayoutTests.exe <path-to-built-app.exe>
// Use a desktop that fits a 1992 x 1300 client plus the window frame
// (e.g. 2560 x 1600 at 100% for the synthetic 96-DPI regression).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class MetricLayoutTests
{
	private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
	private const BindingFlags HiddenStatic = BindingFlags.NonPublic | BindingFlags.Static;
	private static readonly string[] Fields = { "distance", "elapsed", "lap", "pace", "averagePace", "previousLapTime" };
	private static readonly string[] Titles = { "估算里程", "模拟用时", "跑道圈数", "估算当前配速", "估算平均配速", "上一圈用时" };
	private static readonly string[] Values = { "5.23 公里", "28:37", "第 8 圈", "5′29″", "5′28″", "2:11" };
	private static string scenario;

	[DllImport("user32.dll")]
	private static extern bool SetProcessDPIAware();

	private static void Require(bool condition, string message)
	{
		if (!condition) throw new InvalidOperationException(scenario + " " + message);
	}

	private static Label LabelOf(Form form, string name)
	{
		return (Label)form.GetType().GetField(name, Instance).GetValue(form);
	}

	// Visible includes the visibility of all ancestors. Check each local flag
	// separately because the form must stay hidden to avoid its Shown handler.
	private static bool LocallyVisible(Control control)
	{
		object flag = typeof(Control).GetField("STATE_VISIBLE", HiddenStatic).GetRawConstantValue();
		return (bool)typeof(Control).GetMethod("GetState", Instance).Invoke(control, new[] { flag });
	}

	private static void CheckInside(Control child, Rectangle area, string name)
	{
		Require(LocallyVisible(child) && child.Width > 0 && child.Height > 0 && area.Contains(child.Bounds),
			name + " " + child.Bounds + " hidden or outside " + area);
	}

	private static void CheckLabel(Label label, Rectangle content, float points, float fontScale)
	{
		CheckInside(label, content, label.Text);
		Require(label.Text.Length > 0 && Math.Abs(label.Font.SizeInPoints - points * fontScale) < 0.05,
			"Unexpected text or font for " + label.Text + " " + label.Font);
		Size needed = label.GetPreferredSize(Size.Empty);
		Require(needed.Width <= label.Width && needed.Height <= label.Height,
			label.Text + " needs " + needed + " but has " + label.Size);
	}

	private static void CheckGrid(Form form, TableLayoutPanel grid, float scale, float fontScale)
	{
		var viewport = (Panel)grid.Parent;
		Control pane = viewport.Parent;
		Control root = pane.Parent;
		form.PerformLayout();
		root.PerformLayout();
		pane.PerformLayout();
		viewport.PerformLayout();
		grid.PerformLayout();
		Require(!form.Visible && viewport.AutoScroll, "Expected a hidden form with a scrollable details panel");
		// A clamped window can report the requested ClientSize while its
		// docked children still use the smaller native bounds. Check the
		// 52% column, 16px outer padding, 10px inset and 40px header first.
		// Width includes the vertical scrollbar. ClientSize excludes it.
		double paneWidth = (form.ClientSize.Width - 32 * scale) * 0.52 - 10 * scale;
		double paneHeight = form.ClientSize.Height - 72 * scale;
		Require(root.Parent == form && root.Bounds == form.ClientRectangle &&
			Math.Abs(viewport.Width - paneWidth) <= 2 && Math.Abs(viewport.Height - paneHeight) <= 2 &&
			grid.Width == viewport.ClientSize.Width,
			"Invalid window layout. client=" + form.ClientSize + " root=" + root.Bounds +
			" viewport=" + viewport.Bounds + " grid=" + grid.Bounds +
			" desktop=" + Screen.FromControl(form).Bounds);
		for (Control child = viewport; child != form; child = child.Parent)
			CheckInside(child, child.Parent.ClientRectangle, child.GetType().Name);
		Label summary = LabelOf(form, "courseSummary");
		Require(summary.Parent == viewport && summary.Text.Contains("每圈 400 米"), "Missing lap distance");
		CheckLabel(summary, viewport.DisplayRectangle, 10f, fontScale);
		Require(summary.Bottom <= grid.Top && grid.Bottom <= LabelOf(form, "coords").Top,
			"Adjacent content overlaps metrics");
		CheckInside(grid, viewport.DisplayRectangle, "metric grid");
		Require(grid.RowCount == 2 && grid.ColumnCount == 3 && grid.Controls.Count == 6, "Expected a 2x3 grid");
		int[] heights = grid.GetRowHeights();
		int[] widths = grid.GetColumnWidths();
		for (int i = 0; i < Fields.Length; ++i)
		{
			Label value = LabelOf(form, Fields[i]);
			Control card = value.Parent;
			int row = i / 3, col = i % 3;
			Require(card.Parent == grid && grid.GetRow(card) == row && grid.GetColumn(card) == col &&
				card.Controls.Count == 2, "Unexpected cell for " + Fields[i]);
			int x = 0;
			for (int j = 0; j < col; ++j) x += widths[j];
			int y = row == 0 ? 0 : heights[0];
			Padding margin = card.Margin;
			Rectangle slot = new Rectangle(x + margin.Left, y + margin.Top,
				widths[col] - margin.Horizontal, heights[row] - margin.Vertical);
			CheckInside(card, slot, Fields[i]);
			CheckInside(card, grid.ClientRectangle, Fields[i]);
			var title = (Label)(card.Controls[0] == value ? card.Controls[1] : card.Controls[0]);
			Require(title.Text == Titles[i] && title.Bottom <= value.Top, Fields[i] + " caption missing or overlapping");
			Padding padding = card.Padding;
			Rectangle content = new Rectangle(padding.Left, padding.Top,
				card.ClientSize.Width - padding.Horizontal, card.ClientSize.Height - padding.Vertical);
			CheckLabel(title, content, 10f, fontScale);
			CheckLabel(value, content, 16f, fontScale);
		}
		// Inspect the viewport as well as the cards. A large virtual canvas
		// alone does not guarantee that the user can reach the second row.
		viewport.ScrollControlIntoView(grid);
		CheckInside(grid, viewport.ClientRectangle, "scrolled metric grid");
		Console.WriteLine("PASS {0} client={1} viewport={2} grid={3} rows={4}+{5}",
			scenario, form.ClientSize, viewport.ClientSize, grid.Bounds, heights[0], heights[1]);
	}

	private static void ResizeClient(Form form, Size target)
	{
		// Resize the outer window so Windows reports the actual client bounds.
		Size frame = form.Size - form.ClientSize;
		form.Size = target + frame;
		Require(form.ClientSize == target, "Requested client " + target + " but got " + form.ClientSize +
			" on desktop " + Screen.FromControl(form).Bounds + ". Allow space for the window frame.");
	}

	private static void ScaleFonts(Control control, float ratio, List<Font> fonts)
	{
		// Visit children first so inherited fonts are scaled only once.
		foreach (Control child in control.Controls) ScaleFonts(child, ratio, fonts);
		Font original = control.Font;
		var font = new Font(original.FontFamily, original.SizeInPoints * ratio, original.Style, GraphicsUnit.Point);
		fonts.Add(font);
		control.Font = font;
	}

	// Each target starts with a fresh window at the actual system DPI.
	// Scale the whole tree while leaving WinForms' DPI cache untouched.
	private static float Synthetic(Form form, int percent, List<Font> fonts)
	{
		float scale = percent / 100f;
		float ratio = scale * 96f / form.CurrentAutoScaleDimensions.Width;
		form.AutoScaleMode = AutoScaleMode.None;
		if (ratio != 1f)
		{
			form.Scale(new SizeF(ratio, ratio));
			ScaleFonts(form, ratio, fonts);
		}
		ResizeClient(form, new Size((int)Math.Round(996 * scale), (int)Math.Round(650 * scale)));
		Label first = LabelOf(form, Fields[0]);
		Require(Math.Abs(first.Height - 34 * scale) <= 2 &&
			Math.Abs(first.Parent.Padding.Vertical - 14 * scale) <= 2 &&
			Math.Abs(first.Parent.Margin.Bottom - 5 * scale) <= 1,
			"Invalid synthetic fixture. DeviceDpi=" + form.DeviceDpi + " value=" + first.Height +
			" padding=" + first.Parent.Padding + " margin=" + first.Parent.Margin);
		return ratio;
	}

	private static void Exercise(Form form, int percent, List<Font> fonts)
	{
		// Keep the original top-level form and create handles for real scrolling.
		// Never show the form, pump events or activate any button.
		typeof(Control).GetMethod("CreateControl", Instance, null, new[] { typeof(bool) }, null)
			.Invoke(form, new object[] { true });
		string test = percent == 0 ? "system " + form.CurrentAutoScaleDimensions.Width + " DPI" : "synthetic " + percent + "%";
		test += " (DeviceDpi=" + form.DeviceDpi + ")";
		scenario = test;
		float scale = percent == 0 ? form.CurrentAutoScaleDimensions.Width / 96f : percent / 100f;
		// Allow the test to exercise a shorter client than the normal minimum.
		form.MinimumSize = Size.Empty;
		float fontScale = percent == 0 ? 1f : Synthetic(form, percent, fonts);
		var grid = (TableLayoutPanel)LabelOf(form, "distance").Parent.Parent;
		var viewport = (Panel)grid.Parent;
		Size initial = form.ClientSize;
		scenario = test + " initial";
		CheckGrid(form, grid, scale, fontScale);

		// Use populated preview values without starting a preview or its NMEA feed.
		for (int i = 0; i < Fields.Length; ++i) LabelOf(form, Fields[i]).Text = Values[i];
		scenario = test + " populated";
		CheckGrid(form, grid, scale, fontScale);
		Rectangle normalGrid = grid.Bounds;
		// Narrowing the window adds a scrollbar. If the instructions then
		// wrap, the first scroll to the bottom must include the status card.
		scenario = test + " wrapped instructions";
		Label info = LabelOf(form, "verification");
		string original = info.Text;
		info.Text = "自动检测  https://localhost:50443。点“开始模拟”后才会发送位置。";
		ResizeClient(form, new Size((int)Math.Round(832 * scale), (int)Math.Round(530 * scale)));
		viewport.AutoScrollPosition = new Point(0, viewport.DisplayRectangle.Height);
		Require(viewport.AutoScrollPosition.Y < 0, "Expected vertical scrolling");
		CheckInside(LabelOf(form, "output").Parent, viewport.ClientRectangle, "status card after wrapping");
		viewport.AutoScrollPosition = Point.Empty;
		info.Text = original;
		ResizeClient(form, initial);
		Require(grid.Bounds == normalGrid, "Grid did not recover after wrapping");

		scenario = test + " shortened";
		ResizeClient(form, new Size(initial.Width, Math.Min(initial.Height - 40, (int)Math.Round(560 * scale))));
		Require(form.ClientSize.Height < initial.Height, "Window did not shrink");
		CheckGrid(form, grid, scale, fontScale);

		scenario = test + " previous run";
		Label previous = LabelOf(form, "previousRun");
		previous.Text = "上轮估算 5.23 公里 · 28:37 · 手动停止";
		previous.Visible = true;
		CheckGrid(form, grid, scale, fontScale);
		scenario = test + " bottom";
		viewport.AutoScrollPosition = new Point(0, viewport.DisplayRectangle.Height);
		Require(viewport.AutoScrollPosition.Y < 0, "No vertical scrolling");
		CheckInside(previous, viewport.ClientRectangle, "last detail");
		Rectangle visible = viewport.ClientRectangle;
		visible.Offset(-grid.Left, -grid.Top);
		for (int i = 3; i < Fields.Length; ++i)
			CheckInside(LabelOf(form, Fields[i]).Parent, visible, "bottom row " + Fields[i]);
		CheckGrid(form, grid, scale, fontScale);

		scenario = test + " enlarged";
		previous.Visible = false;
		previous.Text = "";
		viewport.AutoScrollPosition = Point.Empty;
		ResizeClient(form, initial);
		CheckGrid(form, grid, scale, fontScale);
		Require(grid.Bounds == normalGrid, "Grid did not recover from " + grid.Bounds + " to " + normalGrid);
	}

	private static void Run(Assembly app, int percent)
	{
		var fonts = new List<Font>();
		try
		{
			object options = Activator.CreateInstance(app.GetType("BinhaiRun.PortalOptions", true),
				Instance, null, new object[] { false }, null);
			using (var form = (Form)Activator.CreateInstance(app.GetType("BinhaiRun.RunWindow", true),
				Instance, null, new object[] { options, false }, null))
				Exercise(form, percent, fonts);
		}
		finally { foreach (Font font in fonts) font.Dispose(); }
	}

	[STAThread]
	public static int Main(string[] args)
	{
		try
		{
			if (args.Length != 1) throw new ArgumentException("Usage: MetricLayoutTests.exe <path-to-built-app.exe>");
			SetProcessDPIAware();
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			Assembly app = Assembly.LoadFrom(args[0]);
			Run(app, 0);

			foreach (int percent in new[] { 100, 125, 150, 200 }) Run(app, percent);
			return 0;
		}
		catch (Exception e)
		{
			Console.Error.WriteLine(e);
			return 1;
		}
	}
}
