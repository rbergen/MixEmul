using System;
using MixLib.Type;

namespace MixAssembler.Value;

public static class ExpressionValue
{
	private const long WordModulus = 1L << (FullWord.ByteCount * MixByte.BitCount);

	public static IValue ParseValue(string text, int sectionCharIndex, ParsingStatus status)
	{
		if (text.Length == 0)
			return null;

		int position = text[0] is '+' or '-' ? 1 : 0;
		var value = ReadTerm(text, ref position, sectionCharIndex, status);
		if (value == null)
			return null;

		if (text[0] == '-')
			value = new NumberValue(value.GetSign(status.LocationCounter).Invert(), value.GetMagnitude(status.LocationCounter));

		// MIXAL evaluates every binary operator from left to right.
		while (position < text.Length)
		{
			if (!IsOperator(text[position]))
				return null;

			int start = position++;
			if (text[start] == '/' && position < text.Length && text[position] == '/')
				position++;

			var operation = text.AsSpan(start, position - start);
			int termStart = position;
			var term = ReadTerm(text, ref position, sectionCharIndex, status);
			if (term == null)
				return null;

			long right = term.GetValue(status.LocationCounter);
			if (operation is "/" or "//" && right == 0)
			{
				if (term.IsValueDefined(status.LocationCounter))
					status.ReportParsingError(sectionCharIndex + termStart, position - termStart, "division by zero");
				return null;
			}

			// A ten-digit literal can exceed a MIX word. Reduce only after the operation.
			Int128 left = value.GetValue(status.LocationCounter);
			Int128 result = operation switch
			{
				"+" => left + right,
				"-" => left - right,
				"*" => left * right,
				"/" => left / right,
				"//" => left * WordModulus / right,
				":" => left * 8 + right,
				_ => throw new InvalidOperationException($"Unknown MIXAL operator {operation.ToString()}")
			};
			value = new NumberValue((long)(result % WordModulus));
		}

		return value;
	}

	private static bool IsOperator(char value) => value is '+' or '-' or '*' or '/' or ':';

	private static IValue ReadTerm(string text, ref int position, int sectionCharIndex, ParsingStatus status)
	{
		if (position == text.Length)
			return null;

		int start = position;
		// At the start of a term, '*' denotes the location counter.
		if (text[position] == '*')
			position++;
		else
			while (position < text.Length && !IsOperator(text[position]))
				position++;

		return position == start ? null : AtomicExpressionValue.ParseValue(text[start..position], sectionCharIndex + start, status);
	}
}
