using System.IO;
using MixLib.Device.Settings;
using MixLib.Device.Step;

namespace MixLib.Device
{
	public class DiskDevice : FileBasedDevice
	{
		private const string MyShortName = "DSK";
		private const string FileNamePrefix = "disk";
		private const string InitializationDescription = "Initializing disk";
		private const string OpeningDescription = "Starting data transfer with disk";
		private const string SeekingDescription = "Seeking sector";

		public const long SectorCount = 4096;
		public const int WordsPerSector = 100;

		public DiskDevice(int id) : base(id, FileNamePrefix)
			=> UpdateSettings();

		public override int RecordWordCount
			=> WordsPerSector;

		public override string ShortName
			=> MyShortName;

		public override bool SupportsInput
			=> true;

		public override bool SupportsOutput
			=> true;

		public static long CalculateBytePosition(long sector)
			=> sector * WordsPerSector * BinaryRecord.BytesPerWord;

		private static FileStream OpenDeviceFile(string path)
			=> OpenStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);

		public sealed override void UpdateSettings()
		{
			var tickCount = DeviceSettings.GetTickCount(DeviceSettings.DiskInitialization);

			DeviceStep nextStep = new NoOpStep(tickCount, InitializationDescription);
			FirstInputDeviceStep = nextStep;
			nextStep.NextStep = new OpenStreamStep(OpeningDescription, OpenDeviceFile);
			nextStep = nextStep.NextStep;
			nextStep.NextStep = new SeekStep();
			nextStep = nextStep.NextStep;
			nextStep.NextStep = new BinaryReadStep(WordsPerSector);
			nextStep = nextStep.NextStep;
			nextStep.NextStep = new CloseStreamStep();
			nextStep = nextStep.NextStep;
			nextStep.NextStep = new WriteToMemoryStep(true, WordsPerSector)
			{
				NextStep = null
			};

			nextStep = new NoOpStep(tickCount, InitializationDescription);
			FirstOutputDeviceStep = nextStep;
			nextStep.NextStep = new ReadFromMemoryStep(true, WordsPerSector);
			nextStep = nextStep.NextStep;
			nextStep.NextStep = new OpenStreamStep(OpeningDescription, OpenDeviceFile);
			nextStep = nextStep.NextStep;
			nextStep.NextStep = new SeekStep();
			nextStep = nextStep.NextStep;
			nextStep.NextStep = new BinaryWriteStep(WordsPerSector);
			nextStep = nextStep.NextStep;
			nextStep.NextStep = new CloseStreamStep
			{
				NextStep = null
			};

			nextStep = new NoOpStep(tickCount, InitializationDescription);
			FirstIocDeviceStep = nextStep;
			nextStep.NextStep = new SeekStep
			{
				NextStep = null
			};
		}

		public static new FileStream OpenStream(string fileName, FileMode fileMode, FileAccess fileAccess, FileShare fileShare)
		{
			var stream = FileBasedDevice.OpenStream(fileName, fileMode, fileAccess, fileShare);
			try
			{
				long size = CalculateBytePosition(SectorCount);
				if (stream.Length < size)
					stream.SetLength(size);

				return stream;
			}
			catch
			{
				stream.Dispose();
				throw;
			}
		}

		private class SeekStep : StreamStep
		{
			public override string StatusDescription => SeekingDescription;

			public override StreamStep.Instance CreateStreamInstance(StreamStatus streamStatus) => new Instance(streamStatus);

			private new class Instance(StreamStatus streamStatus) : StreamStep.Instance(streamStatus)
			{
				private long ticksLeft = Unset;
				private const long Unset = long.MinValue;

				public override bool Tick()
				{
					var desiredPosition = CalculateBytePosition(Operands.Sector);

					if (desiredPosition == StreamStatus.Position)
						return true;

					if (this.ticksLeft == Unset)
						this.ticksLeft = DeviceSettings.GetTickCount(DeviceSettings.DiskSectorSeek);

					this.ticksLeft -= 1L;

					if (this.ticksLeft > 0L)
						return false;

					if (desiredPosition < 0L)
						desiredPosition = 0L;

					else if (Operands.Sector >= SectorCount)
						desiredPosition = CalculateBytePosition(SectorCount - 1);

					StreamStatus.Position = desiredPosition;

					return true;
				}
			}
		}
	}
}
