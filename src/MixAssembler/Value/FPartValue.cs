using MixLib.Type;

namespace MixAssembler.Value
{
	// This class represents the fieldspec part of an instruction's address section
	public static class FPartValue
	{
		public const long Default = long.MinValue;
		public const char TagCharacter = '(';

		public static IValue ParseValue(string text, int sectionCharIndex, ParsingStatus status)
		{
			// an empty fieldspec means we use the default
			if (text.Length == 0)
				return new NumberValue(Default);

			// it can only be a fieldspec if it starts and ends with brackets
			if (text.Length < 2 || text[0] != TagCharacter || text[^1] != ')')
				return null;

			return ExpressionValue.ParseByte(text, 1..^1, sectionCharIndex, "field", status);
		}
	}
}
