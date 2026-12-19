using MixLib.Modules;

namespace MixLib.Instruction;

public static class LoadInstructions
{
	private const byte LoadOpcodeBase = 8;
	private const byte LoadNegOpcodeBase = 16;

	public static bool Load(ModuleBase module, MixInstruction.Instance instance)
		=> LoadRegister(module, instance, negate: false);

	public static bool LoadNegative(ModuleBase module, MixInstruction.Instance instance)
		=> LoadRegister(module, instance, negate: true);

	private static bool LoadRegister(ModuleBase module, MixInstruction.Instance instance, bool negate)
	{
		var field = InstructionHelpers.ReadField(module, instance);
		if (field == null)
			return false;

		if (negate)
			field.InvertSign();

		int opcodeBase = negate ? LoadNegOpcodeBase : LoadOpcodeBase;
		field.ApplyToRegister(module.Registers[instance.MixInstruction.Opcode - opcodeBase]);
		return true;
	}
}
