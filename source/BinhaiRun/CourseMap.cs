using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace BinhaiRun;

internal sealed class CourseMap : Control
{
	private readonly Bitmap background;

	internal IReadOnlyList<TrackFix> Fixes;

	internal IReadOnlyList<TrackFix> PreviousLap;

	internal int Current;

	internal bool HasStarted;

	private bool useMap;

	private RectangleF crop;

	public CourseMap()
	{
		DoubleBuffered = true;
		ResizeRedraw = true;
		using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("stadium.png"))
		{
			using Bitmap original = new Bitmap(stream);
			background = new Bitmap(original);
		}
		Dock = DockStyle.Fill;
	}

	private static RectangleF CourseBounds(IReadOnlyList<LocalPoint> points)
	{
		// The overview uses local metres, with north at the top. Fit the entire
		// course independently of the current lap's sub-metre variation.
		double left = points[0].East, right = left;
		double bottom = points[0].North, top = bottom;
		foreach (LocalPoint p in points)
		{
			left = Math.Min(left, p.East);
			right = Math.Max(right, p.East);
			bottom = Math.Min(bottom, p.North);
			top = Math.Max(top, p.North);
		}
		const float margin = 22f;
		return RectangleF.FromLTRB((float)left - margin, (float)-top - margin,
			(float)right + margin, (float)-bottom + margin);
	}

	private PointF Project(double east, double north, RectangleF area)
	{
		double x = useMap ? Stadium.ScreenX(east, north) : east;
		double y = useMap ? Stadium.ScreenY(east, north) : -north;
		return new PointF(area.Left + (float)((x - crop.Left) / crop.Width) * area.Width,
			area.Top + (float)((y - crop.Top) / crop.Height) * area.Height);
	}

	private PointF ToScreen(TrackFix p, RectangleF area) => Project(p.East, p.North, area);

	private void DrawOverview(Graphics g, RectangleF area, IReadOnlyList<LocalPoint> course)
	{
		var points = new PointF[course.Count];
		for (int i = 0; i < points.Length; ++i)
			points[i] = Project(course[i].East, course[i].North, area);

		// Depict the route itself. No street map or checkpoint locations are inferred.
		g.SmoothingMode = SmoothingMode.AntiAlias;
		float scale = area.Width / crop.Width;
		using var field = new SolidBrush(Color.FromArgb(216, 235, 219));
		bool blue = Stadium.SelectedIndex == 1 || Stadium.SelectedIndex == 3;
		using var border = new Pen(Color.FromArgb(192, 213, 200), 23 * scale) { LineJoin = LineJoin.Round };
		using var track = new Pen(blue ? Color.FromArgb(163, 197, 221) : Color.FromArgb(218, 158, 139), 20 * scale) { LineJoin = LineJoin.Round };
		using var inset = new Pen(blue ? Color.FromArgb(202, 222, 235) : Color.FromArgb(236, 200, 185), 14 * scale) { LineJoin = LineJoin.Round };
		g.DrawPolygon(border, points);
		g.DrawPolygon(track, points);
		g.DrawPolygon(inset, points);
		g.FillPolygon(field, points);

		using var ink = new SolidBrush(Color.FromArgb(60, 93, 84));
		using var mark = new Pen(ink, Math.Max(1f, scale * 0.7f));
		using var caption = new Font(Font.FontFamily, Math.Max(1f, Math.Min(14f, 5f * scale)), GraphicsUnit.Pixel);
		using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
		float northX = area.Left + 9 * scale;
		float northY = area.Top + 6 * scale;
		g.DrawLine(mark, northX, northY, northX, northY + 10 * scale);
		g.FillPolygon(ink, new[] {
			new PointF(northX, northY - 2 * scale),
			new PointF(northX - 2 * scale, northY + 4 * scale),
			new PointF(northX + 2 * scale, northY + 4 * scale)
		});
		g.DrawString("北", caption, ink, northX, northY + 14 * scale, center);

		float x = area.Left + 4 * scale;
		float y = area.Bottom - 5 * scale;
		float end = x + 25 * scale;
		g.DrawLines(mark, new[] { new PointF(x, y - 2 * scale), new PointF(x, y),
			new PointF(end, y), new PointF(end, y - 2 * scale) });
		g.DrawString("25 m", caption, ink, (x + end) / 2, y - 6 * scale, center);
		g.DrawString("跑道示意图", caption, ink, area.Right - 18 * scale, y - 3 * scale, center);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics graphics = e.Graphics;
		graphics.Clear(Color.FromArgb(246, 247, 241));
		useMap = Stadium.SelectedIndex == 0;
		var course = Stadium.CreateTemplate().Centerline;
		crop = useMap ? new RectangleF(99f, 78f, 425f, 525f) : CourseBounds(course);
		float num = Math.Min((float)base.ClientSize.Width / crop.Width, (float)base.ClientSize.Height / crop.Height);
		if (num <= 0f)
		{
			return;
		}
		RectangleF rectangleF = new RectangleF(((float)base.Width - crop.Width * num) / 2f, ((float)base.Height - crop.Height * num) / 2f, crop.Width * num, crop.Height * num);
		if (useMap)
		{
			graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
			graphics.DrawImage(background, rectangleF, crop, GraphicsUnit.Pixel);
			using var brush = new SolidBrush(Color.FromArgb(42, Color.White));
			graphics.FillRectangle(brush, rectangleF);
		}
		else
		{
			DrawOverview(graphics, rectangleF, course);
		}
		if (Fixes == null || Fixes.Count < 2)
		{
			return;
		}
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		PointF[] array = new PointF[Fixes.Count];
		for (int i = 0; i < Fixes.Count; i++)
		{
			ref PointF reference = ref array[i];
			reference = ToScreen(Fixes[i], rectangleF);
		}
		using (Pen pen = new Pen(Color.White, 5.5f))
		{
			using Pen pen2 = new Pen(Color.FromArgb(32, 96, 137), 2.7f);
			graphics.DrawLines(pen, array);
			graphics.DrawLines(pen2, array);
		}
		PointF pointF = ToScreen(Fixes[Current], rectangleF);
		if (HasStarted && Current > 0)
		{
			int num2 = Math.Max((PreviousLap != null) ? (1 - PreviousLap.Count) : 0, Current - 12);
			PointF[] array2 = new PointF[Current - num2 + 1];
			for (int j = num2; j <= Current; j++)
			{
				TrackFix p = ((j < 0) ? PreviousLap[PreviousLap.Count - 1 + j] : Fixes[j]);
				ref PointF reference2 = ref array2[j - num2];
				reference2 = ToScreen(p, rectangleF);
			}
			using Pen pen3 = new Pen(Color.FromArgb(227, 91, 34), 3.2f);
			graphics.DrawLines(pen3, array2);
		}
		using SolidBrush brush2 = new SolidBrush(Color.FromArgb(60, 236, 99, 37));
		using SolidBrush brush3 = new SolidBrush(Color.FromArgb(199, 72, 22));
		graphics.FillEllipse(brush2, pointF.X - 11f, pointF.Y - 11f, 22f, 22f);
		graphics.FillEllipse(Brushes.White, pointF.X - 6f, pointF.Y - 6f, 12f, 12f);
		graphics.FillEllipse(brush3, pointF.X - 4f, pointF.Y - 4f, 8f, 8f);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			background.Dispose();
		}
		base.Dispose(disposing);
	}
}
