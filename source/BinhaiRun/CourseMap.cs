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

	private readonly RectangleF crop = new RectangleF(99f, 78f, 425f, 525f);

	public CourseMap()
	{
		DoubleBuffered = true;
		using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("stadium.png"))
		{
			using Bitmap original = new Bitmap(stream);
			background = new Bitmap(original);
		}
		Dock = DockStyle.Fill;
	}

	private PointF ToScreen(TrackFix p, RectangleF area)
	{
		return new PointF(area.Left + (float)((Stadium.ScreenX(p.East, p.North) - (double)crop.X) / (double)crop.Width) * area.Width, area.Top + (float)((Stadium.ScreenY(p.East, p.North) - (double)crop.Y) / (double)crop.Height) * area.Height);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics graphics = e.Graphics;
		graphics.Clear(Color.FromArgb(246, 247, 241));
		float num = Math.Min((float)base.ClientSize.Width / crop.Width, (float)base.ClientSize.Height / crop.Height);
		if (num <= 0f)
		{
			return;
		}
		RectangleF rectangleF = new RectangleF(((float)base.Width - crop.Width * num) / 2f, ((float)base.Height - crop.Height * num) / 2f, crop.Width * num, crop.Height * num);
		graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
		graphics.DrawImage(background, rectangleF, crop, GraphicsUnit.Pixel);
		using (SolidBrush brush = new SolidBrush(Color.FromArgb(42, Color.White)))
		{
			graphics.FillRectangle(brush, rectangleF);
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
