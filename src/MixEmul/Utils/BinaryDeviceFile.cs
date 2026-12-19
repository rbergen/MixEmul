using System;
using System.IO;

namespace MixGui.Utils;

internal static class BinaryDeviceFile
{
	public static void WriteRecord(string path, long offset, long recordSize, Action<Stream> write, long? expectedLength = null)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recordSize);
		using var record = new MemoryStream();
		write(record);
		if (record.Length != recordSize)
			throw new InvalidDataException($"Expected {recordSize} bytes for a record, received {record.Length}.");

		using var source = OpenSource(path);
		if (expectedLength.HasValue && source.Length != expectedLength)
			throw new IOException("The device length has changed. Reload the device before saving.");

		FileReplacement.Write(path, destination =>
		{
			source.CopyTo(destination);
			destination.Position = offset;
			record.WriteTo(destination);
		});
	}

	public static void Truncate(string path, long expectedLength, long newLength)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(newLength);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(newLength, expectedLength);

		using var source = OpenSource(path);
		if (source.Length != expectedLength)
			throw new IOException("The tape length has changed. Reload the tape before truncating it.");

		FileReplacement.Write(path, destination =>
		{
			source.CopyTo(destination);
			destination.SetLength(newLength);
		});
	}

	// Prevent concurrent in-place writes while allowing replacement of the original.
	private static FileStream OpenSource(string path)
		=> File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
}
