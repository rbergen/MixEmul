using System.Text;
using System.IO;
using MixLib.Device;
using MixLib.Device.Step;
using MixLib.Type;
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
	public void InvalidPathIsReportedByTheDeviceInsteadOfEscapingTransferStartup()
	{
		using var machine = Mix.CreateSynchronous();
		var reader = (CardReaderDevice)machine.Devices[16];
		reader.FilePath = "invalid\0name";
		int errors = 0;
		reader.ReportingEvent += (_, args) =>
		{
			if (args.Severity == Severity.Error)
				errors++;
		};

		reader.StartInput(machine.Memory, 100, 0, null);
		Finish(reader);
		errors.Should().Be(1);
	}

	[Fact]
	public void AlternatingOutputDevicesAppendAtTheCurrentEnd()
	{
		string path = Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			foreach (var (unit, letter) in new[] { (17, 'A'), (18, 'B'), (17, 'C') })
			{
				var device = (FileBasedDevice)machine.Devices[unit];
				device.FilePath = path;
				machine.Memory[100][0] = letter;
				device.StartOutput(machine.Memory, 100, 0, null);
				Finish(device);
			}

			File.ReadAllLines(path).Should().Equal("A", "B", "C");
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void SharedPathBlocksEditsAndDefersTheSecondOutputInstruction()
	{
		string path = Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			var punch = (CardWriterDevice)machine.Devices[17];
			var printer = (PrinterDevice)machine.Devices[18];
			punch.FilePath = path;
			printer.FilePath = Path.Combine(Path.GetDirectoryName(path), ".", Path.GetFileName(path).ToUpperInvariant());
			var program = MixAssembler.Assembler.Assemble([" OUT 100(17)", " OUT 200(18)", " HLT", " END 0"]);
			machine.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
			machine.Memory[100][0] = 'A';
			machine.Memory[200][0] = 'B';

			machine.StepInstruction();
			punch.Busy.Should().BeTrue();
			Assert.Throws<InvalidOperationException>(() => { using var edit = printer.BeginFileEdit(); });

			machine.StepInstruction();
			punch.Busy.Should().BeFalse();
			printer.Busy.Should().BeTrue();
			machine.StepInstruction();
			File.ReadAllLines(path).Should().Equal("A", "B");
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

	[Theory]
	[InlineData(17)]
	[InlineData(18)]
	public void TextOutputPreservesMixCharactersAcrossRecords(int unit)
	{
		string path = Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			var output = (FileBasedDevice)machine.Devices[unit];
			output.FilePath = path;
			foreach (char character in "ΔΣΠ")
			{
				machine.Memory[100][0] = character;
				output.StartOutput(machine.Memory, 100, 0, null);
				Finish(output);
			}

			string expected = $"Δ{Environment.NewLine}Σ{Environment.NewLine}Π{Environment.NewLine}";
			File.ReadAllBytes(path).Should().Equal(Encoding.UTF8.GetBytes(expected));

			var input = (FileBasedDevice)machine.Devices[16];
			input.FilePath = path;
			foreach (char character in "ΔΣΠ")
			{
				input.StartInput(machine.Memory, 200, 0, null);
				Finish(input);
				((char)machine.Memory[200][0]).Should().Be(character);
			}
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData("HELLO")]
	[InlineData("AΔΣΠB")]
	public void EditorRoundTripKeepsTheStreamOpenAndWritesNoPreamble(string text)
	{
		using var stream = new MemoryStream();
		var record = new MixByteCollection(8);
		record.Load(text);
		TextWriteStep.WriteBytes(stream, 8, [record]);
		stream.ToArray().Should().Equal(Encoding.UTF8.GetBytes(text + Environment.NewLine));

		stream.Position = 0;
		var records = TextReadStep.ReadBytes(stream, 8);
		stream.CanRead.Should().BeTrue();
		records.Should().ContainSingle();
		records[0].ToString(true).Should().Be(text);
		records[0][7].ByteValue.Should().Be(0);
	}

	[Fact]
	public void TextRecordWidthCountsMixCharactersBeforeTrimmingSpaces()
	{
		using var stream = new MemoryStream();
		var record = new MixByteCollection(6);
		record.Load("Δ Σ A");
		TextWriteStep.WriteBytes(stream, 4, [record, new MixByteCollection(6)]);
		stream.ToArray().Should().Equal(Encoding.UTF8.GetBytes($"Δ Σ{Environment.NewLine}{Environment.NewLine}"));
	}

	[Fact]
	public void InvalidUtf8IsReportedWithoutOverwritingMemory()
	{
		string path = Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			var input = (FileBasedDevice)machine.Devices[16];
			input.FilePath = path;
			File.WriteAllBytes(path, [0xFF, 0x41, 0x0A]);
			int errors = 0;
			input.ReportingEvent += (_, args) =>
			{
				if (args.Severity == Severity.Error)
					errors++;
			};
			machine.Memory[100].LongValue = -42;

			input.StartInput(machine.Memory, 100, 0, null);
			Finish(input);

			errors.Should().Be(1);
			machine.Memory[100].LongValue.Should().Be(-42);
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
