using System.Text;
using System.IO;
using MixLib.Device;
using MixLib.Misc;

namespace MixLib.Tests;

public class FileTransferTests
{
	[Theory]
	[InlineData(0)]
	[InlineData(8)]
	[InlineData(16)]
	[InlineData(20)]
	public void FailedOpenLeavesMemoryIntactAndDeviceIdle(int unit)
	{
		using var machine = Mix.CreateSynchronous();
		var device = (FileBasedDevice)machine.Devices[unit];
		device.FilePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "missing.mixdev");
		int errors = 0;
		device.ReportingEvent += (_, args) =>
		{
			if (args.Severity == Severity.Error)
				errors++;
		};
		machine.Memory[100].LongValue = -42;

		device.StartInput(machine.Memory, 100, 0, null);
		Finish(device);

		errors.Should().Be(1);
		machine.Memory[100].LongValue.Should().Be(-42);
	}

	[Theory]
	[InlineData(17)]
	[InlineData(18)]
	public void TextOutputAppendsToExistingFile(int unit)
	{
		string path = Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			var device = (FileBasedDevice)machine.Devices[unit];
			device.FilePath = path;
			File.WriteAllText(path, "existing");
			machine.Memory[100][0] = 'A';

			device.StartOutput(machine.Memory, 100, 0, null);
			Finish(device);

			File.ReadAllText(path).Should().StartWith("existingA");
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void CorruptDiskRecordCanBeRepairedAndRetried()
	{
		string path = Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			var disk = (DiskDevice)machine.Devices[8];
			disk.FilePath = path;
			File.WriteAllBytes(path, [45, 0, 0, 0, 0, 255]);
			machine.Memory[100].LongValue = 7;

			disk.StartInput(machine.Memory, 100, 0, null);
			Finish(disk);
			machine.Memory[100].LongValue.Should().Be(7);
			new FileInfo(path).Length.Should().Be(DiskDevice.CalculateBytePosition(DiskDevice.SectorCount));

			using (var stream = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None))
				stream.Write([45, 0, 0, 0, 0, 42]);

			disk.StartInput(machine.Memory, 100, 0, null);
			Finish(disk);
			machine.Memory[100].LongValue.Should().Be(-42);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void TapeInitiallyAppendsAndResumesAtRewindPosition()
	{
		string path = Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			var tape = (TapeDevice)machine.Devices[0];
			tape.FilePath = path;
			File.WriteAllBytes(path, new byte[600]);
			machine.Memory[100].LongValue = 42;

			tape.StartOutput(machine.Memory, 100, 0, null);
			Finish(tape);
			new FileInfo(path).Length.Should().Be(1200);

			tape.StartIoc(-1, 0, null);
			Finish(tape);
			tape.StartInput(machine.Memory, 200, 0, null);
			Finish(tape);
			machine.Memory[200].LongValue.Should().Be(42);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData(16, "\n")]
	[InlineData(20, "\n")]
	[InlineData(16, "\r")]
	[InlineData(20, "\r")]
	[InlineData(16, "\r\n")]
	[InlineData(20, "\r\n")]
	public void TextInputConsumesOnePhysicalLinePerRecord(int unit, string newline)
	{
		string path = Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			var device = (FileBasedDevice)machine.Devices[unit];
			device.FilePath = path;
			File.WriteAllText(path, new string('A', 100) + newline + "B\r\n\nC");

			foreach (char expected in "AB C ")
			{
				device.StartInput(machine.Memory, 100, 0, null);
				Finish(device);
				((char)machine.Memory[100][0]).Should().Be(expected);
				((char)machine.Memory[100][1]).Should().Be(expected == 'A' ? 'A' : ' ');
			}
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData("utf-8")]
	[InlineData("utf-16")]
	public void PaperTapeResumesAfterEncodedRecordsAndRewind(string encodingName)
	{
		string path = Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			var device = (PaperTapeDevice)machine.Devices[20];
			device.FilePath = path;
			File.WriteAllText(path, "AΔ\r\nΣB\n", Encoding.GetEncoding(encodingName));

			device.StartInput(machine.Memory, 100, 0, null);
			Finish(device);
			((char)machine.Memory[100][1]).Should().Be('Δ');
			device.StartInput(machine.Memory, 100, 0, null);
			Finish(device);
			((char)machine.Memory[100][0]).Should().Be('Σ');

			device.StartIoc(0, 0, null);
			Finish(device);
			device.StartInput(machine.Memory, 100, 0, null);
			Finish(device);
			((char)machine.Memory[100][0]).Should().Be('A');
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static void Finish(MixDevice device)
	{
		for (int tick = 0; device.Busy && tick < 100000; tick++)
			device.Tick();
		device.Busy.Should().BeFalse();
	}
}
