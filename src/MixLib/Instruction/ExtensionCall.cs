using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction;

internal abstract class ModuleCall(ModuleBase.RunMode mode, MixInstruction.Instance instance)
{
	public ModuleBase.RunMode Mode => mode;
	public string Mnemonic { get; } = instance.Instruction.Mnemonic;
	public long InstructionValue { get; } = instance.InstructionWord.LongValue;
}

internal sealed class ExtensionCall : ModuleCall
{
	private readonly Registers transfer = new();
	private readonly MemoryFullWord instruction;
	private readonly MemoryFullWord value;

	private ExtensionCall(ModuleBase.RunMode mode, MixInstruction.Instance instance, ExtensionResource inputs, IFullWord operand)
		: base(mode, instance)
	{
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
		if (caller is not Mix { FloatingPointModule: { } module })
		{
			caller.ReportRuntimeError($"{definition.Mnemonic} requires an extension module");
			return false;
		}

		if (module.PendingCall is not ExtensionCall call)
		{
			if (module.PendingCall != null || module.ResolveEntry(definition.Mnemonic) is not int entry)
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
			if (module.SelectEntry(entry))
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
				caller.ReportRuntimeError($"{call.Mnemonic} failed at module address {module.ProgramCounter}");
				break;
		}
		return false;
	}
}
