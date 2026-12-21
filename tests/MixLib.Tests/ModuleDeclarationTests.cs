using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace MixLib.Tests;

public class ModuleDeclarationTests
{
	[Fact]
	public void FirstClaimWinsAndPredefinedSelectionsOverrideOnlyTheirOwnFallback()
	{
		var warnings = new List<string>();
		var result = new ModuleDeclarations(InstructionSet.CreateMain(["FIX"]),
		[
			"* @INSTRUCTION FIX", "* @INSTRUCTION FADD", "* @INSTRUCTION ADD 5 10 2 A A",
			"* @INSTRUCTION MAX 5 8 2 A,V A", "* @INSTRUCTION MAX 5 10 2 - -",
			"* @INSTRUCTION OTHER 5 8 3 - -", "* @INSTRUCTION MASK 5 3 2 - -",
			"* @INSTRUCTION FADD", "* @INSTRUCTION BAD 1 5 2 A A", "* @INSTRUCTION XOR 5 8 5 A A",
			"* @INSTRUCTION HLT", "* @INSTRUCTION MAX", "* @INSTRUCTION TEST 5 10 1 - -"
		], warnings.Add);
		Assert.Equal(new[] { "FADD", "MAX", "TEST" }, result.Accepted.Select(d => d.Definition.Mnemonic));
		Assert.Equal(10, warnings.Count);
		Assert.Contains("JSON instruction FIX", warnings[0]);
		Assert.Contains("MAX on line 4", warnings[3]);
		Assert.Equal(2, result.Instructions["MAX"].TickCount);
		Assert.Null(result.Instructions["XOR"]);
		Assert.Null(result.Instructions["MASK"]);
	}

	[Theory]
	[InlineData("UNKNOWN")]
	[InlineData("TEST 5 8 1 A")]
	[InlineData("TEST 5 64 1 A A")]
	[InlineData("TEST 5 8 0 A A")]
	[InlineData("TEST 5 8 1 A,A A")]
	[InlineData("TEST 5 8 1 BAD A")]
	[InlineData("TEST 5 8 1 - V")]
	[InlineData("TEST 5 8 1 A I")]
	[InlineData("TEST 5 8 1 A A extra")]
	public void MalformedDeclarationsIdentifySourceLine(string declaration)
	{
		var error = Assert.Throws<FormatException>(() => new ModuleDeclarations(InstructionSet.Instance,
			["* @INSTRUCTION XOR", "* @INSTRUCTION " + declaration], _ => { }));
		Assert.Contains("Line 2", error.Message);
		Assert.Null(InstructionSet.Instance["XOR"]);
	}

	[Fact]
	public void DraftComparisonPreservesCommentOrderWhenRemovingAnExistingDefinition()
	{
		var startup = InstructionConfiguration.Parse("""
			{"instructions":[{"mnemonic":"MAX","opcode":5,"field":8,"ticks":2,"inputs":[],"outputs":[]}]}
			""");
		var module = new ModuleDeclarations(startup,
			["* @INSTRUCTION MAX 5 8 2 - -", "* @INSTRUCTION OTHER 5 8 3 - -"], _ => { });
		Assert.Empty(module.Accepted);
		Assert.Equal(2, module.Identified.Count);
		var saved = module.Compare(startup);
		Assert.Equal(ExtensionIssue.Duplicate, saved[module.Identified[0]].Issue);
		Assert.Equal(ExtensionIssue.EncodingConflict, saved[module.Identified[1]].Issue);
		var draft = InstructionSet.CreateMain([]);
		var conflict = Assert.Single(module.Compare(draft));
		Assert.Equal("OTHER", conflict.Key.Definition.Mnemonic);
		Assert.Equal(1, conflict.Value.EarlierLine);
		Assert.Null(draft["MAX"]);
		Assert.Same(startup, module.Instructions);
	}

	[Fact]
	public void JsonPreservesExistingRecordsAndRoundTripsResourceLists()
	{
		const string json = """
			{"instructions":["FIX",{"mnemonic":"OLD","opcode":5,"field":12,"ticks":3,"inputs":[],"outputs":["OV"]}]}
			""";
		var startup = InstructionConfiguration.Parse(json);
		var result = new ModuleDeclarations(startup,
			["* @INSTRUCTION XOR", "* @INSTRUCTION NEW 5 10 1 V,I,I3,A A,X,CI", "* @INSTRUCTION EMPTY 5 11 2 - -"], _ => { });
		string saved = InstructionConfiguration.Append(json, result.Accepted.Select(d => d.Definition));
		using var file = JsonDocument.Parse(saved);
		var records = file.RootElement.GetProperty("instructions");
		Assert.Equal("FIX", records[0].GetString());
		Assert.Equal("OLD", records[1].GetProperty("mnemonic").GetString());
		Assert.Equal("XOR", records[2].GetString());
		Assert.Equal("NEW", records[3].GetProperty("mnemonic").GetString());
		Assert.Equal(0, records[4].GetProperty("inputs").GetArrayLength());
		Assert.True(result.Instructions.HasSameExtensions(InstructionConfiguration.Parse(saved)));
		Assert.Throws<JsonException>(() => InstructionConfiguration.Append(saved, [result.Accepted[0].Definition]));
	}
}
