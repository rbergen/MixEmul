using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction;

internal sealed class ExtensionCall
{
	public ModuleBase.RunMode Mode { get; }
	public long InstructionValue { get; }

	private readonly Registers transfer = new();
	private readonly MemoryFullWord instruction;
	private readonly MemoryFullWord value;

	private ExtensionCall(ModuleBase.RunMode mode, MixInstruction.Instance instance, ExtensionResource inputs, IFullWord operand)
	{
		Mode = mode;
		InstructionValue = instance.InstructionWord.LongValue;
		if (inputs.HasFlag(ExtensionResource.I))
		{
			this.instruction = new MemoryFullWord(ExtensionDefinition.InstructionAddress);
			this.instruction.CopyValueFrom(instance.InstructionWord);
		}
		if (operand != null)
		{
			this.value = new MemoryFullWord(ExtensionDefinition.ValueAddress);
			this.value.CopyValueFrom(operand);
		}
	}

	internal IMemoryFullWord Read(int address) => address switch
	{
		ExtensionDefinition.InstructionAddress => this.instruction,
		ExtensionDefinition.ValueAddress => this.value,
		_ => null
	};

	internal static bool Execute(ModuleBase caller, MixInstruction.Instance instance, ExtensionDefinition definition)
	{
		if (caller is not Mix { ExtensionModule: { } module } mix)
		{
			caller.ReportRuntimeError($"{definition.Mnemonic} requires an extension module");
			return false;
		}

		var call = module.PendingCall;
		if (call == null)
		{
			if (module.ResolveEntry(definition.Mnemonic) is not int entry)
			{
				caller.ReportRuntimeError($"Expected distinct valid {definition.Mnemonic} and EXIT addresses");
				return false;
			}

			// Resolve V using the caller's index registers and memory view, before switching modes.
			IFullWord operand = null;
			if (definition.Inputs.HasFlag(ExtensionResource.V))
			{
				operand = InstructionHelpers.GetMemoryOperand(caller, instance);
				if (operand == null)
					return false;
			}

			call = new ExtensionCall(caller.Mode, instance, definition.Inputs, operand);
			module.BeginCall(call);
			call.transfer.CopySelectedFrom(caller.Registers, definition.Inputs);
			module.Registers.Reset();
			module.Registers.CopySelectedFrom(call.transfer, definition.Inputs);
			bool stopped = module.SelectEntry(entry);
			mix.ActiveTrace?.Enter(definition.Mnemonic, operand);
			if (stopped)
			{
				caller.ReportBreakpointReached();
				return false;
			}
		}

		module.Tick();
		switch (module.Status)
		{
			case ModuleBase.RunStatus.Idle:
				call.transfer.CopySelectedFrom(module.Registers, definition.Outputs);
				module.RestoreCaller();
				caller.Registers.CopySelectedFrom(call.transfer, definition.Outputs);
				return true;
			case ModuleBase.RunStatus.BreakpointReached:
				caller.ReportBreakpointReached();
				break;
			case ModuleBase.RunStatus.InvalidInstruction:
			case ModuleBase.RunStatus.RuntimeError:
				module.RestoreCaller();
				caller.ReportRuntimeError($"{definition.Mnemonic} failed at module address {module.ProgramCounter}");
				break;
		}
		return false;
	}
}
