using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction;

public static class AddressTransferInstructions
{
	private const byte OpcodeBase = 48;

	public static bool Enter(ModuleBase module, MixInstruction.Instance instance)
		=> EnterAddress(module, instance, negate: false);

	public static bool EnterNegative(ModuleBase module, MixInstruction.Instance instance)
		=> EnterAddress(module, instance, negate: true);

	public static bool Increase(ModuleBase module, MixInstruction.Instance instance)
		=> AddAddress(module, instance, subtract: false);

	public static bool Decrease(ModuleBase module, MixInstruction.Instance instance)
		=> AddAddress(module, instance, subtract: true);

	private static (Register Destination, int Address) GetOperands(ModuleBase module, MixInstruction.Instance instance)
	{
		int registerIndex = instance.MixInstruction.Opcode - OpcodeBase;
		int address = module.Registers.GetIndexedAddress(instance.AddressValue, instance.Index);
		return (module.Registers[registerIndex], address);
	}

	private static bool EnterAddress(ModuleBase module, MixInstruction.Instance instance, bool negate)
	{
		var (register, address) = GetOperands(module, instance);
		register.LongValue = negate ? -address : address;

		// An indexed sum of zero takes its sign from the instruction before ENN negates it.
		if (address == 0)
			register.Sign = negate ? instance.Sign.Invert() : instance.Sign;

		return true;
	}

	private static bool AddAddress(ModuleBase module, MixInstruction.Instance instance, bool subtract)
	{
		var (register, address) = GetOperands(module, instance);
		return InstructionHelpers.AddToRegister(module, register, subtract ? -address : address);
	}
}
