using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction
{
	public static class InstructionHelpers
	{
		public const int InvalidAddress = int.MinValue;

		internal static IMemoryFullWord GetMemoryOperand(ModuleBase module, MixInstruction.Instance instance)
		{
			int address = GetReadAddress(module, instance);
			return address == InvalidAddress ? null : ReadWord(module, address);
		}

		internal static int GetReadAddress(ModuleBase module, MixInstruction.Instance instance)
			=> GetValidIndexedAddress(module, instance.AddressValue, instance.Index, true, allowInput: true);

		internal static IMemoryFullWord ReadWord(ModuleBase module, int address)
		{
			if (module is FloatingPointModule && address < 0)
				return ReadInput(module, address);

			return module.Memory[address];
		}

		private static IMemoryFullWord ReadInput(ModuleBase module, int address)
		{
			if (module is FloatingPointModule { PendingCall: ExtensionCall call } && call.Read(address) is { } word)
				return word;

			module.ReportRuntimeError($"Unavailable module input at {address}");
			return null;
		}

		internal static IMemoryFullWord GetDestination(ModuleBase module, MixInstruction.Instance instance)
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
			=> SetArithmeticResult(module, register, register.LongValue + value, register.Sign);

		internal static bool SetArithmeticResult(ModuleBase module, Register register, long value, Word.Signs zeroSign)
		{
			long magnitude = value.GetMagnitude();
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

			// Only exact zero uses the supplied sign. Overflow can also leave zero magnitude.
			register.Sign = value == 0 ? zeroSign : value.GetSign();
			register.MagnitudeLongValue = magnitude;
			return true;
		}

		public static int GetValidIndexedAddress(ModuleBase module, int addressBase, int registerIndex)
			=> GetValidIndexedAddress(module, addressBase, registerIndex, true);

		public static InstanceValidationError[] ValidateIndex(MixInstruction.Instance instance)
			=> instance.Index > 6 ? [new InstanceValidationError(InstanceValidationError.Sources.Index, 0, 6)] : null;

		public static int GetValidIndexedAddress(ModuleBase module, int addressBase, int registerIndex, bool reportErrors)
			=> GetValidIndexedAddress(module, addressBase, registerIndex, reportErrors, allowInput: false);

		private static int GetValidIndexedAddress(ModuleBase module, int addressBase, int registerIndex, bool reportErrors, bool allowInput)
		{
			if (registerIndex < 0 || registerIndex > (int)Registers.Offset.rI6)
			{
				if (reportErrors)
					module.ReportRuntimeError("Register index invalid: " + registerIndex);

				return int.MinValue;
			}

			var indexedAddress = module.Registers.GetIndexedAddress(addressBase, registerIndex);

			if (allowInput && module is FloatingPointModule && indexedAddress is ExtensionDefinition.InstructionAddress or ExtensionDefinition.ValueAddress)
				return indexedAddress;

			if (indexedAddress >= module.Memory.MinWordIndex && indexedAddress <= module.Memory.MaxWordIndex)
				return indexedAddress;

			if (reportErrors)
				module.ReportRuntimeError("Indexed memory address invalid: " + indexedAddress);

			return int.MinValue;
		}

		public static InstanceValidationError[] ValidateIndexAndFieldSpec(MixInstruction.Instance instance)
		{
			var indexErrors = ValidateIndex(instance);
			if (instance.FieldSpec.IsValid)
				return indexErrors;

			var fieldError = new InstanceValidationError(InstanceValidationError.Sources.FieldSpec, "valid fieldspec required");
			return indexErrors == null ? [fieldError] : [.. indexErrors, fieldError];
		}
	}
}
