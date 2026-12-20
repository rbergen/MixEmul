using System;
using System.Collections.Generic;
using System.IO;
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

	private readonly List<string> selections = [];
	private readonly List<ExtensionDefinition> custom = [];
	internal IEnumerable<string> Selections => this.selections;
	internal IEnumerable<ExtensionDefinition> Custom => this.custom;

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

		for (int i = 0; i < document.Instructions.Length; i++)
		{
			var item = document.Instructions[i];
			try
			{
				if (item.ValueKind == JsonValueKind.String)
				{
					this.selections.Add(item.Deserialize<string>(Options));
					continue;
				}

				var record = item.Deserialize<CustomRecord>(Options)
					?? throw new JsonException("Expected a predefined name or a complete instruction definition.");
				this.custom.Add(new ExtensionDefinition(record.Mnemonic, record.Opcode, record.Field, record.Ticks,
					Resources(record.Inputs, "inputs"), Resources(record.Outputs, "outputs")));
			}
			catch (JsonException error)
			{
				throw new JsonException($"instructions[{i}] {error.Message}", error);
			}
		}
	}

	private static ExtensionResource Resources(string[] names, string property)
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
