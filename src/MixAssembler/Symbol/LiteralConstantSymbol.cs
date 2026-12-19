using MixAssembler.Value;
using MixLib.Type;

namespace MixAssembler.Symbol
{
	public class LiteralConstantSymbol(Word.Signs literalSign, long literalMagnitude, string name) : SingleValueSymbol(name)
	{
		public override long MemoryWordMagnitude
			=> literalMagnitude;

		public override Word.Signs MemoryWordSign
			=> literalSign;

		public override long MemoryWordValue
			=> literalSign.ApplyTo(literalMagnitude);

		private static string GetName(Word.Signs literalSign, long literalMagnitude, int count)
			=> string.Concat("=", literalSign.IsNegative() ? "-" : string.Empty, literalMagnitude, '=', count);

		public static IValue ParseValue(string text, int sectionCharIndex, ParsingStatus status)
		{
			if (text.Length < 2 || text[0] != '=' || text[^1] != '=')
				return null;

			var expressionValue = WValue.ParseValue(text[1..^1], sectionCharIndex + 1, status);

			if (expressionValue == null)
				return null;

			var literalMagnitude = expressionValue.GetMagnitude(status.LocationCounter);
			var literalSign = expressionValue.GetSign(status.LocationCounter);

			// A caller can supply a symbol table that already contains literals.
			string name;
			do
			{
				int index = status.NextLiteralIndex(literalSign, literalMagnitude);
				name = GetName(literalSign, literalMagnitude, index);
			}
			while (status.Symbols.Contains(name));

			SymbolBase literalConstantSymbol = new LiteralConstantSymbol(literalSign, literalMagnitude, name);
			status.Symbols.Add(literalConstantSymbol);
			return literalConstantSymbol;
		}
	}
}
