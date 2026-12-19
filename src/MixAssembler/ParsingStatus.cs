using System;
using System.Collections.Generic;
using MixLib.Misc;
using MixLib.Type;

namespace MixAssembler
{
	public class ParsingStatus(SymbolCollection symbols) : AssemblingStatus
	{
		public LineSection LineSection { get; set; } = LineSection.LocationField;
		public SymbolCollection Symbols { get; private set; } = symbols ?? [];

		// Interactive edits can read loaded symbols but create temporary names only in Symbols.
		internal SymbolCollection ProgramSymbols { get; init; }

		public ParsingStatus() : this(null) { }

		private readonly Dictionary<(Word.Signs Sign, long Magnitude), int> literalCounts = [];

		internal int NextLiteralIndex(Word.Signs sign, long magnitude)
		{
			var key = (sign, magnitude);
			int index = this.literalCounts.GetValueOrDefault(key);
			this.literalCounts[key] = index + 1;
			return index;
		}

		internal IValue ParseOperand(string text, int start, string name, Func<string, int, ParsingStatus, IValue> parse)
		{
			int firstFinding = Findings.Count;
			var value = parse(text, start, this);
			if (value != null)
				return value;

			// Keep any more specific error and its exact source span.
			for (int i = firstFinding; i < Findings.Count; i++)
				if (Findings[i].Severity == Severity.Error)
					return null;

			ReportParsingError(start, text.Length, $"unable to parse {name}");
			return null;
		}

		public void ReportParsingError(int causeStartIndex, int causeLength, string message)
			=> ReportParsingError(LineSection, causeStartIndex, causeLength, message);

		public void ReportParsingWarning(int causeStartIndex, int causeLength, string message)
			=> ReportParsingWarning(LineSection, causeStartIndex, causeLength, message);
	}
}
