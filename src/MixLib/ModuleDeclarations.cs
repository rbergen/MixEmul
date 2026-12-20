using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using MixLib.Type;

namespace MixLib;

public sealed record ModuleDeclaration(int Line, ExtensionDefinition Definition)
{
	public override string ToString() => $"{Definition.Mnemonic}   (line {Line})";
}

/// <summary>Collects declarations for one module image, starting from the session's JSON vocabulary.</summary>
public sealed class ModuleDeclarations
{
	public InstructionSet Instructions { get; }
	public IReadOnlyList<ModuleDeclaration> Accepted { get; }

	public ModuleDeclarations(InstructionSet startup, string[] source, Action<string> warn)
	{
		var accepted = new List<ModuleDeclaration>();
		for (int i = 0; i < source.Length; i++)
		{
			if (!source[i].StartsWith('*'))
				continue;
			string[] parts = source[i][1..].Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length == 0 || parts[0] != "@INSTRUCTION")
				continue;

			try
			{
				if (parts.Length == 2 && !ExtensionDefinition.Predefined.ContainsKey(parts[1]))
				{
					var earlier = accepted.Find(d => d.Definition.Mnemonic == parts[1]);
					if (earlier != null || startup[parts[1]] != null)
					{
						string origin = earlier == null ? "the startup instruction set" : $"line {earlier.Line}";
						warn($"Line {i + 1}: ignored {parts[1]}. Already defined by {origin}.");
						continue;
					}
				}

				var definition = Parse(parts);
				string conflict = Conflict(startup, accepted, definition, parts.Length == 2);
				if (conflict != null)
					warn($"Line {i + 1}: ignored {definition.Mnemonic}. Already claimed by {conflict}.");
				else
					accepted.Add(new ModuleDeclaration(i + 1, definition));
			}
			catch (Exception error) when (error is ArgumentException or JsonException)
			{
				throw new FormatException($"Line {i + 1}: {error.Message}", error);
			}
		}

		Accepted = accepted.AsReadOnly();
		var all = startup.Extensions.Concat(accepted.Select(d => d.Definition)).ToArray();
		Instructions = accepted.Count == 0 ? startup : InstructionSet.CreateMain(
			all.Where(d => ExtensionDefinition.Predefined.ContainsKey(d.Mnemonic)).Select(d => d.Mnemonic),
			all.Where(d => !ExtensionDefinition.Predefined.ContainsKey(d.Mnemonic)));
	}

	private static ExtensionDefinition Parse(string[] parts)
	{
		if (parts.Length == 2)
			return ExtensionDefinition.Predefined.GetValueOrDefault(parts[1])
				?? throw new ArgumentException($"Unknown predefined instruction '{parts[1]}'.");

		if (parts.Length != 7 || !Number(parts[2], out int opcode) || !Number(parts[3], out int field) || !Number(parts[4], out int ticks))
			throw new ArgumentException("Expected @INSTRUCTION name [opcode field ticks inputs outputs].");

		var definition = new ExtensionDefinition(parts[1], opcode, field, ticks,
			Resources(parts[5], "inputs"), Resources(parts[6], "outputs"));
		definition.ValidateCharacteristics();
		return definition;

		static bool Number(string text, out int value)
			=> int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

		static ExtensionResource Resources(string text, string property)
			=> InstructionConfiguration.Resources(text == "-" ? [] : text.Split(','), property);
	}

	private static string Conflict(InstructionSet startup, List<ModuleDeclaration> accepted, ExtensionDefinition candidate, bool selection)
	{
		bool Matches(ExtensionDefinition existing) => existing.Mnemonic == candidate.Mnemonic ||
			(existing.Opcode == candidate.Opcode && existing.Field == candidate.Field);

		if (startup.Extensions.FirstOrDefault(Matches) is { } configured)
			return $"JSON instruction {configured.Mnemonic}";
		if (accepted.Find(d => Matches(d.Definition)) is { } earlier)
			return $"{earlier.Definition.Mnemonic} on line {earlier.Line}";

		// A predefined selection can legitimately override a general decoder such as ADD.
		if (selection)
			return null;
		if (ExtensionDefinition.Predefined.Values.FirstOrDefault(Matches) is { } reserved)
			return $"predefined instruction {reserved.Mnemonic}";
		var native = startup[candidate.Mnemonic] ?? startup.GetInstruction((byte)candidate.Opcode, new FieldSpec(candidate.Field));
		return native == null ? null : $"standard instruction {native.Mnemonic}";
	}
}
