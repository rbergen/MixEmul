using MixLib.Instruction;

namespace MixLib.Tests;

public class MoveInstructionTests
{
	[Fact]
	public void InterleavedMovesUseEachMachinesOwnAddresses()
	{
		using var first = Mix.CreateSynchronous();
		using var second = Mix.CreateSynchronous();
		PrepareMove(first, 10, 20, 42);
		PrepareMove(second, 30, 40, 77);

		for (int tick = 0; tick < 3; tick++)
		{
			first.Tick();
			second.Tick();
		}

		first.Memory[20].LongValue.Should().Be(42);
		second.Memory[40].LongValue.Should().Be(77);
		first.Registers.RI1.LongValue.Should().Be(21);
		second.Registers.RI1.LongValue.Should().Be(41);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void RestartDiscardsAnUnfinishedMove(bool reset)
	{
		using var machine = Mix.CreateSynchronous();
		PrepareMove(machine, 10, 20, 42);
		machine.Tick();

		if (reset)
			machine.Reset();
		else
			machine.LoadInstructionInstances([], null).Should().BeTrue();

		PrepareMove(machine, 30, 40, 77);
		machine.StepInstruction();

		machine.Memory[40].LongValue.Should().Be(77);
		machine.Registers.RI1.LongValue.Should().Be(41);
	}

	private static void PrepareMove(Mix machine, byte source, int destination, int value)
	{
		machine.Memory[0][1] = source;
		machine.Memory[0][MixInstruction.FieldSpecByte] = 1;
		machine.Memory[0][MixInstruction.OpcodeByte] = 7;
		machine.Registers.RI1.LongValue = destination;
		machine.Memory[source].LongValue = value;
	}
}
