
namespace MixLib.Type
{
	public interface IMemory
	{
		InstructionSet Instructions => InstructionSet.Instance;

		void ClearSourceLines();

		void Reset();

		SearchResult FindMatch(SearchParameters options);

		IMemoryFullWord this[int index] { get; set; }

		MemoryFullWord GetRealWord(int index);

		// Read existing storage without materializing an empty word.
		MemoryFullWord GetStoredWord(int index) => this[index] as MemoryFullWord;

		void ResetRealWord(int index);

		void ClearRealWordSourceLine(int index);

		int WordCount { get; }

		int MinWordIndex { get; set; }

		int MaxWordIndex { get; set; }

		long MaxProfilingTickCount { get; }

		long MaxProfilingExecutionCount { get; }
	}
}
