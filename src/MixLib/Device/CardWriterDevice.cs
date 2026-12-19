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
			FirstInputDeviceStep = null;

			DeviceStep nextStep = new NoOpStep(DeviceSettings.GetTickCount(DeviceSettings.CardWriterInitialization), InitializationDescription);
			FirstOutputDeviceStep = nextStep;
			nextStep.NextStep = new ReadFromMemoryStep(false, MyRecordWordCount);
			nextStep = nextStep.NextStep;
			nextStep.NextStep = OpenStreamStep.Writer(OpeningDescription);
			nextStep = nextStep.NextStep;
			nextStep.NextStep = new TextWriteStep(MyRecordWordCount);
			nextStep = nextStep.NextStep;
			nextStep.NextStep = new CloseStreamStep
			{
				NextStep = null
			};

			FirstIocDeviceStep = null;
		}
	}
}
