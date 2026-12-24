using MixAssembler;
using MixLib.Modules;

namespace MixLib.Tests.Execution;

internal static class InstructionTestExtensions
{
	public static void LoadInstruction(this Mix machine, string instruction)
	{
		var result = Assembler.Assemble([$" {instruction}", " END 0"], machine.Memory.Instructions);
		result.Findings.ContainsErrors.Should().BeFalse();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
	}
}
