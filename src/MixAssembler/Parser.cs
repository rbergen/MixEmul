using System.Collections.Generic;
using MixAssembler.Finding;
using MixAssembler.Instruction;
using MixAssembler.Symbol;
using MixAssembler.Value;
using MixLib;
using MixLib.Instruction;
using MixLib.Type;

namespace MixAssembler
{
	/// <summary>
	/// This class contains the logic for parsing MIXAL code. 
	/// </summary>
	public static class Parser
	{
		public const int FieldSpacing = 2;
		public const int MinAddressLength = 10;
		public const int MinLocLength = 8;
		public const int MinOpLength = 4;

		private static readonly LoaderInstructions loaderInstructions = new();

		private static bool IsCommentLine(string sourceLine)
			=> string.IsNullOrWhiteSpace(sourceLine) || sourceLine[0] == '*';

		/// <summary>
		/// This method parses an "in-memory" instruction. That is: an instruction without a location field. 
		/// </summary>
		public static ParsedSourceLine ParseInstructionLine(string instructionLine, ParsingStatus status)
			// add an empty location field, then parse as usual.
			=> ParseLine(" " + instructionLine, status);

		/// <summary>
		/// This method is used to handle instructions targeted at the assembler itself. 
		/// </summary>
		private static bool HandleAssemblyInstruction(string opField, string addressField, SymbolBase symbol, IInstructionParameters instructionParameters, ParsingStatus status)
		{
			status.LineSection = LineSection.AddressField;
			switch (opField)
			{
				case "EQU":
					if (symbol == null)
						return true;

					var expression = status.ParseOperand(addressField, 0, "value", WValue.ParseValue);
					if (expression != null)
						symbol.SetValue(expression.GetSign(status.LocationCounter), expression.GetMagnitude(status.LocationCounter));

					return true;

				case "ORIG":
					// The loader parameters already contain the parsed W-value.
					if (instructionParameters is LoaderInstructionParameters parameters)
						status.LocationCounter = (int)parameters.Value.GetValue(status.LocationCounter);

					return true;

				case "CON":
				case "ALF":
					// these instructions set the value of the memory word at the location counter, which is actually a loader instruction. 
					// However, during assembly these memory words must be skipped, which is why we increase the location counter.
					status.LocationCounter++;

					return true;
			}

			return false;
		}

		private static void GetMixOrLoaderInstructionAndParameters(string opField, string addressField, ParsingStatus status, out InstructionBase instruction, out IInstructionParameters instructionParameters)
		{
			status.LineSection = LineSection.AddressField;
			instructionParameters = null;

			instruction = loaderInstructions[opField];

			if (instruction != null)
			{
				instructionParameters = LoaderInstructionParameters.ParseAddressField(instruction, addressField, status);
				return;
			}

			instruction = status.Instructions[opField];

			if (instruction != null)
			{
				instructionParameters = MixInstructionParameters.ParseAddressField(addressField, status, (MixInstruction)instruction);
				status.LocationCounter++;
			}
		}

		private static ParsedSourceLine ParseLine(string sourceLine, ParsingStatus status)
		{

			if (IsCommentLine(sourceLine))
				return new ParsedSourceLine(status.LineNumber, sourceLine);

			var fields = ScanFields(sourceLine);
			string location = sourceLine[fields.Location].ToUpperInvariant();
			string operation = sourceLine[fields.Operation].ToUpperInvariant();
			string address = sourceLine[fields.Address].ToUpperInvariant();
			string comment = sourceLine[fields.Comment];

			if (operation == string.Empty)
			{
				status.ReportParsingError(LineSection.LocationField, 0, sourceLine.Length, "op and address fields are missing");

				return new ParsedSourceLine(status.LineNumber, location, string.Empty, string.Empty, string.Empty, null, null);
			}

			int locationCounter = status.LocationCounter;
			var symbol = ParseLocField(location, status);
			// A local EQU defines one value, not a location followed by another definition.
			if (symbol is not LocalSymbol || operation != "EQU")
				symbol?.SetValue(status.LocationCounter);

			GetMixOrLoaderInstructionAndParameters(operation, address, status, out InstructionBase instruction, out IInstructionParameters instructionParameters);

			// the following call must be made even if a MIX or loader instruction was found, as some loader instructions require the assembler to act, as well
			var assemblyInstructionHandled = HandleAssemblyInstruction(operation, address, symbol, instructionParameters, status);

			// if the line isn't a comment or a MIX or loader instruction, it must be an assembler instruction. If not, we don't know the mnemonic
			if (instruction == null && !assemblyInstructionHandled)
				status.ReportParsingError(LineSection.OpField, 0, operation.Length, "operation mnemonic unknown");

			return new ParsedSourceLine(status.LineNumber, location, operation, address, comment, instruction, instructionParameters) { LocationCounter = locationCounter, SourceStarts = (fields.Operation.Start.Value, fields.Address.Start.Value, fields.Comment.Start.Value) };
		}

		private static SymbolBase ParseLocField(string locField, ParsingStatus status)
		{
			if (locField == string.Empty)
				return null;

			status.LineSection = LineSection.LocationField;

			var symbol = ValueSymbol.ParseDefinition(locField, 0, status);
			if (symbol == null)
			{
				status.ReportParsingError(0, locField.Length, "invalid symbol name");
				return null;
			}

			if (!status.Symbols.Contains(symbol))
			{
				status.Symbols.Add(symbol);
				return symbol;
			}

			symbol = status.Symbols[symbol.Name];

			if (!symbol.IsSymbolDefined || symbol.IsMultiValuedSymbol)
				return symbol;

			status.ReportParsingError(0, locField.Length, "symbol already defined");
			return null;
		}

		public static PreInstruction[] ParseSource(string[] sourceLines, ParsingStatus status)
		{
			status.LocationCounter = 0;
			bool foundEnd = false;
			var preInstructions = new List<PreInstruction>(sourceLines.Length);

			for (int lineNumber = 0; lineNumber < sourceLines.Length; lineNumber++)
			{
				status.LineNumber = lineNumber;
				string source = sourceLines[lineNumber];
				if (foundEnd)
				{
					if (!IsCommentLine(source))
						status.ReportParsingWarning(LineSection.CommentField, 0, source.Length, "END has been parsed; line will be treated as comment");
					preInstructions.Add(new ParsedSourceLine(lineNumber, source));
					continue;
				}

				var line = ParseLine(source, status);
				if (line.OpField == "END")
				{
					foundEnd = true;
					AppendGeneratedWords(status, preInstructions);
				}

				preInstructions.Add(line);
			}

			if (!foundEnd)
				status.Findings.Add(new AssemblyError(int.MinValue, LineSection.CommentField, 0, 0, new ParsingError("END operation is mandatory but not included")));

			return [.. preInstructions];
		}

		private static void AppendGeneratedWords(ParsingStatus status, List<PreInstruction> instructions)
		{
			// Preserve symbol-table order. Literals carry their signed value, implicit variables start at zero.
			foreach (SymbolBase symbol in status.Symbols)
			{
				if (symbol.IsSymbolDefined)
					continue;

				int address = status.LocationCounter++;
				symbol.SetValue(address);
				var value = new NumberValue(symbol.MemoryWordSign, symbol.MemoryWordMagnitude);
				instructions.Add(new PreInstruction(loaderInstructions["CON"], new LoaderInstructionParameters(value, 0))
				{
					LocationCounter = address
				});
			}
		}

		/// <summary>Locates fields in unformatted MIXAL without resolving symbols or validating the instruction.</summary>
		public static (System.Range Location, System.Range Operation, System.Range Address, System.Range Comment) ScanFields(string sourceLine)
		{
			int position = 0;

			if (IsCommentLine(sourceLine))
				return (0..0, 0..0, 0..0, 0..sourceLine.Length);

			System.Range ReadField(bool allowQuotes = false)
			{
				int start = position;
				if (allowQuotes && position < sourceLine.Length && sourceLine[position] == '"')
				{
					// An ALF operand may extend to the end of the line without a closing quote.
					int closing = sourceLine.IndexOf('"', position + 1);
					position = closing < 0 ? sourceLine.Length : closing + 1;
				}

				while (position < sourceLine.Length && !char.IsWhiteSpace(sourceLine[position]))
					position++;

				var field = start..position;
				while (position < sourceLine.Length && char.IsWhiteSpace(sourceLine[position]))
					position++;

				return field;
			}

			// Leading whitespace denotes an empty location field.
			var location = ReadField();
			var operation = ReadField();
			var address = ReadField(allowQuotes: true);
			return (location, operation, address, position..sourceLine.Length);
		}
	}
}
