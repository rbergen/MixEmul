using System;
using System.Collections.Generic;
using System.Linq;
using MixLib.Instruction;
using MixLib.Modules;
using static MixLib.ExtensionResource;

namespace MixLib;

[Flags]
public enum ExtensionResource
{
	None = 0,
	A = 1 << (int)Registers.Offset.rA,
	I1 = 1 << (int)Registers.Offset.rI1,
	I2 = 1 << (int)Registers.Offset.rI2,
	I3 = 1 << (int)Registers.Offset.rI3,
	I4 = 1 << (int)Registers.Offset.rI4,
	I5 = 1 << (int)Registers.Offset.rI5,
	I6 = 1 << (int)Registers.Offset.rI6,
	X = 1 << (int)Registers.Offset.rX,
	J = 1 << 8,
	CI = 1 << 9,
	OV = 1 << 10,
	I = 1 << 11,
	V = 1 << 12
}

public sealed record ExtensionDefinition(string Mnemonic, int Opcode, int Field, int Ticks,
	ExtensionResource Inputs, ExtensionResource Outputs)
{
	private const ExtensionResource Writable = A | X | I1 | I2 | I3 | I4 | I5 | I6 | J | CI | OV;
	public const int InstructionAddress = -2;
	public const int ValueAddress = -1;

	internal static readonly IReadOnlyDictionary<string, ExtensionDefinition> Predefined = new ExtensionDefinition[]
	{
		new("FADD", 1, 6, 4, A | V | OV, A | OV),
		new("FSUB", 2, 6, 4, A | V | OV, A | OV),
		new("FMUL", 3, 6, 9, A | V | OV, A | OV),
		new("FDIV", 4, 6, 11, A | V | OV, A | OV),
		new("FLOT", 5, 6, 3, A | OV, A | OV),
		new("FIX", 5, 7, 3, A, A | OV),
		new("FCMP", 56, 6, 4, A | V | OV, CI | OV),
		new("AND", 5, 3, 2, A | V, A),
		new("OR", 5, 4, 2, A | V, A),
		new("XOR", 5, 5, 2, A | V, A)
	}.ToDictionary(d => d.Mnemonic, StringComparer.Ordinal);

	internal void Validate()
	{
		ValidateCharacteristics();
		if (Predefined.ContainsKey(Mnemonic) || Predefined.Values.Any(d => d.Opcode == Opcode && d.Field == Field))
			throw new ArgumentException($"Reserved extension name or encoding for '{Mnemonic}'.");
	}

	internal void ValidateCharacteristics()
	{
		if (Mnemonic is null or "" or "EXIT" or "EQU" or "ORIG" or "CON" or "ALF" or "END" ||
			Mnemonic.Length > 10 || !Mnemonic.Any(char.IsAsciiLetterUpper) ||
			!Mnemonic.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c)) ||
			(Mnemonic.Length == 2 && char.IsAsciiDigit(Mnemonic[0]) && Mnemonic[1] is 'H' or 'F' or 'B'))
			throw new ArgumentException($"Invalid or reserved extension name or encoding for '{Mnemonic}'.");
		if (Opcode is < 0 or > 63)
			throw new ArgumentException($"{Mnemonic} requires an opcode from 0 to 63.");
		if (Field is < 0 or > 63)
			throw new ArgumentException($"{Mnemonic} requires a field from 0 to 63.");
		if (Ticks <= 0)
			throw new ArgumentException($"{Mnemonic} requires a positive tick count.");
		if ((Inputs & ~(Writable | I | V)) != None)
			throw new ArgumentException($"{Mnemonic} has invalid inputs.");
		if ((Outputs & ~Writable) != None)
			throw new ArgumentException($"{Mnemonic} cannot return {Outputs & ~Writable} as output.");
	}

	internal bool Execute(ModuleBase caller, MixInstruction.Instance instance)
		=> ExtensionCall.Execute(caller, instance, this);
}
