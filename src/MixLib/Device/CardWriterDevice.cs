using MixLib.Device.Settings;
using MixLib.Device.Step;
using MixLib.Type;

namespace MixLib.Device
{
	public class CardWriterDevice : FileBasedDevice
	{
		private const string MyShortName = "CWR";
		private const string FileNamePrefix = "crdout";
		private const string InitializationDescription = "Initializing card punch";
		private const string OpeningDescription = "Starting write to card punch";
		private const int MyRecordWordCount = 16;
		public const int BytesPerRecord = MyRecordWordCount * FullWord.ByteCount;

		public CardWriterDevice(int id) : base(id, FileNamePrefix)
			=> UpdateSettings();

		public override int RecordWordCount
			=> MyRecordWordCount;

		public override string ShortName
			=> MyShortName;

		public override bool SupportsInput
			=> false;

		public override bool SupportsOutput
			=> true;

		public sealed override void UpdateSettings()
		{

			FirstOutputDeviceStep = DeviceStep.Sequence(
				new NoOpStep(DeviceSettings.GetTickCount(DeviceSettings.CardWriterInitialization), InitializationDescription),
				new ReadFromMemoryStep(false, MyRecordWordCount),
				OpenStreamStep.Writer(OpeningDescription),
				new TextWriteStep(MyRecordWordCount),
				new CloseStreamStep());
		}
	}
}
