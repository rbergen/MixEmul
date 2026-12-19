namespace MixAssembler.Tests;

public class AssemblyResultTests
{
	[Fact]
	public void ValidProgramReturnsInstancesAndSymbols()
	{
		var result = Assembler.Assemble(["START HLT", " END START"]);

		result.Findings.ContainsErrors.Should().BeFalse();
		result.Instances.Should().NotBeNullOrEmpty();
		result.Symbols.Should().NotBeNull();
	}

	[Fact]
	public void MissingEndPreservesParsedSourceAndFindings()
	{
		var result = Assembler.Assemble(["START HLT"]);

		result.Findings.ContainsErrors.Should().BeTrue();
		result.PreInstructions.Should().ContainSingle();
		result.Instances.Should().BeNull();
		result.Symbols.Should().BeNull();
	}
}
