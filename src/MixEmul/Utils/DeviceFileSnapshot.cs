using System;
using System.IO;

namespace MixGui.Utils;

internal static class DeviceFileSnapshot
{
	public static byte[] Read(Stream source, long offset, long size)
	{
		source.Position = offset;
		var bytes = new byte[checked((int)Math.Clamp(source.Length - offset, 0, size))];
		source.ReadExactly(bytes);
		return bytes;
	}

	// Keep in-place writers out until the staged replacement is published.
	public static FileStream OpenVerified(string path, long? length, long offset, byte[] expected)
	{
		var source = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
		try
		{
			if ((length.HasValue && source.Length != length) ||
				(expected != null && !Read(source, offset, expected.Length).AsSpan().SequenceEqual(expected)))
				throw new IOException("Device data has changed. Reload the device before saving.");

			source.Position = 0;
			return source;
		}
		catch
		{
			source.Dispose();
			throw;
		}
	}
}
