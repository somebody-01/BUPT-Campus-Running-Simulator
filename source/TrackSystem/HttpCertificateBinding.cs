using System;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace TrackSystem;

internal static class HttpCertificateBinding
{
	private struct HttpVersion
	{
		public ushort Major;

		public ushort Minor;
	}

	[StructLayout(LayoutKind.Explicit, Size = 128)]
	private struct SockAddressStorage
	{
		[FieldOffset(0)]
		public long Alignment;

		[FieldOffset(0)]
		public ushort Family;

		[FieldOffset(2)]
		public short NetworkPort;
	}

	private struct SniKey
	{
		public SockAddressStorage IpPort;

		public IntPtr Host;
	}

	private struct SniQuery
	{
		public int Exact;

		public SniKey Key;

		public uint Token;
	}

	private struct IpQuery
	{
		public int Exact;

		public IntPtr Sockaddr;

		public uint Token;
	}

	private struct BindingInfo
	{
		public uint HashLength;

		public IntPtr Hash;

		public Guid AppId;

		public IntPtr Store;
	}

	internal sealed class Registration
	{
		internal readonly Guid ApplicationId;

		internal readonly string Store;

		internal readonly byte[] Der;

		internal Registration(Guid applicationId, string store, byte[] der)
		{
			ApplicationId = applicationId;
			Store = store;
			Der = der;
		}
	}

	// Application identifier registered by the Windows Web Management service.
	internal static readonly Guid PortalApplication = new Guid("7125f84e-a584-49bf-b90f-ecaa96fe8b63");
	private const int HttpInitializeConfig = 2;

	private const int IpSsl = 1;

	private const int SniSsl = 5;

	private const int InsufficientBuffer = 122;

	[DllImport("httpapi.dll", ExactSpelling = true)]
	private static extern uint HttpInitialize(HttpVersion version, uint flags, IntPtr reserved);

	[DllImport("httpapi.dll", ExactSpelling = true)]
	private static extern uint HttpTerminate(uint flags, IntPtr reserved);

	[DllImport("httpapi.dll", ExactSpelling = true)]
	private static extern uint HttpQueryServiceConfiguration(IntPtr service, int config, IntPtr input, int inputSize, IntPtr output, int outputSize, out int returned, IntPtr overlapped);

	internal static byte[] FindPeer(Uri origin, byte[] peerDer, Func<Uri, Registration> lookup)
	{
		if (origin.Scheme != "https" || !origin.IsLoopback || peerDer == null)
		{
			return null;
		}
		Registration registration = lookup(origin);
		if (registration == null || registration.ApplicationId != PortalApplication)
		{
			return null;
		}
		if (registration.Der != null && peerDer.SequenceEqual(registration.Der))
		{
			return registration.Der;
		}
		if (!origin.DnsSafeHost.Equals("localhost", StringComparison.OrdinalIgnoreCase) || registration.ApplicationId == Guid.Empty || !string.Equals(registration.Store, "Windows Web Management", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		IPAddress[] array = new IPAddress[2]
		{
			IPAddress.IPv6Loopback,
			IPAddress.Loopback
		};
		foreach (IPAddress iPAddress in array)
		{
			UriBuilder uriBuilder = new UriBuilder(origin);
			uriBuilder.Host = iPAddress.ToString();
			UriBuilder uriBuilder2 = uriBuilder;
			Registration registration2 = lookup(uriBuilder2.Uri);
			if (registration2?.Der != null && registration.ApplicationId == registration2.ApplicationId && string.Equals(registration.Store, registration2.Store, StringComparison.OrdinalIgnoreCase) && peerDer.SequenceEqual(registration2.Der))
			{
				return registration2.Der;
			}
		}
		return null;
	}

	internal static Registration ReadRegistration(Uri origin)
	{
		if (origin.Scheme != "https" || !origin.IsLoopback)
		{
			return null;
		}
		HttpVersion version = new HttpVersion
		{
			Major = 2,
			Minor = 0
		};
		if (HttpInitialize(version, 2u, IntPtr.Zero) != 0)
		{
			return null;
		}
		try
		{
			if (origin.DnsSafeHost.Equals("localhost", StringComparison.OrdinalIgnoreCase))
			{
				IntPtr intPtr = Marshal.StringToHGlobalUni("localhost");
				try
				{
					SniKey key = new SniKey
					{
						Host = intPtr,
						IpPort = new SockAddressStorage
						{
							Family = 2,
							NetworkPort = IPAddress.HostToNetworkOrder((short)origin.Port)
						}
					};
					SniQuery sniQuery = new SniQuery
					{
						Key = key
					};
					return Query(5, sniQuery, Marshal.SizeOf(typeof(SniKey)));
				}
				finally
				{
					Marshal.FreeHGlobal(intPtr);
				}
			}
			if (!IPAddress.TryParse(origin.DnsSafeHost, out var address) || !IPAddress.IsLoopback(address))
			{
				return null;
			}
			SocketAddress socketAddress = new IPEndPoint(address, origin.Port).Serialize();
			byte[] array = new byte[socketAddress.Size];
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = socketAddress[i];
			}
			IntPtr intPtr2 = Marshal.AllocHGlobal(array.Length);
			try
			{
				Marshal.Copy(array, 0, intPtr2, array.Length);
				return Query(1, new IpQuery
				{
					Sockaddr = intPtr2
				}, IntPtr.Size);
			}
			finally
			{
				Marshal.FreeHGlobal(intPtr2);
			}
		}
		finally
		{
			HttpTerminate(2u, IntPtr.Zero);
		}
	}

	private static Registration Query(int config, object query, int keySize)
	{
		int num = Marshal.SizeOf(query);
		IntPtr intPtr = Marshal.AllocHGlobal(num);
		try
		{
			Marshal.StructureToPtr(query, intPtr, fDeleteOld: false);
			int returned;
			uint num2 = HttpQueryServiceConfiguration(IntPtr.Zero, config, intPtr, num, IntPtr.Zero, 0, out returned, IntPtr.Zero);
			if (num2 != 122 || returned < keySize + Marshal.SizeOf(typeof(BindingInfo)) || returned > 65536)
			{
				return null;
			}
			IntPtr intPtr2 = Marshal.AllocHGlobal(returned);
			try
			{
				if (HttpQueryServiceConfiguration(IntPtr.Zero, config, intPtr, num, intPtr2, returned, out var returned2, IntPtr.Zero) != 0 || returned2 > returned || returned2 < keySize + Marshal.SizeOf(typeof(BindingInfo)))
				{
					return null;
				}
				BindingInfo bindingInfo = (BindingInfo)Marshal.PtrToStructure(IntPtr.Add(intPtr2, keySize), typeof(BindingInfo));
				if (bindingInfo.HashLength != 20 || bindingInfo.Hash == IntPtr.Zero)
				{
					return null;
				}
				byte[] array = new byte[20];
				Marshal.Copy(bindingInfo.Hash, array, 0, array.Length);
				string text = ((bindingInfo.Store == IntPtr.Zero) ? "MY" : Marshal.PtrToStringUni(bindingInfo.Store));
				if (string.IsNullOrWhiteSpace(text))
				{
					text = "MY";
				}
				byte[] array2 = LookupPublicCertificate(text, BitConverter.ToString(array).Replace("-", ""));
				return new Registration(bindingInfo.AppId, text, array2);
			}
			finally
			{
				Marshal.FreeHGlobal(intPtr2);
			}
		}
		finally
		{
			Marshal.FreeHGlobal(intPtr);
		}
	}

	internal static byte[] PortalLeaf(string thumbprint) =>
		LookupPublicCertificate("Windows Web Management", thumbprint);

	private static byte[] LookupPublicCertificate(string name, string thumbprint)
	{
		using X509Store x509Store = new X509Store(name, StoreLocation.LocalMachine);
		x509Store.Open(OpenFlags.OpenExistingOnly);
		X509Certificate2Collection x509Certificate2Collection = x509Store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false);
		try
		{
			return (x509Certificate2Collection.Count == 1) ? x509Certificate2Collection[0].RawData : null;
		}
		finally
		{
			X509Certificate2Enumerator enumerator = x509Certificate2Collection.GetEnumerator();
			while (enumerator.MoveNext())
			{
				X509Certificate2 current = enumerator.Current;
				current.Dispose();
			}
		}
	}
}
