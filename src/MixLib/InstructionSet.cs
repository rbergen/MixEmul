using System;
using System.Collections.Generic;
using System.Linq;
using MixLib.Instruction;
using MixLib.Type;
using MixLib.Utils;

namespace MixLib
{
	public class InstructionSet
	{
		private readonly SortedDictionary<string, MixInstruction> mnemonicInstructionMap = [];
		private readonly SortedDictionary<byte, List<MixInstruction>> opcodeInstructionMap = [];

		private readonly Dictionary<string, ExtensionDefinition> extensions = new(StringComparer.Ordinal);
		internal IEnumerable<string> ExtensionNames => this.extensions.Keys;
		internal IEnumerable<ExtensionDefinition> Extensions => this.extensions.Values;

		public bool HasSameExtensions(InstructionSet other)
			=> this.extensions.Count == other.extensions.Count &&
				this.extensions.All(pair => other.extensions.GetValueOrDefault(pair.Key) == pair.Value);

		public static InstructionSet Instance { get; } = new();

		public static InstructionSet ExtensionModule { get; } = new(module: true);

		/// <summary>Build a main machine vocabulary with exactly the selected predefined extensions.</summary>
		public static InstructionSet CreateMain(IEnumerable<string> selections)
			=> CreateMain(selections, []);

		public static InstructionSet CreateMain(IEnumerable<string> selections, IEnumerable<ExtensionDefinition> custom)
		{
			ArgumentNullException.ThrowIfNull(selections);
			ArgumentNullException.ThrowIfNull(custom);
			var result = new InstructionSet(module: false);
			foreach (var name in selections)
				if (result.SelectPredefined(name) is { } problem)
					throw new ArgumentException(problem.Message);
			foreach (var definition in custom)
				if (result.TryRegister(definition, selection: false) is { } problem)
					throw new ArgumentException(problem.Message);
			return result;
		}

		// Library callers use the packaged defaults independently of the GUI's editable file.
		public InstructionSet() : this(InstructionConfiguration.Defaults) { }

		internal InstructionSet(InstructionConfiguration configuration, Action<int, ExtensionFinding> report = null)
			: this(module: false)
			=> configuration.Register(this, report);

		private InstructionSet(bool module)
		{
			var fullWord = new MetaFieldSpec(true, FullWordRegister.DefaultFieldSpec);
			var indexWord = new MetaFieldSpec(true, IndexRegister.DefaultFieldSpec);
			MixInstruction.Validator validateOperand = InstructionHelpers.ValidateIndexAndFieldSpec;
			MixInstruction.Validator validateIndex = InstructionHelpers.ValidateIndex;

			const string registers = "A123456X";
			for (byte offset = 0; offset < registers.Length; offset++)
			{
				char register = registers[offset];
				bool fullWidth = register is 'A' or 'X';
				var field = fullWidth ? fullWord : indexWord;
				AddInstruction($"LD{register}", (byte)(8 + offset), field, 2, LoadInstructions.Load, validateOperand);
				AddInstruction($"LD{register}N", (byte)(16 + offset), field, 2, LoadInstructions.LoadNegative, validateOperand);
				AddInstruction($"ST{register}", (byte)(24 + offset), field, 2, StoreInstructions.StoreRegister, validateOperand);
				AddInstruction($"CMP{register}", (byte)(56 + offset), field, 2, ComparisonInstructions.Compare, validateOperand);

				byte transfer = (byte)(48 + offset);
				AddInstruction($"INC{register}", transfer, new FieldSpec(0), 1, AddressTransferInstructions.Increase, validateIndex);
				AddInstruction($"DEC{register}", transfer, new FieldSpec(1), 1, AddressTransferInstructions.Decrease, validateIndex);
				AddInstruction($"ENT{register}", transfer, new FieldSpec(2), 1, AddressTransferInstructions.Enter, validateIndex);
				AddInstruction($"ENN{register}", transfer, new FieldSpec(3), 1, AddressTransferInstructions.EnterNegative, validateIndex);

				AddRegisterJumps((byte)(40 + offset), register, fullWidth);
			}

			AddInstruction("STJ", 32, new MetaFieldSpec(true, AddressRegister.DefaultFieldSpec), 2, StoreInstructions.StoreRegister, validateOperand);
			AddInstruction("STZ", 33, new MetaFieldSpec(true, Memory.DefaultFieldSpec), 2, StoreInstructions.StoreZero, validateOperand);

			AddInstruction("ADD", 1, fullWord, 2, ArithmaticInstructions.AddSubstract, validateOperand);
			AddInstruction("SUB", 2, fullWord, 2, ArithmaticInstructions.AddSubstract, validateOperand);
			AddInstruction("MUL", 3, fullWord, 10, ArithmaticInstructions.Multiply, validateOperand);
			AddInstruction("DIV", 4, fullWord, 12, ArithmaticInstructions.Divide, validateOperand);

			AddInstruction("JMP", 39, new FieldSpec(0), 1, JumpInstructions.NonRegJump, validateIndex);
			AddInstruction("JSJ", 39, new FieldSpec(1), 1, JumpInstructions.NonRegJump, validateIndex);
			AddInstruction("JOV", 39, new FieldSpec(2), 1, JumpInstructions.NonRegJump, validateIndex);
			AddInstruction("JNOV", 39, new FieldSpec(3), 1, JumpInstructions.NonRegJump, validateIndex);
			AddInstruction("JL", 39, new FieldSpec(4), 1, JumpInstructions.NonRegJump, validateIndex);
			AddInstruction("JE", 39, new FieldSpec(5), 1, JumpInstructions.NonRegJump, validateIndex);
			AddInstruction("JG", 39, new FieldSpec(6), 1, JumpInstructions.NonRegJump, validateIndex);
			AddInstruction("JGE", 39, new FieldSpec(7), 1, JumpInstructions.NonRegJump, validateIndex);
			AddInstruction("JNE", 39, new FieldSpec(8), 1, JumpInstructions.NonRegJump, validateIndex);
			AddInstruction("JLE", 39, new FieldSpec(9), 1, JumpInstructions.NonRegJump, validateIndex);

			AddInstruction("MOVE", 7, new MetaFieldSpec(false, new FieldSpec(1)), 1, MiscInstructions.Move, validateIndex);

			AddInstruction("SLA", 6, new FieldSpec(0), 2, ShiftInstructions.ShiftA, validateIndex);
			AddInstruction("SRA", 6, new FieldSpec(1), 2, ShiftInstructions.ShiftA, validateIndex);
			AddInstruction("SLAX", 6, new FieldSpec(2), 2, ShiftInstructions.ShiftAX, validateIndex);
			AddInstruction("SRAX", 6, new FieldSpec(3), 2, ShiftInstructions.ShiftAX, validateIndex);
			AddInstruction("SLC", 6, new FieldSpec(4), 2, ShiftInstructions.ShiftAX, validateIndex);
			AddInstruction("SRC", 6, new FieldSpec(5), 2, ShiftInstructions.ShiftAX, validateIndex);
			AddInstruction("SLB", 6, new FieldSpec(6), 2, ShiftInstructions.ShiftAXBinary, validateIndex);
			AddInstruction("SRB", 6, new FieldSpec(7), 2, ShiftInstructions.ShiftAXBinary, validateIndex);

			AddInstruction("NOP", 0, new MetaFieldSpec(false, new FieldSpec(0)), 1, MiscInstructions.Noop, null);
			AddInstruction("NUM", 5, new FieldSpec(0), 10, MiscInstructions.ConvertToNumeric, null);
			AddInstruction("CHAR", 5, new FieldSpec(1), 10, MiscInstructions.ConvertToChar, null);
			AddInstruction("HLT", 5, new FieldSpec(2), 10, MiscInstructions.Halt, null);

			// Module code can use the NAND board but cannot start I/O, interrupt or dispatch another extension.
			if (module)
			{
				AddInstruction("[NAND]", 5, new FieldSpec(63), 1, MiscInstructions.Nand, validateIndex);
				return;
			}

			AddInstruction("INT", 5, new FieldSpec(9), 2, MiscInstructions.ForceInterrupt, null);

			var ioMetaSpec = new MetaFieldSpec(MetaFieldSpec.Presences.Mandatory, false);
			AddInstruction("JBUS", 34, ioMetaSpec, 1, IOInstructions.JumpIfBusy, IOInstructions.InstanceValid);
			AddInstruction("IOC", 35, ioMetaSpec, 1, IOInstructions.IOControl, IOInstructions.InstanceValid);
			AddInstruction("IN", IOInstructions.INOpCode, ioMetaSpec, 1, IOInstructions.Input, IOInstructions.InstanceValid);
			AddInstruction("OUT", 37, ioMetaSpec, 1, IOInstructions.Output, IOInstructions.InstanceValid);
			AddInstruction("JRED", 38, ioMetaSpec, 1, IOInstructions.JumpIfReady, IOInstructions.InstanceValid);
		}

		internal InstructionSet CopyMain()
		{
			var copy = new InstructionSet(module: false);
			foreach (var definition in Extensions)
				copy.RegisterExtension(definition);
			return copy;
		}

		internal ExtensionFinding SelectPredefined(string name)
		{
			if (name != null && ExtensionDefinition.Predefined.TryGetValue(name, out var definition))
				return TryRegister(definition, selection: true);
			if (name != null && this[name] != null && !this.extensions.ContainsKey(name))
				return new(ExtensionIssue.StandardName, null, ExistingName: name);
			return new(ExtensionIssue.UnknownSelection, null, Detail: name);
		}

		internal ExtensionFinding TryRegister(ExtensionDefinition definition, bool selection)
		{
			var finding = CheckExtension(definition, selection);
			if (finding == null)
				RegisterExtension(definition);
			return finding;
		}

		internal ExtensionFinding CheckExtension(ExtensionDefinition definition, bool selection)
		{
			ArgumentNullException.ThrowIfNull(definition);
			if (definition.CheckCharacteristics() is { } invalid)
				return invalid;

			string name = definition.Mnemonic;
			if (!selection && ExtensionDefinition.Predefined.TryGetValue(name, out var reserved))
				return new(ExtensionIssue.PredefinedName, definition, reserved);
			if (this.extensions.TryGetValue(name, out var existing))
				return new(existing == definition ? ExtensionIssue.Duplicate : ExtensionIssue.NameConflict, definition, existing);
			if (this[name] != null)
				return new(ExtensionIssue.StandardName, definition, ExistingName: name);

			// Only a predefined selection may specialize a general decoder such as ADD.
			if (!selection)
			{
				var owner = ExtensionDefinition.Predefined.Values.FirstOrDefault(d =>
					d.Opcode == definition.Opcode && d.Field == definition.Field);
				if (owner != null)
					return new(ExtensionIssue.EncodingConflict, definition, owner);
				var instruction = FindInstruction((byte)definition.Opcode, (byte)definition.Field);
				if (instruction != null)
					return new(ExtensionIssue.EncodingConflict, definition,
						this.extensions.GetValueOrDefault(instruction.Mnemonic), instruction.Mnemonic);
			}

			return null;
		}

		private void RegisterExtension(ExtensionDefinition definition)
		{
			this.extensions.Add(definition.Mnemonic, definition);
			AddInstruction(definition.Mnemonic, (byte)definition.Opcode, new FieldSpec(definition.Field), definition.Ticks,
				definition.Execute, InstructionHelpers.ValidateIndex);
		}

		private void AddRegisterJumps(byte opcode, char register, bool fullWidth)
		{
			string[] conditions = ["N", "Z", "P", "NN", "NZ", "NP", "E", "O"];
			// Only A and X support even and odd jumps.
			int count = fullWidth ? conditions.Length : 6;
			for (int field = 0; field < count; field++)
				AddInstruction($"J{register}{conditions[field]}", opcode, new FieldSpec(field), 1,
					JumpInstructions.RegJump, InstructionHelpers.ValidateIndex);
		}

		private void AddInstruction(string mnemonic, byte opcode, MetaFieldSpec metaFieldSpec, int tickCount, MixInstruction.Executor executor, MixInstruction.Validator validator)
			=> AddInstruction(new MixInstruction(opcode, mnemonic, metaFieldSpec, tickCount, executor, validator));

		private void AddInstruction(string mnemonic, byte opcode, FieldSpec fieldSpec, int tickCount, MixInstruction.Executor executor, MixInstruction.Validator validator)
			=> AddInstruction(new MixInstruction(opcode, fieldSpec, mnemonic, tickCount, executor, validator));

		private void AddInstruction(MixInstruction instruction)
		{
			this.mnemonicInstructionMap.Add(instruction.Mnemonic, instruction);
			this.opcodeInstructionMap.GetOrCreate(instruction.Opcode).Add(instruction);
		}

		// Select the operation from the encoded bytes. Operand validation is a separate step.
		public MixInstruction.Instance Decode(IFullWord word)
			=> GetInstruction(word)?.CreateInstance(word);

		public MixInstruction GetInstruction(IFullWord word)
			=> FindInstruction(word[MixInstruction.OpcodeByte], word[MixInstruction.FieldSpecByte].ByteValue);

		public MixInstruction GetInstruction(byte opcode, FieldSpec fieldSpec)
			=> FindInstruction(opcode, fieldSpec?.MixByteValue.ByteValue);

		private MixInstruction FindInstruction(byte opcode, byte? field)
		{
			if (!this.opcodeInstructionMap.TryGetValue(opcode, out var instructions))
				return null;

			// A fixed field takes precedence over the general instruction for the opcode.
			MixInstruction fallback = null;
			foreach (var instruction in instructions)
			{
				if (instruction.FieldSpec is null)
					fallback = instruction;
				else if (instruction.FieldSpec.MixByteValue.ByteValue == field)
					return instruction;
			}

			return fallback;
		}

		public MixInstruction this[string mnemonic]
			=> this.mnemonicInstructionMap.TryGetValue(mnemonic, out var value) ? value : null;

		public MixInstruction[] this[byte opcode]
			=> this.opcodeInstructionMap.TryGetValue(opcode, out var instructions)
				? [.. instructions.OrderBy(instruction => instruction.Mnemonic)]
				: [];
	}
}
