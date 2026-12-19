using MixLib.Instruction;
using MixLib.Type;

namespace MixAssembler.Symbol
{
	public class ValueSymbol(string name) : SingleValueSymbol(name), IValueSymbol
	{
		public const long MaxValue = (1 << MixByte.BitCount * MixInstruction.AddressByteCount) - 1;
		public const long MinValue = -MaxValue;
		public const int MaxNameLength = 10;

		public long Value
			=> Sign.ApplyTo(Magnitude);

		public static SymbolBase ParseDefinition(string text)
			=> !IsValueSymbolName(text) ? null : new ValueSymbol(text);

		public static bool IsValueSymbolName(string text)
		{
			if (text.Length == 0 || text.Length > MaxNameLength)
				return false;

			bool letterFound = false;

			for (int i = 0; i < text.Length; i++)
			{
				if (char.IsLetter(text[i]))
					letterFound = true;

				else if (!char.IsNumber(text[i]))
					return false;
			}

			return letterFound;
		}

		public static SymbolBase ParseDefinition(string text, int sectionCharIndex, ParsingStatus status)
		{
			var symbol = LocalSymbol.ParseDefinition(text, sectionCharIndex, status);

			if (symbol != null)
				return symbol;

			return ParseDefinition(text);
		}

		public static IValue ParseValue(string text, int sectionCharIndex, ParsingStatus status)
		{
			var symbolValue = LocalSymbol.ParseValue(text, sectionCharIndex, status);

			if (symbolValue != null)
				return symbolValue;

			if (!IsValueSymbolName(text))
				return null;

			SymbolBase symbol = status.Symbols[text] ?? status.ProgramSymbols?[text];
			if (symbol == null)
			{
				symbol = new ValueSymbol(text);
				status.Symbols.Add(symbol);
			}

			return symbol;
		}
	}
}
