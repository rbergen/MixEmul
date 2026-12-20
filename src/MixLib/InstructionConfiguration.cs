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

	// Both startup and preview use the same registration rules. Only preview continues after a bad entry.
	internal void Register(Action<string> select, Action<ExtensionDefinition> add, Action<int, string> report)
	{
		for (int i = 0; i < this.instructions.Length; i++)
		{
			var item = this.instructions[i];
			try
			{
				if (item.ValueKind == JsonValueKind.String)
				{
					select(item.Deserialize<string>(Options));
					continue;
				}

				var record = item.Deserialize<CustomRecord>(Options)
					?? throw new JsonException("Expected a predefined name or a complete instruction definition.");
				add(new ExtensionDefinition(record.Mnemonic, record.Opcode, record.Field, record.Ticks,
					Resources(record.Inputs, "inputs"), Resources(record.Outputs, "outputs")));
			}
			catch (Exception error) when (error is JsonException or ArgumentException)
			{
				if (report == null)
					throw new JsonException($"instructions[{i}] {error.Message}", error);
				report(i, error.Message);
			}
		}
	}

	internal static ExtensionResource Resources(string[] names, string property)
	{
		if (names == null)
			throw new JsonException($"Expected an array for {property}.");

		var result = ExtensionResource.None;
		foreach (string name in names)
		{
			if (name == null || !Enum.IsDefined(typeof(ExtensionResource), name) ||
				!Enum.TryParse<ExtensionResource>(name, out var resource) || resource == ExtensionResource.None ||
				result.HasFlag(resource))
				throw new JsonException($"Invalid or repeated resource '{name}' in {property}.");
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
			if (ExtensionDefinition.Predefined.GetValueOrDefault(definition.Mnemonic) == definition)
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
		_ = new InstructionSet(new InstructionConfiguration(json), report);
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
