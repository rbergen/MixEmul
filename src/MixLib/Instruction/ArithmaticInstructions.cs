using System;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction;

public static class ArithmaticInstructions
{
	private const byte SubOpcode = 2;

	private static WordField GetOperand(ModuleBase module, MixInstruction.Instance instance)
	{
		int address = InstructionHelpers.GetValidIndexedAddress(module, instance.AddressValue, instance.Index);
		return address == InstructionHelpers.InvalidAddress
			? null
			: WordField.LoadFromFullWord(instance.FieldSpec, module.Memory[address]);
	}

	public static bool AddSubstract(ModuleBase module, MixInstruction.Instance instance)
	{
		var operand = GetOperand(module, instance);
		if (operand == null)
			return false;

		long value = operand.LongValue;
		return InstructionHelpers.AddToRegister(module, module.Registers.RA,
			instance.MixInstruction.Opcode == SubOpcode ? -value : value);
	}

	public static bool Divide(ModuleBase module, MixInstruction.Instance instance)
	{
		var operand = GetOperand(module, instance);
		if (operand == null)
			return false;

		var a = module.Registers.RA;
		var x = module.Registers.RX;
		long divisor = operand.MagnitudeLongValue;
		// The quotient fits in one word exactly when the high word is smaller than the divisor.
		if (a.MagnitudeLongValue >= divisor)
		{
			module.ReportOverflow();
			return true;
		}

		long dividend = (a.MagnitudeLongValue << x.BitCount) | x.MagnitudeLongValue;
		var (quotient, remainder) = Math.DivRem(dividend, divisor);
		x.Sign = a.Sign;
		a.Sign = ProductSign(a, operand);
		a.MagnitudeLongValue = quotient;
		x.MagnitudeLongValue = remainder;
		return true;
	}

	public static bool Multiply(ModuleBase module, MixInstruction.Instance instance)
	{
		var operand = GetOperand(module, instance);
		if (operand == null)
			return false;

		var a = module.Registers.RA;
		var x = module.Registers.RX;
		long product = a.MagnitudeLongValue * operand.MagnitudeLongValue;
		a.Sign = x.Sign = ProductSign(a, operand);
		a.MagnitudeLongValue = product >> x.BitCount;
		x.MagnitudeLongValue = product & x.MaxMagnitude;
		return true;
	}

	private static Word.Signs ProductSign(Register a, WordField operand)
		=> a.Sign == operand.Sign ? Word.Signs.Positive : Word.Signs.Negative;
}
