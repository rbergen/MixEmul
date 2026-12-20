using System.IO;
using System.Threading;
using MixLib.Device;
using MixLib.Device.Settings;

namespace MixLib.Tests;

public class DeviceStreamTests
{
	[Fact]
	public void EditingOneFileDoesNotDelayAnotherDeviceOnADifferentPath()
	{
		using var machine = Mix.CreateSynchronous();
		var tape = (TapeDevice)machine.Devices[0];
		var other = (TapeDevice)machine.Devices[1];
		using var edit = tape.BeginFileEdit();

		var transfer = new Thread(() => other.StartIoc(0, 0, null)) { IsBackground = true };
		transfer.Start();
		transfer.Join(TimeSpan.FromSeconds(5)).Should().BeTrue();
		other.Busy.Should().BeTrue();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ShutdownReleasesAnOpenTape(bool reset)
	{
		string path = Path.GetTempFileName();
		using var machine = Mix.CreateSynchronous();
		var tape = (TapeDevice)machine.Devices[0];
		try
		{
			tape.FilePath = path;
			tape.StartInput(machine.Memory, 0, 0, null);
			int ticks = Math.Max(1, DeviceSettings.GetTickCount(DeviceSettings.TapeInitialization));
			for (int i = 0; i <= ticks; i++)
				tape.Tick();

			Assert.Throws<IOException>(() => File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose());
			if (reset)
				machine.Reset();
			else
				machine.Dispose();

			using var reopened = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
		}
		finally
		{
			tape.CloseStream();
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData("first", 12)]
	[InlineData("second", 3)]
	public void OnlyTheSameFileResumesAtTheSavedPosition(string name, int expected)
	{
		var status = new StreamStatus { FileName = "first", Position = 12 };
		status.FileName = name;
		using var stream = new MemoryStream { Position = 3 };
		status.Stream = stream;
		stream.Position.Should().Be(expected);
		status.Position.Should().Be(expected);
	}

	[Fact]
	public void FailedResumeReleasesTheStreamAndAllowsRetry()
	{
		var status = new StreamStatus { Position = 12 };
		using var rejected = new ReadOnlyPositionStream();

		Assert.Throws<NotSupportedException>(() => status.Stream = rejected);

		rejected.CanRead.Should().BeFalse();
		status.Stream.Should().BeNull();
		using var replacement = new MemoryStream();
		status.Stream = replacement;
		replacement.Position.Should().Be(12);
	}

	[Fact]
	public void FailedSeekKeepsThePreviousPosition()
	{
		using var stream = new MemoryStream { Position = 4 };
		var status = new StreamStatus { Stream = stream };
		int errors = 0;
		status.ReportingEvent += (_, _) => errors++;

		status.Position = -1;

		errors.Should().Be(1);
		status.Position.Should().Be(4);
	}

	[Fact]
	public void ReadingTheCurrentPositionDoesNotSeek()
	{
		using var stream = new ReadOnlyPositionStream();
		var status = new StreamStatus { Stream = stream };
		stream.ReadByte();
		status.UpdatePosition();
		status.Position.Should().Be(1);
		stream.SeekAttempts.Should().Be(0);
	}

	private sealed class ReadOnlyPositionStream() : MemoryStream([1, 2])
	{
		public int SeekAttempts { get; private set; }
		public override long Position
		{
			get => base.Position;
			set
			{
				SeekAttempts++;
				throw new NotSupportedException();
			}
		}
	}
}
