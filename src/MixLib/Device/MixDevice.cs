using System;
using MixLib.Device.Step;
using MixLib.Events;
using MixLib.Interrupts;
using MixLib.Type;

namespace MixLib.Device
{
	public abstract class MixDevice(int id)
	{
		private const string IdleDescription = "Idle";
		private const string ReadingDescription = "Reading from memory";
		private const string WritingDescription = "Writing to memory";

		internal Tracing.TraceRecorder Recorder { get; set; }
		private long operation;
		private int? origin;

		internal void ObserveWait(string action)
			=> Recorder?.Device(new(Id, action, Origin: Recorder.Origin));

		private void Observe(string action, bool failed = false)
			=> Recorder?.Device(new(Id, action, Failed: failed, Operation: this.operation, Origin: this.origin));

		private void Transfer(bool input, int address, int offset, bool signed, MixByte[] bytes, int start)
		{
			if (Recorder is not { Writing: true } recorder) return;
			try { RecordTransfer(input, address, offset, signed, bytes, start); }
			catch (Exception error) { recorder.Fail(error); }
		}

		private void RecordTransfer(bool input, int address, int offset, bool signed, MixByte[] bytes, int start)
		{
			var chars = new char[FullWord.ByteCount];
			var values = new string[FullWord.ByteCount];
			for (int i = 0; i < chars.Length; i++)
			{
				var value = bytes[start + i];
				chars[i] = value.CharValue;
				values[i] = value.ToString();
			}
			string sign = signed ? bytes[start - 1].CharValue + " " : "";
			Recorder.Device(new(Id, input ? "Wrote to memory" : "Read from memory",
				address, offset + 1, RecordWordCount, sign + string.Join(" ", values), new string(chars),
				Operation: this.operation, Origin: this.origin));
		}

		private bool stepFailed;
		private InOutputOperands currentOperands;
		private DeviceStep.Instance currentStepInstance;

		private volatile DeviceStep currentStep;
		protected DeviceStep CurrentStep => this.currentStep;
		protected DeviceStep FirstInputDeviceStep { get; set; }
		protected DeviceStep FirstIocDeviceStep { get; set; }
		protected DeviceStep FirstOutputDeviceStep { get; set; }
		public int Id => id;
		public abstract int RecordWordCount { get; }
		public abstract string ShortName { get; }
		public abstract bool SupportsInput { get; }
		public abstract bool SupportsOutput { get; }


		public event ReportingEventHandler ReportingEvent;

		public bool Busy
			=> CurrentStep != null;

		internal virtual bool TransferBlocked => Busy;

		internal string RecordedStatus => this.currentStepInstance?.Progress is string progress
			? $"{StatusDescription} ({progress})" : StatusDescription;

		public string StatusDescription
			=> CurrentStep?.StatusDescription ?? IdleDescription;

		protected virtual DeviceStep.Instance GetCurrentStepInstance()
			=> CurrentStep.CreateInstance();

		public override string ToString()
			=> ShortName + ": " + Id;

		protected virtual void OnReportingEvent(ReportingEventArgs args)
		{
			if (args.Severity == Misc.Severity.Error)
				this.stepFailed = true;

			ReportingEvent?.Invoke(this, args);
		}

		private void StepInstance_Reporting(object sender, ReportingEventArgs args)
			=> OnReportingEvent(args);

		protected virtual void OnTransferFailed() { }

		public virtual void Reset()
		{
			Recorder?.Edited();
			this.currentStepInstance = null;
			this.currentStep = null;
		}

		public virtual void StartInput(IMemory memory, int value, int sector, InterruptQueueCallback callback)
		{
			if (SupportsInput)
				StartTransfer(FirstInputDeviceStep, new InOutputOperands(memory, value, sector, callback));
		}

		public virtual void StartIoc(int value, int sector, InterruptQueueCallback callback)
			=> StartTransfer(FirstIocDeviceStep, new InOutputOperands(null, value, sector, callback));

		public virtual void StartOutput(IMemory memory, int value, int sector, InterruptQueueCallback callback)
		{
			if (SupportsOutput)
				StartTransfer(FirstOutputDeviceStep, new InOutputOperands(memory, value, sector, callback));
		}

		protected virtual void StartTransfer(DeviceStep firstStep, InOutputOperands operands)
		{
			if (Busy || firstStep == null)
				return;

			this.currentOperands = operands;
			this.currentStep = firstStep;
			operands.Unit = this;
			// A transfer can start before recording, or while a previous recording is sealed.
			this.operation = 0;
			this.origin = null;
			Recorder?.Edited();
			if (Recorder is { Writing: true } recorder)
			{
				this.operation = recorder.NextOperation();
				this.origin = recorder.Origin;
				Observe(firstStep == FirstInputDeviceStep ? "Started input" :
					firstStep == FirstOutputDeviceStep ? "Started output" : $"Started IOC {operands.MValue}");
			}
		}

		public void Tick()
		{
			// If no I/O step is set, we're idle
			if (CurrentStep == null)
				return;

			// At I/O start, the step instance is unset
			if (this.currentStepInstance == null)
			{
				this.currentStepInstance = GetCurrentStepInstance();
				this.currentStepInstance.Operands = this.currentOperands;
				this.currentStepInstance.ReportingEvent += StepInstance_Reporting;
			}

			// Current step still busy? If so, we're done here
			this.stepFailed = false;
			Recorder?.DeviceAdvanced();
			if (!this.currentStepInstance.Tick() && !this.stepFailed)
				return;

			var next = this.stepFailed ? null : CurrentStep.NextStep;
			if (this.stepFailed)
				OnTransferFailed();

			if (next == null)
			{
				// Publish idle only after cleanup. Callbacks may start another transfer.
				var callback = this.currentOperands.InterruptQueueCallback;
				this.currentStepInstance = null;
				this.currentStep = null;
				Observe(this.stepFailed ? "Failed" : "Finished", this.stepFailed);
				if (callback != null)
				{
					// The callback can immediately start a new operation on this device.
					var completedOperation = this.operation;
					var completedOrigin = this.origin;
					callback(new Interrupt(Id));
					Recorder?.Device(new(Id, "Requested interrupt", Operation: completedOperation, Origin: completedOrigin));
				}
				return;
			}

			this.currentStep = next;
			// Move on to next I/O step
			var currentStepInstance = GetCurrentStepInstance();
			currentStepInstance.Operands = this.currentOperands;
			currentStepInstance.ReportingEvent += StepInstance_Reporting;
			currentStepInstance.InputFromPreviousStep = this.currentStepInstance.OutputForNextStep;
			this.currentStepInstance = currentStepInstance;
			if (Recorder != null) Observe(StatusDescription);
		}

		public abstract void UpdateSettings();

		protected class ReadFromMemoryStep(bool includeSign, int recordWordCount) : TickingStep(recordWordCount)
		{
			public override string StatusDescription
				=> ReadingDescription;

			protected override TickingStep.Instance CreateTickingInstance()
				=> new Instance(TickCount, includeSign);

			private new class Instance : TickingStep.Instance
			{
				private readonly MixByte[] mBytesForReading;
				private readonly bool mIncludeSign;
				private readonly int mWordByteCount;

				public Instance(int tickCount, bool includeSign) : base(tickCount)
				{
					mIncludeSign = includeSign;
					mWordByteCount = FullWord.ByteCount;

					if (includeSign)
						mWordByteCount++;

					mBytesForReading = new MixByte[TickCount * mWordByteCount];
				}

				public override object OutputForNextStep => mBytesForReading;

				protected override void ProcessTick()
				{
					int currentAddress = Operands.MValue + CurrentTick;

					int currentByte = mWordByteCount * CurrentTick;
					if (currentAddress > Operands.Memory.MaxWordIndex)
					{
						// Keep the device record full length beyond the end of memory.
						Operands.Unit?.Observe("Padding beyond memory");
						Array.Fill(mBytesForReading, new MixByte(), currentByte, mWordByteCount);
						if (mIncludeSign)
							mBytesForReading[currentByte] = Word.Signs.Positive.ToChar();
						return;
					}

					var word = Operands.Memory[currentAddress];
					if (mIncludeSign)
						mBytesForReading[currentByte++] = word.Sign.ToChar();

					for (int index = 0; index < FullWord.ByteCount; index++)
						mBytesForReading[currentByte + index] = word[index];
					Operands.Unit?.Transfer(false, currentAddress, CurrentTick, mIncludeSign, mBytesForReading, currentByte);
				}
			}
		}

		protected class WriteToMemoryStep(bool includeSign, int recordWordCount) : TickingStep(recordWordCount)
		{
			public override string StatusDescription => WritingDescription;

			protected override TickingStep.Instance CreateTickingInstance() => new Instance(TickCount, includeSign);

			private new class Instance : TickingStep.Instance
			{
				private readonly MixByte[] mBytesForWriting;
				private readonly bool mIncludeSign;
				private readonly int mWordByteCount;

				public Instance(int tickCount, bool includeSign) : base(tickCount)
				{
					mIncludeSign = includeSign;
					mWordByteCount = FullWord.ByteCount;

					if (includeSign)
						mWordByteCount++;

					mBytesForWriting = new MixByte[TickCount * mWordByteCount];
				}

				protected override void ProcessTick()
				{
					int currentAddress = Operands.MValue + CurrentTick;

					if (currentAddress > Operands.Memory.MaxWordIndex)
					{
						Operands.Unit?.Observe("Skipped beyond memory");
						return;
					}

					int currentByte = mWordByteCount * CurrentTick;

					if (mIncludeSign)
					{
						Operands.Memory[currentAddress].Sign = mBytesForWriting[currentByte].ToSign();
						currentByte++;
					}
					else
						Operands.Memory[currentAddress].Sign = Word.Signs.Positive;

					for (int index = 0; index < FullWord.ByteCount; index++)
						Operands.Memory[currentAddress][index] = mBytesForWriting[currentByte + index];
					Operands.Unit?.Transfer(true, currentAddress, CurrentTick, mIncludeSign, mBytesForWriting, currentByte);
				}

				public override object InputFromPreviousStep
				{
					set
					{
						var sourceArray = (MixByte[])value;
						Array.Copy(sourceArray, mBytesForWriting, Math.Min(sourceArray.Length, mBytesForWriting.Length));
					}
				}
			}
		}
	}
}
