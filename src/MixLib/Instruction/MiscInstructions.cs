using MixLib.Interrupts;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction
{
	/// <summary>
	/// Methods for performing miscellaneous MIX instructions
	/// </summary>
	public static class MiscInstructions
	{
		private const byte ZeroCharValue = 30;


		/// <summary>
		/// Method for performing the NOP instruction
		/// </summary>
		[System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "<Pending>")]
		public static bool Noop(ModuleBase module, MixInstruction.Instance instance)
			=> true;


		/// <summary>
		/// Method for performing the CHAR instruction
		/// </summary>
		[System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "<Pending>")]
		public static bool ConvertToChar(ModuleBase module, MixInstruction.Instance instance)
		{
			long magnitude = module.Registers.RA.MagnitudeLongValue;
			magnitude = WriteDigits(module.Registers.RX, magnitude);
			WriteDigits(module.Registers.RA, magnitude);
			return true;
		}

		private static long WriteDigits(Register register, long magnitude)
		{
			for (int i = register.ByteCount - 1; i >= 0; i--)
			{
				register[i] = ZeroCharValue + (int)(magnitude % 10);
				magnitude /= 10;
			}

			return magnitude;
		}

		public static bool ConvertToNumeric(ModuleBase module, MixInstruction.Instance instance)
		{
			var accumulator = module.Registers.RA;
			long value = AppendDigits(0, accumulator);
			value = AppendDigits(value, module.Registers.RX);

			if (value > accumulator.MaxMagnitude)
				module.ReportOverflow();

			accumulator.MagnitudeLongValue = value & accumulator.MaxMagnitude;
			return true;
		}

		private static long AppendDigits(long value, Register register)
		{
			for (int i = 0; i < register.ByteCount; i++)
				value = value * 10 + register[i] % 10;

			return value;
		}

		public static bool ForceInterrupt(ModuleBase module, MixInstruction.Instance instance)
		{
			if (module is not Mix)
			{
				module.ReportRuntimeError($"The {instance.Instruction.Mnemonic} instruction is only available in Mix");
				return false;
			}

			var machine = (Mix)module;
			InterruptHandler.HandleInterrupt(machine, new Interrupt(Interrupt.Types.Forced));
			machine.ActiveTrace?.Event(Tracing.TraceEvent.Interrupt,
				machine.Mode == ModuleBase.RunMode.Normal ? "Return from interrupt" : "Forced interrupt");
			module.CompletedWithoutAdvance = true;

			return false;
		}

		/// <summary>
		/// Method for performing the HLT instruction
		/// </summary>
		public static bool Halt(ModuleBase module, MixInstruction.Instance instance)
		{
			module.Halt(instance.AddressValue);
			module.CompletedWithoutAdvance = true;

			return false;
		}

		// Complement the 30 magnitude bits only. The sign (including negative zero) bypasses the gates.
		internal static bool Nand(ModuleBase module, MixInstruction.Instance instance)
		{
			if (module is not ExtensionModule)
			{
				module.ReportRuntimeError("[NAND] requires the extension module");
				return false;
			}

			var operand = InstructionHelpers.GetMemoryOperand(module, instance);
			if (operand == null)
				return false;

			var a = module.Registers.RA;
			a.MagnitudeLongValue = a.MaxMagnitude ^ (a.MagnitudeLongValue & operand.MagnitudeLongValue);
			return true;
		}

		public static bool Move(ModuleBase module, MixInstruction.Instance instance)
		{
			var move = module.PendingMove;
			if (move == null)
			{
				int count = instance.FieldSpec.MixByteValue.ByteValue;
				if (count == 0)
					return true;

				int source = InstructionHelpers.GetReadAddress(module, instance);
				if (source == InstructionHelpers.InvalidAddress)
					return false;

				int destination = InstructionHelpers.GetValidIndexedAddress(module, 0, 1);
				if (destination == InstructionHelpers.InvalidAddress)
					return false;

				module.PendingMove = new MoveStatus(instance, source, destination, count);
				return false;
			}

			// Each word takes one tick to copy and another to advance rI1.
			if (move.WordCopied)
			{
				module.Registers.RI1.LongValue++;
				move.WordCopied = false;
				if (--move.Remaining > 0)
					return false;

				module.PendingMove = null;
				return true;
			}

			var memory = module.Memory;
			bool input = module is ExtensionModule && move.Source < 0;
			if ((!input && move.Source < memory.MinWordIndex) || move.Source > memory.MaxWordIndex ||
				move.Destination < memory.MinWordIndex || move.Destination > memory.MaxWordIndex)
			{
				module.PendingMove = null;
				module.ReportRuntimeError("Source or target address overflow");
				return false;
			}

			var word = InstructionHelpers.ReadWord(module, move.Source);
			if (word == null)
			{
				module.PendingMove = null;
				return false;
			}
			memory[move.Destination] = word;
			move.Source++;
			move.Destination++;
			move.WordCopied = true;
			return false;
		}

		internal sealed class MoveStatus(MixInstruction.Instance instruction, int source, int destination, int count)
		{
			public MixInstruction.Instance Instruction { get; } = instruction;
			public int Source { get; set; } = source;
			public int Destination { get; set; } = destination;
			public int Remaining { get; set; } = count;
			public bool WordCopied { get; set; }
		}
	}
}
