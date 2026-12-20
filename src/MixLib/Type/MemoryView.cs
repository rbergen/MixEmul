using System;

namespace MixLib.Type
{
	public class MemoryView : IMemory
	{
		private int minIndex;
		private int maxIndex;
		private int indexOffset;

		public InstructionSet Instructions => SourceMemory.Instructions;

		public IMemory SourceMemory { get; private set; }

		public MemoryView(IMemory sourceMemory)
			: this(sourceMemory, sourceMemory.MinWordIndex, sourceMemory.MaxWordIndex, 0) { }

		public MemoryView(IMemory sourceMemory, int indexOffset)
			: this(sourceMemory, checked(sourceMemory.MinWordIndex - indexOffset),
				checked(sourceMemory.MaxWordIndex - indexOffset), indexOffset) { }

		public MemoryView(IMemory sourceMemory, int minIndex, int maxIndex, int indexOffset)
		{
			SourceMemory = sourceMemory;

			ValidateParameters(minIndex, maxIndex, indexOffset);

			this.minIndex = minIndex;
			this.maxIndex = maxIndex;
			this.indexOffset = indexOffset;
		}

		public int WordCount
			=> this.maxIndex - this.minIndex + 1;

		public long MaxProfilingTickCount
			=> SourceMemory.MaxProfilingTickCount;

		public long MaxProfilingExecutionCount
			=> SourceMemory.MaxProfilingExecutionCount;

		public MemoryFullWord GetStoredWord(int index)
			=> SourceMemory.GetStoredWord(TranslateIndex(index));

		public MemoryFullWord GetRealWord(int index)
			=> SourceMemory.GetRealWord(TranslateIndex(index));

		public void ResetRealWord(int index)
			=> SourceMemory.ResetRealWord(TranslateIndex(index));

		public void ClearRealWordSourceLine(int index)
			=> SourceMemory.ClearRealWordSourceLine(TranslateIndex(index));

		private int TranslateIndex(int index)
		{
			if (index < this.minIndex || index > this.maxIndex)
				throw new ArgumentOutOfRangeException(nameof(index), index, $"Address must be between {this.minIndex} and {this.maxIndex}, inclusive.");

			return index + this.indexOffset;
		}

		private void ValidateParameters(int minIndex, int maxIndex, int offset)
		{
			if (minIndex > maxIndex)
				throw new IndexOutOfRangeException("MinWordIndex must not exceed MaxWordIndex");

			if ((long)minIndex + offset < SourceMemory.MinWordIndex)
				throw new IndexOutOfRangeException("MinWordIndex + IndexOffset must be greater than or equal to the MinWordIndex of SourceMemory");

			if ((long)maxIndex + offset > SourceMemory.MaxWordIndex)
				throw new IndexOutOfRangeException("MaxWordIndex + IndexOffset must be less than or equal to the MaxWordIndex of SourceMemory");
		}

		public void ClearSourceLines()
		{
			for (long index = this.minIndex; index <= this.maxIndex; index++)
				ClearRealWordSourceLine((int)index);
		}

		public void Reset()
		{
			for (long index = this.minIndex; index <= this.maxIndex; index++)
				ResetRealWord((int)index);
		}

		public SearchResult FindMatch(SearchParameters options)
		{
			int start = options.SearchFromWordIndex ?? MinWordIndex;
			if (start < MinWordIndex || start > MaxWordIndex)
				return null;

			// Wrap at the view boundary, which may differ from the source boundary.
			int sourceStart = TranslateIndex(start);
			var result = SourceMemory.FindMatch(options.FromAddress(sourceStart, keepCaret: true));
			if (result == null || result.WordIndex > TranslateIndex(MaxWordIndex))
			{
				if (!options.WrapSearch)
					return null;

				result = SourceMemory.FindMatch(options.FromAddress(TranslateIndex(MinWordIndex), keepCaret: false));
				if (result == null || result.WordIndex > sourceStart)
					return null;
			}

			result.WordIndex -= IndexOffset;
			return result;
		}

		public IMemoryFullWord this[int index]
		{
			get => SourceMemory[TranslateIndex(index)];
			set => SourceMemory[TranslateIndex(index)] = value;
		}

		public int MinWordIndex
		{
			get => this.minIndex;
			set
			{
				ValidateParameters(value, this.maxIndex, this.indexOffset);

				this.minIndex = value;
			}
		}

		public int MaxWordIndex
		{
			get => this.maxIndex;
			set
			{
				ValidateParameters(this.minIndex, value, this.indexOffset);

				this.maxIndex = value;
			}
		}

		public int IndexOffset
		{
			get => this.indexOffset;
			set
			{
				ValidateParameters(this.minIndex, this.maxIndex, value);

				this.indexOffset = value;
			}
		}
	}
}
