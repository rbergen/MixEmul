using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixGui.Utils;
using MixLib.Device;
using MixLib.Device.Step;
using Xunit;

namespace MixEmul.Tests;

public sealed class BinaryDeviceFileTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();
	private string PathName => Path.Combine(directory.FullName, "device.mixdev");
	private static readonly int RecordSize = checked((int)TapeDevice.CalculateBytePosition(1));

	public void Dispose() => directory.Delete(recursive: true);

	private byte[] CreateFile(int records)
	{
		var bytes = new byte[records * RecordSize];
		new Random(42).NextBytes(bytes);
		File.WriteAllBytes(PathName, bytes);
		return bytes;
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(3)]
	public void FailedWritePreservesEveryByteAndLength(int record)
	{
		var original = CreateFile(3);
		Assert.Throws<IOException>(() => BinaryDeviceFile.WriteRecord(PathName, record * RecordSize, RecordSize, stream =>
		{
			stream.Write("PARTIAL"u8);
			throw new IOException("Simulated write failure");
		}));

		Assert.Equal(original, File.ReadAllBytes(PathName));
		Assert.Single(directory.GetFiles());
	}

	[Theory]
	[InlineData(3)]
	[InlineData(4096)]
	public void EditingOneRecordPreservesAdjacentData(int count)
	{
		var expected = CreateFile(count);
		int offset = count / 2 * RecordSize;
		var replacement = new byte[RecordSize];
		replacement.CopyTo(expected, offset);

		BinaryDeviceFile.WriteRecord(PathName, offset, RecordSize, stream => stream.Write(replacement));

		Assert.Equal(expected, File.ReadAllBytes(PathName));
		Assert.Single(directory.GetFiles());
	}

	[Fact]
	public void ChangedTailBlocksOverwriteAndTruncationButAllowsUnrelatedEdits()
	{
		var bytes = CreateFile(2);
		var first = bytes[..RecordSize];
		var tail = bytes[RecordSize..];
		bytes[^1] ^= 1;
		File.WriteAllBytes(PathName, bytes);

		Assert.Throws<IOException>(() => BinaryDeviceFile.WriteRecord(PathName, RecordSize, RecordSize,
			stream => stream.Write(first), bytes.Length, tail));
		Assert.Throws<IOException>(() => BinaryDeviceFile.Truncate(PathName, bytes.Length, RecordSize, tail));
		Assert.Equal(bytes, File.ReadAllBytes(PathName));

		BinaryDeviceFile.WriteRecord(PathName, 0, RecordSize, stream => stream.Write(tail), bytes.Length, first);
		tail.CopyTo(bytes, 0);
		Assert.Equal(bytes, File.ReadAllBytes(PathName));
		Assert.Single(directory.GetFiles());
	}

	[Fact]
	public void AppendAndTruncateRoundTrip()
	{
		var original = CreateFile(2);
		BinaryDeviceFile.WriteRecord(PathName, original.Length, RecordSize, stream => stream.Write(new byte[RecordSize]));
		Assert.Equal(3 * RecordSize, new FileInfo(PathName).Length);
		BinaryDeviceFile.Truncate(PathName, 3 * RecordSize, 2 * RecordSize);
		Assert.Equal(original, File.ReadAllBytes(PathName));
		Assert.Single(directory.GetFiles());
	}

	[Theory]
	[InlineData(1)]
	[InlineData(4)]
	public void StaleTruncationCannotExtendOrDiscardNewRecords(int actualCount)
	{
		var original = CreateFile(actualCount);
		Assert.ThrowsAny<IOException>(() => BinaryDeviceFile.Truncate(PathName, 3 * RecordSize, 2 * RecordSize));
		Assert.Equal(original, File.ReadAllBytes(PathName));
	}

	[Fact]
	public void InvalidRecordSizeAndStaleSaveLeaveFileIntact()
	{
		var original = CreateFile(3);
		Assert.Throws<InvalidDataException>(() => BinaryDeviceFile.WriteRecord(PathName, 0, RecordSize, stream => stream.WriteByte(1)));
		Assert.ThrowsAny<IOException>(() => BinaryDeviceFile.WriteRecord(PathName, 0, RecordSize,
			stream => stream.Write(new byte[RecordSize]), 2 * RecordSize));
		Assert.Equal(original, File.ReadAllBytes(PathName));
	}

	[Fact]
	public Task EditorSavesBeforeNavigatingAndRevertsToLatestSave() => UiThread.Run(() =>
	{
		File.WriteAllBytes(PathName, new byte[2 * RecordSize]);
		using var editor = new BinaryFileDeviceEditor();
		editor.Initialize(TapeDevice.CalculateRecordCount, TapeDevice.WordsPerRecord, FileBasedDevice.OpenStream,
			TapeDevice.CalculateBytePosition, BinaryReadStep.ReadWords, BinaryWriteStep.WriteWords);
		Assert.True(editor.SetDevice(new TapeDevice(0) { FilePath = PathName }));
		_ = editor.Handle;
		var slider = Assert.IsType<TrackBar>(Assert.Single(editor.Controls.Find("mRecordTrackBar", true)));
		var selector = Assert.IsType<NumericUpDown>(Assert.Single(editor.Controls.Find("mRecordUpDown", true)));
		var value = Assert.IsType<LongValueTextBox>(editor.Controls.Find("LongValueTextBox", true).First());
		void Click(string name) => Assert.IsType<Button>(Assert.Single(editor.Controls.Find(name, true))).PerformClick();

		value.Text = "42";
		Assert.True(editor.SaveCurrentSector());
		value.Text = "99";
		Click("mRevertButton");
		Assert.Equal(42, value.LongValue);

		value.Text = "77";
		slider.Value = 1;
		Assert.Equal(1, selector.Value);
		Assert.Equal(0, value.LongValue);
		selector.Value = 0;
		Assert.Equal(0, slider.Value);
		Assert.Equal(77, value.LongValue);

		Click("mAppendButton");
		Assert.Equal(3, editor.DeviceRecordCount);
		Click("mTruncateButton");
		Assert.Equal(2, editor.DeviceRecordCount);
		Assert.Equal(2 * RecordSize, new FileInfo(PathName).Length);
		Click("mTruncateButton");
		Assert.Equal(1, editor.DeviceRecordCount);
		Assert.Equal(RecordSize, new FileInfo(PathName).Length);

		File.WriteAllBytes(PathName, new byte[4 * RecordSize]);
		editor.UpdateSettings();
		Assert.Equal(4, editor.DeviceRecordCount);
		slider.Value = 3;
		File.WriteAllBytes(PathName, new byte[RecordSize]);
		editor.UpdateSettings();
		Assert.Equal(1, editor.DeviceRecordCount);
		Assert.Equal(0, selector.Value);
		Assert.Equal(0, slider.Value);
	});

	[Fact]
	public void FirstSaveRefusesToReplaceAFileCreatedAfterRefresh()
	{
		var original = CreateFile(1);
		Assert.ThrowsAny<IOException>(() => BinaryDeviceFile.WriteRecord(PathName, 0, RecordSize,
			stream => stream.Write(new byte[RecordSize]), createOnly: true));
		Assert.Equal(original, File.ReadAllBytes(PathName));
		Assert.Single(directory.GetFiles());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task DiskRefreshDoesNotCreateOrExtendUntilSave(bool existing) => UiThread.Run(() =>
	{
		if (existing)
			File.WriteAllBytes(PathName, new byte[RecordSize]);
		using var editor = new BinaryFileDeviceEditor();
		editor.Initialize(DiskDevice.SectorCount, DiskDevice.WordsPerSector, DiskDevice.OpenStream,
			DiskDevice.CalculateBytePosition, BinaryReadStep.ReadWords, BinaryWriteStep.WriteWords);
		Assert.True(editor.SetDevice(new DiskDevice(8) { FilePath = PathName }));
		editor.UpdateSettings();
		Assert.Equal(existing, File.Exists(PathName));
		if (existing)
			Assert.Equal(RecordSize, new FileInfo(PathName).Length);
		var input = (LongValueTextBox)editor.Controls.Find("LongValueTextBox", true).First();
		input.Text = "42";
		Assert.True(editor.SaveCurrentSector());
		Assert.Equal(DiskDevice.CalculateBytePosition(DiskDevice.SectorCount), new FileInfo(PathName).Length);
		using var stream = File.OpenRead(PathName);
		Assert.Equal(42, BinaryReadStep.ReadWords(stream, 1)[0].LongValue);
	});

	[Fact]
	public void ActiveWriterBlocksEdits()
	{
		var original = CreateFile(2);
		using (File.Open(PathName, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
		{
			Assert.ThrowsAny<IOException>(() => BinaryDeviceFile.Truncate(PathName, 2 * RecordSize, RecordSize));
			Assert.ThrowsAny<IOException>(() => BinaryDeviceFile.WriteRecord(PathName, 0, RecordSize, stream => stream.Write(new byte[RecordSize])));
		}
		Assert.Equal(original, File.ReadAllBytes(PathName));
	}
}
