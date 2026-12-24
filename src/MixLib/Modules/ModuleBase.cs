using System.Collections.Generic;
using MixLib.Instruction;
using MixLib.Misc;
using MixLib.Settings;
using MixLib.Type;

namespace MixLib.Modules
{
	public abstract class ModuleBase
	{
		private int mProgramCounter;

		public IBreakpointManager BreakpointManager { protected get; set; }
		public abstract string ModuleName { get; }
		public abstract IMemory FullMemory { get; }
		public abstract IMemory Memory { get; }
		public abstract Registers Registers { get; }
		public abstract RunStatus Status { get; protected set; }
		public abstract RunMode Mode { get; set; }

		public virtual Devices Devices
			=> null;

		protected bool IsBreakpointSet(int address)
			=> BreakpointManager != null && BreakpointManager.IsBreakpointSet(address);

		protected bool RejectLoad(int location, string message)
		{
			AddLogLine(new LogLine(ModuleName, Severity.Error, location, "Loader error", message));
			return false;
		}

		public abstract void ResetProfilingCounts();

		public void ReportBreakpointReached()
		{
			AddLogLine(new LogLine(ModuleName, Severity.Info, ProgramCounter, "Breakpoint", "Reached breakpoint"));
			Status = RunStatus.BreakpointReached;
		}

		public abstract void AddLogLine(LogLine line);

		internal MiscInstructions.MoveStatus PendingMove { get; set; }

		internal virtual void ClearInstructionState()
			=> PendingMove = null;

		internal bool CompletedWithoutAdvance { get; set; }

		public int ProgramCounter
		{
			get => mProgramCounter;
			set
			{
				value = System.Math.Clamp(value, Memory.MinWordIndex, Memory.MaxWordIndex);
				if (mProgramCounter == value)
					return;

				mProgramCounter = value;
				OnProgramCounterChanged();
			}
		}

		internal virtual void OnProgramCounterChanged()
			=> PendingMove = null;

		protected virtual void PrepareProgramMemory()
			=> FullMemory.ClearSourceLines();

		public virtual bool LoadInstructionInstances(InstructionInstanceBase[] instances, SymbolCollection symbols)
		{
			// Validate the entire layout before replacing any part of the current program.
			var writes = new List<(int Address, IFullWord Word, string Source)>(instances.Length);
			int location = 0;
			int? entryPoint = null;

			// MIX can load control memory. A module's register storage is outside its program view.
			bool IsProgramAddress(int address) => address >= FullMemory.MinWordIndex && address <= Memory.MaxWordIndex;

			foreach (var instance in instances)
			{
				IFullWord word;
				switch (instance)
				{
					case LoaderInstruction.Instance directive:
						var operation = ((LoaderInstruction)directive.Instruction).Operation;
						int address = (int)directive.Value.LongValue;
						if (operation == LoaderInstruction.Operations.SetMemoryWord)
						{
							word = directive.Value;
							break;
						}

						if (!IsProgramAddress(address))
							return RejectLoad(location, $"Invalid {directive.Instruction.Mnemonic} address {address}");

						if (operation == LoaderInstruction.Operations.SetLocationCounter)
							location = address;
						else
							entryPoint = address;
						continue;

					case MixInstruction.Instance instruction:
						var errors = instruction.Validate();
						if (errors != null)
							ReportLoadInstanceErrors(location, errors);

						word = instruction.InstructionWord;
						break;

					default:
						continue;
				}

				if (!IsProgramAddress(location))
					return RejectLoad(location, "Location counter overflow");

				writes.Add((location++, word, instance.SourceLine));
			}

			ClearInstructionState();
			if (this is Mix loaded) loaded.Trace.Seal(programChanged: true);
			PrepareProgramMemory();
			ResetProfilingCounts();

			foreach (var (address, word, source) in writes)
			{
				var destination = FullMemory[address];
				destination.MagnitudeLongValue = word.MagnitudeLongValue;
				destination.Sign = word.Sign;
				destination.SourceLine = source;
			}

			if (entryPoint is int start)
			{
				if (start < 0 && Mode != RunMode.Control)
				{
					AddLogLine(new LogLine(ModuleName, Severity.Info, "Mode switch", "Switching to Control mode for a negative entry point"));
					Mode = RunMode.Control;
				}

				ProgramCounter = start;
			}

			AddLogLine(new LogLine(ModuleName, Severity.Info, "Loader info", "Program loaded"));
			Status = RunStatus.Idle;
			return true;
		}

		protected MixInstruction.Instance DecodeInstruction(IMemoryFullWord word)
		{
			// A running MOVE can overwrite its own opcode before the final tick.
			if (PendingMove != null)
				return PendingMove.Instruction;

			var instance = Memory.Instructions.Decode(word);
			if (instance == null)
			{
				ReportInvalidInstruction("Opcode (and field) do not encode an instruction");
				return null;
			}

			var errors = instance.Validate();
			if (errors == null)
				return instance;

			ReportInvalidInstruction(errors);
			return null;
		}

		protected void ExecuteInstruction(MixInstruction.Instance instance, IMemoryFullWord instructionWord)
		{
			bool advance = instance.ExecuteValidated(this);
			if (!advance && !CompletedWithoutAdvance)
				return;

			if (ExecutionSettings.ProfilingEnabled)
				instructionWord.IncreaseProfilingExecutionCount();

			if (this is Mix machine)
				machine.ActiveTrace?.Complete(instance.MixInstruction.Mnemonic);

			if (advance)
			{
				if (ProgramCounter == Memory.MaxWordIndex)
				{
					ReportRuntimeError("Program counter overflow");
					return;
				}

				ProgramCounter++;
			}

			StopAtBreakpoint();
		}

		protected bool StopAtBreakpoint()
		{
			if (Status != RunStatus.Running || !IsBreakpointSet(ProgramCounter))
				return false;

			ReportBreakpointReached();
			return true;
		}

		protected void ReportInvalidInstruction(InstanceValidationError[] errors)
		{
			foreach (InstanceValidationError error in errors)
				ReportInvalidInstruction(error.CompiledMessage);
		}

		protected void ReportInvalidInstruction(string message)
		{
			AddLogLine(new LogLine(ModuleName, Severity.Error, ProgramCounter, "Invalid instruction", message));
			Status = RunStatus.InvalidInstruction;
		}

		private void ReportLoadInstanceErrors(int counter, InstanceValidationError[] errors)
		{
			foreach (InstanceValidationError error in errors)
				AddLogLine(new LogLine(ModuleName, Severity.Warning, counter, "Loaded invalid instruction", error.CompiledMessage));
		}

		public void ReportOverflow()
		{
			AddLogLine(new LogLine(ModuleName, Severity.Info, ProgramCounter, "Overflow", "Overflow occured"));
			Registers.OverflowIndicator = true;
		}

		public void ReportRuntimeError(string message)
		{
			AddLogLine(new LogLine(ModuleName, Severity.Error, ProgramCounter, "Runtime error", message));
			Status = RunStatus.RuntimeError;
		}

		public enum RunStatus
		{
			Idle,
			Stepping,
			Running,
			Halted,
			InvalidInstruction,
			RuntimeError,
			BreakpointReached
		}

		public enum RunMode
		{
			Normal = 0,
			Control,
			Module
		}

		public abstract void Halt(int code);

		public abstract void Reset();
	}
}
