using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BinhaiRun;

internal static class AppTheme
{
	internal static readonly Color Canvas = Color.FromArgb(30, 30, 30);
	internal static readonly Color Panel = Color.FromArgb(42, 42, 42);
	internal static readonly Color Surface = Color.FromArgb(50, 50, 50);
	internal static readonly Color Primary = Color.FromArgb(78, 50, 130);
	internal static readonly Color Pressed = Color.FromArgb(59, 50, 140);
	internal static readonly Color DisabledEdge = Color.FromArgb(83, 83, 83);
	internal static readonly Color Edge = Color.FromArgb(142, 108, 187);
	internal static readonly Color Text = Color.White;
	internal static readonly Color Muted = Color.White;
	internal static readonly Color Accent = Color.FromArgb(162, 205, 243);
	internal static readonly Color OnAccent = Canvas;
	internal static readonly Color Warning = Color.FromArgb(250, 230, 214);
	internal static readonly Color Alert = Color.FromArgb(248, 199, 206);
	internal static readonly Color Lavender = Color.FromArgb(182, 156, 210);
	internal static readonly Color Route = Accent;
	internal static readonly Color Position = Alert;
	internal static readonly Color Disabled = Color.FromArgb(218, 218, 218);

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int data, int length);

	[DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
	private static extern int SetWindowTheme(IntPtr hwnd, string subApp, string id);

	internal static void ApplyWindow(Form form)
	{
		form.BackColor = Canvas;
		form.ForeColor = Text;
		void Style(object sender, EventArgs args)
		{
			int dark = 1, caption = ColorTranslator.ToWin32(Canvas);
			if (DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int)) != 0)
				DwmSetWindowAttribute(form.Handle, 19, ref dark, sizeof(int));
			DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));
		}
		form.HandleCreated += Style;
		if (form.IsHandleCreated) Style(form, EventArgs.Empty);
	}

	internal static void ThemeScrollbars(Control control)
	{
		void Style(object sender, EventArgs args) => SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
		control.HandleCreated += Style;
		if (control.IsHandleCreated) Style(control, EventArgs.Empty);
	}

	internal static void StyleButton(Button button, bool primary = false) =>
		SetButton(button, primary ? Primary : Lavender);

	internal static void SetButton(Button button, Color fill)
	{
		button.FlatStyle = FlatStyle.Flat;
		button.UseVisualStyleBackColor = false;
		button.FlatAppearance.BorderSize = 0;
		button.BackColor = fill;
		button.ForeColor = fill.GetBrightness() > .52f ? Canvas : Text;
	}

	internal static GraphicsPath Rounded(RectangleF bounds, float radius)
	{
		var path = new GraphicsPath();
		float diameter = Math.Min(2 * radius, Math.Min(bounds.Width, bounds.Height));
		if (diameter < 1)
		{
			path.AddRectangle(bounds);
			return path;
		}
		path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
		path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
		path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
		path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
		path.CloseFigure();
		return path;
	}

	internal static void PaintSurface(Graphics g, RectangleF bounds, float radius, Color color, Color outline = default)
	{
		if (bounds.Width < 1 || bounds.Height < 1) return;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using var path = Rounded(bounds, radius);
		using var brush = new SolidBrush(color);
		g.FillPath(brush, path);
		if (outline.A == 0) return;
		using var pen = new Pen(outline, Math.Max(1, g.DpiX / 96f));
		g.DrawPath(pen, path);
	}
}

// Keep Button's automation, keyboard, dialog and click handling. Only the
// surface changes. The radius follows the actual height after DPI scaling.
internal sealed class PillButton : Button
{
	private bool hover, mouseDown, spaceDown;

	public PillButton()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
			ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
	}

	protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
	protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }
	protected override void OnMouseDown(MouseEventArgs e)
	{
		mouseDown = e.Button == MouseButtons.Left;
		base.OnMouseDown(e);
		Invalidate();
	}
	protected override void OnMouseUp(MouseEventArgs e) { mouseDown = false; base.OnMouseUp(e); Invalidate(); }
	protected override void OnMouseCaptureChanged(EventArgs e)
	{
		if (!Capture) mouseDown = false;
		base.OnMouseCaptureChanged(e);
		Invalidate();
	}
	protected override void OnKeyDown(KeyEventArgs e)
	{
		if (e.KeyCode == Keys.Space) { spaceDown = true; Invalidate(); }
		base.OnKeyDown(e);
	}
	protected override void OnKeyUp(KeyEventArgs e)
	{
		if (e.KeyCode == Keys.Space) { spaceDown = false; Invalidate(); }
		base.OnKeyUp(e);
	}
	protected override void OnLostFocus(EventArgs e) { spaceDown = false; base.OnLostFocus(e); Invalidate(); }
	protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
	protected override void OnEnabledChanged(EventArgs e)
	{
		if (!Enabled) hover = mouseDown = spaceDown = false;
		base.OnEnabledChanged(e);
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		var g = e.Graphics;
		using (var background = new SolidBrush(Parent?.BackColor ?? AppTheme.Canvas)) g.FillRectangle(background, ClientRectangle);
		float u = g.DpiX / 96f;
		bool pressed = Enabled && (spaceDown || mouseDown && hover);
		Color fill = !Enabled ? AppTheme.Panel : pressed ? AppTheme.Pressed : BackColor;
		Color ink = !Enabled || pressed ? AppTheme.Text : ForeColor;
		Color edge = !Enabled ? AppTheme.DisabledEdge : hover ? AppTheme.Text : Color.Empty;
		RectangleF rect = new(u, u, Width - 2 * u, Height - 2 * u);
		AppTheme.PaintSurface(g, rect, rect.Height / 2, fill, edge);
		if (Focused && ShowFocusCues && Enabled && Width > 12 * u && Height > 12 * u)
		{
			rect.Inflate(-3 * u, -3 * u);
			using var focus = AppTheme.Rounded(rect, rect.Height / 2);
			using var stroke = new Pen(ink, u) { DashStyle = DashStyle.Dot };
			g.DrawPath(stroke, focus);
		}
		var caption = ClientRectangle;
		caption.Inflate(-Math.Max(2, Height / 5), 0);
		TextRenderer.DrawText(g, Text, Font, caption, ink, TextFormatFlags.HorizontalCenter |
			TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
			TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
	}
}

internal sealed class MetricPanel : Panel
{
	internal MetricPanel()
	{
		DoubleBuffered = true;
		ResizeRedraw = true;
	}
	protected override void OnPaintBackground(PaintEventArgs e)
	{
		using (var background = new SolidBrush(Parent?.BackColor ?? AppTheme.Canvas)) e.Graphics.FillRectangle(background, ClientRectangle);
		AppTheme.PaintSurface(e.Graphics, ClientRectangle, 12 * e.Graphics.DpiX / 96f, BackColor);
	}
}

// Retain the native list, keyboard navigation, selection and accessibility.
internal sealed class CourseSelector : ComboBox
{
	internal CourseSelector()
	{
		DrawMode = DrawMode.OwnerDrawFixed;
		DropDownStyle = ComboBoxStyle.DropDownList;
		FlatStyle = FlatStyle.Flat;
		BackColor = AppTheme.Surface;
		ForeColor = AppTheme.Text;
	}

	protected override void OnFontChanged(EventArgs e)
	{
		base.OnFontChanged(e);
		ItemHeight = Math.Max(Font.Height + 4, (int)Math.Ceiling(Font.Height * 1.28));
	}

	protected override void OnDrawItem(DrawItemEventArgs e)
	{
		bool closed = (e.State & DrawItemState.ComboBoxEdit) != 0;
		bool selected = !closed && (e.State & DrawItemState.Selected) != 0;
		using var brush = new SolidBrush(selected ? AppTheme.Accent : AppTheme.Surface);
		e.Graphics.FillRectangle(brush, e.Bounds);
		if (e.Index < 0 || e.Index >= Items.Count) return;
		var r = e.Bounds;
		int inset = Math.Max(5, Font.Height / 3);
		r.Inflate(-inset, 0);
		if (closed) r.Width = Math.Min(r.Width, Math.Max(0, Width - Font.Height - inset * 2));
		TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, r,
			!Enabled ? AppTheme.Disabled : selected ? AppTheme.OnAccent : AppTheme.Text,
			TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
			TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
	}

	protected override void WndProc(ref Message m)
	{
		base.WndProc(ref m);
		const int paint = 0x000F, print = 0x0317, printClient = 0x0318;
		if ((m.Msg != paint && m.Msg != printClient && m.Msg != print) || IsDisposed || !IsHandleCreated || Width < 16) return;
		using var g = m.Msg != paint && m.WParam != IntPtr.Zero ? Graphics.FromHdc(m.WParam) : CreateGraphics();
		if (!Enabled)
		{
			DrawLocked(g);
			return;
		}
		int w = Math.Max(SystemInformation.VerticalScrollBarWidth, Height * 4 / 5);
		using (var background = new SolidBrush(Parent?.BackColor ?? AppTheme.Canvas)) g.FillRectangle(background, ClientRectangle);
		AppTheme.PaintSurface(g, new RectangleF(1, 1, Width - 2, Height - 2), Height / 2f, AppTheme.Surface, Focused ? AppTheme.Lavender : AppTheme.Edge);
		int inset = Math.Max(7, Height * 2 / 5);
		TextRenderer.DrawText(g, Text, Font, new Rectangle(inset, 0, Math.Max(0, Width - w - inset), Height),
			AppTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
			TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		float x = Width - w * .70f, y = Height / 2f, d = Math.Max(3f, Font.Height * .16f);
		using var pen = new Pen(Enabled ? AppTheme.Muted : AppTheme.Disabled, Math.Max(1.6f, d * .4f));
		g.DrawLines(pen, new[] { new PointF(x - d, y - d / 2), new PointF(x, y + d / 2), new PointF(x + d, y - d / 2) });
	}

	private void DrawLocked(Graphics g)
	{
		// Draw the same pill silhouette for a locked course.
		using (var background = new SolidBrush(Parent?.BackColor ?? AppTheme.Canvas)) g.FillRectangle(background, ClientRectangle);
		AppTheme.PaintSurface(g, new RectangleF(1, 1, Width - 2, Height - 2), Height / 2f, AppTheme.Panel, AppTheme.DisabledEdge);
		float u = Height / 36f;
		using var caption = new Font(Font.FontFamily, 13f * u, FontStyle.Bold, GraphicsUnit.Pixel);
		const string state = "已锁定";
		const TextFormatFlags format = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
			TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
		int padding = Math.Max(5, (int)(14 * u));
		int badge = (int)Math.Ceiling(49 * u);
		bool showText = Width > badge + 215 * u;
		int lockX = Width - padding - (int)(13 * u) - (showText ? badge + padding : 0);
		TextRenderer.DrawText(g, Text, Font, new Rectangle(padding, 0, Math.Max(0, lockX - 2 * padding), Height),
			AppTheme.Disabled, format);
		if (showText)
			TextRenderer.DrawText(g, state, caption, new Rectangle(Width - padding - badge, 0, badge, Height),
				AppTheme.Muted, (format & ~TextFormatFlags.EndEllipsis) | TextFormatFlags.HorizontalCenter);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using var pen = new Pen(AppTheme.Muted, Math.Max(1, 1.6f * u));
		g.DrawArc(pen, lockX + 2 * u, 10 * u, 8 * u, 11 * u, 180, 180);
		g.DrawRectangle(pen, lockX, 16 * u, 12 * u, 9 * u);
	}
}
