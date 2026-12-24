using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MixLib.Type;

namespace MixLib
{
	public class Memory(int minIndex, int maxIndex) : IMemory, IEnumerable
	{
		public InstructionSet Instructions
		{
			get;
			internal set
			{
				lock (this.syncLock)
				{
					field = value;
					// Instruction searches decode the stored words directly.
					foreach (var word in this.words.Values)
						word.Instructions = value;
				}
			}
		} = InstructionSet.Instance;

		public static readonly FieldSpec DefaultFieldSpec = new(0, 5);

		private readonly SortedDictionary<int, MemoryFullWord> words = [];
		private readonly Dictionary<int, AddressReference> references = [];

		// Memory publishes storage changes under syncLock. Retained references read
		// the current word without another dictionary lookup for each byte.
		private sealed class AddressReference(Memory memory, int index) : VirtualMemoryFullWord(memory, index)
		{
			internal volatile MemoryFullWord Word;
			internal override MemoryFullWord StoredWord => Word;
		}

		private readonly Lock syncLock = new();

		internal Action<int> TraceChange
		{
			get;
			set
			{
				lock (this.syncLock)
				{
					field = value;
					foreach (var word in this.words.Values)
						word.TraceChange = value;
				}
			}
		}

		public int MinWordIndex { get; set; } = minIndex;
		public int MaxWordIndex { get; set; } = maxIndex;

		public int WordCount
			=> MaxWordIndex - MinWordIndex + 1;

		public void ResetProfilingCounts()
		{
			lock (syncLock)
			{
				foreach (MemoryFullWord word in this.words.Values)
					word.ResetProfilingCounts();
			}
		}

		public long MaxProfilingTickCount
		{
			get
			{
				lock (syncLock)
				{
					return this.words.Count == 0 ? 0 : this.words.Values.Select(w => w.ProfilingTickCount).Max();
				}
			}
		}

		public long MaxProfilingExecutionCount
		{
			get
			{
				lock (syncLock)
				{
					return this.words.Count == 0 ? 0 : this.words.Values.Select(w => w.ProfilingExecutionCount).Max();
				}
			}
		}

		public SearchResult FindMatch(SearchParameters options)
		{
			int start = options.SearchFromWordIndex ?? MinWordIndex;
			if (start < MinWordIndex || start > MaxWordIndex)
				return null;

			var result = FindInRange(options, start, MaxWordIndex);
			// Include the starting word on wrap to search the fields and text before the caret.
			if (result == null && options.WrapSearch)
				result = FindInRange(options.FromAddress(MinWordIndex, keepCaret: false), MinWordIndex, start);

			return result;
		}

		private SearchResult FindInRange(SearchParameters options, int first, int last)
		{
			bool checkedEmptyWord = false;
			for (int index = first; ; index++)
			{
				var word = GetStoredWord(index);

				var result = word?.FindMatch(options);
				if (word == null && !checkedEmptyWord)
				{
					// Only the word at the caret can have a partial search.
					bool atCaret = index == options.SearchFromWordIndex;
					result = VirtualMemoryFullWord.FindDefaultMatch(options, atCaret);
					checkedEmptyWord = !atCaret;
				}

				if (result != null)
				{
					result.WordIndex = index;
					return result;
				}

				if (index == last)
					return null;
			}
		}

		public IEnumerator GetEnumerator()
		{
			lock (syncLock)
			{
				return this.words.Values.ToArray().GetEnumerator();
			}
		}

		public void ClearSourceLines()
		{
			lock (syncLock)
			{
				foreach (MemoryFullWord word in this.words.Values)
					word.SourceLine = null;
			}
		}

		public void Reset()
		{
			lock (syncLock)
			{
				if (TraceChange != null)
					foreach (var word in this.words.Values)
					{
						word.TraceChange = null;
						TraceChange(word.Index);
					}
				this.words.Clear();
				foreach (var reference in this.references.Values)
					reference.Word = null;
			}
		}

		public IMemoryFullWord this[int index]
		{
			get
			{
				ValidateIndex(index);

				lock (syncLock)
				{
					if (!this.references.TryGetValue(index, out var reference))
						this.references[index] = reference = new AddressReference(this, index) { Word = this.words.GetValueOrDefault(index) };

					return reference;
				}
			}
			set
			{
				if (index < MinWordIndex || index > MaxWordIndex)
					throw new IndexOutOfRangeException($"index must be between MinWordIndex ({MinWordIndex}) and MaxWordIndex ({MaxWordIndex}), inclusive");

				var word = GetRealWord(index);

				for (int byteIndex = 0; byteIndex < value.ByteCount; byteIndex++)
					word[byteIndex] = value[byteIndex];

				word.Sign = value.Sign;
			}
		}

		private void ValidateIndex(int index)
		{
			if (index < MinWordIndex || index > MaxWordIndex)
				throw new ArgumentOutOfRangeException(nameof(index), index, $"Address must be between MinWordIndex ({MinWordIndex}) and MaxWordIndex ({MaxWordIndex}), inclusive");
		}

		public MemoryFullWord GetStoredWord(int index)
		{
			ValidateIndex(index);
			lock (syncLock)
				return this.words.GetValueOrDefault(index);
		}

		public MemoryFullWord GetRealWord(int index)
		{
			ValidateIndex(index);
			MemoryFullWord word;

			lock (syncLock)
			{
				if (!this.words.TryGetValue(index, out word))
				{
					word = new MemoryFullWord(index, 0) { Instructions = Instructions, TraceChange = TraceChange };
					TraceChange?.Invoke(index);
					this.words[index] = word;
					if (this.references.TryGetValue(index, out var reference))
						reference.Word = word;
				}
			}

			return word;
		}

		public bool HasContents(int index)
		{
			lock (syncLock)
			{
				return this.words.ContainsKey(index) && !this.words[index].IsEmpty;
			}
		}

		public int? LastAddressWithContentsBefore(int index)
		{
			if (index <= MinWordIndex)
				return null;

			var collection = this.words.TakeWhile(kvp => kvp.Key < index).Reverse().SkipWhile(kvp => kvp.Value.IsEmpty);

			lock (syncLock)
			{
				return collection.Any() ? collection.First().Key : null;
			}
		}

		public int? FirstAddressWithContentsAfter(int index)
		{
			if (index >= MaxWordIndex)
				return null;

			var collection = this.words.SkipWhile(kvp => kvp.Key <= index || kvp.Value.IsEmpty);

			lock (syncLock)
			{
				return collection.Any() ? collection.First().Key : null;
			}
		}

		public void ResetRealWord(int index)
		{
			ValidateIndex(index);
			lock (syncLock)
			{
				if (this.words.Remove(index, out var removed))
				{
					removed.TraceChange = null;
					TraceChange?.Invoke(index);
				}
				if (this.references.TryGetValue(index, out var reference))
					reference.Word = null;
			}
		}

		public void ClearRealWordSourceLine(int index)
		{
			ValidateIndex(index);
			lock (syncLock)
			{
				if (this.words.TryGetValue(index, out var value))
					value.SourceLine = null;
			}
		}
	}
}
