using MixLib;
using MixLib.Type;
using MixLib.Instruction;

namespace MixAssembler.Tests;

public class InteractiveAssemblyTests
{
	[Theory]
	[InlineData("LDA UNKNOWN")]
	[InlineData("LDA 1F")]
	[InlineData("LDA =42=")]
	[InlineData("LDA UNKNOWN,64")]
	public void FailedEditsLeaveTheLoadedSymbolsUnchanged(string edit)
	{
		var program = Assembler.Assemble(["START HLT", " END START"]);
		var symbols = program.Symbols;
		var original = symbols["START"];

		for (int attempt = 0; attempt < 2; attempt++)
		{
			var instance = Assembler.Assemble(edit, 10, out _, symbols, out var findings);
			instance.Should().BeNull();
			findings.ContainsErrors.Should().BeTrue();
			symbols.Count.Should().Be(1);
			symbols["START"].Should().BeSameAs(original);
		}
	}

	[Theory]
	[InlineData("NOP -0", Word.Signs.Positive, Word.Signs.Negative)]
	[InlineData("NOP 0", Word.Signs.Negative, Word.Signs.Positive)]
	public void EditingZeroPreservesBothSnapshots(string text, Word.Signs before, Word.Signs after)
	{
		using var machine = Mix.CreateSynchronous();
		var word = machine.Memory[100];
		word.Sign = before;
		word.SourceLine = "original";
		var result = Assembler.AssembleInstruction(text, 100);
		var instruction = result.Instance.Should().BeOfType<MixInstruction.Instance>().Which;

		var original = (IWord)word.Clone();
		word.CopyValueFrom(instruction.InstructionWord);
		var edited = (IWord)word.Clone();

		word.Sign.Should().Be(after);
		word.SourceLine.Should().Be("original");
		word.LongValue = 42;
		original.Sign.Should().Be(before);
		original.MagnitudeLongValue.Should().Be(0);
		edited.Sign.Should().Be(after);
		edited.MagnitudeLongValue.Should().Be(0);
	}

	[Fact]
	public void FailedEditRetainsParsedTextAndDiagnosticForTheEditor()
	{
		var result = Assembler.AssembleInstruction("lda 1,7", 100);
		result.Instance.Should().BeNull();
		result.ParsedLine.OpField.Should().Be("LDA");
		result.ParsedLine.AddressField.Should().Be("1,7");
		result.Findings.Should().ContainSingle().Which.StartCharIndex.Should().Be(1);
	}

	[Fact]
	public void EditCanUseLoadedSymbolsInAllThreeOperandParts()
	{
		var program = Assembler.Assemble(["BASE EQU 20", "IDX EQU 3", "PART EQU 4:5", " END 0"]);
		var result = Assembler.AssembleInstruction("LDA BASE,IDX(PART)", 10, program.Symbols);
		result.Findings.ContainsErrors.Should().BeFalse();
		var instruction = result.Instance.Should().BeOfType<MixInstruction.Instance>().Which;
		instruction.AddressValue.Should().Be(20);
		instruction.Index.Should().Be(3);
		instruction.FieldSpec.MixByteValue.ByteValue.Should().Be(37);
	}

	[Fact]
	public void EditResolvesProgramSymbolsAndUsesTheCurrentMemoryAddress()
	{
		var program = Assembler.Assemble(["BASE EQU 20", " END 0"]);
		var instance = Assembler.Assemble("LDA BASE+*", 10, out var line, program.Symbols, out var findings);
		findings.ContainsErrors.Should().BeFalse();
		line.AddressField.Should().Be("BASE+*");
		instance.Should().BeOfType<MixInstruction.Instance>().Which.AddressValue.Should().Be(30);
	}
}
