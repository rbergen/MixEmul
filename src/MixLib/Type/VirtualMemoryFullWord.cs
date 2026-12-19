using System;
using System.Collections;
using System.Collections.Generic;
using MixLib.Instruction;
using MixLib.Utils;

namespace MixLib.Type
{
	public class VirtualMemoryFullWord(IMemory memory, int index) : IMemoryFullWord
	{
		private static readonly string defaultCharString;
		private static readonly string defaultNonCharString;
		private static readonly string defaultInstructionString;
		private const long DefaultLongValue = 0;
		private static readonly FullWord defaultWord;

		private readonly IMemory memory = memory;

		public int Index => index;

		static VirtualMemoryFullWord()
		{
			defaultWord = new FullWord(DefaultLongValue);
			defaultCharString = defaultWord.ToString(true);
			defaultNonCharString = defaultWord.ToString(false);

			var instruction = InstructionSet.Instance.GetInstruction(defaultWord);
			if (instruction != null)
			{
				var instance = instruction.CreateInstance(defaultWord);

				if (instance != null)
					defaultInstructionString = new InstructionText(instance).InstanceText;
			}
		}

		public int BitCount
			=> defaultWord.BitCount;

		public int ByteCount
			=> FullWord.ByteCount;

		public int Count
			=> ByteCount;

		private FullWord ActiveWord
			=> StoredWord ?? defaultWord;

		public long MaxMagnitude
			=> defaultWord.MaxMagnitude;

		public long ProfilingTickCount
			=> StoredWord?.ProfilingTickCount ?? 0;

		public long ProfilingExecutionCount
			=> StoredWord?.ProfilingExecutionCount ?? 0;

		IEnumerator IEnumerable.GetEnumerator()
			=> ((IEnumerable)ActiveWord).GetEnumerator();

		IEnumerator<MixByte> IEnumerable<MixByte>.GetEnumerator()
			=> ((IEnumerable<MixByte>)ActiveWord).GetEnumerator();

		public int MaxByteCount
			=> ActiveWord.MaxByteCount;

		public bool IsEmpty
			=> ActiveWord.IsEmpty;

		public MixByte[] ToArray()
			=> [.. ActiveWord];

		public MixByte[] Slice(int startIndex, int count)
			=> ActiveWord.Slice(startIndex, count);

		public object Clone()
			=> ActiveWord.Clone();

		public override string ToString() => ToString(false);

		public string ToString(bool asChars)
			=> StoredWord?.ToString(asChars) ?? (asChars ? defaultCharString : defaultNonCharString);

		internal virtual MemoryFullWord StoredWord => this.memory.GetStoredWord(Index);

		private MemoryFullWord WritableWord(bool changesDefault = true)
			=> StoredWord ?? (changesDefault ? this.memory.GetRealWord(Index) : null);

		public string SourceLine
		{
			get => StoredWord?.SourceLine;
			set => WritableWord(value != null)?.SourceLine = value;
		}

		public void Load(string text)
			=> WritableWord(text != defaultCharString)?.Load(text);

		public void InvertSign() => WritableWord().InvertSign();

		public MixByte this[int index]
		{
			get => ActiveWord[index];
			set => WritableWord(defaultWord[index].ByteValue != (value?.ByteValue ?? 0))?[index] = value;
		}

		public long LongValue
		{
			get => ActiveWord.LongValue;
			set => WritableWord(value != 0)?.LongValue = value;
		}

		public MixByte[] Magnitude
		{
			get => ActiveWord.Magnitude;
			set
			{
				// Word keeps only the rightmost five bytes.
				int start = Math.Max(0, value.Length - ByteCount);
				bool nonZero = Array.FindIndex(value, start, b => b.ByteValue != 0) >= 0;
				WritableWord(nonZero)?.Magnitude = value;
			}
		}

		public long MagnitudeLongValue
		{
			get => ActiveWord.MagnitudeLongValue;
			set => WritableWord(value != 0)?.MagnitudeLongValue = value;
		}

		public Word.Signs Sign
		{
			get => ActiveWord.Sign;
			set => WritableWord(value != defaultWord.Sign)?.Sign = value;
		}

		public static SearchResult FindDefaultMatch(SearchParameters options, bool isStartIndex)
		{
			int index;

			if ((!isStartIndex || options.SearchFromField <= FieldTypes.Value) && (options.SearchFields & FieldTypes.Value) == FieldTypes.Value)
			{
				index = DefaultLongValue.ToString().FindMatch(options, isStartIndex && options.SearchFromField == FieldTypes.Value ? options.SearchFromFieldIndex : 0);

				if (index >= 0)
					return new SearchResult { Field = FieldTypes.Value, FieldIndex = index };
			}

			if ((!isStartIndex || options.SearchFromField <= FieldTypes.Chars) && (options.SearchFields & FieldTypes.Chars) == FieldTypes.Chars)
			{
				index = defaultCharString.FindMatch(options, isStartIndex && options.SearchFromField == FieldTypes.Chars ? options.SearchFromFieldIndex : 0);

				if (index >= 0)
					return new SearchResult { Field = FieldTypes.Chars, FieldIndex = index };
			}

			if ((!isStartIndex || options.SearchFromField <= FieldTypes.Instruction) && (options.SearchFields & FieldTypes.Instruction) == FieldTypes.Instruction)
			{
				index = defaultInstructionString.FindMatch(options, isStartIndex && options.SearchFromField == FieldTypes.Instruction ? options.SearchFromFieldIndex : 0);

				if (index >= 0)
					return new SearchResult { Field = FieldTypes.Instruction, FieldIndex = index };
			}

			return null;
		}

		public override bool Equals(object obj)
			=> obj is VirtualMemoryFullWord other && other.Index == Index && other.memory == this.memory;

		public override int GetHashCode() => HashCode.Combine(this.memory, Index);

		public void IncreaseProfilingTickCount(int ticks)
			=> WritableWord().IncreaseProfilingTickCount(ticks);

		public void IncreaseProfilingExecutionCount()
			=> WritableWord().IncreaseProfilingExecutionCount();
	}
}
