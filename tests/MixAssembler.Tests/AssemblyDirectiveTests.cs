using MixLib.Type;

namespace MixAssembler.Tests;

public class AssemblyDirectiveTests
{
	[Fact]
	public void BareForwardAddressResolvesToLaterEqu()
	{
		var result = Assembler.Assemble([" JMP DEST", "DEST EQU 42", " END 0"]);

		result.Findings.ContainsErrors.Should().BeFalse();
		result.Instances[0].Should().BeOfType<MixLib.Instruction.MixInstruction.Instance>()
			.Which.AddressValue.Should().Be(42);
	}

	[Fact]
	public void UnresolvedOriginDoesNotRelocateSubsequentLabels()
	{
		var status = new ParsingStatus();
		Parser.ParseSource([" ORIG 100", " ORIG MISSING+2", "START HLT", " END START"], status);

		status.Findings.Should().ContainSingle();
		status.Symbols["START"].GetValue(0).Should().Be(100);
	}

	[Fact]
	public void EquAndOrigApplySignedValueAndLocationCounter()
	{
		var result = Assembler.Assemble([
			"NEG EQU -42",
			"BASE EQU 100",
			" ORIG BASE+2",
			"START HLT",
			" END START"]);

		result.Findings.ContainsErrors.Should().BeFalse();
		result.Symbols["NEG"].GetSign(0).Should().Be(Word.Signs.Negative);
		result.Symbols["NEG"].GetValue(0).Should().Be(-42);
		result.Symbols["START"].GetValue(0).Should().Be(102);
	}

	[Theory]
	[InlineData("CONST EQU ?")]
	[InlineData(" ORIG ?")]
	public void MalformedValueProducesAParsingError(string directive)
	{
		var result = Assembler.Assemble([directive, "START HLT", " END START"]);

		result.Instances.Should().BeNull();
		result.Findings.Should().ContainSingle()
			.Which.LineSection.Should().Be(LineSection.AddressField);
	}

	[Theory]
	[InlineData("CONST EQU MISSING")]
	[InlineData(" ORIG MISSING")]
	public void UndefinedSymbolProducesOneDiagnostic(string directive)
	{
		var result = Assembler.Assemble([directive, "START HLT", " END START"]);

		result.Instances.Should().BeNull();
		result.Findings.Should().ContainSingle()
			.Which.Message.Should().Contain("MISSING");
	}
}
