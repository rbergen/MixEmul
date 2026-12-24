using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MixAssembler;
using MixLib.Modules;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui;
using MixGui.Components;
using MixGui.Settings;
using MixLib;
using MixLib.Misc;
using MixLib.Modules.Settings;
using MixLib.Settings;
using Xunit;

namespace MixEmul.Tests;

[Collection("Runtime settings")]
public class InstructionSettingsTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("MixInstructions-");
	private readonly string originalModule = ModuleSettings.ExtensionProgramFile;
	private readonly InstructionSettings settings;
	private readonly List<LogLine> log = [];

	public InstructionSettingsTests()
	{
		this.settings = new InstructionSettings(this.directory.FullName);
		ModuleSettings.ExtensionProgramFile = Path.Combine(this.directory.FullName, "module.mixal");
		File.WriteAllLines(ModuleSettings.ExtensionProgramFile, ["FIX NOP", "XOR NOP", "EXIT HLT 0", " END 0"]);
	}

	public void Dispose()
	{
		ModuleSettings.ExtensionProgramFile = this.originalModule;
		this.directory.Delete(true);
	}

	private static T Find<T>(Control parent, string name) where T : Control
		=> Assert.IsAssignableFrom<T>(Assert.Single(parent.Controls.Find(name, true)));

	[System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SendMessageW(nint window, int message, nint key, nint flags);

	[Theory]
	[InlineData(1f)]
	[InlineData(1.3f)]
	public Task HelpShowsValidExamplesWithoutChangingCommentProcessing(float scale) => UiThread.Run(() =>
	{
		this.settings.Save("""{"instructions":[]}""");
		var configuration = new Configuration();
		using var dialog = new InstructionSettingsForm(this.settings, configuration, null) { Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var check = Find<CheckBox>(dialog, "discoverInstructions");
		var link = Find<LinkLabel>(dialog, "instructionCommentsHelp");
		using var font = new System.Drawing.Font(link.Font.FontFamily, link.Font.Size * scale);
		link.Font = font;
		dialog.Size = dialog.MinimumSize;
		Application.DoEvents();
		Assert.True(link.Right < Find<Button>(dialog, "reloadExtensions").Left);

		void ClickCaption(int x)
		{
			int point = (link.Height / 2 << 16) | x;
			SendMessageW(link.Handle, 0x0200, 0, point); // Move over the link before pressing.
			SendMessageW(link.Handle, 0x0201, 1, point);
			SendMessageW(link.Handle, 0x0202, 0, point);
		}
		Assert.Equal(check.Right, link.Left);
		Assert.Empty(check.Text);
		Assert.Equal("Process instruction comments", link.Text);
		Assert.Equal(link.Text, check.AccessibleName);
		Assert.Equal("instruction comments", link.Text.Substring(link.LinkArea.Start, link.LinkArea.Length));

		ClickCaption(link.Width / 8);
		Assert.True(check.Checked);
		Assert.True(configuration.DiscoverInstructionComments);
		bool before = check.Checked;
		string[] examples = [];
		dialog.BeginInvoke(() =>
		{
			var help = Application.OpenForms.OfType<InstructionCommentsHelp>().Single();
			examples = help.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<TextBox>()
				.Where(box => box.ReadOnly && !box.Text.Contains("mnemonic")).Select(box => box.Text).ToArray();
			help.Close();
		});
		ClickCaption(link.Width * 2 / 3);
		Assert.Equal(before, check.Checked);
		Assert.Equal(before, configuration.DiscoverInstructionComments);
		var parsed = new ModuleDeclarations(InstructionSet.CreateMain([]), examples, message => Assert.Fail(message));
		Assert.Equal(["XOR", "MAX"], parsed.Accepted.Select(d => d.Definition.Mnemonic));
	});

	[Theory]
	[InlineData("created")]
	[InlineData("changed")]
	[InlineData("deleted")]
	public void JsonSavePreservesExternalChanges(string scenario)
	{
		if (scenario != "created")
			this.settings.Save("""{"instructions":["FIX"]}""");
		var document = this.settings.OpenDocument();
		string original = document.Text;
		const string external = """{"instructions":["XOR"]}""";
		if (scenario == "deleted")
			File.Delete(this.settings.PathForSave);
		else
			File.WriteAllText(this.settings.PathForSave, external);
		Assert.ThrowsAny<IOException>(() => this.settings.Save(document, """{"instructions":[]}"""));
		Assert.Equal(original, document.Text);
		if (scenario == "deleted")
			Assert.False(File.Exists(this.settings.PathForSave));
		else
			Assert.Equal(external, this.settings.Read());
	}

	[Fact]
	public Task JsonCloseProtectsIncompleteEditsUntilUndone() => UiThread.Run(() =>
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		int prompts = 0;
		using var dialog = new InstructionSettingsForm(this.settings, new Configuration(), null,
			confirmDiscard: () => { prompts++; return false; }) { Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		Find<Button>(dialog, "editJson").PerformClick();
		var draft = Find<RichTextBox>(dialog, "jsonDraft");
		draft.SelectedText = "{";
		Application.DoEvents();
		dialog.Close();
		Assert.True(dialog.Visible);
		Assert.Equal(1, prompts);
		draft.Undo();
		dialog.Close();
		Assert.False(dialog.Visible);
		Assert.Equal(1, prompts);
	});

	[Fact]
	public Task EditorOpensTheLocalFileForRepairWithoutOverwritingIt() => UiThread.Run(() =>
	{
		File.WriteAllText(this.settings.PathForSave, "broken JSON");
		using var dialog = new InstructionSettingsForm(this.settings, new Configuration(), null, confirmDiscard: () => true) { ShowInTaskbar = false, Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var editor = Find<RichTextBox>(dialog, "jsonDraft");
		Assert.False(Find<Button>(dialog, "saveJson").Enabled);
		Assert.Single(Find<ListView>(dialog, "mFindingsListView").Items);
		Find<Button>(dialog, "editJson").PerformClick();
		Assert.Equal("broken JSON", editor.Text);
		editor.Text = """{"instructions":[]}""";
		dialog.Close();
		Assert.Equal("broken JSON", this.settings.Read());
	});

	[Fact]
	public Task LiveDiagnosticsFollowJsonWithoutMovingTheCaretOrEnablingSave() => UiThread.Run(() =>
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		using var dialog = new InstructionSettingsForm(this.settings, new Configuration(), null) { Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		Find<Button>(dialog, "editJson").PerformClick();
		var input = Find<RichTextBox>(dialog, "jsonDraft");
		var list = Find<ListView>(dialog, "mFindingsListView");
		input.Text = """{"instructions":["UNKNOWN"]}""";
		input.Select(2, 0);
		UiThread.WaitFor(() => list.Items.Count == 1);
		Assert.Equal(2, input.SelectionStart);
		list.Items[0].Selected = true;
		Assert.Equal("\"UNKNOWN\"", input.SelectedText);
		Assert.Equal(GuiSettings.GetColor(GuiSettings.ErrorText).ToArgb(), input.SelectionColor.ToArgb());
		input.SelectedText = "\"FIX\"";
		UiThread.WaitFor(() => list.Items.Count == 0);
		Assert.False(Find<Button>(dialog, "saveJson").Enabled);
		Assert.True(input.Visible);
	});

	[Fact]
	public Task PreviewValidatesFilesAndNavigatesMultipleErrors() => UiThread.Run(() =>
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		using var dialog = new InstructionSettingsForm(this.settings, new Configuration(), null) { ShowInTaskbar = false, Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var path = Find<TextBox>(dialog, "configurationPath");
		Assert.Equal(this.settings.PathForSave, path.Text);
		Assert.True(path.ReadOnly);
		Assert.Equal(BorderStyle.None, path.BorderStyle);
		path.SelectAll();
		Assert.Equal(path.Text, path.SelectedText);
		var source = Find<InstructionJsonView>(dialog, "jsonSource");
		var edit = Find<Button>(dialog, "editJson");
		edit.PerformClick();
		var draft = Find<RichTextBox>(dialog, "jsonDraft");
		Assert.Equal(0, draft.SelectionLength);
		Assert.Equal(0, draft.SelectionStart);
		edit.PerformClick();
		var reload = Find<Button>(dialog, "reloadExtensions");
		var open = Find<Button>(dialog, "openJson");
		Assert.Equal("&Reload", reload.Text);
		Assert.Equal(new System.Drawing.Size(62, 23), open.Size);
		Assert.Equal(open.Size, reload.Size);
		Assert.Equal(open.Size, edit.Size);
		Assert.Equal(open.PointToScreen(default).X, edit.PointToScreen(default).X);
		Assert.Equal(open.PointToScreen(default).Y + open.Height + 5, edit.PointToScreen(default).Y);
		Assert.True(open.PointToScreen(default).Y > reload.PointToScreen(default).Y + reload.Height);
		Assert.Equal(open.PointToScreen(default).X, reload.PointToScreen(default).X);
		Assert.StartsWith("{", source.Text);
		var list = Find<ListView>(dialog, "mFindingsListView");
		var save = Find<Button>(dialog, "saveJson");
		Assert.False(save.Enabled);
		Assert.Equal(open.PointToScreen(default).X, save.PointToScreen(default).X);
		dialog.ShowFile("other.json", """{"instructions":["FLOT"]}""");
		Assert.True(save.Enabled);
		dialog.ShowFile("import.json", """
			{
			  "instructions": [
			    "FIX",
			    "UNKNOWN",
			    "FIX",
			    {
			      "mnemonic": "TEST",
			      "opcode": 5,
			      "field": 8,
			      "ticks": 2,
			      "inputs": ["A"],
			      "outputs": ["V"]
			    }
			  ]
			}
			""");
		Assert.Equal("import.json", Find<TextBox>(dialog, "sourcePath").Text);
		Assert.False(save.Enabled);
		Assert.Equal(3, list.Items.Count);
		list.Items[2].Selected = true;
		Application.DoEvents();
		Assert.Equal("\"TEST\"", source.SelectedText);
		Assert.Equal("7", list.Items[2].SubItems[1].Text);
		Assert.True(source.SelectionFont.Underline);
		Assert.Equal(GuiSettings.GetColor(GuiSettings.ErrorText).ToArgb(), source.SelectionColor.ToArgb());
		edit.PerformClick();
		Assert.Equal("\"TEST\"", draft.SelectedText);
		Assert.Equal(GuiSettings.GetColor(GuiSettings.CommentFieldText).ToArgb(), draft.SelectionColor.ToArgb());
		Assert.Equal(3, list.Items.Count);
		list.Items[0].Selected = true;
		Assert.Equal("\"UNKNOWN\"", draft.SelectedText);
		list.Items[1].Selected = true;
		Assert.Equal("\"FIX\"", draft.SelectedText);
		draft.Text = """{"instructions":["FIX"]}""";
		Assert.False(save.Enabled);
		edit.PerformClick();
		Assert.False(save.Enabled);
		Assert.Empty(list.Items);
		int oldWidth = path.Width;
		var split = Find<SplitContainer>(dialog, "sourceSplit");
		Assert.Equal(80, split.Panel2.Height);
		Assert.Equal(0, edit.Top);
		var close = Find<Button>(dialog, "close");
		Assert.Equal(close.Parent.ClientSize.Height - 1, close.Bottom);
		split.SplitterDistance = 115;
		Assert.Equal(close.Parent.ClientSize.Height - 1, close.Bottom);
		Assert.Equal(0, edit.Top);
		Assert.Equal(open.PointToScreen(default).Y + open.Height + 5, edit.PointToScreen(default).Y);
		dialog.Size = dialog.MinimumSize;
		Application.DoEvents();
		Assert.True(path.Width < oldWidth);
		Assert.Equal(open.PointToScreen(default).X, reload.PointToScreen(default).X);
		Assert.True(Assert.IsType<NumberedSource>(source.Parent).Height >= split.Panel1MinSize - 28);
		Assert.True(save.Visible);
		dialog.ShowFile("invalid.json", "{\n  \"instructions\": [}");
		Assert.False(save.Enabled);
		Assert.Single(list.Items);
		Assert.Equal("2", list.Items[0].SubItems[1].Text);

	});

	private void WriteModule(params string[] declarations)
		=> File.WriteAllLines(ModuleSettings.ExtensionProgramFile,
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
	public Task DeclarationsFollowDraftConflictsAndCannotBeAddedTwice() => UiThread.Run(() =>
	{
		this.settings.Save("""{"instructions":["FIX"]}""");
		WriteModule("* @INSTRUCTION MAX 5 8 2 A,V A", "* @INSTRUCTION XOR");
		using var machine = this.settings.StartMachine(this.log.Add, discover: true);
		using var dialog = new InstructionSettingsForm(this.settings, new Configuration { DiscoverInstructionComments = true },
			null, confirmDiscard: () => true, saved: () => { }) { Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var choices = Find<CheckedListBox>(dialog, "declarations");
		var add = Find<Button>(dialog, "appendDeclarations");
		var save = Find<Button>(dialog, "saveJson");
		var draft = Find<RichTextBox>(dialog, "jsonDraft");
		string Status(int i) => choices.GetItemText(choices.Items[i]);
		choices.SetItemChecked(0, true);
		add.PerformClick();
		Assert.Contains("Already in JSON", Status(0));
		string added = draft.Text;
		choices.SetItemChecked(0, true);
		Assert.Empty(choices.CheckedItems);
		Assert.False(add.Enabled);
		save.PerformClick();
		Assert.Contains("Already in JSON", Status(0));
		choices.SetItemChecked(1, true);
		Assert.True(add.Enabled);
		choices.SetItemChecked(0, true);
		Assert.Single(choices.CheckedItems);
		Assert.Equal(added, draft.Text);
		dialog.ShowFile("changed.json", added.Replace("\"ticks\": 2", "\"ticks\": 3"));
		Assert.Contains("Conflict with JSON: tick count", Status(0));
		choices.SetItemChecked(0, true);
		Assert.False(choices.GetItemChecked(0));
		dialog.ShowFile("other.json", added.Replace("MAX", "OTHER"));
		Assert.Contains("opcode 5, field 8 used by OTHER", Status(0));
		Assert.Equal(2, machine.Memory.Instructions["MAX"].TickCount);
		dialog.ShowFile("invalid.json", "{");
		Assert.False(choices.Enabled);
		Assert.False(add.Enabled);
		dialog.ShowFile("empty.json", """{"instructions":[]}""");
		Assert.Equal("MAX   (line 1)", Status(0));
		Assert.Empty(choices.CheckedItems);
		choices.SetItemChecked(1, true);
		choices.SetItemChecked(0, true);
		Assert.True(add.Enabled);
		add.PerformClick();
		Assert.Contains("Already in JSON", Status(0));
		Assert.Contains("Already in JSON", Status(1));
		Assert.False(add.Enabled);
	});

	[Fact]
	public Task SavedCommentRemainsVisibleAfterRestartAndFollowsLiveEdits() => UiThread.Run(() =>
	{
		this.settings.Save("""{"instructions":["FIX","XOR"]}""");
		WriteModule("* @INSTRUCTION XOR");
		using var machine = this.settings.StartMachine(this.log.Add, discover: true);
		Assert.Empty(this.settings.Discovered);
		using var dialog = new InstructionSettingsForm(this.settings, new Configuration { DiscoverInstructionComments = true },
			null, confirmDiscard: () => true) { Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var choices = Find<CheckedListBox>(dialog, "declarations");
		var edit = Find<Button>(dialog, "editJson");
		Assert.Contains("Already in JSON", choices.GetItemText(Assert.Single(choices.Items)));
		choices.SetItemChecked(0, true);
		Assert.Empty(choices.CheckedItems);
		edit.PerformClick();
		Find<RichTextBox>(dialog, "jsonDraft").Text = """{"instructions":["FIX"]}""";
		var watch = System.Diagnostics.Stopwatch.StartNew();
		while (choices.GetItemText(choices.Items[0]).Contains("Already") && watch.ElapsedMilliseconds < 3000)
		{
			Application.DoEvents();
			System.Threading.Thread.Sleep(10);
		}
		Assert.Equal("XOR   (line 1)", choices.GetItemText(choices.Items[0]));
		Assert.False(choices.Enabled);
		edit.PerformClick();
		choices.SetItemChecked(0, true);
		Assert.True(Find<Button>(dialog, "appendDeclarations").Enabled);
		Assert.NotNull(machine.Memory.Instructions["XOR"]);
	});

	[Fact]
	public void StartupReportsEachConflictAndRejectsTheEntireConfiguration()
	{
		File.WriteAllText(this.settings.PathForSave, """{"instructions":["FIX","FIX","LDA"]}""");
		using var machine = this.settings.StartMachine(this.log.Add);
		Assert.Null(machine.ExtensionModule);
		Assert.Null(machine.Memory.Instructions["FIX"]);
		Assert.Contains(this.log, line => line.Message.Contains("Instruction 2: FIX is already defined."));
		Assert.Contains(this.log, line => line.Message.Contains("Instruction 3: LDA is a standard MIX instruction"));
	}

	[Fact]
	public Task SaveKeepsJsonOpenAndTracksSubsequentEdits() => UiThread.Run(() =>
	{
		this.settings.Save("""{"instructions":[]}""");
		using var dialog = new InstructionSettingsForm(this.settings, new Configuration(), null,
			confirmDiscard: () => throw new InvalidOperationException(), saved: () => { }) { Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var save = Find<Button>(dialog, "saveJson");
		var edit = Find<Button>(dialog, "editJson");
		dialog.ShowFile("import.json", """{"instructions":["FIX"]}""");
		save.PerformClick();
		Assert.True(dialog.Visible);
		Assert.Equal(DialogResult.None, dialog.DialogResult);
		Assert.False(save.Enabled);
		Assert.Equal(this.settings.PathForSave, Find<TextBox>(dialog, "sourcePath").Text);
		edit.PerformClick();
		Find<RichTextBox>(dialog, "jsonDraft").Text = """{"instructions":["FLOT"]}""";
		edit.PerformClick();
		Assert.True(save.Enabled);
		save.PerformClick();
		Assert.False(save.Enabled);
		Assert.Equal("""{"instructions":["FLOT"]}""", this.settings.Read());
		dialog.Close();
		Assert.False(dialog.Visible);
	});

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
		Find<Button>(dialog, "editJson").PerformClick();
		var editor = Find<RichTextBox>(dialog, "jsonDraft");
		var choices = Find<CheckedListBox>(dialog, "declarations");
		Assert.Same(discover.Parent.Parent, reload.Parent.Parent);
		Assert.IsType<GroupBox>(reload.Parent.Parent);
		Assert.IsType<GroupBox>(choices.Parent.Parent);
		Assert.IsType<GroupBox>(Find<Button>(dialog, "openJson").Parent.Parent);
		Assert.False(choices.Visible);
		editor.Text = "unsaved draft";
		discover.Checked = true;
		Assert.True(choices.Visible);
		Assert.Empty(choices.Items);
		var sections = Find<SplitContainer>(dialog, "instructionSections");
		sections.SplitterDistance = 180;
		dialog.Size = dialog.MinimumSize;
		Application.DoEvents();
		Assert.True(sections.Panel2.Height >= sections.Panel2MinSize);
		var close = Find<Button>(dialog, "close");
		Assert.True(close.PointToScreen(default).Y + close.Height <= dialog.Controls.OfType<StatusStrip>().Single().PointToScreen(default).Y);
		var modulePath = Find<TextBox>(dialog, "modulePath");
		Assert.True(modulePath.ReadOnly);
		Assert.Equal(ModuleSettings.ExtensionProgramFile, modulePath.Text);
		var status = Assert.Single(dialog.Controls.OfType<StatusStrip>()).Items[0];
		Assert.Equal("Reload module code to apply.", status.Text);
		configuration.Save(this.directory.FullName);
		Assert.True(Configuration.Load(this.directory.FullName).DiscoverInstructionComments);
		reload.PerformClick();
		Assert.True(choices.Visible);
		Assert.Single(choices.Items);
		Assert.NotNull(machine.Memory.Instructions["XOR"]);
		Assert.Equal("unsaved draft", editor.Text);

		discover.Checked = false;
		Assert.False(choices.Visible);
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
		using var dialog = new InstructionSettingsForm(this.settings, new Configuration { DiscoverInstructionComments = true }, null, confirmDiscard: () => true) { ShowInTaskbar = false, Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var choices = Find<CheckedListBox>(dialog, "declarations");
		choices.SetItemChecked(1, true);
		Find<Button>(dialog, "appendDeclarations").PerformClick();
		string pending = Find<RichTextBox>(dialog, "jsonDraft").Text;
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
		Assert.Equal(71, retained.LongValue);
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
		var symbols = machine.ExtensionModule.Symbols;
		machine.Memory[100].LongValue = 42;
		WriteModule(bad);
		Assert.False(this.settings.Reload(machine, this.log.Add, true, () => true));
		Assert.Same(symbols, machine.ExtensionModule.Symbols);
		Assert.NotNull(machine.Memory.Instructions["XOR"]);
		Assert.Equal(42, machine.Memory[100].LongValue);
		Assert.Equal("XOR", Assert.Single(this.settings.Discovered).Definition.Mnemonic);
	}

	[Theory]
	[InlineData(200)]
	[InlineData(256)]
	public void RestoringDefaultAfterUpgradeLoadsTheBundledModule(int words)
	{
		var path = this.directory.FullName;
		File.WriteAllText(Path.Combine(path, "config.json"), $$"""{"FloatingPointMemoryWordCount":{{words}}}""");
		ModuleSettings.ExtensionProgramFile = Path.Combine(AppContext.BaseDirectory, "extensions.mixal");
		var previous = MixLib.Device.Settings.DeviceSettings.DefaultDeviceFilesDirectory;
		try
		{
			var configuration = Configuration.Load(path);
			RuntimeSettings.Initialize(configuration, path);
			Assert.Equal(words, ModuleSettings.ExtensionMemoryWordCount);
			using var limited = this.settings.StartMachine(this.log.Add);
			Assert.Null(limited.ExtensionModule);
			Assert.NotNull(limited.Memory.Instructions["ADD"]);

			configuration.ExtensionMemoryWordCount = null;
			configuration.Save(path);
			RuntimeSettings.Initialize(Configuration.Load(path), path);
			using var restored = this.settings.StartMachine(this.log.Add);
			Assert.NotNull(restored.ExtensionModule);
			Assert.NotNull(restored.Memory.Instructions["FLOT"]);
		}
		finally
		{
			RuntimeSettings.Initialize(new Configuration(), previous);
		}
	}

	[Fact]
	public void BundledModuleLoadsWithTheShippedSelection()
	{
		ModuleSettings.ExtensionProgramFile = Path.Combine(AppContext.BaseDirectory, "extensions.mixal");
		Assert.Equal("extensions.mixal", ModuleSettings.ExtensionProgramFileDefault);
		using var machine = this.settings.StartMachine(this.log.Add);
		Assert.Null(machine.Memory.Instructions["FSQRT"]);
		Assert.NotNull(machine.ExtensionModule);
		Assert.Empty(this.settings.Discovered);
		foreach (string name in new[] { "FADD", "FSUB", "FMUL", "FDIV", "FLOT", "FIX", "FCMP" })
			Assert.NotNull(machine.Memory.Instructions[name]);
		foreach (string name in new[] { "AND", "OR", "XOR" })
			Assert.Null(machine.Memory.Instructions[name]);
	}

	[Fact]
	public void BundledSquareRootCanBeDiscoveredAndPersistedWithoutChangingTheCatalogue()
	{
		ModuleSettings.ExtensionProgramFile = Path.Combine(AppContext.BaseDirectory, "extensions.mixal");
		using var first = this.settings.StartMachine(this.log.Add, discover: true);
		var definition = Assert.Single(this.settings.Discovered).Definition;
		Assert.Equal("FSQRT", definition.Mnemonic);
		Assert.Equal((5, 8, 20), (definition.Opcode, definition.Field, definition.Ticks));
		Assert.Equal(ExtensionResource.A, definition.Inputs);
		Assert.Equal(ExtensionResource.A | ExtensionResource.OV, definition.Outputs);
		Run(first);
		var document = this.settings.OpenDocument();
		this.settings.Save(document, InstructionConfiguration.Append(document.Text, [definition]));
		using var next = this.settings.StartMachine(this.log.Add);
		Assert.Empty(this.settings.Discovered);
		Run(next);

		static void Run(Mix machine)
		{
			var result = Assembler.Assemble([" ENTA 144", " FLOT", " FSQRT", " FIX", " END 0"], machine.Memory.Instructions);
			Assert.True(machine.LoadInstructionInstances(result.Instances, result.Symbols));
			for (int i = 0; i < 500 && machine.ProgramCounter < 4; i++)
				machine.Tick();
			Assert.Equal(4, machine.ProgramCounter);
			Assert.Equal(12, machine.Registers.RA.LongValue);
			Assert.Equal(27, machine.TickCounter);
			Assert.False(machine.Registers.OverflowIndicator);
		}
	}

	private sealed class EntryBreakpoint : IBreakpointManager
	{
		public System.Collections.ICollection Breakpoints => new[] { 0 };
		public bool IsBreakpointSet(int address) => address == 0;
	}

	[Fact]
	public Task CustomOnlyWorkflowSurvivesPersistenceConflictsAndRepair() => UiThread.Run(() =>
	{
		const string declaration = "* @INSTRUCTION MAX 5 10 3 A,V A";
		string[] program = ["MAX CMPA [V]", " JGE EXIT", " LDA [V]", "EXIT HLT 0", " END 0"];
		this.settings.Save("""{"instructions":[]}""");
		File.WriteAllLines(ModuleSettings.ExtensionProgramFile, program);
		var config = new Configuration();
		using var machine = this.settings.StartMachine(this.log.Add);
		Assert.Null(machine.Memory.Instructions["MAX"]);
		Assert.Null(machine.Memory.Instructions["FADD"]);
		bool saved = false;
		using var dialog = new InstructionSettingsForm(this.settings, config,
			_ => this.settings.Reload(machine, this.log.Add, config.DiscoverInstructionComments, () => true),
			saved: () => saved = true) { Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		File.WriteAllLines(ModuleSettings.ExtensionProgramFile, [declaration, .. program]);
		Find<CheckBox>(dialog, "discoverInstructions").Checked = true;
		Find<Button>(dialog, "reloadExtensions").PerformClick();
		var choices = Find<CheckedListBox>(dialog, "declarations");
		Assert.Equal("MAX", Assert.Single(choices.Items.Cast<ModuleDeclaration>()).Definition.Mnemonic);
		CheckProfiledCall(machine);
		choices.SetItemChecked(0, true);
		Find<Button>(dialog, "appendDeclarations").PerformClick();
		Find<Button>(dialog, "saveJson").PerformClick();
		Assert.True(saved);
		dialog.Close();
		string persisted = this.settings.Read();
		Assert.NotNull(InstructionConfiguration.Parse(persisted)["MAX"]);

		// A conflicting comment must not change the persisted instruction's cost.
		File.WriteAllLines(ModuleSettings.ExtensionProgramFile, [declaration.Replace("3 A,V", "7 A,V"), .. program]);
		using var next = this.settings.StartMachine(this.log.Add, discover: true);
		Assert.Empty(this.settings.Discovered);
		Assert.Contains(this.log, line => line.Severity == Severity.Warning && line.Message.Contains("JSON instruction MAX"));
		CheckProfiledCall(next);

		File.WriteAllText(this.settings.PathForSave, """{"instructions":["HLT"]}""");
		using var disabled = this.settings.StartMachine(this.log.Add, discover: true);
		Assert.Null(disabled.ExtensionModule);
		Assert.NotNull(disabled.Memory.Instructions["HLT"]);
		this.settings.Save(this.settings.OpenDocument(), persisted);
		Assert.Null(disabled.Memory.Instructions["MAX"]);
		File.WriteAllLines(ModuleSettings.ExtensionProgramFile, program);
		using var repaired = this.settings.StartMachine(this.log.Add);
		CheckProfiledCall(repaired);
	});

	private static void CheckProfiledCall(Mix machine)
	{
		var module = machine.ExtensionModule;
		Assert.NotNull(module);
		Assert.Equal("Extensions", module.ModuleName);
		Assert.Null(machine.Memory.Instructions["FADD"]);
		var result = new ProgramLoader(_ => { }, machine.Memory.Instructions).AssembleSource([" MAX 200", " END 0"]);
		Assert.True(machine.LoadInstructionInstances(result.Instances, result.Symbols));
		machine.Memory[200].LongValue = 9;
		machine.Registers.RA.LongValue = 3;
		machine.Registers.RX.LongValue = 41;
		module.BreakpointManager = new EntryBreakpoint();
		bool profiling = ExecutionSettings.ProfilingEnabled;
		try
		{
			ExecutionSettings.ProfilingEnabled = true;
			for (int i = 0; i < 3; i++)
				machine.Tick();
			Assert.Equal(ModuleBase.RunStatus.BreakpointReached, machine.Status);
			Assert.Equal(ModuleBase.RunMode.Module, machine.Mode);
			Assert.Equal(0, module.Memory[0].ProfilingExecutionCount);
			Assert.Equal(0, machine.Memory[0].ProfilingExecutionCount);
			for (int i = 0; i < 8 && machine.ProgramCounter == 0; i++)
				machine.Tick();
			Assert.Equal(1, machine.ProgramCounter);
			Assert.Equal(9, machine.Registers.RA.LongValue);
			Assert.Equal(41, machine.Registers.RX.LongValue);
			Assert.Equal(3, machine.TickCounter);
			Assert.Equal(3, machine.Memory[0].ProfilingTickCount);
			Assert.Equal(1, machine.Memory[0].ProfilingExecutionCount);
			Assert.Equal(1, module.Memory[0].ProfilingExecutionCount);
			Assert.Equal(2, module.Memory[0].ProfilingTickCount);
			machine.ResetProfilingCounts();
			Assert.Equal(0, machine.Memory[0].ProfilingTickCount);
			Assert.Equal(0, module.Memory[0].ProfilingExecutionCount);
		}
		finally
		{
			ExecutionSettings.ProfilingEnabled = profiling;
		}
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
		Assert.Null(machine.ExtensionModule);
		Assert.Null(machine.Memory.Instructions["XOR"]);
		Assert.Empty(this.settings.Discovered);
	}

	[Fact]
	public void ReloadReinterpretsExistingProgramAndSearchWithoutChangingMachineState()
	{
		this.settings.Save("""{"instructions":[]}""");
		WriteModule("* @INSTRUCTION MAX 5 10 3 A,V A");
		using var machine = this.settings.StartMachine(this.log.Add, discover: true);
		var program = Assembler.Assemble([" NOP", " MAX 200", " END 0"], machine.Memory.Instructions);
		Assert.True(machine.LoadInstructionInstances(program.Instances, program.Symbols));
		machine.Tick();
		Assert.Equal(1, machine.ProgramCounter);
		machine.Registers.RA.LongValue = 73;
		var word = machine.Memory[1];
		var value = word.LongValue;
		var ticks = machine.TickCounter;
		var search = new MixLib.Type.SearchParameters { SearchFields = MixLib.Type.FieldTypes.Instruction, SearchText = "MAX" };
		Assert.Equal(1, machine.Memory.FindMatch(search).WordIndex);
		Assert.True(this.settings.Reload(machine, this.log.Add, false, () => true));
		Assert.Equal(value, word.LongValue);
		Assert.Null(word.Instructions.Decode(word));
		Assert.Null(machine.Memory.FindMatch(search));
		Assert.Equal(73, machine.Registers.RA.LongValue);
		Assert.Equal(1, machine.ProgramCounter);
		Assert.Equal(ticks, machine.TickCounter);
		Assert.True(this.settings.Reload(machine, this.log.Add, true, () => true));
		Assert.Equal(1, machine.Memory.FindMatch(search).WordIndex);

		machine.Tick();
		WriteModule("* @INSTRUCTION MAX 5 10 1 A,V A");
		Assert.True(this.settings.Reload(machine, this.log.Add, true, () => true));
		machine.Tick();
		Assert.Equal(ModuleBase.RunMode.Module, machine.Mode);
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
		Assert.NotNull(current.ExtensionModule);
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
		Assert.Null(machine.ExtensionModule);
		Assert.Null(machine.Memory.Instructions["FIX"]);
		Assert.NotNull(machine.Memory.Instructions["HLT"]);
		Assert.NotEmpty(this.log);
		Assert.Equal(json, this.settings.Read());
	}
}
