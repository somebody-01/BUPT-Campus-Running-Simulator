using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BinhaiRun;

internal static class AppTheme
{
	internal static readonly Color Canvas = Color.FromArgb(14, 23, 34);
	internal static readonly Color Panel = Color.FromArgb(20, 35, 51);
	internal static readonly Color Surface = Color.FromArgb(29, 48, 67);
	internal static readonly Color Edge = Color.FromArgb(53, 76, 97);
	internal static readonly Color Text = Color.White;
	internal static readonly Color Muted = Color.FromArgb(237, 245, 251);
	internal static readonly Color Accent = Color.FromArgb(86, 224, 194);
	internal static readonly Color OnAccent = Color.FromArgb(10, 41, 37);
	internal static readonly Color Warning = Color.FromArgb(255, 195, 124);
	internal static readonly Color Alert = Color.FromArgb(255, 120, 129);
	internal static readonly Color Route = Color.FromArgb(98, 187, 255);
	internal static readonly Color Position = Color.FromArgb(255, 135, 69);
	internal static readonly Color Disabled = Color.FromArgb(216, 228, 240);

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
		SetButton(button, primary ? Accent : Color.FromArgb(183, 207, 226));

	internal static void SetButton(Button button, Color fill)
	{
		bool strong = fill.GetBrightness() > .52f;
		button.FlatStyle = FlatStyle.Flat;
		button.UseVisualStyleBackColor = false;
		button.BackColor = fill;
		button.ForeColor = strong ? Canvas : Text;
		button.FlatAppearance.BorderSize = 1;
		button.FlatAppearance.BorderColor = strong ? fill : Edge;
		button.FlatAppearance.MouseOverBackColor = strong ? ControlPaint.Light(fill, 0.28f) : Color.FromArgb(40, 65, 89);
		button.FlatAppearance.MouseDownBackColor = strong ? ControlPaint.Dark(fill, 0.09f) : Color.FromArgb(22, 39, 56);
		button.Paint -= DrawDisabledButton;
		button.Paint += DrawDisabledButton;
	}

	// WinForms otherwise draws a system-gray caption on top of the enabled fill.
	private static void DrawDisabledButton(object sender, PaintEventArgs e)
	{
		var button = (Button)sender;
		if (button.Enabled) return;
		var r = button.ClientRectangle;
		e.Graphics.Clear(Panel);
		ControlPaint.DrawBorder(e.Graphics, r, Edge, ButtonBorderStyle.Solid);
		TextRenderer.DrawText(e.Graphics, button.Text, button.Font, r, Disabled,
			TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
			TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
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
		using var fill = new SolidBrush(AppTheme.Surface);
		g.FillRectangle(fill, ClientRectangle);
		int inset = Math.Max(5, Height / 4);
		TextRenderer.DrawText(g, Text, Font, new Rectangle(inset, 0, Math.Max(0, Width - w - inset), Height),
			AppTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
			TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
		ControlPaint.DrawBorder(g, ClientRectangle, Focused ? AppTheme.Accent : AppTheme.Edge, ButtonBorderStyle.Solid);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		float x = Width - w * .55f, y = Height / 2f, d = Math.Max(3f, Font.Height * .16f);
		using var pen = new Pen(Enabled ? AppTheme.Muted : AppTheme.Disabled, Math.Max(1.6f, d * .4f));
		g.DrawLines(pen, new[] { new PointF(x - d, y - d / 2), new PointF(x, y + d / 2), new PointF(x + d, y - d / 2) });
	}

	private void DrawLocked(Graphics g)
	{
		using var fill = new SolidBrush(AppTheme.Canvas);
		g.FillRectangle(fill, ClientRectangle);
		ControlPaint.DrawBorder(g, ClientRectangle, AppTheme.Edge, ButtonBorderStyle.Solid);
		float u = Height / 36f;
		using var caption = new Font(Font.FontFamily, 13f * u, FontStyle.Bold, GraphicsUnit.Pixel);
		const string state = "已锁定";
		const TextFormatFlags format = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
			TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
		int padding = Math.Max(3, (int)(9 * u));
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
