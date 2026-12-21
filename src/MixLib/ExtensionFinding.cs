using System;
using System.Collections.Generic;

namespace MixLib;

public enum ExtensionIssue
{
	InvalidEntry, InvalidName, InvalidOpcode, InvalidField, InvalidTicks, InvalidInputs, InvalidOutputs,
	UnknownSelection, StandardName, PredefinedName, Duplicate, NameConflict, EncodingConflict
}

/// <summary>A rejected instruction. A standard MIX instruction has a name but no extension definition.</summary>
public sealed record ExtensionFinding(ExtensionIssue Issue, ExtensionDefinition Definition,
	ExtensionDefinition Existing = null, string ExistingName = null, string Detail = null, int? EarlierLine = null)
{
	internal bool IsConflict => Issue is ExtensionIssue.StandardName or ExtensionIssue.PredefinedName
		or ExtensionIssue.Duplicate or ExtensionIssue.NameConflict or ExtensionIssue.EncodingConflict;

	public IEnumerable<string> Differences
	{
		get
		{
			if (Issue != ExtensionIssue.NameConflict)
				yield break;
			if (Definition.Opcode != Existing.Opcode) yield return "opcode";
			if (Definition.Field != Existing.Field) yield return "field";
			if (Definition.Ticks != Existing.Ticks) yield return "tick count";
			if (Definition.Inputs != Existing.Inputs) yield return "inputs";
			if (Definition.Outputs != Existing.Outputs) yield return "outputs";
		}
	}

	public string Message => Issue switch
	{
		ExtensionIssue.InvalidEntry => Detail,
		ExtensionIssue.InvalidName => $"'{Definition.Mnemonic}' is not a valid extension mnemonic or is reserved by MIXAL.",
		ExtensionIssue.InvalidOpcode => $"{Definition.Mnemonic} requires an opcode from 0 to 63.",
		ExtensionIssue.InvalidField => $"{Definition.Mnemonic} requires a field from 0 to 63.",
		ExtensionIssue.InvalidTicks => $"{Definition.Mnemonic} requires a positive tick count.",
		ExtensionIssue.InvalidInputs => $"{Definition.Mnemonic} has invalid inputs.",
		ExtensionIssue.InvalidOutputs => $"{Definition.Mnemonic} cannot return {Detail} as output.",
		ExtensionIssue.UnknownSelection => $"'{Detail}' is not a predefined instruction. Supply a complete definition for a custom instruction.",
		ExtensionIssue.StandardName => $"{ExistingName} is a standard MIX instruction and cannot be redefined.",
		ExtensionIssue.PredefinedName => $"{Existing.Mnemonic} is a predefined instruction and cannot be redefined. Select it by name.",
		ExtensionIssue.Duplicate => $"{Definition.Mnemonic} is already defined.",
		ExtensionIssue.NameConflict => $"{Definition.Mnemonic} is already defined. Differences: {string.Join(", ", Differences)}.",
		ExtensionIssue.EncodingConflict => $"Opcode {Definition.Opcode} with field {Definition.Field} is already assigned to {Existing?.Mnemonic ?? ExistingName}.",
		_ => throw new InvalidOperationException()
	};
}
