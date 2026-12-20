using MixAssembler.Instruction;
using MixAssembler.Value;
using MixLib;
using MixLib.Type;
using MixAssembler.Symbol;

namespace MixAssembler.Tests.Value;

public class ExpressionValueTests
{
	[Theory]
	[InlineData("1073741823+2/2", 0)]
	[InlineData("-1073741823-3/2", -1)]
	[InlineData("2+3*4", 20)]
	[InlineData("2*3+4", 10)]
	[InlineData("-17/3", -5)]
	[InlineData("1//3", 357913941)]
	[InlineData("-1//3", -357913941)]
	[InlineData("1//2/2", 268435456)]
	[InlineData("1:5", 13)]
	[InlineData("1073741823+1", 0)]
	[InlineData("9999999999*9999999999", 989345793)]
	[InlineData("2**", 14)]
	[InlineData("***", 49)]
	[InlineData("*+2*3", 27)]
	public void EvaluatesInSourceOrder(string text, long expected)
	{
		var status = new ParsingStatus { LocationCounter = 7 };
		var expression = ExpressionValue.ParseValue(text, 0, status);
		status.Findings.ContainsErrors.Should().BeFalse();
		expression.GetValue(7).Should().Be(expected);
	}

	[Theory]
	[InlineData(" LDA 6/0", 2)]
	[InlineData(" LDA 1,6//0", 5)]
	[InlineData(" LDA 1(6/0)", 4)]
	public void DivisionByZeroIdentifiesTheDivisor(string line, int offset)
	{
		var result = Assembler.Assemble([line, " END 0"]);
		result.Instances.Should().BeNull();
		result.Findings.Should().Contain(f => f.LineSection == LineSection.AddressField &&
			f.StartCharIndex == offset && f.Length == 1 && f.Message.Contains("division by zero"));
	}

	[Theory]
	[InlineData("*12")]
	[InlineData("1///2")]
	[InlineData("1+")]
	[InlineData("1+-2")]
	[InlineData("-")]
	public void RejectsMalformedExpressions(string text)
	{
		ExpressionValue.ParseValue(text, 0, new ParsingStatus()).Should().BeNull();
	}

	[Theory]
	[InlineData("ZERO", Word.Signs.Negative)]
	[InlineData("+ZERO", Word.Signs.Negative)]
	[InlineData("-ZERO", Word.Signs.Positive)]
	public void UnaryExpressionsPreserveTheSignOfZero(string text, Word.Signs sign)
	{
		var status = new ParsingStatus();
		var zero = new ValueSymbol("ZERO");
		zero.SetValue(Word.Signs.Negative, 0);
		status.Symbols.Add(zero);

		var result = ExpressionValue.ParseValue(text, 0, status);
		result.GetMagnitude(0).Should().Be(0);
		result.GetSign(0).Should().Be(sign);
	}

	[Fact]
	public void LiteralAddressAndStoredWordHaveIndependentSigns()
	{
		var literal = new LiteralConstantSymbol(Word.Signs.Negative, 0, "=-0=0");
		literal.IsValueDefined(0).Should().BeFalse();
		literal.SetValue(12);
		literal.IsSymbolDefined.Should().BeTrue();
		literal.GetValue(0).Should().Be(12);
		literal.MemoryWordSign.Should().Be(Word.Signs.Negative);
		literal.MemoryWordMagnitude.Should().Be(0);
	}

	[Fact]
	public void UnresolvedFieldIsReportedAtItsOwnPosition()
	{
		var status = new AssemblingStatus();
		var field = new ValueSymbol("FIELD");
		var operand = new MixInstructionParameters(new NumberValue(1), 1, new NumberValue(0), 1, field, 8);
		operand.CreateInstance(InstructionSet.Instance["LDA"], status).Should().BeNull();
		status.Findings.Should().ContainSingle();
		status.Findings[0].StartCharIndex.Should().Be(1);
		status.Findings[0].Length.Should().Be(7);
	}
}
