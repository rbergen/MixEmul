using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction;

public static class StoreInstructions
{
	private const byte StoreOpcodeBase = 24;
	private const byte StoreJumpOpcode = 32;

	public static bool StoreRegister(ModuleBase module, MixInstruction.Instance instance)
	{
		var destination = InstructionHelpers.GetMemoryOperand(module, instance);
		if (destination == null)
			return false;

		int opcode = instance.MixInstruction.Opcode;
		var source = opcode == StoreJumpOpcode ? module.Registers.RJ : module.Registers[opcode - StoreOpcodeBase];
		WordField.LoadFromRegister(instance.FieldSpec, source).ApplyToFullWord(destination);
		return true;
	}

	public static bool StoreZero(ModuleBase module, MixInstruction.Instance instance)
	{
		var destination = InstructionHelpers.GetMemoryOperand(module, instance);
		if (destination == null)
			return false;

		WordField.Zero(instance.FieldSpec).ApplyToFullWord(destination);
		return true;
	}
}
