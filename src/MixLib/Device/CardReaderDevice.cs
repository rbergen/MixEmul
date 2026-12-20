using MixLib.Device.Settings;
using MixLib.Device.Step;
using MixLib.Type;

namespace MixLib.Device
{
	public class CardReaderDevice : FileBasedDevice
	{
		private const string MyShortName = "CRD";
		private const string FileNamePrefix = "crdin";
		private const string InitializationDescription = "Initializing card reader";
		private const string OpeningDescription = "Starting read from card reader";
		private const int MyRecordWordCount = 16;
		public const int BytesPerRecord = MyRecordWordCount * FullWord.ByteCount;

		public CardReaderDevice(int id) : base(id, FileNamePrefix)
			=> UpdateSettings();

		public override int RecordWordCount
			=> MyRecordWordCount;

		public override string ShortName
			=> MyShortName;

		public override bool SupportsInput
			=> true;

		public override bool SupportsOutput
			=> false;

		public sealed override void UpdateSettings()
		{
			FirstInputDeviceStep = DeviceStep.Sequence(
				new NoOpStep(DeviceSettings.GetTickCount(DeviceSettings.CardReaderInitialization), InitializationDescription),
				OpenStreamStep.Reader(OpeningDescription),
				new TextReadStep(MyRecordWordCount),
				new CloseStreamStep(),
				new WriteToMemoryStep(false, MyRecordWordCount));
		}
	}
}
