using System;
using System.Collections.Concurrent;
using MixLib.Device.Settings;
using MixLib.Device.Step;
using MixLib.Type;

namespace MixLib.Device
{
	public class TeletypeDevice : MixDevice
	{
		private const string MyShortName = "TTY";

		private const string InitializationDescription = "Initializing teletype";
		private const string ReadingDescription = "Reading line from teletype";
		private const string WritingDescription = "Writing line to teletype";

		private const int MyRecordWordCount = 14;

		private readonly ConcurrentQueue<string> inputBuffer = new();
		private readonly ConcurrentQueue<string> outputBuffer = new();

		public event EventHandler InputRequired;
		public event EventHandler OutputAdded;

		public TeletypeDevice(int id) : base(id)
			=> UpdateSettings();

		public override int RecordWordCount
			=> MyRecordWordCount;

		public override string ShortName
			=> MyShortName;

		public override bool SupportsInput
			=> true;

		public override bool SupportsOutput
			=> true;

		public void AddInputLine(string line)
		{
			Recorder?.Edited();
			this.inputBuffer.Enqueue(line);
		}

		public string GetOutputLine()
			=> this.outputBuffer.TryDequeue(out var line) ? line : null;

		public sealed override void UpdateSettings()
		{
			int tickCount = DeviceSettings.GetTickCount(DeviceSettings.TeletypeInitialization);
			FirstInputDeviceStep = DeviceStep.Sequence(
				new NoOpStep(tickCount, InitializationDescription),
				new ReadLineStep(this),
				new WriteToMemoryStep(false, MyRecordWordCount));

			FirstOutputDeviceStep = DeviceStep.Sequence(
				new NoOpStep(tickCount, InitializationDescription),
				new ReadFromMemoryStep(false, MyRecordWordCount),
				new WriteLineStep(this));
		}

		private void RequestInput() => InputRequired?.Invoke(this, EventArgs.Empty);

		private void PublishOutput(string line)
		{
			this.outputBuffer.Enqueue(line);
			OutputAdded?.Invoke(this, EventArgs.Empty);
		}

		private sealed class ReadLineStep(TeletypeDevice device) : DeviceStep
		{
			public override string StatusDescription => ReadingDescription;
			public override DeviceStep.Instance CreateInstance() => new Instance(device);

			private new sealed class Instance(TeletypeDevice device) : DeviceStep.Instance
			{
				private MixByte[] bytes;

				public override object OutputForNextStep => this.bytes;

				public override bool Tick()
				{
					if (!device.inputBuffer.TryDequeue(out var line))
					{
						device.RequestInput();
						return false;
					}

					this.bytes = TextReadStep.ProcessReadText(line, FullWord.ByteCount * MyRecordWordCount);
					return true;
				}
			}
		}

		private sealed class WriteLineStep(TeletypeDevice device) : DeviceStep
		{
			public override string StatusDescription => WritingDescription;
			public override DeviceStep.Instance CreateInstance() => new Instance(device);

			private new sealed class Instance(TeletypeDevice device) : DeviceStep.Instance
			{
				private MixByte[] bytes;

				public override object InputFromPreviousStep
				{
					set => this.bytes = (MixByte[])value;
				}

				public override bool Tick()
				{
					if (this.bytes != null)
						device.PublishOutput(new MixByteCollection(this.bytes).ToString(true));

					return true;
				}
			}
		}
	}
}
