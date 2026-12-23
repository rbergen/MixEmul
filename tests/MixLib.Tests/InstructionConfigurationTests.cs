using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using MixLib.Type;

namespace MixLib.Tests;

public class InstructionConfigurationTests
{
	[Fact]
	public void SemanticFindingsIdentifyTheClaimAndItsOwnerWithoutPublishingPartialResults()
	{
		const string json = """
			{"instructions":[
			  {"mnemonic":"FSQRT","opcode":5,"field":8,"ticks":20,"inputs":["A"],"outputs":["A","OV"]},
			  {"mnemonic":"FSQRT","opcode":5,"field":8,"ticks":20,"inputs":["A"],"outputs":["OV","A"]},
			  {"mnemonic":"FSQRT","opcode":5,"field":9,"ticks":2,"inputs":[],"outputs":[]},
			  {"mnemonic":"OTHER","opcode":5,"field":8,"ticks":2,"inputs":[],"outputs":[]},
			  {"mnemonic":"LDA","opcode":5,"field":9,"ticks":2,"inputs":[],"outputs":[]},
			  {"mnemonic":"FADD","opcode":5,"field":9,"ticks":2,"inputs":[],"outputs":[]},
			  {"mnemonic":"MASK","opcode":5,"field":3,"ticks":2,"inputs":[],"outputs":[]},
			  {"mnemonic":"ALT","opcode":1,"field":1,"ticks":2,"inputs":[],"outputs":[]},
			  "FIX","FIX","UNKNOWN","LDA"]}
			""";
		var errors = new Dictionary<int, ExtensionFinding>();
		Assert.Null(InstructionConfiguration.Validate(json, errors.Add));
		Assert.Equal(10, errors.Count);
		Assert.Equal(ExtensionIssue.Duplicate, errors[1].Issue);
		Assert.Equal(errors[1].Definition, errors[1].Existing);
		Assert.Equal(ExtensionIssue.NameConflict, errors[2].Issue);
		Assert.Equal(8, errors[2].Existing.Field);
		Assert.Equal(9, errors[2].Definition.Field);
		Assert.Equal(new[] { "field", "tick count", "inputs", "outputs" }, errors[2].Differences);
		Assert.Equal(ExtensionIssue.EncodingConflict, errors[3].Issue);
		Assert.Equal("OTHER", errors[3].Definition.Mnemonic);
		Assert.Equal("Opcode 5 with field 8 is already assigned to FSQRT.", errors[3].Message);
		Assert.Equal(ExtensionIssue.StandardName, errors[4].Issue);
		Assert.Equal(ExtensionIssue.PredefinedName, errors[5].Issue);
		Assert.Equal("AND", errors[6].Existing.Mnemonic);
		Assert.Equal("ADD", errors[7].ExistingName);
		Assert.Equal(ExtensionIssue.Duplicate, errors[9].Issue);
		Assert.Equal(ExtensionIssue.UnknownSelection, errors[10].Issue);
		Assert.Equal(ExtensionIssue.StandardName, errors[11].Issue);
		Assert.Equal("Instruction 2: FSQRT is already defined.",
			Assert.Throws<JsonException>(() => InstructionConfiguration.Parse(json)).Message);
	}

	[Theory]
	[InlineData("""{"mnemonic":"EXTRA"}""", "Missing instruction properties")]
	[InlineData("""{"other":1}""", "Unknown instruction property 'other'")]
	[InlineData("""{"mnemonic":"MAX","opcode":5,"field":8,"ticks":"two","inputs":[],"outputs":[]}""", "'ticks' must be an integer")]
	[InlineData("""{"mnemonic":"MAX","opcode":5,"field":8,"ticks":2,"inputs":["A","A"],"outputs":[]}""", "Resource 'A' occurs more than once in inputs")]
	public void EntryErrorsUseInstructionPropertyNames(string entry, string expected)
	{
		var error = Assert.Throws<JsonException>(() => InstructionConfiguration.Parse("{\"instructions\":[" + entry + "]}"));
		Assert.Contains(expected, error.Message);
		Assert.DoesNotContain("CustomRecord", error.Message);
	}

	[Fact]
	public void ShippedFileSelectsExactlyTheFloatingPointOperations()
	{
		string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, InstructionConfiguration.FileName));
		using var file = JsonDocument.Parse(json);
		Assert.Equal(new[] { "FADD", "FSUB", "FMUL", "FDIV", "FLOT", "FIX", "FCMP" },
			file.RootElement.GetProperty("instructions").Deserialize<string[]>());
		var configured = InstructionConfiguration.Parse(json);
		for (byte opcode = 0; opcode < 64; opcode++)
		for (int field = 0; field < 64; field++)
		{
			var spec = new FieldSpec(field);
			Assert.Equal(InstructionSet.Instance.GetInstruction(opcode, spec)?.Mnemonic,
				configured.GetInstruction(opcode, spec)?.Mnemonic);
		}
	}

	[Fact]
	public void OnlyExplicitlySelectedExtensionsAreActive()
	{
		var set = InstructionConfiguration.Parse("""
			{"instructions":["XOR",{"mnemonic":"MAX","opcode":5,"field":8,"ticks":7,
			 "inputs":["A","V"],"outputs":["A"]}]}
			""");
		Assert.Equal("XOR", set.GetInstruction(5, new FieldSpec(5)).Mnemonic);
		Assert.Equal(7, set["MAX"].TickCount);
		Assert.Null(set["FADD"]);
		Assert.Null(set["AND"]);
		Assert.Equal("ADD", set.GetInstruction(1, new FieldSpec(6)).Mnemonic);
		Assert.Null(InstructionSet.Instance["MAX"]);
		Assert.Null(InstructionSet.Instance["XOR"]);
	}

	[Theory]
	[InlineData("""{"instructions":["\uD800"]}""")]
	[InlineData("""{"instructions":[{"mnemonic":"MAX","opcode":5,"field":8,"ticks":1,"ticks":2,"inputs":[],"outputs":[]}]}""")]
	[InlineData("""{"instructions":[{"mnemonic":"MAX","opcode":5,"field":8,"ticks":1,"inputs":["V","V"],"outputs":[]}]}""")]
	[InlineData("null")]
	[InlineData("{}")]
	[InlineData("{")]
	[InlineData("""{"instructions":null}""")]
	[InlineData("""{"instructions":[],"instructions":["FIX"]}""")]
	[InlineData("""{"instructions":[],"unknown":true}""")]
	[InlineData("""{"instructions":["FIX",null]}""")]
	[InlineData("""{"instructions":["FIX","ADD"]}""")]
	[InlineData("""{"instructions":["FIX","FIX"]}""")]
	[InlineData("""{"instructions":["UNKNOWN"]}""")]
	[InlineData("""{"instructions":[{"mnemonic":"ADD"}]}""")]
	[InlineData("""{"instructions":[{"\uD800":1}]}""")]
	public void RejectsMalformedOrConflictingDocuments(string json)
		=> Assert.Throws<JsonException>(() => InstructionConfiguration.Parse(json));

	[Theory]
	[InlineData("ADD", 5, 8, "A", "A")]
	[InlineData("END", 5, 8, "A", "A")]
	[InlineData("FIX", 5, 8, "A", "A")]
	[InlineData("TEST", 1, 0, "A", "A")]
	[InlineData("TEST", 5, 3, "A", "A")]
	[InlineData("TEST", 5, 64, "A", "A")]
	[InlineData("TEST", 5, 8, "A", "V")]
	[InlineData("TEST", 5, 8, "A", "I")]
	[InlineData("TEST", 5, 8, "1", "A")]
	[InlineData("TEST", 5, 8, "A, V", "A")]
	[InlineData("TEST", 5, 8, "None", "A")]
	public void RejectsEntireCandidateIncludingValidFirstSelection(string mnemonic, int opcode, int field, string input, string output)
	{
		var json = $$"""
			{"instructions":["FLOT",{"mnemonic":"{{mnemonic}}","opcode":{{opcode}},"field":{{field}},
			 "ticks":1,"inputs":["{{input}}"],"outputs":["{{output}}"]}]}
			""";
		Assert.Throws<JsonException>(() => InstructionConfiguration.Parse(json));
	}
}
