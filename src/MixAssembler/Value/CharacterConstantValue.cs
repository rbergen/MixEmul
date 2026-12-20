using MixLib.Type;

namespace MixAssembler.Value
{
	public static class CharacterConstantValue
	{
		[System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "Delegate interface")]
		public static IValue ParseValue(string text, int sectionCharIndex, ParsingStatus status)
		{
			if (text.StartsWith('"'))
			{
				text = text[1..];
				if (text.EndsWith('"'))
					text = text[..^1];
			}

			text = text.PadRight(FullWord.ByteCount);

			var word = new FullWord();

			for (int i = 0; i < FullWord.ByteCount; i++)
				word[i] = text[i];

			return new NumberValue(word.LongValue);
		}
	}
}
