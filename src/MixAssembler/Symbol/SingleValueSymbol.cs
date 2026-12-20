using MixLib.Type;

namespace MixAssembler.Symbol;

/// <summary>
/// A named value or an allocated literal address. The sign is stored separately to preserve negative zero.
/// </summary>
public abstract class SingleValueSymbol(string name) : SymbolBase(name)
{
	private bool isDefined;

	public long Magnitude { get; private set; }
	public Word.Signs Sign { get; private set; } = Word.Signs.Positive;
	public override bool IsSymbolDefined => this.isDefined;

	public override bool IsValueDefined(int currentAddress) => IsSymbolDefined;
	public override long GetValue(int currentAddress) => Sign.ApplyTo(Magnitude);
	public override long GetMagnitude(int currentAddress) => Magnitude;
	public override Word.Signs GetSign(int currentAddress) => Sign;

	public override void SetValue(long value) => SetValue(value.GetSign(), value.GetMagnitude());

	public override void SetValue(Word.Signs sign, long magnitude)
	{
		Sign = sign;
		Magnitude = magnitude;
		this.isDefined = true;
	}
}
