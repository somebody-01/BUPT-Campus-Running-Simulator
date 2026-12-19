using System;

namespace TrackSystem;

internal sealed class ReferenceFix
{
	public readonly double Latitude;

	public readonly double Longitude;

	public readonly DateTimeOffset Utc;

	public ReferenceFix(double latitude, double longitude, DateTimeOffset utc)
	{
		Latitude = latitude;
		Longitude = longitude;
		Utc = utc;
	}
}
