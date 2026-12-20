using System;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction;

public static class ShiftInstructions
{
	private const int WordBits = FullWordRegister.RegisterByteCount * MixByte.BitCount;
	private const int PairBits = 2 * WordBits;
	private const long WordMask = (1L << WordBits) - 1;
	private const long PairMask = (1L << PairBits) - 1;

	private const byte SlaField = 0;
	private const byte SraField = 1;
	private const byte SlaxField = 2;
	private const byte SraxField = 3;
	private const byte SlcField = 4;
	private const byte SrcField = 5;
	private const byte SlbField = 6;
	private const byte SrbField = 7;

	private static int GetShiftCount(ModuleBase module, MixInstruction.Instance instance)
	{
		int count = module.Registers.GetIndexedAddress(instance.AddressValue, instance.Index);
		if (count < 0)
			module.ReportRuntimeError($"Indexed value must be nonnegative: {count}");

		return count;
	}

	public static bool ShiftA(ModuleBase module, MixInstruction.Instance instance)
	{
		int count = GetShiftCount(module, instance);
		if (count <= 0)
			return count == 0;

		var a = module.Registers.RA;
		int bits = Math.Min(count, a.ByteCount) * MixByte.BitCount;
		a.MagnitudeLongValue = instance.MixInstruction.FieldSpec.MixByteValue.ByteValue switch
		{
			SlaField => (a.MagnitudeLongValue << bits) & WordMask,
			SraField => a.MagnitudeLongValue >> bits,
			_ => a.MagnitudeLongValue
		};
		return true;
	}

	public static bool ShiftAX(ModuleBase module, MixInstruction.Instance instance)
		=> ShiftPair(module, instance, MixByte.BitCount);

	public static bool ShiftAXBinary(ModuleBase module, MixInstruction.Instance instance)
		=> ShiftPair(module, instance, 1);

	private static bool ShiftPair(ModuleBase module, MixInstruction.Instance instance, int bitsPerUnit)
	{
		int count = GetShiftCount(module, instance);
		if (count <= 0)
			return count == 0;

		var a = module.Registers.RA;
		var x = module.Registers.RX;
		// The two magnitudes form one 60-bit value. Each register retains its own sign.
		long pair = (a.MagnitudeLongValue << WordBits) | x.MagnitudeLongValue;
		byte field = instance.MixInstruction.FieldSpec.MixByteValue.ByteValue;
		int distance = count * bitsPerUnit;
		int bits = field is SlcField or SrcField ? distance % PairBits : Math.Min(distance, PairBits);
		long shifted = field switch
		{
			SlaxField or SlbField => pair << bits,
			SraxField or SrbField => pair >> bits,
			SlcField => (pair << bits) | (pair >> (PairBits - bits)),
			SrcField => (pair >> bits) | (pair << (PairBits - bits)),
			_ => pair
		};

		a.MagnitudeLongValue = (shifted & PairMask) >> WordBits;
		x.MagnitudeLongValue = shifted & WordMask;
		return true;
	}
}
