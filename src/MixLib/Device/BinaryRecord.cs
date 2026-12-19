using System.IO;
using MixLib.Type;

namespace MixLib.Device;

internal static class BinaryRecord
{
	// On disk each word has one MIX sign character followed by five magnitude bytes.
	internal const int BytesPerWord = FullWord.ByteCount + 1;

	internal static byte[] CreateBuffer(int wordCount)
		=> new byte[checked(wordCount * BytesPerWord)];

	internal static byte[] Read(Stream stream, int wordCount)
	{
		var buffer = CreateBuffer(wordCount);
		// A short read need not mean EOF. Leave only the missing tail zero-filled.
		stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
		return buffer;
	}

	internal static void Write(Stream stream, byte[] buffer)
	{
		stream.Write(buffer);
		stream.Flush();
	}
}
