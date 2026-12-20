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
				callback?.Invoke(new Interrupt(Id));
				return;
			}

			this.currentStep = next;
			// Move on to next I/O step
			var currentStepInstance = GetCurrentStepInstance();
			currentStepInstance.Operands = this.currentOperands;
			currentStepInstance.ReportingEvent += StepInstance_Reporting;
			currentStepInstance.InputFromPreviousStep = this.currentStepInstance.OutputForNextStep;
			this.currentStepInstance = currentStepInstance;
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
						return;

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
