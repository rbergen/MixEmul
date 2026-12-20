using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MixAssembler;
using MixLib.Modules;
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
		using var dialog = new InstructionSettingsForm(this.settings, new Configuration(), null) { ShowInTaskbar = false, Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var editor = Assert.Single(System.Linq.Enumerable.OfType<TextBox>(dialog.Controls));
		Assert.Equal("broken JSON", editor.Text);
		editor.Text = """{"instructions":[]}""";
		dialog.Close();
		Assert.Equal("broken JSON", this.settings.Read());
	});

	private void WriteModule(params string[] declarations)
		=> File.WriteAllLines(ModuleSettings.FloatingPointProgramFile,
			[.. declarations, "FIX NOP", "XOR NOP", "MAX CMPA [V]", " JGE EXIT", " LDA [V]", "EXIT HLT 0", " END 0"]);

	[Fact]
	public void OnlyEnabledModuleLoadingDiscoversComments()
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		WriteModule("* @INSTRUCTION XOR", "* @INSTRUCTION MAX 5 8 2 A,V A");
		using var first = this.settings.StartMachine(this.log.Add);
		Assert.Null(first.Memory.Instructions["MAX"]);
		Assert.Empty(this.settings.Discovered);
		using var next = this.settings.StartMachine(this.log.Add, discover: true);
		Assert.Equal(2, this.settings.Discovered.Count);
		Assert.NotNull(next.Memory.Instructions["MAX"]);
		var ordinary = Assembler.Assemble(["* @INSTRUCTION AND", " AND 0", " END 0"], next.Memory.Instructions);
		Assert.True(ordinary.Findings.ContainsErrors);
		Assert.Null(next.Memory.Instructions["AND"]);
	}

	[Fact]
	public Task DiscoveryPersistsSeparatelyAndReloadKeepsPendingJson() => UiThread.Run(() =>
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		WriteModule("* @INSTRUCTION XOR");
		using var machine = this.settings.StartMachine(this.log.Add);
		var configuration = new Configuration();
		using var dialog = new InstructionSettingsForm(this.settings, configuration,
			_ => this.settings.Reload(machine, this.log.Add, configuration.DiscoverInstructionComments, () => true))
			{ ShowInTaskbar = false, Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var discover = (CheckBox)dialog.Controls.Find("discoverInstructions", true).Single();
		var reload = (Button)dialog.Controls.Find("reloadExtensions", true).Single();
		var editor = dialog.Controls.OfType<TextBox>().Single();
		var choices = dialog.Controls.OfType<CheckedListBox>().Single();
		Assert.Same(discover.Parent, reload.Parent);
		Assert.False(choices.Visible);
		editor.Text = "unsaved draft";
		discover.Checked = true;
		configuration.Save(this.directory.FullName);
		Assert.True(Configuration.Load(this.directory.FullName).DiscoverInstructionComments);
		reload.PerformClick();
		Assert.True(choices.Visible);
		Assert.Single(choices.Items);
		Assert.NotNull(machine.Memory.Instructions["XOR"]);
		Assert.Equal("unsaved draft", editor.Text);

		discover.Checked = false;
		reload.PerformClick();
		Assert.False(choices.Visible);
		Assert.Null(machine.Memory.Instructions["XOR"]);
		Assert.Equal("unsaved draft", editor.Text);
		Assert.Equal("""{"instructions":["FIX"]}""", this.settings.Read());
	});

	[Fact]
	public Task PersistCheckedDeclarationsThenRestartWithJsonPriority() => UiThread.Run(() =>
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		WriteModule("* @INSTRUCTION XOR", "* @INSTRUCTION MAX 5 8 2 A,V A");
		using var first = this.settings.StartMachine(this.log.Add, discover: true);
		using var dialog = new InstructionSettingsForm(this.settings, new Configuration(), null) { ShowInTaskbar = false, Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var choices = Assert.Single(dialog.Controls.OfType<CheckedListBox>());
		choices.SetItemChecked(1, true);
		Assert.Single(dialog.Controls.OfType<Button>()).PerformClick();
		string pending = Assert.Single(dialog.Controls.OfType<TextBox>()).Text;
		Assert.Null(InstructionConfiguration.Parse(pending)["XOR"]);
		Assert.NotNull(InstructionConfiguration.Parse(pending)["MAX"]);
		Assert.Null(InstructionConfiguration.Parse(this.settings.Read())["MAX"]);
		this.settings.Save(pending);
		dialog.Close();
		using var next = this.settings.StartMachine(this.log.Add, discover: true);
		Assert.Equal("XOR", Assert.Single(this.settings.Discovered).Definition.Mnemonic);
		Assert.Contains(this.log, l => l.Severity == Severity.Warning && l.Message.Contains("JSON instruction MAX"));
		Assert.NotNull(next.Memory.Instructions["FIX"]);
		Assert.NotNull(next.Memory.Instructions["MAX"]);
	});

	[Fact]
	public void ReloadStartsFromFrozenJsonAndInvalidatesOnlyChangedMappings()
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		WriteModule("* @INSTRUCTION XOR");
		using var machine = this.settings.StartMachine(this.log.Add, discover: true);
		var original = machine.Memory.Instructions;
		var retained = machine.Memory[100];
		retained.LongValue = 71;
		this.settings.Save("""{"instructions":["XOR"]}""");
		Assert.True(this.settings.Reload(machine, this.log.Add, true, () => throw new InvalidOperationException()));
		Assert.Same(original, machine.Memory.Instructions);
		Assert.Equal(71, retained.LongValue);

		WriteModule("* @INSTRUCTION MAX 5 8 2 A,V A");
		Assert.False(this.settings.Reload(machine, this.log.Add, true, () => false));
		Assert.Same(original, machine.Memory.Instructions);
		Assert.Equal(71, retained.LongValue);
		Assert.True(this.settings.Reload(machine, this.log.Add, true, () => true));
		Assert.Equal(0, retained.LongValue);
		Assert.Same(machine.Memory.Instructions, retained.Instructions);
		Assert.Null(retained.Instructions["XOR"]);
		Assert.NotNull(retained.Instructions["FIX"]);
		Assert.NotNull(retained.Instructions["MAX"]);
		Assert.True(this.settings.Reload(machine, this.log.Add, false, () => true));
		Assert.Null(retained.Instructions["MAX"]);
		Assert.Empty(this.settings.Discovered);
	}

	[Theory]
	[InlineData("* @INSTRUCTION MISSING 5 8 1 - -")]
	[InlineData("* @INSTRUCTION MAX 5 8 1 V V")]
	[InlineData(" BADOP")]
	public void BadReloadKeepsCurrentMachineAndImage(string bad)
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		WriteModule("* @INSTRUCTION XOR");
		using var machine = this.settings.StartMachine(this.log.Add, discover: true);
		var symbols = machine.FloatingPointModule.Symbols;
		machine.Memory[100].LongValue = 42;
		WriteModule(bad);
		Assert.False(this.settings.Reload(machine, this.log.Add, true, () => true));
		Assert.Same(symbols, machine.FloatingPointModule.Symbols);
		Assert.NotNull(machine.Memory.Instructions["XOR"]);
		Assert.Equal(42, machine.Memory[100].LongValue);
		Assert.Equal("XOR", Assert.Single(this.settings.Discovered).Definition.Mnemonic);
	}

	[Fact]
	public void PersistedMaxRetainsEncodingAndExecutionAfterRemovingComment()
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		WriteModule("* @INSTRUCTION MAX 5 10 3 A,V A");
		using var first = this.settings.StartMachine(this.log.Add, discover: true);
		long word = RunMax(first);
		this.settings.Save(InstructionConfiguration.Append(this.settings.Read(), [Assert.Single(this.settings.Discovered).Definition]));
		WriteModule();
		using var next = this.settings.StartMachine(this.log.Add, discover: false);
		Assert.Equal(word, RunMax(next));
		Assert.Empty(this.settings.Discovered);

		static long RunMax(Mix machine)
		{
			var result = Assembler.Assemble([" MAX 200", " END 0"], machine.Memory.Instructions);
			Assert.True(machine.LoadInstructionInstances(result.Instances, result.Symbols));
			machine.Memory[200].LongValue = 9;
			machine.Registers.RA.LongValue = 3;
			for (int tick = 0; tick < 10 && machine.ProgramCounter == 0; tick++)
				machine.Tick();
			Assert.Equal(1, machine.ProgramCounter);
			Assert.Equal(9, machine.Registers.RA.LongValue);
			Assert.Equal(3, machine.TickCounter);
			return machine.Memory[0].LongValue;
		}
	}

	[Fact]
	public void InvalidStartupJsonCannotBeRecoveredByComments()
	{
		File.WriteAllText(this.settings.PathForSave, """{"instructions":["HLT"]}""");
		WriteModule("* @INSTRUCTION XOR");
		using var machine = this.settings.StartMachine(this.log.Add, discover: true);
		Assert.Null(machine.FloatingPointModule);
		Assert.Null(machine.Memory.Instructions["XOR"]);
		Assert.Empty(this.settings.Discovered);
	}

	[Fact]
	public void PausedCallCannotBeRebound()
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		WriteModule("* @INSTRUCTION MAX 5 10 1 A,V A");
		using var machine = this.settings.StartMachine(this.log.Add, discover: true);
		var result = Assembler.Assemble([" MAX 200", " END 0"], machine.Memory.Instructions);
		Assert.True(machine.LoadInstructionInstances(result.Instances, result.Symbols));
		machine.Tick();
		Assert.Equal(ModuleBase.RunMode.Module, machine.Mode);
		WriteModule();
		Assert.False(this.settings.Reload(machine, this.log.Add, true, () => throw new InvalidOperationException()));
		Assert.Equal(ModuleBase.RunMode.Module, machine.Mode);
		Assert.NotNull(machine.Memory.Instructions["MAX"]);
	}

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
