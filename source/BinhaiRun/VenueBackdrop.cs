using System.Drawing;
using System.Drawing.Drawing2D;

namespace BinhaiRun;

// Offline, schematic context only. The other layers project the actual route
// and position independently. Nothing here feeds the simulated GPS stream.
// Hainan landmarks/roads reference © OpenStreetMap contributors (ODbL).
// https://www.openstreetmap.org/copyright
internal static class VenueBackdrop
{
	private static readonly Color Paving = Color.FromArgb(55, 54, 65);
	private static readonly Color Border = Color.FromArgb(86, 84, 100);
	private static readonly Color CourtSurface = Color.FromArgb(51, 64, 81);
	private static readonly Color CourtLine = Color.FromArgb(111, 129, 151);

	// Coordinates in metres. Beijing follows the track axes, Hainan uses east and south.
	internal static void Draw(Graphics g, int course, float rotation)
	{
		if (course == 1 || course == 2) g.RotateTransform(rotation);
		switch (course)
		{
			case 0: Binhai(g); break;
			case 1: Shahe(g); break;
			case 2: Xitucheng(g); break;
			case 3: Aquatics(g); break;
		}
	}

	private static void Road(Graphics g, float width, params PointF[] points)
	{
		using var edge = new Pen(Border, width + 1.1f) { LineJoin = LineJoin.Round };
		using var fill = new Pen(Paving, width) { LineJoin = LineJoin.Round };
		g.DrawLines(edge, points);
		g.DrawLines(fill, points);
		if (width < 8) return;
		using var middle = new Pen(Color.FromArgb(128, 118, 131), .55f) { DashPattern = new[] { 6f, 7f } };
		g.DrawLines(middle, points);
	}

	private static void Roof(Graphics g, float x, float y, float w, float h)
	{
		using var shade = new SolidBrush(Color.FromArgb(100, 15, 15, 23));
		using var top = new SolidBrush(Color.FromArgb(73, 71, 84));
		using var edge = new Pen(Color.FromArgb(111, 108, 127), .65f);
		g.FillRectangle(shade, x + 1.9f, y + 2.3f, w, h);
		g.FillRectangle(top, x, y, w, h);
		g.DrawRectangle(edge, x, y, w, h);
		if (w < 8 || h < 8) return;
		using var seam = new Pen(Color.FromArgb(91, 89, 107), .6f);
		g.DrawRectangle(seam, x + 1.5f, y + 1.5f, w - 3, h - 3);
		if (w > h * 1.6f) g.DrawLine(seam, x + 2, y + h / 2, x + w - 2, y + h / 2);
		if (h > w * 1.6f) g.DrawLine(seam, x + w / 2, y + 2, x + w / 2, y + h - 2);
	}

	private static void Trees(Graphics g, float x, float y, float dx, float dy, int count)
	{
		using var canopy = new SolidBrush(Color.FromArgb(50, 70, 66));
		using var rim = new Pen(Color.FromArgb(65, 89, 81), .6f);
		for (int i = 0; i < count; ++i)
		{
			float r = 2.4f + .35f * (i % 3);
			g.FillEllipse(canopy, x - r, y - r, r * 2, r * 2);
			g.DrawEllipse(rim, x - r, y - r, r * 2, r * 2);
			x += dx;
			y += dy;
		}
	}

	private static void Court(Graphics g, float cx, float cy, bool large)
	{
		float x = large ? 7.5f : 5.4f;
		float y = large ? 14 : 10;
		using var fill = new SolidBrush(CourtSurface);
		using var line = new Pen(CourtLine, .45f);
		g.FillRectangle(fill, cx - x, cy - y, 2 * x, 2 * y);
		g.DrawRectangle(line, cx - x, cy - y, 2 * x, 2 * y);
		g.DrawLine(line, cx - x, cy, cx + x, cy);
		if (large)
		{
			g.DrawEllipse(line, cx - 2, cy - 2, 4, 4);
			g.DrawRectangle(line, cx - 2.5f, cy - y, 5, 5.8f);
			g.DrawRectangle(line, cx - 2.5f, cy + y - 5.8f, 5, 5.8f);
		}
		else
		{
			g.DrawRectangle(line, cx - 4, cy - 6, 8, 12);
		}
	}

	private static void Shahe(Graphics g)
	{
		Road(g, 12, new PointF(102, -270), new PointF(102, 250));
		Road(g, 6, new PointF(-51, -105), new PointF(-51, 91), new PointF(-150, 91));
		Road(g, 6, new PointF(-190, -131), new PointF(102, -83));
		Road(g, 11, new PointF(-210, 156), new PointF(200, 156));
		Roof(g, -147, -96, 75, 17);
		Roof(g, -143, -47, 76, 25);
		Roof(g, -143, -22, 31, 56);
		Roof(g, -96, -22, 29, 56);
		Roof(g, -143, 34, 76, 22);
		Roof(g, -115, 95, 58, 11);
		Roof(g, -115, 111, 58, 11);
		Roof(g, -115, 127, 58, 11);
		Roof(g, 124, -53, 60, 20);
		Roof(g, 124, 5, 55, 27);
		Trees(g, -60, -87, 0, 8, 22);
		Trees(g, 86, -79, 0, 8, 27);
		Trees(g, -42, 133, 8, 0, 16);
		foreach (int y in new[] { -61, -30, 2, 34, 65, 104 }) Court(g, 66, y, true);
		for (int i = 0; i < 7; ++i) Court(g, -33 + i * 14, 108, false);
	}

	private static void Xitucheng(Graphics g)
	{
		Road(g, 15, new PointF(85, -240), new PointF(85, 240));
		Road(g, 5, new PointF(-70, -230), new PointF(-70, 91));
		Road(g, 5, new PointF(-180, -119), new PointF(24, -119), new PointF(24, -99), new PointF(85, -99));
		Road(g, 5, new PointF(-200, 37), new PointF(-70, 37));
		Road(g, 6, new PointF(-155, 86), new PointF(85, 96));
		Roof(g, -55, -175, 74, 48);
		Roof(g, 32, -165, 33, 59);
		Roof(g, -117, -111, 40, 15);
		Roof(g, -117, -96, 12, 29);
		Roof(g, -88, -96, 11, 29);
		Roof(g, -117, -67, 40, 12);
		Roof(g, -137, -19, 54, 47);
		Roof(g, -132, 50, 57, 14);
		Roof(g, -52, 102, 110, 12);
		Roof(g, -56, 136, 92, 16);
		for (int i = 0; i < 3; i++) Roof(g, 111, 60 * i - 119, 46, 18);
		Roof(g, 101, 50, 44, 14);
		Roof(g, 103, 64, 14, 58);
		Roof(g, 101, 122, 47, 14);
		for (int i = 0; i < 6; ++i) Roof(g, -63, i * 19 - 57, 10, 18);
		Trees(g, 70, -87, 0, 8, 23);
		Trees(g, 98, -123, 0, 8, 21);
		Trees(g, -54, 84, 8, 0, 16);
		Trees(g, -65, -108, 8, 0, 10);
	}

	private static void Binhai(Graphics g)
	{
		// Broad, sweeping grandstands on opposite sides of the seafront venue.
		Road(g, 14, new PointF(-53, 229), new PointF(69, 114), new PointF(191, -16));
		Road(g, 6, new PointF(69, 114), new PointF(145, 201));
		Road(g, 4, new PointF(-156, 159), new PointF(-93, 117), new PointF(-31, 131), new PointF(-10, 157));
		Road(g, 4, new PointF(15, -177), new PointF(35, -125), new PointF(80, -106),
			new PointF(105, -78), new PointF(132, -65), new PointF(125, -24), new PointF(135, 14));
		Road(g, 4, new PointF(74, -6), new PointF(110, 1), new PointF(124, -11), new PointF(180, -24));
		Road(g, 4, new PointF(-141, 94), new PointF(-114, 82), new PointF(-67, -54), new PointF(-41, -103), new PointF(-10, -117), new PointF(26, -116), new PointF(42, -102));
		Trees(g, -91, 39, 3, -8, 15);
		Trees(g, 81, -68, 1.2f, 8, 9);
		Trees(g, 92, 9, .9f, 8, 7);
		Trees(g, 59, 112, 6, -6, 10);
		Trees(g, -98, 87, 7, 4, 9);
		using var roof = new SolidBrush(Color.FromArgb(70, 70, 84));
		using var edge = new Pen(Color.FromArgb(111, 108, 127), .7f);
		var west = new PointF[] { new(-64, -51), new(-46, 65), new(-63, 68), new(-45, 97),
			new(-64, 110), new(-69, 79), new(-102, 55), new(-102, 43) };
		g.FillPolygon(roof, west);
		g.DrawPolygon(edge, west);
		using var stand = new Pen(Color.FromArgb(88, 87, 109), 16f);
		using var trim = new Pen(Color.FromArgb(133, 128, 157), .7f);
		foreach (PointF[] sweep in new[]
		{
			new PointF[] { new(-16, -101), new(21, -98), new(53, -76), new(65, -42),
				new(73, 20), new(73, 49), new(59, 70) },
			new PointF[] { new(-70, -52), new(-68, -12), new(-58, 46), new(-40, 83),
				new(-9, 103), new(27, 104) }
		})
		{
			g.DrawCurve(stand, sweep);
			g.DrawCurve(trim, sweep);
		}
	}

	private static void Aquatics(Graphics g)
	{
		Road(g, 16, new PointF(220, -110), new PointF(52, 127), new PointF(-36, 250));
		Road(g, 12, new PointF(11, -222), new PointF(-130, -14), new PointF(-202, 77));
		Road(g, 6, new PointF(-260, -114), new PointF(-130, -14), new PointF(52, 127), new PointF(220, 255));
		Road(g, 5, new PointF(-103, -144), new PointF(31, -58), new PointF(76, -1), new PointF(128, 36));
		Road(g, 5, new PointF(31, -58), new PointF(100, -172));
		Trees(g, -114, -11, 6.5f, 5, 24);
		Trees(g, 114, 18, -5, 7, 14);
		Trees(g, -80, -139, 7, 4.5f, 13);

		// The two halls and the smaller outdoor court face the diagonal road.
		var state = g.Save();
		try
		{
			g.RotateTransform(33);
			Roof(g, 7, -181, 73, 86);
			Roof(g, 14, -175, 59, 73);
			Court(g, 48, -70, false);
			Court(g, 62, -70, false);
			Roof(g, -87, 100, 69, 24);
			Roof(g, -87, 124, 17, 19);
			Roof(g, -33, 124, 15, 9);
			Roof(g, -62, 40, 31, 10);
		}
		finally { g.Restore(state); }

		using var roof = new SolidBrush(Color.FromArgb(74, 74, 91));
		using var line = new Pen(Color.FromArgb(111, 108, 131), .8f);
		var north = new PointF[] { new(-26, -135), new(13, -196), new(27, -196),
			new(73, -164), new(76, -147), new(66, -127), new(-6, -102), new(-17, -110) };
		g.FillPolygon(roof, north);
		g.DrawPolygon(line, north);
		for (int i = 0; i < 4; ++i)
			g.DrawLine(line, -11 + 9 * i, -114 - 3 * i, 18 + 9 * i, -161 - 3 * i);
	}
}

