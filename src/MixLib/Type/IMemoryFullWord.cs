
namespace MixLib.Type
{
	public interface IMemoryFullWord : IFullWord
	{
		InstructionSet Instructions => InstructionSet.Instance;

		int Index { get; }

		string SourceLine { get; set; }

		long ProfilingTickCount { get; }

		long ProfilingExecutionCount { get; }

		void IncreaseProfilingTickCount(int ticks);

		void IncreaseProfilingExecutionCount();
	}
}
