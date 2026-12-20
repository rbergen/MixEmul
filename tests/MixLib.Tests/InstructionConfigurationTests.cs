using System;
using System.IO;
using System.Text.Json;
using MixLib.Type;

namespace MixLib.Tests;

public class InstructionConfigurationTests
{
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
