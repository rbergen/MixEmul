using MixAssembler;
using MixLib.Modules;

namespace MixLib.Tests.Execution;

public class JumpInstructionTests
{
	[Theory]
	[InlineData("JMP", true, true, true, true)]
	[InlineData("JSJ", true, true, false, true)]
	[InlineData("JOV", true, true, true, false)]
	[InlineData("JOV", false, false, false, false)]
	[InlineData("JNOV", true, false, false, false)]
	[InlineData("JNOV", false, true, true, false)]
	public void JumpUpdatesReturnAddressAndOverflow(string mnemonic, bool overflow, bool taken, bool savesReturn, bool finalOverflow)
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.OverflowIndicator = overflow;
		ExecuteJump(machine, mnemonic, taken, savesReturn);
		machine.Registers.OverflowIndicator.Should().Be(finalOverflow);
	}

	[Theory]
	[InlineData("JL", true, false, false)]
	[InlineData("JE", false, true, false)]
	[InlineData("JG", false, false, true)]
	[InlineData("JGE", false, true, true)]
	[InlineData("JNE", true, false, true)]
	[InlineData("JLE", true, true, false)]
	public void ComparisonJumpsRespectIndicator(string mnemonic, bool less, bool equal, bool greater)
	{
		using var machine = Mix.CreateSynchronous();
		foreach (var (indicator, taken) in new[] { (Registers.CompValues.Less, less), (Registers.CompValues.Equal, equal), (Registers.CompValues.Greater, greater) })
		{
			machine.Registers.CompareIndicator = indicator;
			ExecuteJump(machine, mnemonic, taken, taken);
			machine.Registers.CompareIndicator.Should().Be(indicator);
		}
	}

	[Theory]
	[InlineData("JAN", true, false, false)]
	[InlineData("JAZ", false, true, false)]
	[InlineData("JAP", false, false, true)]
	[InlineData("JANN", false, true, true)]
	[InlineData("JANZ", true, false, true)]
	[InlineData("JANP", true, true, false)]
	[InlineData("JAE", false, true, true)]
	[InlineData("JAO", true, false, false)]
	public void RegisterJumpsRespectSignAndParity(string mnemonic, bool negativeOdd, bool zero, bool positiveEven)
	{
		using var machine = Mix.CreateSynchronous();
		foreach (var (value, taken) in new[] { (-3, negativeOdd), (0, zero), (2, positiveEven) })
		{
			machine.Registers.RA.LongValue = value;
			ExecuteJump(machine, mnemonic, taken, taken);
		}
	}

	private static void ExecuteJump(Mix machine, string mnemonic, bool taken, bool savesReturn)
	{
		var result = Assembler.Assemble([" ORIG 10", $" {mnemonic} 100,1", " END 10"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
		machine.Registers.RI1.LongValue = 2;
		machine.Registers.RJ.LongValue = 42;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);

		machine.ProgramCounter.Should().Be(taken ? 102 : 11);
		machine.Registers.RJ.LongValue.Should().Be(savesReturn ? 11 : 42);
	}
}
