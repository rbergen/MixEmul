using System.Collections.Generic;
using MixLib.Instruction;
using MixLib.Misc;
using MixLib.Modules.Settings;
using MixLib.Settings;
using MixLib.Type;

namespace MixLib.Modules
{
	public class ExtensionModule : ModuleBase
	{
		private const string MyModuleName = "Extensions";
		private const string ExitSymbol = "EXIT";

		private readonly Mix mix;
		private readonly int memoryWordCount;
		private readonly Memory fullMemory;
		private readonly MemoryView memory;
		private int? exit;
		private Dictionary<string, int> entries = [];

		public SymbolCollection Symbols { get; private set; }

		public ExtensionModule(Mix mix)
		{
			this.mix = mix;
			this.memoryWordCount = ModuleSettings.ExtensionMemoryWordCount;
			this.fullMemory = new Memory(0, this.memoryWordCount + 8) { Instructions = InstructionSet.ExtensionModule };
			this.memory = new MemoryView(this.fullMemory, 0, this.memoryWordCount - 1, 0);
			ProgramCounter = 0;
		}

		// The words after the module program hold the calling machine's registers.
		internal void BeginCall(ExtensionCall call)
		{
			Registers.SaveToMemory(this.fullMemory, this.memoryWordCount, 0);
			PendingCall = call;
			this.mix.Mode = RunMode.Module;
		}

		internal void RestoreCaller()
		{
			if (PendingCall is not { } call)
				return;

			PendingCall = null;
			Registers.LoadFromMemory(this.fullMemory, this.memoryWordCount);
			this.mix.Mode = call.Mode;
		}

		internal void CancelCall()
		{
			if (PendingCall != null)
				ClearInstructionState();
		}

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
			if (PendingCall != null)
			{
				ReportRuntimeError($"Unexpected module halt {code}");
				return;
			}

			Status = RunStatus.Idle;
			AddLogLine(new LogLine(ModuleName, Severity.Info, ProgramCounter, "Halt requested", "Halting Mix"));
			this.mix.Halt(code);
		}

		internal ExtensionCall PendingCall { get; private set; }

		internal override void ClearInstructionState()
		{
			base.ClearInstructionState();
			RestoreCaller();
			ProgramCounter = 0;
			Status = RunStatus.Idle;
		}

		/// <summary>Discard the module program and its entry points together.</summary>
		public void ClearProgram()
		{
			ClearInstructionState();
			this.fullMemory.Reset();
			Symbols = [];
			this.exit = null;
			this.entries.Clear();
		}

		public override void Reset()
		{
			ClearInstructionState();
			AddLogLine(new LogLine(ModuleName, Severity.Info, "Reset", "Module reset"));
		}

		private static int? GetSymbolAddress(SymbolCollection symbols, string name)
			=> symbols?[name] is IValueSymbol symbol ? (int)symbol.Value : null;

		protected override void PrepareProgramMemory()
			=> this.memory.Reset();

		public override bool LoadInstructionInstances(InstructionInstanceBase[] instances, SymbolCollection symbols)
			=> LoadInstructionInstances(instances, symbols, this.mix.Memory.Instructions);

		internal bool LoadInstructionInstances(InstructionInstanceBase[] instances, SymbolCollection symbols, InstructionSet instructions)
		{
			if (PendingCall != null)
				return RejectLoad(ProgramCounter, "Cannot reload the module during a call");

			if (GetSymbolAddress(symbols, ExitSymbol) is not int exit || !IsProgramAddress(exit))
				return RejectLoad(0, "A valid EXIT is required");

			var candidate = new Dictionary<string, int>();
			foreach (string name in instructions.ExtensionNames)
			{
				if (GetSymbolAddress(symbols, name) is not int entry || entry == exit || !IsProgramAddress(entry))
					return RejectLoad(0, $"Expected a valid entry for {name} distinct from EXIT");
				candidate.Add(name, entry);
			}

			if (!base.LoadInstructionInstances(instances, symbols))
				return false;

			Symbols = symbols;
			this.entries = candidate;
			this.exit = exit;
			return true;
		}

		private bool IsProgramAddress(int address)
			=> address >= 0 && address < this.memoryWordCount;

		internal int? ResolveEntry(string mnemonic)
			=> this.entries.TryGetValue(mnemonic, out int entry) ? entry : null;

		internal bool SelectEntry(int address)
		{
			ProgramCounter = address;
			if (!IsBreakpointSet(ProgramCounter))
				return false;

			ReportBreakpointReached();
			return true;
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

		public void Tick()
		{
			if (this.exit == null)
			{
				ReportRuntimeError($"Missing {ExitSymbol} symbol");
				return;
			}

			if (ProgramCounter == this.exit)
			{
				Status = RunStatus.Idle;
				return;
			}

			Status = RunStatus.Running;

			IMemoryFullWord instructionWord = Memory[ProgramCounter];
			var instance = DecodeInstruction(instructionWord);
			if (instance == null)
				return;

			if (PendingMove == null)
				this.mix.ActiveTrace?.Start(true, ProgramCounter, instance.InstructionWord, instance.MixInstruction.Mnemonic);
			CompletedWithoutAdvance = false;
			if (ExecutionSettings.ProfilingEnabled)
				instructionWord.IncreaseProfilingTickCount(instance.MixInstruction.TickCount);

			ExecuteInstruction(instance, instructionWord);
		}
	}
}
