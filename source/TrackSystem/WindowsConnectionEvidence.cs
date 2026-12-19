using System;

namespace TrackSystem;

internal sealed class WindowsConnectionEvidence
{
	private DateTimeOffset started;

	private ReferenceFix newest;

	private ReferenceFix matched;

	private ReferenceFix reference;

	private bool moving;

	public void Begin(DateTimeOffset now)
	{
		started = now;
		newest = null;
		Reset();
	}

	public void Reset()
	{
		matched = null;
		reference = null;
		moving = false;
	}

	public bool IsConnected(DateTimeOffset now)
	{
		if (matched != null && (now < matched.Utc.AddSeconds(-1.0) || now >= matched.Utc.AddSeconds(6.0)))
		{
			Reset();
		}
		return moving;
	}

	public void Observe(ReferenceFix sample, DateTimeOffset now, Func<DateTimeOffset, ReferenceFix> nearest)
	{
		IsConnected(now);
		if (!Valid(sample) || sample.Utc < started || sample.Utc > now.AddSeconds(1.0))
		{
			Reset();
			return;
		}
		if (newest != null && sample.Utc <= newest.Utc)
		{
			if (sample.Utc < newest.Utc || Metres(sample, newest) > 0.5)
			{
				Reset();
			}
			return;
		}
		newest = sample;
		if ((now - sample.Utc).TotalSeconds > 4.0)
		{
			Reset();
			return;
		}
		ReferenceFix referenceFix = nearest(sample.Utc);
		if (!Valid(referenceFix) || referenceFix.Utc < started || Math.Abs((sample.Utc - referenceFix.Utc).TotalSeconds) > 1.25 || Metres(sample, referenceFix) > 5.0)
		{
			Reset();
			return;
		}
		moving = matched != null && referenceFix.Utc > reference.Utc && Metres(matched, sample) >= 1.0 && Metres(reference, referenceFix) >= 1.0;
		matched = sample;
		reference = referenceFix;
	}

	private static bool Valid(ReferenceFix p)
	{
		if (p != null && Math.Abs(p.Latitude) <= 90.0)
		{
			return Math.Abs(p.Longitude) <= 180.0;
		}
		return false;
	}

	private static double Metres(ReferenceFix a, ReferenceFix b)
	{
		double num = Math.Sin((b.Latitude - a.Latitude) * (Math.PI / 180.0) / 2.0);
		double num2 = Math.Sin((b.Longitude - a.Longitude) * (Math.PI / 180.0) / 2.0);
		double d = num * num + Math.Cos(a.Latitude * (Math.PI / 180.0)) * Math.Cos(b.Latitude * (Math.PI / 180.0)) * num2 * num2;
		return 12742017.6 * Math.Asin(Math.Min(1.0, Math.Sqrt(d)));
	}
}
