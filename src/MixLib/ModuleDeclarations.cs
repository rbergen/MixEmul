using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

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
	public IReadOnlyList<ModuleDeclaration> Identified { get; }

	public ModuleDeclarations(InstructionSet startup, string[] source, Action<string> warn)
	{
		var accepted = new List<ModuleDeclaration>();
		var identified = new List<ModuleDeclaration>();
		var active = startup.CopyMain();
		InstructionSet standard = null;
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
						string sourceName = earlier == null ? "the startup instruction set" : $"line {earlier.Line}";
						warn($"Line {i + 1}: ignored {parts[1]}. Already defined by {sourceName}.");
						continue;
					}
				}

				var definition = Parse(parts);
				var declaration = new ModuleDeclaration(i + 1, definition);
				var conflict = active.TryRegister(definition, selection: parts.Length == 2);
				if (conflict == null)
				{
					accepted.Add(declaration);
					identified.Add(declaration);
					continue;
				}

				if (!conflict.IsConflict)
					throw new ArgumentException(conflict.Message);

				string origin = "";
				if (conflict.Existing != null && conflict.Issue != ExtensionIssue.PredefinedName)
				{
					var earlier = accepted.Find(d => d.Definition == conflict.Existing);
					if (earlier != null)
						origin = $" See {earlier.Definition.Mnemonic} on line {earlier.Line}.";
					else if (startup.Extensions.Contains(conflict.Existing))
					{
						origin = $" See JSON instruction {conflict.Existing.Mnemonic}.";
						// A persisted declaration is still useful when comparing a different JSON draft.
						standard ??= InstructionSet.CreateMain([]);
						if (standard.CheckExtension(definition, parts.Length == 2) == null)
							identified.Add(declaration);
					}
				}
				warn($"Line {i + 1}: ignored {definition.Mnemonic}. {conflict.Message}{origin}");
			}
			catch (Exception error) when (error is ArgumentException or JsonException)
			{
				throw new FormatException($"Line {i + 1}: {error.Message}", error);
			}
		}

		Accepted = accepted.AsReadOnly();
		Identified = identified.AsReadOnly();
		Instructions = accepted.Count == 0 ? startup : active;
	}

	private static ExtensionDefinition Parse(string[] parts)
	{
		if (parts.Length == 2)
			return ExtensionDefinition.Predefined.GetValueOrDefault(parts[1])
				?? throw new ArgumentException($"Unknown predefined instruction '{parts[1]}'.");

		if (parts.Length != 7 || !Number(parts[2], out int opcode) || !Number(parts[3], out int field) || !Number(parts[4], out int ticks))
			throw new ArgumentException("Expected @INSTRUCTION name [opcode field ticks inputs outputs].");

		return new ExtensionDefinition(parts[1], opcode, field, ticks,
			Resources(parts[5], "inputs"), Resources(parts[6], "outputs"));

		static bool Number(string text, out int value)
			=> int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

		static ExtensionResource Resources(string text, string property)
			=> InstructionConfiguration.Resources(text == "-" ? [] : text.Split(','), property);
	}

	/// <summary>Compare in source order without modifying the draft or the running machine.</summary>
	public IReadOnlyDictionary<ModuleDeclaration, ExtensionFinding> Compare(InstructionSet draft)
	{
		var conflicts = new Dictionary<ModuleDeclaration, ExtensionFinding>();
		var available = new Dictionary<ExtensionDefinition, int>();
		var candidates = InstructionSet.CreateMain([]);
		foreach (var item in Identified)
		{
			var definition = item.Definition;
			if (draft.CheckExtension(definition, definition.IsPredefined) is { } conflict)
			{
				conflicts.Add(item, conflict);
				continue;
			}

			// Removing a JSON entry can expose multiple previously shadowed comments.
			if (candidates.TryRegister(definition, definition.IsPredefined) is { } duplicate)
				conflicts.Add(item, duplicate with { EarlierLine = available[duplicate.Existing] });
			else
				available.Add(definition, item.Line);
		}
		return conflicts;
	}
}
