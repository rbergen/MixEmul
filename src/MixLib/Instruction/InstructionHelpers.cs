using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction
{
	public static class InstructionHelpers
	{
		public const int InvalidAddress = int.MinValue;

		internal static IMemoryFullWord GetMemoryOperand(ModuleBase module, MixInstruction.Instance instance)
		{
			int address = GetValidIndexedAddress(module, instance.AddressValue, instance.Index);
			return address == InvalidAddress ? null : module.Memory[address];
		}

		internal static WordField ReadField(ModuleBase module, MixInstruction.Instance instance)
		{
			var word = GetMemoryOperand(module, instance);
			return word == null ? null : WordField.LoadFromFullWord(instance.FieldSpec, word);
		}

		internal static bool AddToRegister(ModuleBase module, Register register, long value)
		{
			long sum = register.LongValue + value;
			// Exact cancellation preserves the original register sign.
			if (sum != 0)
				register.Sign = sum.GetSign();

			long magnitude = sum.GetMagnitude();
			if (magnitude > register.MaxMagnitude)
			{
				if (register is IndexRegister)
				{
					module.ReportRuntimeError("Index register overflow");
					return false;
				}

				module.ReportOverflow();
				magnitude &= register.MaxMagnitude;
			}

			register.MagnitudeLongValue = magnitude;
			return true;
		}

		public static int GetValidIndexedAddress(ModuleBase module, int addressBase, int registerIndex)
			=> GetValidIndexedAddress(module, addressBase, registerIndex, true);

		public static InstanceValidationError[] ValidateIndex(MixInstruction.Instance instance)
			=> instance.Index > 6 ? [new InstanceValidationError(InstanceValidationError.Sources.Index, 0, 6)] : null;

		public static int GetValidIndexedAddress(ModuleBase module, int addressBase, int registerIndex, bool reportErrors)
		{
			if (registerIndex < 0 || registerIndex > (int)Registers.Offset.rI6)
			{
				if (reportErrors)
					module.ReportRuntimeError("Register index invalid: " + registerIndex);

				return int.MinValue;
			}

			var indexedAddress = module.Registers.GetIndexedAddress(addressBase, registerIndex);

			if (indexedAddress >= module.Memory.MinWordIndex && indexedAddress <= module.Memory.MaxWordIndex)
				return indexedAddress;

			if (reportErrors)
				module.ReportRuntimeError("Indexed memory address invalid: " + indexedAddress);

			return int.MinValue;
		}

		public static InstanceValidationError[] ValidateIndexAndFieldSpec(MixInstruction.Instance instance)
		{
			int index = 0;
			InstanceValidationError[] errorArray = new InstanceValidationError[2];

			if (instance.Index > 6)
			{
				errorArray[index] = new InstanceValidationError(InstanceValidationError.Sources.Index, 0, 6);
				index++;
			}

			if (!instance.FieldSpec.IsValid)
			{
				errorArray[index] = new InstanceValidationError(InstanceValidationError.Sources.FieldSpec, "valid fieldspec required");
				index++;
			}

			if (index == 1)
				return [errorArray[0]];

			if (index == 2)
				return errorArray;

			return null;
		}
	}
}
