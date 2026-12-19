using MixLib.Modules;

namespace MixLib.Instruction
{
	/// <summary>
	/// Methods for performing MIX jump instructions
	/// </summary>
	public static class JumpInstructions
	{
		private const byte JmpField = 0;
		private const byte JsjField = 1;
		private const byte JovField = 2;
		private const byte JnovField = 3;
		private const byte JlField = 4;
		private const byte JeField = 5;
		private const byte JgField = 6;
		private const byte JgeField = 7;
		private const byte JneField = 8;
		private const byte JleField = 9;
		private const byte RegJumpOpcodeBase = 40;
		private const byte RegJumpNegField = 0;
		private const byte RegJumpZeroField = 1;
		private const byte RegJumpPosField = 2;
		private const byte RegJumpNonNegField = 3;
		private const byte RegJumpNonZeroField = 4;
		private const byte RegJumpNonPosField = 5;
		private const byte RegJumpEvenField = 6;
		private const byte RegJumpOddField = 7;

		public static void Jump(ModuleBase module, int indexedAddress)
			=> Jump(module, indexedAddress, saveReturnAddress: true);

		private static void Jump(ModuleBase module, int indexedAddress, bool saveReturnAddress)
		{
			if (saveReturnAddress)
				module.Registers.RJ.LongValue = module.ProgramCounter + 1;

			module.ProgramCounter = indexedAddress;
			module.CompletedWithoutAdvance = true;
		}

		public static bool NonRegJump(ModuleBase module, MixInstruction.Instance instance)
		{
			int target = InstructionHelpers.GetValidIndexedAddress(module, instance.AddressValue, instance.Index);
			if (target == int.MinValue)
				return false;

			byte field = instance.MixInstruction.FieldSpec.MixByteValue.ByteValue;
			var registers = module.Registers;
			var comparison = registers.CompareIndicator;
			bool taken = field switch
			{
				JmpField or JsjField => true,
				JovField => registers.OverflowIndicator,
				JnovField => !registers.OverflowIndicator,
				JlField => comparison == Registers.CompValues.Less,
				JeField => comparison == Registers.CompValues.Equal,
				JgField => comparison == Registers.CompValues.Greater,
				JgeField => comparison is Registers.CompValues.Greater or Registers.CompValues.Equal,
				JneField => comparison != Registers.CompValues.Equal,
				JleField => comparison is Registers.CompValues.Less or Registers.CompValues.Equal,
				_ => false
			};

			if (field is JovField or JnovField)
				registers.OverflowIndicator = false;

			if (taken)
				Jump(module, target, saveReturnAddress: field != JsjField);

			return !taken;
		}

		public static bool RegJump(ModuleBase module, MixInstruction.Instance instance)
		{
			int target = InstructionHelpers.GetValidIndexedAddress(module, instance.AddressValue, instance.Index);
			if (target == int.MinValue)
				return false;

			int registerIndex = instance.MixInstruction.Opcode - RegJumpOpcodeBase;
			long value = module.Registers[registerIndex].LongValue;
			bool taken = instance.MixInstruction.FieldSpec.MixByteValue.ByteValue switch
			{
				RegJumpNegField => value < 0,
				RegJumpZeroField => value == 0,
				RegJumpPosField => value > 0,
				RegJumpNonNegField => value >= 0,
				RegJumpNonZeroField => value != 0,
				RegJumpNonPosField => value <= 0,
				RegJumpEvenField => value % 2 == 0,
				RegJumpOddField => value % 2 != 0,
				_ => false
			};

			if (taken)
				Jump(module, target);

			return !taken;
		}
	}
}
