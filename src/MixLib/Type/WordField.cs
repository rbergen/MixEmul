using System;

namespace MixLib.Type
{
	public class WordField : Word
	{
		private readonly FieldSpec fieldSpec;

		private WordField(FieldSpec fieldSpec, int byteCount) : base(byteCount)
			=> this.fieldSpec = fieldSpec;

		public void ApplyToFullWord(IFullWord word)
		{
			int byteCount = this.fieldSpec.ByteCount;
			int lowBoundByteIndex = this.fieldSpec.LowBoundByteIndex;

			for (int i = 0; i < byteCount; i++)
				word[lowBoundByteIndex + i] = base[i];

			if (this.fieldSpec.IncludesSign)
				word.Sign = Sign;
		}

		public void ApplyToRegister(Register register)
		{
			int fieldSpecByteCount = this.fieldSpec.ByteCount;

			if (fieldSpecByteCount > register.ByteCountWithPadding)
				throw new ArgumentOutOfRangeException(nameof(register), register, "bytecount too large for this register");

			int paddingByteCount = register.ByteCount - fieldSpecByteCount;

			for (int i = 0; i < paddingByteCount; i++)
				register[i] = 0;

			var fromWordByteCount = Math.Max(0, -paddingByteCount);
			fieldSpecByteCount--;

			while (fieldSpecByteCount >= fromWordByteCount)
			{
				register[paddingByteCount + fieldSpecByteCount] = base[fieldSpecByteCount];
				fieldSpecByteCount--;
			}

			register.Sign = Sign;
		}

		public int CompareTo(IFullWord toCompare)
		{
			var field = LoadFromFullWord(this.fieldSpec, toCompare);

			long wordValue = LongValue;
			long fieldValue = field.LongValue;

			return wordValue.CompareTo(fieldValue);
		}

		public static WordField LoadFromFullWord(FieldSpec fieldSpec, IFullWord word)
		{
			int fieldSpecByteCount = fieldSpec.ByteCount;

			var field = new WordField(fieldSpec, fieldSpecByteCount);
			int lowBoundByteIndex = fieldSpec.LowBoundByteIndex;

			for (int i = 0; i < fieldSpecByteCount; i++)
				field[i] = word[lowBoundByteIndex + i];

			if (fieldSpec.IncludesSign)
				field.Sign = word.Sign;

			return field;
		}

		internal static WordField Zero(FieldSpec fieldSpec)
			=> new(fieldSpec, fieldSpec.ByteCount);

		public static WordField LoadFromRegister(FieldSpec fieldSpec, Register register)
		{
			// Stores take the rightmost bytes and zero-fill any wider destination field.
			var field = Zero(fieldSpec);
			int count = Math.Min(field.ByteCount, register.ByteCount);
			for (int i = 1; i <= count; i++)
				field[field.ByteCount - i] = register[register.ByteCount - i];

			if (fieldSpec.IncludesSign)
				field.Sign = register.Sign;

			return field;
		}
	}
}
