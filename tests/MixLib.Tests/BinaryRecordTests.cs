using System;
using System.IO;
using MixLib.Device;
using MixLib.Device.Step;
using MixLib.Type;

namespace MixLib.Tests;

public class BinaryRecordTests
{
	[Fact]
	public void DeviceBytesCanBeReadAsEditorWordsAcrossShortReads()
	{
		using var output = new MemoryStream();
		BinaryWriteStep.WriteBytes(output, 2, [45, 0, 0, 0, 1, 2, 44, 0, 0, 0, 0, 3]);
		using var input = new FragmentedStream(output.ToArray());
		var words = BinaryReadStep.ReadWords(input, 2);
		words[0].LongValue.Should().Be(-66);
		words[1].LongValue.Should().Be(3);
	}

	[Fact]
	public void ShortReadsContinueUntilTheRecordIsComplete()
	{
		using var stream = new FragmentedStream([45, 1, 2, 3, 4, 5, 44, 6, 7, 8, 9, 10, 11]);
		var bytes = BinaryReadStep.ReadBytes(stream, 2);
		stream.Position.Should().Be(12);
		for (int i = 0; i < bytes.Length; i++)
			bytes[i].ByteValue.Should().Be(stream.ToArray()[i]);
	}

	[Fact]
	public void OnlyMissingBytesAtEndOfStreamAreZeroFilled()
	{
		using var stream = new FragmentedStream([1, 2, 3]);
		var bytes = BinaryReadStep.ReadBytes(stream, 1);
		Array.ConvertAll(bytes, b => b.ByteValue).Should().Equal(1, 2, 3, 0, 0, 0);
	}

	[Fact]
	public void WordRoundTripPreservesSignedZeroAndAllMagnitudeBytes()
	{
		using var stream = new MemoryStream();
		IFullWord[] words = [new FullWord(Word.Signs.Negative, 0), new FullWord(1073741823), new FullWord(-66)];
		BinaryWriteStep.WriteWords(stream, 3, words);
		stream.Length.Should().Be(18);
		stream.ToArray().Should().Equal(
			45, 0, 0, 0, 0, 0,
			44, 63, 63, 63, 63, 63,
			45, 0, 0, 0, 1, 2);
		stream.Position = 0;
		var restored = BinaryReadStep.ReadWords(stream, 3);
		for (int i = 0; i < words.Length; i++)
		{
			restored[i].Sign.Should().Be(words[i].Sign);
			restored[i].MagnitudeLongValue.Should().Be(words[i].MagnitudeLongValue);
		}
	}

	[Fact]
	public void WordWritesRespectRequestedRecordSize()
	{
		using var stream = new MemoryStream();
		BinaryWriteStep.WriteWords(stream, 1, [new FullWord(-42), new FullWord(99)]);
		BinaryWriteStep.WriteWords(stream, 2, [new FullWord(17)]);
		stream.Length.Should().Be(18);
		stream.Position = 0;
		var words = BinaryReadStep.ReadWords(stream, 3);
		words[0].LongValue.Should().Be(-42);
		words[1].LongValue.Should().Be(17);
		words[2].IsEmpty.Should().BeTrue();
	}

	[Fact]
	public void RecordOffsetsMatchTheBinaryFormat()
	{
		TapeDevice.CalculateBytePosition(2).Should().Be(1200);
		DiskDevice.CalculateBytePosition(4095).Should().Be(4095L * 600);
	}

	private sealed class FragmentedStream(byte[] data) : MemoryStream(data)
	{
		public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 2));
		public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 2)]);
	}
}
