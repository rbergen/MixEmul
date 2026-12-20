using MixLib;
using System;
using MixAssembler.Value;
using MixLib.Instruction;
using MixLib.Type;

namespace MixAssembler.Instruction
{
	/// <summary>
	/// This class contains the parameters that are required to create an instance object of a specific MIX instruction "template".
	/// 
	/// The (static) ParseAddressField method is to be called during the parsing of the MIXAL source (first assembly pass), to create a parameter object based on the MIX instruction's address field.
	/// The CreateInstance method should be called during the second assembly pass, to create the actual MIX instruction instance.
	/// </summary>
	public class MixInstructionParameters(IValue address, int indexPartCharIndex, IValue index, int fieldPartCharIndex, IValue field, int textLength) : IInstructionParameters
	{
		private bool AreValuesDefined(AssemblingStatus status)
		{
			if (!address.IsValueDefined(status.LocationCounter))
			{
				status.ReportParsingError(LineSection.AddressField, 0, indexPartCharIndex, "address value undefined");
				return false;
			}

			if (!index.IsValueDefined(status.LocationCounter))
			{
				status.ReportParsingError(LineSection.AddressField, indexPartCharIndex, fieldPartCharIndex - indexPartCharIndex, "index value undefined");
				return false;
			}

			if (!field.IsValueDefined(status.LocationCounter))
			{
				status.ReportParsingError(LineSection.AddressField, fieldPartCharIndex, textLength - fieldPartCharIndex, "field value undefined");
				return false;
			}

			return true;
		}

		/// <summary>
		/// Create a MIX instruction instance with the parameters contained in this object.
		/// </summary>
		/// <param name="instruction">MixInstruction to create an instance of. This method will throw an exception if this parameter is of a different instruction type.</param>
		/// <param name="status">AssemblingStatus object reflecting the current state of the assembly process</param>
		/// <returns></returns>
		public InstructionInstanceBase CreateInstance(InstructionBase instruction, AssemblingStatus status)
		{
			if (instruction is not MixInstruction mixInstruction)
				throw new ArgumentException("instruction must be a MixInstruction", nameof(instruction));

			if (!AreValuesDefined(status))
				return null;

			const int maxAddress = (1 << (MixInstruction.AddressByteCount * MixByte.BitCount)) - 1;
			long magnitude = address.GetMagnitude(status.LocationCounter);
			if (magnitude is < 0 or > maxAddress)
			{
				status.ReportParsingError(LineSection.AddressField, 0, indexPartCharIndex,
					$"address value {address.GetValue(status.LocationCounter)} invalid", -maxAddress, maxAddress);
				return null;
			}

			long indexValue = index.GetValue(status.LocationCounter);
			if (!status.ValidateOperandByte(indexValue, indexPartCharIndex, fieldPartCharIndex - indexPartCharIndex, "index"))
				return null;

			var fieldSpecValue = GetFieldSpecValue(status, mixInstruction);
			if (fieldSpecValue == null)
				return null;

			var instructionWord = new FullWord
			{
				Sign = address.GetSign(status.LocationCounter),
				[0] = (int)(magnitude >> MixByte.BitCount),
				[1] = (int)(magnitude & MixByte.MaxValue),
				[MixInstruction.IndexByte] = (int)indexValue,
				[MixInstruction.FieldSpecByte] = fieldSpecValue,
				[MixInstruction.OpcodeByte] = mixInstruction.Opcode
			};

			// A fixed field can select a different operation, e.g. ADD(6) encodes FADD.
			// Preserve caller-supplied templates outside the standard instruction set.
			var set = status.Instructions;
			var instance = ReferenceEquals(set[mixInstruction.Mnemonic], mixInstruction)
				? set.Decode(instructionWord)
				: mixInstruction.CreateInstance(instructionWord);
			ReportInstanceErrors(status, instance);

			return instance;
		}

		private MixByte GetFieldSpecValue(AssemblingStatus status, MixInstruction mixInstruction)
		{
			var fieldValue = field.GetValue(status.LocationCounter);

			if (fieldValue != FPartValue.Default && !status.ValidateOperandByte(fieldValue, fieldPartCharIndex, textLength - fieldPartCharIndex, "field"))
				return null;

			switch (mixInstruction.MetaFieldSpec.Presence)
			{
				case MetaFieldSpec.Presences.Forbidden:
					if (fieldValue == FPartValue.Default)
						return mixInstruction.FieldSpec.MixByteValue;

					status.ReportParsingError(LineSection.AddressField, fieldPartCharIndex, textLength - fieldPartCharIndex, "fieldspec forbidden for this instruction");
					return null;

				case MetaFieldSpec.Presences.Optional:
					if (fieldValue == FPartValue.Default)
						return mixInstruction.MetaFieldSpec.DefaultFieldSpec.MixByteValue;

					return (int)fieldValue;

				case MetaFieldSpec.Presences.Mandatory:
					if (fieldValue != FPartValue.Default)
						return (int)fieldValue;

					status.ReportParsingError(LineSection.AddressField, fieldPartCharIndex, textLength - fieldPartCharIndex, "fieldspec mandatory for this instruction");
					return null;
			}
			return null;
		}

		/// <summary>
		/// Creates an instance of this class by parsing the address field of a MIX instruction. 
		/// </summary>
		/// <param name="instruction">The operation that determines whether a module input is legal.</param>
		/// <param name="addressField">The address field to parse.</param>
		/// <param name="status">ParsingStatus object reflecting the current state of the parse process</param>
		/// 
		/// <returns></returns>
		public static IInstructionParameters ParseAddressField(string addressField, ParsingStatus status, MixInstruction instruction = null)
		{
			// A literal contains a W-value with its own commas and field specifications.
			int suffixStart = 0;
			if (addressField.StartsWith('='))
			{
				int closing = addressField.IndexOf('=', 1);
				if (closing < 0)
				{
					status.ReportParsingError(0, addressField.Length, "unterminated literal constant");
					return null;
				}

				suffixStart = closing + 1;
			}

			int sectionCharIndex = addressField.IndexOf(FPartValue.TagCharacter, suffixStart);
			if (sectionCharIndex < 0)
				sectionCharIndex = addressField.Length;

			int indexCharIndex = addressField.IndexOf(IPartValue.TagCharacter, suffixStart, sectionCharIndex - suffixStart);
			if (indexCharIndex < 0)
				indexCharIndex = sectionCharIndex;

			string operand = addressField[..indexCharIndex];
			if (operand is "[I]" or "[V]")
			{
				if (instruction?.AcceptsModuleInput != true || indexCharIndex != sectionCharIndex)
				{
					status.ReportParsingError(0, indexCharIndex, "module inputs require an unindexed memory read");
					return null;
				}
				operand = (operand == "[I]" ? ExtensionDefinition.InstructionAddress : ExtensionDefinition.ValueAddress).ToString();
			}

			var address = status.ParseOperand(operand, 0, "address", APartValue.ParseValue);
			if (address == null)
				return null;

			var index = status.ParseOperand(addressField[indexCharIndex..sectionCharIndex], indexCharIndex, "index", IPartValue.ParseValue);
			if (index == null)
				return null;

			var field = status.ParseOperand(addressField[sectionCharIndex..], sectionCharIndex, "field", FPartValue.ParseValue);
			if (field == null)
				return null;

			return new MixInstructionParameters(address, indexCharIndex, index, sectionCharIndex, field, addressField.Length);
		}

		private void ReportInstanceErrors(AssemblingStatus status, MixInstruction.Instance instance)
		{
			var errorArray = instance.Validate();

			if (errorArray == null)
				return;

			foreach (InstanceValidationError error in errorArray)
			{
				var (start, end) = error.Source switch
				{
					InstanceValidationError.Sources.Address => (0, indexPartCharIndex),
					InstanceValidationError.Sources.Index => (indexPartCharIndex, fieldPartCharIndex),
					InstanceValidationError.Sources.FieldSpec => (fieldPartCharIndex, textLength),
					_ => (0, textLength)
				};
				status.ReportError(LineSection.AddressField, start, end - start, error);
			}
		}
	}
}
