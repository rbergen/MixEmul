using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction
{
	/// <summary>
	/// Methods for performing MIX comparison instructions
	/// </summary>
	public static class ComparisonInstructions
	{
		private const int OpcodeBase = 56;

		/// <summary>
		/// Method for performing CMPx instructions
		/// </summary>
		public static bool Compare(ModuleBase module, MixInstruction.Instance instance)
		{
			var operand = InstructionHelpers.GetMemoryOperand(module, instance);
			if (operand == null)
				return false;

			int registerIndex = instance.MixInstruction.Opcode - OpcodeBase;
			var register = module.Registers[registerIndex];
			var field = WordField.LoadFromFullWord(instance.FieldSpec, register.FullWordValue);
			module.Registers.CompareIndicator = field.CompareTo(operand).ToCompValue();

			return true;
		}
	}
}
