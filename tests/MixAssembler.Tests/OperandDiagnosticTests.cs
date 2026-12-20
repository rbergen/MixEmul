using MixAssembler.Instruction;
using MixAssembler.Value;
using MixLib;
using MixLib.Instruction;
using MixLib.Type;

namespace MixAssembler.Tests;

public class OperandDiagnosticTests
{
	[Theory]
	[InlineData(" LDA 1,70-MISSING", 5, 7, "MISSING")]
	[InlineData(" LDA 1(70-MISSING)", 5, 7, "MISSING")]
	[InlineData(" CON 1(6-MISSING)", 4, 7, "MISSING")]
	[InlineData(" CON 1H+2", 1, 1, "definition")]
	[InlineData(" LDA 6/MISSING", 2, 7, "MISSING")]
	[InlineData(" LDA 6//MISSING", 3, 7, "MISSING")]
	[InlineData(" LDA -4096,1(5)", 0, 5, "address value -4096 invalid")]
	[InlineData(" LDA =3,4(?)=", 4, 3, "unable to parse field")]
	[InlineData(" CON 5,?", 2, 1, "unable to parse value")]
	[InlineData(" LDA 6/0", 2, 1, "division by zero")]
	[InlineData(" LDA 1,6//0", 5, 1, "division by zero")]
	[InlineData(" LDA 1(6/0)", 4, 1, "division by zero")]
	[InlineData(" LDA 1,64", 1, 3, "index value invalid")]
	[InlineData(" LDA 1(64)", 1, 4, "field value invalid")]
	[InlineData(" ORIG 1/0", 2, 1, "division by zero")]
	[InlineData("SIZE EQU 5,1/0", 4, 1, "division by zero")]
	[InlineData(" CON 5,1(63)", 3, 4, "field must be a fieldspec")]
	[InlineData(" LDA =5,1/0=", 5, 1, "division by zero")]
	[InlineData(" LDA ?", 0, 1, "unable to parse address")]
	[InlineData(" LDA 1,", 1, 1, "unable to parse index")]
	[InlineData(" LDA 1()", 1, 2, "unable to parse field")]
	public void ReportsOneErrorAtTheOffendingText(string source, int start, int length, string message)
	{
		var result = Assembler.Assemble([source, " END 0"]);
		result.Instances.Should().BeNull();
		var error = result.Findings.Should().ContainSingle().Which;
		error.LineSection.Should().Be(LineSection.AddressField);
		error.StartCharIndex.Should().Be(start);
		error.Length.Should().Be(length);
		error.Message.Should().Contain(message);
	}

	[Fact]
	public void InteractiveAssemblyKeepsSeparateIndexAndFieldErrors()
	{
		var instruction = Assembler.Assemble("LDA 1,7(63)", 0, out _, null, out var findings);
		instruction.Should().BeNull();
		findings.Should().HaveCount(2);
		findings[0].StartCharIndex.Should().Be(1);
		findings[0].Length.Should().Be(2);
		findings[1].StartCharIndex.Should().Be(3);
		findings[1].Length.Should().Be(4);
	}

	[Fact]
	public void InteractiveAssemblyReportsOnlyTheDivisor()
	{
		var instruction = Assembler.Assemble("LDA 1,6//0", 0, out _, null, out var findings);
		instruction.Should().BeNull();
		var error = findings.Should().ContainSingle().Which;
		error.StartCharIndex.Should().Be(5);
		error.Length.Should().Be(1);
		error.Message.Should().Contain("division by zero");
	}

	[Fact]
	public void ErrorOnEarlierLineDoesNotSuppressLaterFallback()
	{
		var result = Assembler.Assemble([" LDA 1/0", " CON ?", " END 0"]);
		result.Findings.Should().HaveCount(2);
		result.Findings[0].LineNumber.Should().Be(0);
		result.Findings[1].LineNumber.Should().Be(1);
		result.Findings[1].Message.Should().Contain("unable to parse value");
	}

	[Theory]
	[InlineData(64, 5, 1, 2)]
	[InlineData(256, 5, 1, 2)]
	[InlineData(0, 64, 3, 3)]
	[InlineData(0, 256, 3, 3)]
	public void EncodingRejectsOutOfRangeBytesBeforeConversion(long index, long field, int start, int length)
	{
		var status = new AssemblingStatus();
		var operands = new MixInstructionParameters(new NumberValue(1), 1, new NumberValue(index), 3, new NumberValue(field), 6);
		operands.CreateInstance(InstructionSet.Instance["LDA"], status).Should().BeNull();
		var error = status.Findings.Should().ContainSingle().Which;
		error.StartCharIndex.Should().Be(start);
		error.Length.Should().Be(length);
	}

	[Theory]
	[InlineData("-0", Word.Signs.Negative, 0, 0)]
	[InlineData("63", Word.Signs.Positive, 0, 63)]
	[InlineData("-64", Word.Signs.Negative, 1, 0)]
	[InlineData("4095", Word.Signs.Positive, 63, 63)]
	public void EncodesAddressBytesWithoutChangingTheSuffix(string address, Word.Signs sign, int high, int low)
	{
		var result = Assembler.AssembleInstruction($"LDA {address},6(1:5)", 0);
		var word = result.Instance.Should().BeOfType<MixInstruction.Instance>().Which.InstructionWord;
		word.Sign.Should().Be(sign);
		new[] { (int)word[0], (int)word[1], (int)word[2], (int)word[3], (int)word[4] }
			.Should().Equal(high, low, 6, 13, 8);
	}

	[Theory]
	[InlineData("ADD", "FADD")]
	[InlineData("SUB", "FSUB")]
	[InlineData("MUL", "FMUL")]
	[InlineData("DIV", "FDIV")]
	[InlineData("CMPA", "FCMP")]
	public void ExplicitFloatingPointFieldSelectsTheRuntimeOperation(string mnemonic, string expected)
	{
		var result = Assembler.AssembleInstruction($"{mnemonic} -0,2(0:6)", 0);
		var instance = result.Instance.Should().BeOfType<MixInstruction.Instance>().Which;
		instance.MixInstruction.Should().BeSameAs(InstructionSet.Instance[expected]);
		instance.ToString().Should().Be($"{expected} -0,2");
		result.ParsedLine.OpField.Should().Be(mnemonic);
	}

	[Fact]
	public void ValidInstructionTextRoundTripsEveryOpcodeAndField()
	{
		var set = InstructionSet.Instance;
		var word = new FullWord { Sign = Word.Signs.Negative, [MixInstruction.IndexByte] = 6 };
		for (int opcode = 0; opcode <= MixByte.MaxValue; opcode++)
		for (int field = 0; field <= MixByte.MaxValue; field++)
		{
			word[MixInstruction.OpcodeByte] = opcode;
			word[MixInstruction.FieldSpecByte] = field;
			var instance = set.Decode(word);
			if (instance == null || instance.Validate() != null)
				continue;

			var result = Assembler.AssembleInstruction(instance.ToString(), 0);
			var encoded = result.Instance.Should().BeOfType<MixInstruction.Instance>().Which;
			encoded.MixInstruction.Should().BeSameAs(instance.MixInstruction);
			encoded.InstructionWord.MagnitudeLongValue.Should().Be(word.MagnitudeLongValue);
			encoded.AddressSign.Should().Be(Word.Signs.Negative);
		}
	}
}
