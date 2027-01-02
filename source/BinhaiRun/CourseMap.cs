using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace BinhaiRun;

// All venues share one north-up metre projection. Never infer checkpoint
// positions from an old map or from the geometry of a particular track.
internal sealed class CourseMap : Control
{
	internal IReadOnlyList<TrackFix> Fixes;
	internal IReadOnlyList<TrackFix> PreviousLap;
	internal int Current;
	internal bool HasStarted;

	internal CourseMap()
	{
		DoubleBuffered = true;
		ResizeRedraw = true;
		BackColor = AppTheme.Panel;
		ForeColor = AppTheme.Text;
		Dock = DockStyle.Fill;
		AccessibleName = "跑道示意图";
		AccessibleDescription = "上北下南，蓝线表示跑道，粉色圆点表示当前位置。周边建筑和道路为示意，打卡点以微信小程序为准。";
	}

	private readonly struct View
	{
		internal readonly PointF Center;
		internal readonly float Scale;

		internal View(RectangleF bounds)
		{
			Center = new PointF(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
			// All four tracks share a 400 m lap. Frame the immediate surroundings
			// with the same undistorted scale as the route and the 25 m key.
			Scale = Math.Min(bounds.Width / 234f, bounds.Height / 274f);
		}

		internal PointF Project(double east, double north) =>
			new(Center.X + (float)east * Scale, Center.Y - (float)north * Scale);
		internal PointF Project(TrackFix fix) => Project(fix.East, fix.North);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		var g = e.Graphics;
		using (var background = new SolidBrush(Parent?.BackColor ?? AppTheme.Canvas)) g.FillRectangle(background, ClientRectangle);
		float width = ClientSize.Width, height = ClientSize.Height;
		if (width < 32 || height < 54) return;
		float unit = Math.Min(g.DpiX / 96f, Math.Min(width / 268f, height / 285f));
		float header = 51 * unit, footer = 54 * unit;
		var course = Stadium.CreateTemplate().Centerline;
		var area = new RectangleF(8 * unit, header, width - 16 * unit, height - header - footer);
		var view = new View(area);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		AppTheme.PaintSurface(g, new RectangleF(1, 1, width - 2, height - 2), 18 * unit, BackColor);
		float rotation = (float)(-Math.Atan2(course[1].East - course[0].East,
			course[0].North - course[1].North) * 180 / Math.PI);
		DrawSurroundings(g, view, area, unit, rotation);
		DrawTrack(g, view, course, rotation);
		DrawRunner(g, view, unit);
		DrawKey(g, view, unit, header, height - footer);
	}

	private static void DrawSurroundings(Graphics g, View view, RectangleF area, float unit, float rotation)
	{
		var state = g.Save();
		try
		{
			using var clip = AppTheme.Rounded(area, 12 * unit);
			g.SetClip(clip, CombineMode.Intersect);
			using var ground = new SolidBrush(Color.FromArgb(37, 39, 44));
			g.FillRectangle(ground, area);
			g.TranslateTransform(view.Center.X, view.Center.Y);
			g.ScaleTransform(view.Scale, view.Scale);
			VenueBackdrop.Draw(g, Stadium.SelectedIndex, rotation);
		}
		finally { g.Restore(state); }

		using var font = new Font("Segoe UI", 10 * unit, GraphicsUnit.Pixel);
		using var ink = new SolidBrush(Color.FromArgb(225, 225, 233));
		const string credit = "© OpenStreetMap contributors";
		SizeF size = g.MeasureString(credit, font);
		var box = new RectangleF(area.Right - size.Width - 12 * unit, area.Bottom - size.Height - 6 * unit,
			size.Width + 6 * unit, size.Height + 2 * unit);
		AppTheme.PaintSurface(g, box, 3 * unit, Color.FromArgb(215, AppTheme.Canvas));
		g.DrawString(credit, font, ink, box.X + 3 * unit, box.Y + unit);
	}

	private static void DrawTrack(Graphics g, View view, IReadOnlyList<LocalPoint> course, float rotation)
	{
		float s = view.Scale;
		var polygon = new PointF[course.Count];
		for (int i = 0; i < polygon.Length; i++)
			polygon[i] = view.Project(course[i].East, course[i].North);
		using var loop = new GraphicsPath();
		loop.AddClosedCurve(polygon);
		using var edge = new Pen(AppTheme.Edge, 21 * s);
		using var lanes = new Pen(AppTheme.Pressed, 19.8f * s);
		g.DrawPath(edge, loop);
		g.DrawPath(lanes, loop);

		// Draw lane lines on the outside only. The lawn covers the inner half.
		for (int i = 4; i > 0; --i)
		{
			using var line = new Pen(AppTheme.Edge, (4 * i + .5f) * s);
			g.DrawPath(line, loop);
			lanes.Width = (4 * i - .35f) * s;
			g.DrawPath(lanes, loop);
		}
		using var turf = new SolidBrush(AppTheme.Primary);
		g.FillPath(turf, loop);

		// Field markings follow the local direction of the straights, while
		// the scale, north indicator and labels always remain horizontal.
		var state = g.Save();
		try
		{
			g.TranslateTransform(view.Center.X, view.Center.Y);
			g.RotateTransform(rotation);
			g.ScaleTransform(s, s);
			using var stripe = new SolidBrush(Color.FromArgb(90, AppTheme.Edge));
			for (int i = 0; i < 10; i += 2)
				g.FillRectangle(stripe, -30, -48 + 9.6f * i, 60, 9.6f);
			using var pitch = new Pen(Color.FromArgb(160, AppTheme.Lavender), .55f);
			g.DrawRectangle(pitch, -30, -48, 60, 96);
			g.DrawLine(pitch, -30, 0, 30, 0);
			g.DrawEllipse(pitch, -8, -8, 16, 16);
			using var spot = new SolidBrush(pitch.Color);
			g.FillEllipse(spot, -.8f, -.8f, 1.6f, 1.6f);
			for (int i = 0; i < 2; ++i)
			{
				g.DrawRectangle(pitch, -17, -48, 34, 14);
				g.DrawRectangle(pitch, -8, -48, 16, 5);
				g.DrawArc(pitch, -8, -46, 16, 16, 30, 120);
				g.RotateTransform(180);
			}
		}
		finally { g.Restore(state); }
	}

	private void DrawRunner(Graphics g, View view, float unit)
	{
		if (Fixes == null || Fixes.Count < 2 || Current < 0 || Current >= Fixes.Count) return;
		var lap = new PointF[Fixes.Count];
		for (int i = 0; i < lap.Length; i++) lap[i] = view.Project(Fixes[i]);
		using var outline = new Pen(AppTheme.Canvas, 5.6f * unit) { LineJoin = LineJoin.Round };
		using var route = new Pen(AppTheme.Route, 3f * unit) { LineJoin = LineJoin.Round };
		g.DrawLines(outline, lap);
		g.DrawLines(route, lap);
		if (HasStarted)
		{
			int first = Math.Max(Current - 12, PreviousLap == null ? 0 : Math.Min(0, 1 - PreviousLap.Count));
			if (first < Current)
			{
				using var trail = new Pen(AppTheme.Position, 3.2f * unit) { StartCap = LineCap.Round, LineJoin = LineJoin.Round };
				var recent = new PointF[Current - first + 1];
				for (int i = first; i <= Current; i++)
					recent[i - first] = i < 0 ? view.Project(PreviousLap[PreviousLap.Count - 1 + i]) : lap[i];
				g.DrawLines(trail, recent);
			}
		}
		var p = lap[Current];
		Dot(g, p.X, p.Y, 14 * unit, Color.FromArgb(58, AppTheme.Position));
		Dot(g, p.X, p.Y, 8 * unit, AppTheme.Canvas);
		Dot(g, p.X, p.Y, 6 * unit, AppTheme.Position);
	}

	private static void Dot(Graphics g, float x, float y, float radius, Color color)
	{
		using var brush = new SolidBrush(color);
		g.FillEllipse(brush, x - radius, y - radius, radius * 2, radius * 2);
	}

	private void DrawKey(Graphics g, View view, float u, float header, float footerY)
	{
		float width = ClientSize.Width, margin = 18 * u;
		using var fg = new SolidBrush(AppTheme.Text);
		using var muted = new SolidBrush(AppTheme.Muted);
		using var body = new Font("Microsoft YaHei UI", 14 * u, FontStyle.Bold, GraphicsUnit.Pixel);
		using var title = new Font("Microsoft YaHei UI", 16 * u, FontStyle.Bold, GraphicsUnit.Pixel);
		using var left = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
		using var middle = new StringFormat(left) { Alignment = StringAlignment.Center };
		using var border = new Pen(AppTheme.DisabledEdge, Math.Max(1, u));
		g.DrawString("跑道示意图", title, fg, margin, header * .55f, left);

		float x = width - margin - 7 * u, y = header * .55f;
		g.DrawString("北", body, muted, x - 19 * u, y, middle);
		g.FillPolygon(fg, new[] { new PointF(x, y - 10 * u), new PointF(x + 7 * u, y + 8 * u),
			new PointF(x, y + 4 * u), new PointF(x - 7 * u, y + 8 * u) });

		g.DrawLine(border, margin, footerY, width - margin, footerY);
		float bar = 25 * view.Scale, mid = (ClientSize.Height + footerY) / 2;
		// At very wide or very small sizes reserve a separate line for the scale.
		float scaleX = margin;
		float baseline = mid + 9 * u;
		if (bar + 205 * u > width)
		{
			scaleX = (width - bar) / 2;
			baseline = footerY - 3 * u;
		}
		using var rule = new Pen(AppTheme.Text, Math.Max(1.5f, 1.7f * u));
		g.DrawLines(rule, new[] { new PointF(scaleX, baseline - 5 * u), new PointF(scaleX, baseline),
			new PointF(scaleX + bar, baseline), new PointF(scaleX + bar, baseline - 5 * u) });
		g.DrawString("25 m", body, muted, scaleX + bar / 2, baseline - 14 * u, middle);
		float keyX = width - margin - 169 * u;
		using var line = new Pen(AppTheme.Route, 3 * u) { StartCap = LineCap.Round, EndCap = LineCap.Round };
		g.DrawLine(line, keyX, mid, keyX + 20 * u, mid);
		g.DrawString("跑道", body, fg, keyX + 27 * u, mid, left);
		Dot(g, keyX + 89 * u, mid, 5 * u, AppTheme.Position);
		g.DrawString("当前位置", body, fg, keyX + 101 * u, mid, left);
	}
}
