using MixLib.Modules;

namespace MixLib.Tests.Execution;

public class MoveExecutionTests
{
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(3)]
	[InlineData(63)]
	public void ForwardOverlapReadsEachWordAfterThePreviousWrite(int count)
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction($"MOVE 100({count})");
		machine.Registers.RI1.LongValue = 101;
		machine.Memory[100].LongValue = -42;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.TickCounter.Should().Be(1 + 2 * count);
		machine.ProgramCounter.Should().Be(1);
		machine.Registers.RI1.LongValue.Should().Be(101 + count);
		for (int i = 0; i < count; i++)
			machine.Memory[101 + i].LongValue.Should().Be(-42);
		machine.Memory[101 + count].LongValue.Should().Be(0);
	}

	[Fact]
	public void IndexedSourceIsResolvedOnceAndRegisterAdvancesAfterEachCopy()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("MOVE 1,1(2)");
		machine.Registers.RI1.LongValue = 100;
		machine.Memory[101].LongValue = 42;
		machine.Memory[102].LongValue = 73;

		machine.Tick();
		machine.Memory[100].LongValue.Should().Be(0);
		machine.Tick();
		machine.Memory[100].LongValue.Should().Be(42);
		machine.Registers.RI1.LongValue.Should().Be(100);
		machine.Tick();
		machine.Registers.RI1.LongValue.Should().Be(101);
		machine.Tick();
		machine.Memory[101].LongValue.Should().Be(73);
		machine.ProgramCounter.Should().Be(0);
		machine.Tick();
		machine.Registers.RI1.LongValue.Should().Be(102);
		machine.ProgramCounter.Should().Be(1);
	}

	[Theory]
	[InlineData(3999, 100)]
	[InlineData(100, 3999)]
	public void AddressOverflowPreservesCompletedWords(int source, int destination)
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction($"MOVE {source}(2)");
		machine.Registers.RI1.LongValue = destination;
		machine.Memory[source].LongValue = 42;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.RuntimeError);
		machine.Memory[destination].LongValue.Should().Be(42);
		machine.Registers.RI1.LongValue.Should().Be(destination + 1);
		machine.ProgramCounter.Should().Be(0);
		machine.TickCounter.Should().Be(4);
	}
}
