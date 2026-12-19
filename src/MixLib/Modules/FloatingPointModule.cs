using MixLib.Instruction;
using MixLib.Misc;
using MixLib.Modules.Settings;
using MixLib.Settings;
using MixLib.Type;

namespace MixLib.Modules
{
	public class FloatingPointModule : ModuleBase
	{
		private const string MyModuleName = "Float";
		private const string AccSymbol = "ACC";
		private const string PrenormSymbol = "PRENORM";
		private const string ExitSymbol = "EXIT";
		private const string UnexpectedOverflowSymbol = "OFLO";
		private const string ExponentUnderflowSymbol = "EXPUN";
		private const string ExponentOverflowSymbol = "EXPOV";
		private const string FixOverflowSymbol = "FIXOV";
		private const string DivisionByZeroSymbol = "DIVZRO";

		private readonly Mix mix;
		private readonly int memoryWordCount;
		private readonly Memory fullMemory;
		private readonly MemoryView memory;
		private ModuleAddresses addresses;

		public SymbolCollection Symbols { get; private set; }

		public FloatingPointModule(Mix mix)
		{
			this.mix = mix;
			this.memoryWordCount = ModuleSettings.FloatingPointMemoryWordCount;
			this.fullMemory = new Memory(0, this.memoryWordCount + 8);
			this.memory = new MemoryView(this.fullMemory, 0, this.memoryWordCount - 1, 0);
			ProgramCounter = 0;
		}

		// The words after the module program hold the calling machine's registers.
		internal void SaveRegisters()
			=> Registers.SaveToMemory(this.fullMemory, this.memoryWordCount, 0);

		internal void RestoreRegisters()
			=> Registers.LoadFromMemory(this.fullMemory, this.memoryWordCount);

		public override string ModuleName
			=> MyModuleName;

		public override IMemory Memory
			=> this.memory;

		public override IMemory FullMemory
			=> this.fullMemory;

		public override Registers Registers
			=> this.mix.Registers;

		public override void AddLogLine(LogLine line)
			=> this.mix.AddLogLine(line);

		public override void ResetProfilingCounts()
			=> this.fullMemory.ResetProfilingCounts();

		public override RunStatus Status { get; protected set; } = RunStatus.Idle;

		public override void Halt(int code)
		{
			Status = RunStatus.Idle;
			AddLogLine(new LogLine(ModuleName, Severity.Info, ProgramCounter, "Halt requested", "Halting Mix"));
			this.mix.Halt(code);
		}

		internal FloatingPointInstructions.ExecutionStatus PendingCall { get; set; }

		internal override void ClearInstructionState()
		{
			base.ClearInstructionState();
			PendingCall = null;
		}

		public override void Reset()
		{
			ClearInstructionState();

			ProgramCounter = 0;
			AddLogLine(new LogLine(ModuleName, Severity.Info, "Reset", "Module reset"));
			Status = RunStatus.Idle;
		}

		private readonly struct ModuleAddresses(SymbolCollection symbols)
		{
			public int? Accumulator { get; } = GetSymbolAddress(symbols, AccSymbol);
			public int? Prenorm { get; } = GetSymbolAddress(symbols, PrenormSymbol);
			public int? Exit { get; } = GetSymbolAddress(symbols, ExitSymbol);
			public int? UnexpectedOverflow { get; } = GetSymbolAddress(symbols, UnexpectedOverflowSymbol);
			public int? ExponentOverflow { get; } = GetSymbolAddress(symbols, ExponentOverflowSymbol);
			public int? ExponentUnderflow { get; } = GetSymbolAddress(symbols, ExponentUnderflowSymbol);
			public int? FixOverflow { get; } = GetSymbolAddress(symbols, FixOverflowSymbol);
			public int? DivisionByZero { get; } = GetSymbolAddress(symbols, DivisionByZeroSymbol);
		}

		private static int? GetSymbolAddress(SymbolCollection symbols, string name)
			=> symbols?[name] is IValueSymbol symbol ? (int)symbol.Value : null;

		protected override void PrepareProgramMemory()
			=> this.memory.Reset();

		public override bool LoadInstructionInstances(InstructionInstanceBase[] instances, SymbolCollection symbols)
		{
			if (!base.LoadInstructionInstances(instances, symbols))
				return false;

			Symbols = symbols;
			this.addresses = new ModuleAddresses(symbols);
			ValidateAddresses(Severity.Warning);
			return true;
		}

		private bool ValidateAddress(Severity severity, string name, int address)
		{
			if (address < 0 || address >= this.memoryWordCount)
			{
				AddLogLine(new LogLine(MyModuleName, severity, "Address invalid", $"Symbol {name} contains invalid address value {address}"));
				return false;
			}

			return true;
		}

		private bool ValidateAddresses(Severity severity)
		{
			if (this.addresses.Accumulator == null || this.addresses.Prenorm == null || this.addresses.Exit == null)
			{
				AddLogLine(new LogLine(MyModuleName, severity, "Symbols unset", $"Symbols {AccSymbol}, {PrenormSymbol} and/or {ExitSymbol} are unset"));
				return false;
			}

			return ValidateAddress(severity, AccSymbol, this.addresses.Accumulator.Value) &&
				ValidateAddress(severity, PrenormSymbol, this.addresses.Prenorm.Value) &&
				ValidateAddress(severity, ExitSymbol, this.addresses.Exit.Value);
		}

		public bool ValidateCall(string mnemonic)
		{
			if (!ValidateAddresses(Severity.Error))
				return false;

			int? instructionValue = GetSymbolAddress(Symbols, mnemonic);
			if (instructionValue == null)
			{
				AddLogLine(new LogLine(MyModuleName, Severity.Error, "Symbol unset", $"Symbol for mnemonic {mnemonic} unset"));
				return false;
			}

			return ValidateAddress(Severity.Error, mnemonic, instructionValue.Value);
		}

		public bool PreparePrenorm(IFullWord rAValue)
		{
			Registers.RA.LongValue = rAValue.LongValue;
			ProgramCounter = this.addresses.Prenorm.Value;

			if (IsBreakpointSet(ProgramCounter))
			{
				ReportBreakpointReached();
				return true;
			}

			return false;
		}

		private bool PrepareCall(string mnemonic)
		{
			ProgramCounter = GetSymbolAddress(Symbols, mnemonic).Value;

			if (IsBreakpointSet(ProgramCounter))
			{
				ReportBreakpointReached();
				return true;
			}

			return false;
		}

		public bool PrepareCall(string mnemonic, IFullWord rAValue)
		{
			Registers.RA.LongValue = rAValue.LongValue;

			return PrepareCall(mnemonic);
		}

		public bool PrepareCall(string mnemonic, IFullWord rAValue, IFullWord paramValue)
		{

			Memory[this.addresses.Accumulator.Value].LongValue = rAValue.LongValue;
			Registers.RA.LongValue = paramValue.LongValue;

			return PrepareCall(mnemonic);
		}

		public override RunMode Mode
		{
			get => RunMode.Normal;
			set
			{
				if (value != RunMode.Normal)
					AddLogLine(new LogLine(ModuleName, Severity.Warning, "Invalid mode", $"Mode {value} not supported by this module, change request ignored"));
			}
		}

		public bool Tick()
		{
			bool overflowDetected = false;

			if (this.addresses.Exit == null)
			{
				ReportRuntimeError($"Missing {ExitSymbol} symbol");
				return false;
			}

			if (ProgramCounter == this.addresses.Exit.Value)
			{
				Status = RunStatus.Idle;
				return false;
			}

			if (ProgramCounter == this.addresses.UnexpectedOverflow)
			{
				ReportRuntimeError("Overflow set at instruction start");
				return true;
			}

			if (ProgramCounter == this.addresses.ExponentOverflow)
			{
				AddLogLine(new LogLine(MyModuleName, Severity.Info, "Overflow", "Exponent overflow detected"));
				overflowDetected = true;
			}
			else if (ProgramCounter == this.addresses.ExponentUnderflow)
			{
				AddLogLine(new LogLine(MyModuleName, Severity.Info, "Underflow", "Exponent underflow detected"));
				overflowDetected = true;
			}
			else if (ProgramCounter == this.addresses.FixOverflow)
			{
				AddLogLine(new LogLine(MyModuleName, Severity.Info, "Overflow", "Float to fix overflow detected"));
				overflowDetected = true;
			}
			else if (ProgramCounter == this.addresses.DivisionByZero)
			{
				AddLogLine(new LogLine(MyModuleName, Severity.Info, "Overflow", "Division by zero detected"));
				overflowDetected = true;
			}

			Status = RunStatus.Running;

			IMemoryFullWord instructionWord = Memory[ProgramCounter];
			var instance = DecodeInstruction(instructionWord);
			if (instance == null)
				return false;

			bool advance = instance.ExecuteValidated(this);
			if (ExecutionSettings.ProfilingEnabled)
			{
				instructionWord.IncreaseProfilingTickCount(instance.MixInstruction.TickCount);
				instructionWord.IncreaseProfilingExecutionCount();
			}

			UpdateProgramCounter(advance);
			return overflowDetected;
		}
	}
}
