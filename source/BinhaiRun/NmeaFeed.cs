using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace BinhaiRun;

internal sealed class NmeaFeed : IDisposable
{
	internal const int Port = 29471;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private readonly List<TcpClient> peers = new List<TcpClient>();

	private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 29471);

	private byte[] lastPacket;

	private DateTime lastPublished;

	private volatile bool closed;

	public int Connections
	{
		get
		{
			lock (peers)
			{
				return peers.Count;
			}
		}
	}

	public void Start()
	{
		listener.Server.ExclusiveAddressUse = true;
		listener.Start(8);
		listener.BeginAcceptTcpClient(Accept, null);
	}

	private void Accept(IAsyncResult result)
	{
		try
		{
			TcpClient tcpClient = listener.EndAcceptTcpClient(result);
			lock (peers)
			{
				if (closed || peers.Count >= 16)
				{
					tcpClient.Close();
				}
				else
				{
					tcpClient.NoDelay = true;
					tcpClient.SendTimeout = 80;
					peers.Add(tcpClient);
					if (lastPacket != null && DateTime.UtcNow - lastPublished < TimeSpan.FromSeconds(2.0))
					{
						Send(tcpClient, lastPacket);
					}
				}
			}
			if (!closed)
			{
				listener.BeginAcceptTcpClient(Accept, null);
			}
		}
		catch (ObjectDisposedException)
		{
		}
		catch (SocketException)
		{
		}
		catch (InvalidOperationException)
		{
		}
	}

	private void Send(TcpClient peer, byte[] packet)
	{
		try
		{
			peer.GetStream().Write(packet, 0, packet.Length);
		}
		catch (Exception ex)
		{
			if (!(ex is IOException) && !(ex is SocketException) && !(ex is ObjectDisposedException) && !(ex is InvalidOperationException))
			{
				throw;
			}
			peers.Remove(peer);
			peer.Close();
		}
	}

	private static string Degrees(double coordinate, bool longitude)
	{
		double num = Math.Abs(coordinate);
		int num2 = (int)num;
		double num3 = Math.Round(60.0 * (num - (double)num2), 6);
		if (num3 >= 60.0)
		{
			num2++;
			num3 = 0.0;
		}
		return num2.ToString(longitude ? "000" : "00", Inv) + num3.ToString("00.000000", Inv);
	}

	private static string Frame(string body)
	{
		int num = 0;
		foreach (char c in body)
		{
			num ^= c;
		}
		return "$" + body + "*" + num.ToString("X2", Inv) + "\r\n";
	}

	public void Publish(TrackFix fix, DateTime utc)
	{
		string text = utc.ToString("HHmmss.fff", Inv);
		string text2 = utc.ToString("ddMMyy", Inv);
		string text3 = Degrees(fix.Latitude, longitude: false) + ((fix.Latitude >= 0.0) ? ",N," : ",S,") + Degrees(fix.Longitude, longitude: true) + ((fix.Longitude >= 0.0) ? ",E" : ",W");
		string body = string.Format(Inv, "GPRMC,{0},A,{1},{2:F3},{3:F2},{4},,,S", text, text3, fix.SpeedMps * 3600.0 / 1852.0, fix.HeadingDegrees, text2);
		string body2 = "GPGGA," + text + "," + text3 + ",8,08,0.9,,M,,M,,";
		byte[] bytes = Encoding.ASCII.GetBytes(Frame(body) + Frame(body2));
		lock (peers)
		{
			if (!closed)
			{
				lastPacket = bytes;
				lastPublished = DateTime.UtcNow;
				for (int num = peers.Count - 1; num >= 0; num--)
				{
					Send(peers[num], bytes);
				}
			}
		}
	}

	public void Dispose()
	{
		lock (peers)
		{
			if (closed)
			{
				return;
			}
			closed = true;
			listener.Stop();
			foreach (TcpClient peer in peers)
			{
				peer.Close();
			}
			peers.Clear();
			lastPacket = null;
		}
	}
}
