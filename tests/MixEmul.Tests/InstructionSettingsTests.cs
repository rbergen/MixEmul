using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixGui.Settings;
using MixLib;
using MixLib.Misc;
using MixLib.Modules.Settings;
using Xunit;

namespace MixEmul.Tests;

[Collection("Runtime settings")]
public class InstructionSettingsTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("MixInstructions-");
	private readonly string originalModule = ModuleSettings.FloatingPointProgramFile;
	private readonly InstructionSettings settings;
	private readonly List<LogLine> log = [];

	public InstructionSettingsTests()
	{
		this.settings = new InstructionSettings(this.directory.FullName);
		ModuleSettings.FloatingPointProgramFile = Path.Combine(this.directory.FullName, "module.mixal");
		File.WriteAllLines(ModuleSettings.FloatingPointProgramFile, ["FIX NOP", "XOR NOP", "EXIT HLT 0", " END 0"]);
	}

	public void Dispose()
	{
		ModuleSettings.FloatingPointProgramFile = this.originalModule;
		this.directory.Delete(true);
	}

	[Fact]
	public Task EditorOpensTheLocalFileForRepairWithoutOverwritingIt() => UiThread.Run(() =>
	{
		File.WriteAllText(this.settings.PathForSave, "broken JSON");
		using var dialog = new InstructionSettingsForm(this.settings) { ShowInTaskbar = false, Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var editor = Assert.Single(System.Linq.Enumerable.OfType<TextBox>(dialog.Controls));
		Assert.Equal("broken JSON", editor.Text);
		editor.Text = """{"instructions":[]}""";
		dialog.Close();
		Assert.Equal("broken JSON", this.settings.Read());
	});

	[Fact]
	public void ChangesBecomeActiveOnlyOnNextStartup()
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		using var current = this.settings.StartMachine(this.log.Add);
		Assert.NotNull(current.FloatingPointModule);
		this.settings.Save("""{"instructions":["XOR"]}""");
		current.Reset();
		Assert.NotNull(current.Memory.Instructions["FIX"]);
		Assert.Null(current.Memory.Instructions["XOR"]);
		using var next = this.settings.StartMachine(this.log.Add);
		Assert.Null(next.Memory.Instructions["FIX"]);
		Assert.NotNull(next.Memory.Instructions["XOR"]);
		Assert.Empty(this.log);
	}

	[Fact]
	public void InvalidSavePreservesFileAndLiveMachine()
	{
		string original = """{"instructions":["FIX"]}""";
		this.settings.Save(original);
		using var current = this.settings.StartMachine(this.log.Add);
		Assert.Throws<JsonException>(() => this.settings.Save("""{"instructions":["XOR","HLT"]}"""));
		Assert.Equal(original, this.settings.Read());
		Assert.NotNull(current.Memory.Instructions["FIX"]);
		Assert.Null(current.Memory.Instructions["XOR"]);
	}

	[Theory]
	[InlineData("""{"instructions":["FIX","FLOT"]}""")]
	[InlineData("""{"instructions":["FIX","HLT"]}""")]
	[InlineData("""{"instructions":["FIX",{"mnemonic":"HLT","opcode":5,"field":8,"ticks":2,"inputs":[],"outputs":[]}]}""")]
	[InlineData("not JSON")]
	public void InvalidStartupActivatesOnlyStandardMix(string json)
	{
		File.WriteAllText(this.settings.PathForSave, json);
		using var machine = this.settings.StartMachine(this.log.Add);
		Assert.Null(machine.FloatingPointModule);
		Assert.Null(machine.Memory.Instructions["FIX"]);
		Assert.NotNull(machine.Memory.Instructions["HLT"]);
		Assert.NotEmpty(this.log);
		Assert.Equal(json, this.settings.Read());
	}
}
