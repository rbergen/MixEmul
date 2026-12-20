using System;
using System.IO;
using MixLib.IO;

namespace MixGui.Utils;

internal static class BinaryDeviceFile
{
	public static byte[] WriteRecord(string path, long offset, long recordSize, Action<Stream> write,
		long? expectedLength = null, byte[] expectedRecord = null, bool createOnly = false, long minimumLength = 0)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recordSize);
		using var record = new MemoryStream();
		write(record);
		if (record.Length != recordSize)
			throw new InvalidDataException($"Expected {recordSize} bytes for a record, received {record.Length}.");

		using var source = createOnly ? null : DeviceFileSnapshot.OpenVerified(path, expectedLength, offset, expectedRecord);
		var saved = record.ToArray();

		FileReplacement.WriteDevice(path, destination =>
		{
			source?.CopyTo(destination);
			if (destination.Length < minimumLength)
				destination.SetLength(minimumLength);
			destination.Position = offset;
			destination.Write(saved);
		}, original: source);
		return saved;
	}

	public static void Truncate(string path, long expectedLength, long newLength, byte[] expectedRecord = null)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(newLength);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(newLength, expectedLength);

		using var source = DeviceFileSnapshot.OpenVerified(path, expectedLength, newLength, expectedRecord);

		FileReplacement.WriteDevice(path, destination =>
		{
			source.CopyTo(destination);
			destination.SetLength(newLength);
		}, original: source);
	}
}
