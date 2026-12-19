using System;
using System.Collections.Generic;
using MixLib.Type;

namespace MixAssembler.Symbol
{
	/// <summary>
	/// Tracks successive definitions of one MIXAL local label in source order.
	/// </summary>
	public class LocalSymbol : SymbolBase
	{
		private readonly List<long> addresses = [];
		private ValueSymbol previous;
		private ValueSymbol next;

		public LocalSymbol(int index) : base(index.ToString())
		{
			if (index < 0 || index > 9)
				throw new ArgumentException("index must be between 0 and 9");
		}

		public override bool IsMultiValuedSymbol
			=> true;

		public override bool IsSymbolDefined
			=> true;

		public override void SetValue(long value)
			=> SetValue(value.GetSign(), value.GetMagnitude());

		public override void SetValue(Word.Signs sign, long magnitude)
		{
			// Bind all outstanding forward references to this definition. Later
			// definitions must never change references that are already bound.
			this.previous = this.next ?? new ValueSymbol(Name);
			this.previous.SetValue(sign, magnitude);
			this.next = null;
			this.addresses.Add(this.previous.Value);
		}

		private IValue GetReference(char direction)
		{
			if (direction == 'F')
				return this.next ??= new ValueSymbol(Name);

			// A missing backward reference must stay unresolved even if a label follows.
			return this.previous ?? new ValueSymbol(Name);
		}

		private static bool IsLocalSymbol(string text)
			=> text.Length == 2 && char.IsAsciiDigit(text[0]) && text[1] is 'B' or 'H' or 'F';

		public override bool IsValueDefined(int currentAddress) => false;

		public override long GetValue(int currentAddress)
			=> throw new InvalidOperationException("A local label requires a forward or backward reference.");

		public static SymbolBase ParseDefinition(string text, int sectionCharIndex, ParsingStatus status)
		{
			if (!IsLocalSymbol(text))
				return null;

			if (text[1] != 'H')
				status.ReportParsingError(sectionCharIndex + 1, 1, "local symbol reference found where definition was expected");

			char localSymbolChar = text[0];
			SymbolBase symbol = status.Symbols[localSymbolChar.ToString()];

			if (symbol == null)
				return new LocalSymbol(localSymbolChar - '0');

			if (symbol is not LocalSymbol)
				status.ReportParsingError(sectionCharIndex, 1, "non-local symbol named " + localSymbolChar + " already defined");

			return symbol;
		}

		public static IValue ParseValue(string text, int sectionCharIndex, ParsingStatus status)
		{
			if (!IsLocalSymbol(text))
				return null;

			char localSymbolChar = text[0];
			SymbolBase symbol = status.Symbols[localSymbolChar.ToString()];

			if (symbol == null)
			{
				symbol = new LocalSymbol(localSymbolChar - '0');
				status.Symbols.Add(symbol);
			}

			if (symbol is not LocalSymbol local)
			{
				status.ReportParsingError(sectionCharIndex, 1, "non-local symbol named " + localSymbolChar + " already defined, unable to refer to it");
				return symbol;
			}

			if (text[1] == 'H')
			{
				status.ReportParsingError(sectionCharIndex + 1, 1, "local symbol definition found where reference was expected");
				return new ValueSymbol(text);
			}

			return local.GetReference(text[1]);
		}

		public ICollection<long> Addresses
		{
			get
			{
				this.addresses.Sort();
				return this.addresses;
			}
		}

		public override long GetMagnitude(int currentAddress)
			=> throw new InvalidOperationException("A local label requires a forward or backward reference.");

		public override Word.Signs GetSign(int currentAddress)
			=> throw new InvalidOperationException("A local label requires a forward or backward reference.");
	}
}
