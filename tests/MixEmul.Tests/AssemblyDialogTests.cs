using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui;
using MixGui.Components;
using MixLib;
using Xunit;

namespace MixEmul.Tests;

[Collection("Runtime settings")]
public class AssemblyDialogTests
{
	[Fact]
	public Task ParseReplacesTheProgramAndInvalidatesStaleActions() => UiThread.Run(() =>
	{
		var loader = new ProgramLoader(_ => { }, InstructionSet.CreateMain([]));
		using var dialog = new SourceAndFindingsForm { Opacity = 0 };
		string[] original = ["* My comment  ", "", " ORIG 17", "VALUE   CON   42", " END 17"];
		dialog.SetSource(original, loader);
		dialog.Show();
		Application.DoEvents();

		Button ButtonNamed(string name) => Assert.IsType<Button>(Assert.Single(dialog.Controls.Find(name, true)));
		var edit = ButtonNamed("_editButton");
		var load = ButtonNamed("_loadButton");
		var export = ButtonNamed("_exportButton");
		var draft = Assert.Single(dialog.Controls.Find("assemblyDraft", true)) as TextBox;
		Assert.True(load.Enabled);
		edit.PerformClick();
		Assert.True(draft.Visible);
		Assert.Equal(original, draft.Lines);
		Assert.Null(dialog.Result);
		Assert.False(load.Enabled);
		Assert.False(export.Enabled);

		draft.Lines = [" ORIG 17", " FADD 0", " END 17"];
		edit.PerformClick();
		Assert.False(draft.Visible);
		Assert.True(dialog.Result.Findings.ContainsErrors);
		Assert.False(load.Enabled);
		Assert.False(export.Enabled);
		edit.PerformClick();
		Assert.Equal(draft.GetFirstCharIndexFromLine(1), draft.SelectionStart);

		draft.Lines = [" ORIG 17", "NEW CON 99", " END 17"];
		edit.PerformClick();
		Assert.True(load.Enabled);
		Assert.True(export.Enabled);
		using var machine = Mix.CreateSynchronous();
		Assert.True(loader.Load(machine, dialog.Result, "draft"));
		Assert.Equal(99, machine.FullMemory[17].LongValue);

		edit.PerformClick();
		draft.Clear();
		dialog.Hide();
		dialog.SetSource(original, loader);
		dialog.Show();
		Assert.False(draft.Visible);
		Assert.True(load.Enabled);
		edit.PerformClick();
		Assert.Equal(original, draft.Lines);
	});
}
