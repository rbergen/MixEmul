using System;
using System.Collections.Concurrent;
using System.Threading;
using MixLib.Events;
using MixLib.Instruction;
using MixLib.Interrupts;
using MixLib.Misc;
using MixLib.Modules;
using MixLib.Modules.Settings;
using MixLib.Settings;
using MixLib.Type;

namespace MixLib
{
	public class Mix : ModuleBase, IDisposable
	{
		private const string MyModuleName = "Mix";
		internal const int MemoryMinIndex = -3999;
		internal const int MemoryMaxIndex = 3999;
		private const int TimerMemoryAddress = -10;
		private const int TimerIntervalTicks = 1000;

		private readonly Devices devices = new();
		private readonly Memory fullMemory;
		private readonly Registers registers = new();
		private readonly MemoryView memory;
		private readonly ConcurrentQueue<Interrupt> interruptQueue = new();

		private int ticksUntilTimerUpdate = TimerIntervalTicks;
		private int currentInstructionAddress;
		private int currentInstructionTicksLeft;
		private string currentInstructionMnemonic;
		private readonly ConcurrentQueue<LogLine> log;
		private readonly ExecutionRunner runner;
		private volatile bool runDetached;
		private volatile bool shutdownRequested;

		internal bool ShutdownRequested => this.shutdownRequested;
		private RunStatus status;
		private RunMode mode;
		private bool deferInterrupt;
		private readonly Lock synchronousStepLock = new();
		private bool steppingSynchronously;
		private readonly Lock syncLock = new();

		public ExtensionModule ExtensionModule { get; private set; }
		public long TickCounter { get; private set; }
		public Tracing.TraceRecorder Trace { get; }
		internal Tracing.TraceRecorder ActiveTrace { get; set; }
		internal bool InstructionInProgress => PendingMove != null || Mode == RunMode.Module || this.currentInstructionTicksLeft > 0;
		internal int TimerPhase => this.ticksUntilTimerUpdate;

		public event EventHandler LogLineAdded;
		public event EventHandler StepPerformed;

		public Mix() : this(InstructionSet.Instance) { }

		public Mix(InstructionSet instructions) : this(instructions, useWorker: true) { }

		/// <summary>Creates a machine for caller-driven execution without a background thread.</summary>
		public static Mix CreateSynchronous() => CreateSynchronous(InstructionSet.Instance);

		public static Mix CreateSynchronous(InstructionSet instructions) => new(instructions, useWorker: false);

		private Mix(InstructionSet instructions, bool useWorker)
		{
			ArgumentNullException.ThrowIfNull(instructions);
			if (instructions == InstructionSet.ExtensionModule)
				throw new ArgumentException("Module instructions cannot be installed on the main machine.", nameof(instructions));

			Trace = new(this);
			this.fullMemory = new Memory(MemoryMinIndex, MemoryMaxIndex) { Instructions = instructions };
			SetExtensionModuleEnabled(ModuleSettings.ExtensionModuleEnabled);

			this.memory = new MemoryView(this.fullMemory);

			this.devices.DeviceReportingEvent += DeviceReporting;
			this.log = new ConcurrentQueue<LogLine>();
			ProgramCounter = 0;
			TickCounter = 0L;
			this.status = RunStatus.Idle;
			this.mode = RunMode.Normal;

			SetMemoryBounds();

			ClearInstructionState();
			this.deferInterrupt = false;

			BreakpointManager = null;
			if (useWorker)
				this.runner = new ExecutionRunner(this, () => StepPerformed?.Invoke(this, EventArgs.Empty));
		}

		public override Devices Devices
			=> this.devices;

		public bool IsError
			=> Status == RunStatus.InvalidInstruction || Status == RunStatus.RuntimeError;

		public bool IsExecuting
			=> IsRunning || Status == RunStatus.Stepping;

		public bool IsRunning
			=> Status == RunStatus.Running || Status == RunStatus.Halted;

		public override IMemory FullMemory
			=> this.fullMemory;

		public override IMemory Memory
			=> this.memory;

		public override Registers Registers
			=> this.registers;

		public override string ModuleName
			=> MyModuleName;

		public void QueueInterrupt(Interrupt interrupt)
			=> this.interruptQueue.Enqueue(interrupt);

		public void ContinueRun()
			=> ContinueRun(TimeSpan.Zero);

		public LogLine GetLogLine()
			=> this.log.TryDequeue(out LogLine line) ? line : null;

		public void RequestStop()
			=> RequestStop(true);

		private void DeviceReporting(object sender, DeviceReportingEventArgs args)
			=> AddLogLine(new LogLine(ModuleName, args.Severity, "Device message", string.Concat(new object[] { "Device ", args.ReportingDevice.Id, ": ", args.Message })));

		private void SetMemoryBounds()
		{
			this.memory.IndexOffset = 0;
			// Module ticks still fetch the calling instruction from the main machine.
			var callerMode = Mode == RunMode.Module ? ExtensionModule?.PendingCall?.Mode : Mode;
			this.memory.MinWordIndex = callerMode == RunMode.Control ? this.fullMemory.MinWordIndex : 0;
			this.memory.MaxWordIndex = this.fullMemory.MaxWordIndex;

			if (ProgramCounter < this.memory.MinWordIndex)
				ProgramCounter = this.memory.MinWordIndex;
		}

		public void SetExtensionModuleEnabled(bool enabled)
		{
			if (enabled == (ExtensionModule != null)) return;

			Trace.Seal(programChanged: true);
			if (enabled)
				ExtensionModule = new ExtensionModule(this);
			else
			{
				ExtensionModule.CancelCall();
				ExtensionModule = null;
			}
		}

		public override void AddLogLine(LogLine line)
		{
			ActiveTrace?.Message(line);
			this.log.Enqueue(line);

			LogLineAdded?.Invoke(this, new EventArgs());
		}

		public void ContinueRun(TimeSpan runSpan)
			=> ScheduleExecution(null, runSpan);

		public override void Halt(int code)
		{
			AddLogLine(new LogLine(ModuleName, Severity.Info, ProgramCounter, "Halted", $"System halted with code {code}"));
			Status = RunStatus.Halted;
		}

		public void RequestStop(bool reportStop)
		{
			if (reportStop)
				AddLogLine(new LogLine(ModuleName, Severity.Info, ProgramCounter, "Stopped", "Stop requested"));

			Status = RunStatus.Idle;
		}

		internal override void OnProgramCounterChanged()
		{
			ActiveTrace?.Edited();
			base.OnProgramCounterChanged();
			ExtensionModule?.CancelCall();
			this.currentInstructionTicksLeft = 0;
		}

		internal override void ClearInstructionState()
		{
			base.ClearInstructionState();
			ExtensionModule?.CancelCall();
			this.currentInstructionAddress = int.MinValue;
			this.currentInstructionMnemonic = null;
			this.currentInstructionTicksLeft = 0;
		}

		/// <summary>Replace the idle module and reinterpret existing words under the new definitions.</summary>
		public bool ReloadExtensions(InstructionSet instructions, InstructionInstanceBase[] instances, SymbolCollection symbols)
		{
			ArgumentNullException.ThrowIfNull(instructions);
			if (instructions == InstructionSet.ExtensionModule || IsExecuting || Mode == RunMode.Module || ExtensionModule == null)
				return false;

			if (!ExtensionModule.LoadInstructionInstances(instances, symbols, instructions))
				return false;

			Trace.Seal(programChanged: true);
			if (!this.fullMemory.Instructions.HasSameExtensions(instructions))
			{
				// A paused instruction can keep its remaining ticks only if its cost still applies.
				if (this.currentInstructionTicksLeft > 0 && this.currentInstructionAddress == ProgramCounter && PendingMove == null)
				{
					var word = Memory[ProgramCounter];
					if (Memory.Instructions.GetInstruction(word)?.TickCount != instructions.GetInstruction(word)?.TickCount)
						ClearInstructionState();
				}
				this.fullMemory.Instructions = instructions;
			}
			return true;
		}

		/// <summary>Discard the idle module program and its definitions, allowing a later reload.</summary>
		public void ClearExtensions()
		{
			if (IsExecuting || Mode == RunMode.Module)
				throw new InvalidOperationException("Cannot clear extensions during execution or a module call.");

			ClearInstructionState();
			ExtensionModule?.ClearProgram();
			this.fullMemory.Instructions = InstructionSet.CreateMain([]);
			Trace.Seal(programChanged: true);
		}

		public override void Reset()
		{
			Trace.Seal(programChanged: true);
			ExtensionModule?.ClearInstructionState();
			ClearInstructionState();
			this.fullMemory.Reset();
			this.registers.Reset();
			this.devices.Reset();

			ProgramCounter = 0;
			TickCounter = 0L;
			this.ticksUntilTimerUpdate = TimerIntervalTicks;
			this.deferInterrupt = false;

			this.interruptQueue.Clear();

			AddLogLine(new LogLine(ModuleName, Severity.Info, "Reset", "System reset"));

			Mode = RunMode.Normal;
			Status = RunStatus.Idle;
		}

		/// <summary>Reset the displayed elapsed ticks without changing the interrupt timer.</summary>
		public void ResetTickCounter()
		{
			Trace.Seal();
			TickCounter = 0L;
		}

		public void StartRun()
			=> ScheduleExecution(RunStatus.Running, TimeSpan.Zero);

		public void StartStep()
			=> ScheduleExecution(RunStatus.Stepping, TimeSpan.Zero);

		private void ScheduleExecution(RunStatus? status, TimeSpan runSpan)
		{
			lock (syncLock)
			{
				ObjectDisposedException.ThrowIf(this.shutdownRequested, this);
				if (this.runner == null)
					throw new InvalidOperationException("Use StepInstruction on a synchronous machine.");

				if (status.HasValue)
					Status = status.Value;

				this.runner.Schedule(runSpan);
			}
		}

		/// <summary>Steps a synchronous machine on the calling thread. Returns its resulting status.</summary>
		public RunStatus StepInstruction()
		{
			lock (this.synchronousStepLock)
			{
				ObjectDisposedException.ThrowIf(this.shutdownRequested, this);
				if (this.runner != null || this.steppingSynchronously)
					throw new InvalidOperationException("StepInstruction requires a synchronous machine outside an active step.");

				this.steppingSynchronously = true;
				try
				{
					if (Status != RunStatus.Halted)
						Status = RunStatus.Stepping;
					ExecuteStep();
					return Status;
				}
				finally
				{
					this.steppingSynchronously = false;
				}
			}
		}

		internal void ExecuteStep()
		{
			do
			{
				if (this.shutdownRequested)
					return;

				Tick();
			}
			while (Status == RunStatus.Halted ||
				(IsExecuting && !CompletedWithoutAdvance && this.currentInstructionAddress == ProgramCounter));
		}

		private void IncreaseTickCounter()
		{
			TickCounter++;
			if (--this.ticksUntilTimerUpdate == 0)
			{
				this.ticksUntilTimerUpdate = TimerIntervalTicks;
				var timer = this.fullMemory[TimerMemoryAddress];
				long nextValue = timer.LongValue - 1;
				timer.LongValue = nextValue;
				if (nextValue == 0)
				{
					QueueInterrupt(new Interrupt(Interrupt.Types.Timer));
					ActiveTrace?.Event(Tracing.TraceEvent.Interrupt, "Timer interrupt requested");
				}
			}

			this.devices.Tick();
		}

		private void LoaderTick()
		{
			ActiveTrace?.Begin(loader: true);
			try { IncreaseTickCounter(); }
			finally { ActiveTrace?.End(); }
		}

		public void PrepareLoader()
		{
			Trace.Seal(programChanged: true);
			var instructionWord = new FullWord
			{
				[MixInstruction.OpcodeByte] = IOInstructions.INOpCode,
				[MixInstruction.FieldSpecByte] = Devices.CardReaderUnitCode
			};
			var instance = Memory.Instructions.Decode(instructionWord);
			int ticksLeft = instance.MixInstruction.TickCount;
			while (ticksLeft-- > 0)
				LoaderTick();

			ActiveTrace?.Begin(loader: true);
			try { instance.Execute(this); }
			finally { ActiveTrace?.End(); }

			while (this.devices[Devices.CardReaderUnitCode].Busy)
				LoaderTick();

			ActiveTrace?.Begin(loader: true);
			ProgramCounter = 0;
			IncreaseTickCounter();
			ActiveTrace?.End();
			ActiveTrace?.Begin(loader: true);
			this.registers.RJ.LongValue = 0;
			IncreaseTickCounter();
			ActiveTrace?.End();
		}

		public void SignalInterruptExecuted()
			=> this.deferInterrupt = true;

		public override void ResetProfilingCounts()
		{
			Trace.Seal();
			this.fullMemory.ResetProfilingCounts();
			ExtensionModule?.ResetProfilingCounts();
		}

		private bool DispatchPendingInterrupt()
		{
			if (Mode != RunMode.Normal || this.currentInstructionTicksLeft != 0 || PendingMove != null ||
				Status is not (RunStatus.Running or RunStatus.Stepping or RunStatus.Idle))
				return false;

			// INT protects the first normal instruction, even when the queue is empty.
			if (this.deferInterrupt)
			{
				this.deferInterrupt = false;
				return false;
			}

			if (!this.interruptQueue.TryDequeue(out var interrupt))
				return false;

			InterruptHandler.HandleInterrupt(this, interrupt);
			ActiveTrace?.Event(Tracing.TraceEvent.Interrupt, $"{interrupt.Type} interrupt dispatched");
			return true;
		}

		public void Tick()
		{
			if (ActiveTrace == null)
			{
				TickCore();
				return;
			}

			ActiveTrace.Begin();
			try { TickCore(); }
			finally { ActiveTrace?.End(); }
		}

		private void TickCore()
		{
			CompletedWithoutAdvance = false;
			// A paused call can be replaced in the memory editor before execution resumes.
			if (Mode == RunMode.Module && ExtensionModule?.PendingCall is { } call &&
				call.InstructionValue != Memory[ProgramCounter].LongValue)
				ExtensionModule.CancelCall();

			if (Mode != RunMode.Module)
			{
				if (DispatchPendingInterrupt() && StopAtBreakpoint())
					return;

				IncreaseTickCounter();

				if (Status == RunStatus.Halted)
				{
					if (!this.devices.IsAnyBusy)
						Status = RunStatus.Idle;

					return;
				}
			}

			IMemoryFullWord instructionWord = Memory[ProgramCounter];
			var instance = DecodeInstruction(instructionWord);
			if (instance == null)
			{
				if (Mode == RunMode.Module)
					ResetMode();

				return;
			}

			var instruction = instance.MixInstruction;
			if (this.currentInstructionAddress != ProgramCounter || this.currentInstructionMnemonic != instruction.Mnemonic || (this.currentInstructionTicksLeft <= 0 && Mode != RunMode.Module))
			{
				if (PendingMove == null && Mode != RunMode.Module)
					ActiveTrace?.Start(false, ProgramCounter, instance.InstructionWord, instruction.Mnemonic);
				this.currentInstructionAddress = ProgramCounter;
				this.currentInstructionTicksLeft = instruction.TickCount;
				this.currentInstructionMnemonic = instruction.Mnemonic;

				if (Mode == RunMode.Module)
					ResetMode();
			}

			if (Mode != RunMode.Module && this.currentInstructionTicksLeft > 0)
			{
				this.currentInstructionTicksLeft--;

				if (ExecutionSettings.ProfilingEnabled)
					instructionWord.IncreaseProfilingTickCount(1);
			}

			if (Mode == RunMode.Module || this.currentInstructionTicksLeft == 0)
				ExecuteInstruction(instance, instructionWord);
		}

		private void ResetMode()
			=> Mode = ProgramCounter < 0 ? RunMode.Control : RunMode.Normal;

		public bool RunDetached
		{
			get => this.runDetached;
			set => this.runDetached = value;
		}

		public override RunMode Mode
		{
			get => this.mode;
			set
			{
				if (this.mode != value)
				{
					ActiveTrace?.Edited();
					if (this.mode == RunMode.Module)
						ExtensionModule?.CancelCall();
					this.mode = value;

					SetMemoryBounds();
				}
			}
		}

		public override RunStatus Status
		{
			get
			{
				lock (syncLock)
				{
					return this.status;
				}
			}

			protected set
			{
				lock (syncLock)
				{
					this.status = value;
				}
			}
		}

		public bool NeutralizeStatus()
		{
			if (Status == RunStatus.BreakpointReached || IsError)
			{
				Status = RunStatus.Idle;
				return true;
			}

			return false;
		}

		#region IDisposable Support
		protected virtual void Dispose(bool disposing)
		{
			if (!disposing)
				return;

			lock (syncLock)
				this.shutdownRequested = true;

			if (this.runner != null)
				this.runner.WaitForShutdown();
			else
			{
				// Wait for an in-flight caller-driven step to observe shutdown.
				lock (this.synchronousStepLock) { }
			}

			Trace.Enabled = false;
			Trace.Clear();
			this.devices.CloseStreams();
		}

		public void Dispose()
		{
			Dispose(true);

			GC.SuppressFinalize(this);
		}
		#endregion
	}
}
