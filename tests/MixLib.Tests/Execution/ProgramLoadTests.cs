using MixAssembler;
using MixLib.Modules;

namespace MixLib.Tests.Execution;

public class ProgramLoadTests
{
	[Theory]
	[InlineData(" HLT")]
	[InlineData(" CON -42")]
	public void LastWordCanBeFollowedByEnd(string line)
	{
		using var machine = Mix.CreateSynchronous();
		Load(machine, " ORIG 3999", line, " END 3999").Should().BeTrue();
		machine.ProgramCounter.Should().Be(3999);
		machine.Memory[3999].SourceLine.Should().Contain(line.Trim().Split(' ')[0]);
	}

	[Fact]
	public void OriginCanMoveBackAfterLastWord()
	{
		using var machine = Mix.CreateSynchronous();
		Load(machine, " ORIG 3999", " CON -42", " ORIG -12", " INT 0", " END -12").Should().BeTrue();
		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
		machine.ProgramCounter.Should().Be(-12);
		machine.Memory[3999].LongValue.Should().Be(-42);
		machine.Memory[-12].SourceLine.Should().Contain("INT");
	}

	[Theory]
	[InlineData(" ORIG 4000", " END 0")]
	[InlineData(" ORIG -4000", " END 0")]
	[InlineData(" ORIG 0", " END 4000")]
	[InlineData(" ORIG 0", " END -4000")]
	[InlineData(" CON 22", " END 0")]
	public void RejectedLoadLeavesExistingProgramIntact(string next, string end)
	{
		using var machine = Mix.CreateSynchronous();
		machine.ProgramCounter = 50;
		machine.Memory[3999].LongValue = -7;
		machine.Memory[3999].SourceLine = "original";

		Load(machine, " ORIG 3999", " CON 11", next, end).Should().BeFalse();
		machine.ProgramCounter.Should().Be(50);
		machine.Mode.Should().Be(ModuleBase.RunMode.Normal);
		machine.Memory[3999].LongValue.Should().Be(-7);
		machine.Memory[3999].SourceLine.Should().Be("original");
	}

	[Fact]
	public void ModuleLoadCannotOverwriteSavedRegisters()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain([]));
		var module = new FloatingPointModule(machine);
		int reserved = module.Memory.MaxWordIndex + 1;
		module.FullMemory[reserved].LongValue = 42;
		module.Memory[0].LongValue = 17;

		Load(module, "EXIT NOP", $" ORIG {reserved}", " CON 99", " END 0").Should().BeFalse();
		module.FullMemory[reserved].LongValue.Should().Be(42);
		module.Memory[0].LongValue.Should().Be(17);
	}

	private static bool Load(ModuleBase module, params string[] lines)
	{
		var result = Assembler.Assemble(lines);
		result.Findings.ContainsErrors.Should().BeFalse();
		return module.LoadInstructionInstances(result.Instances, result.Symbols);
	}
}
