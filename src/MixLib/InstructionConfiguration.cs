using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MixLib;

/// <summary>Reads an entire set of instruction declarations before making it available to a machine.</summary>
public sealed class InstructionConfiguration
{
	public const string FileName = "instructions.json";

	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
		AllowDuplicateProperties = false,
		RespectRequiredConstructorParameters = true,
		RespectNullableAnnotations = true
	};

	private sealed record Document(JsonElement[] Instructions);
	private sealed record CustomRecord(string Mnemonic, int Opcode, int Field, int Ticks, string[] Inputs, string[] Outputs);

	private readonly JsonElement[] instructions;

	internal static InstructionConfiguration Defaults { get; } = ReadDefaults();

	private static InstructionConfiguration ReadDefaults()
	{
		using var stream = typeof(InstructionConfiguration).Assembly.GetManifestResourceStream("MixLib." + FileName);
		using var reader = new StreamReader(stream);
		return new InstructionConfiguration(reader.ReadToEnd());
	}

	private InstructionConfiguration(string json)
	{
		var document = JsonSerializer.Deserialize<Document>(json, Options);
		if (document?.Instructions == null)
			throw new JsonException("Expected an object with an instructions array.");

		this.instructions = document.Instructions;
	}

	// Parse stops at the first rejection. Validation reports all independent entry errors.
	internal void Register(InstructionSet set, Action<int, ExtensionFinding> report)
	{
		for (int i = 0; i < this.instructions.Length; i++)
		{
			ExtensionFinding finding;
			try
			{
				finding = RegisterEntry(set, this.instructions[i]);
			}
			catch (JsonException error)
			{
				finding = new(ExtensionIssue.InvalidEntry, null, Detail: EntryError(this.instructions[i], error));
			}

			if (finding == null)
				continue;
			if (report == null)
				throw new JsonException($"Instruction {i + 1}: {finding.Message}");
			report(i, finding);
		}
	}

	private static string EntryError(JsonElement item, JsonException error)
	{
		if (item.ValueKind == JsonValueKind.String)
			return "The predefined instruction name contains invalid text.";
		if (error.Path == null)
			return error.Message;

		// Avoid exposing serializer type names or paths in the editor and startup log.
		var properties = Options.GetTypeInfo(typeof(CustomRecord)).Properties.Select(p => p.Name).ToHashSet();
		var seen = new HashSet<string>();
		foreach (var property in item.EnumerateObject())
		{
			if (!properties.Contains(property.Name))
				return $"Unknown instruction property '{property.Name}'.";
			if (!seen.Add(property.Name))
				return $"Instruction property '{property.Name}' occurs more than once.";
		}
		properties.ExceptWith(seen);
		if (properties.Count > 0)
			return $"Missing instruction properties: {string.Join(", ", properties)}.";

		return error.Path.Split('[')[0] switch
		{
			"$.mnemonic" => "The mnemonic must be a string.",
			"$.opcode" or "$.field" or "$.ticks" => $"The value of '{error.Path[2..]}' must be an integer.",
			"$.inputs" or "$.outputs" => "Inputs and outputs must be arrays of resource names.",
			_ => "Expected a complete instruction definition."
		};
	}

	private static ExtensionFinding RegisterEntry(InstructionSet set, JsonElement item)
	{
		if (item.ValueKind == JsonValueKind.String)
			return set.SelectPredefined(item.Deserialize<string>(Options));
		if (item.ValueKind != JsonValueKind.Object)
			return new(ExtensionIssue.InvalidEntry, null, Detail: "Expected a predefined name or a complete instruction definition.");

		var record = item.Deserialize<CustomRecord>(Options);
		var definition = new ExtensionDefinition(record.Mnemonic, record.Opcode, record.Field, record.Ticks,
			Resources(record.Inputs, "inputs"), Resources(record.Outputs, "outputs"));
		return set.TryRegister(definition, selection: false);
	}

	internal static ExtensionResource Resources(string[] names, string property)
	{
		if (names == null)
			throw new JsonException($"Expected an array for {property}.");

		var result = ExtensionResource.None;
		foreach (string name in names)
		{
			if (name == null || !Enum.IsDefined(typeof(ExtensionResource), name) ||
				!Enum.TryParse<ExtensionResource>(name, out var resource) || resource == ExtensionResource.None)
				throw new JsonException($"Unknown resource '{name}' in {property}.");
			if (result.HasFlag(resource))
				throw new JsonException($"Resource '{name}' occurs more than once in {property}.");
			result |= resource;
		}
		return result;
	}

	public static string Append(string json, IEnumerable<ExtensionDefinition> definitions)
	{
		// Validate before parsing into a mutable tree, including duplicate property names.
		Parse(json);
		var root = JsonNode.Parse(json);
		var instructions = root["instructions"].AsArray();
		foreach (var definition in definitions)
		{
			if (definition.IsPredefined)
				instructions.Add(definition.Mnemonic);
			else
				instructions.Add(JsonSerializer.SerializeToNode(new CustomRecord(definition.Mnemonic, definition.Opcode,
					definition.Field, definition.Ticks, Names(definition.Inputs), Names(definition.Outputs)), Options));
		}

		string candidate = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
		Parse(candidate);
		return candidate;

		static string[] Names(ExtensionResource resources)
			=> Enum.GetValues<ExtensionResource>().Where(r => r != ExtensionResource.None && resources.HasFlag(r))
				.Select(r => r.ToString()).ToArray();
	}

	/// <summary>Report independent instruction errors by array index. Invalid document syntax throws JsonException.</summary>
	public static void ValidateEntries(string json, Action<int, string> report)
	{
		ArgumentNullException.ThrowIfNull(report);
		Validate(json, (index, finding) => report(index, finding.Message));
	}

	/// <summary>Report every invalid entry. Only a fully valid document yields an instruction set.</summary>
	public static InstructionSet Validate(string json, Action<int, ExtensionFinding> report)
	{
		ArgumentNullException.ThrowIfNull(report);
		bool valid = true;
		var set = new InstructionSet(new InstructionConfiguration(json), (index, finding) =>
		{
			valid = false;
			report(index, finding);
		});
		return valid ? set : null;
	}

	public static InstructionSet Parse(string json)
	{
		try
		{
			return new InstructionSet(new InstructionConfiguration(json));
		}
		catch (ArgumentException error)
		{
			throw new JsonException(error.Message, error);
		}
	}
}
