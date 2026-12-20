using System.Linq;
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
		var close = ButtonNamed("_closeButton");
		var split = Assert.Single(dialog.Controls.OfType<SplitContainer>());
		Assert.Equal(new System.Drawing.Size(568, 405), dialog.ClientSize);
		Assert.Equal(new System.Drawing.Size(62, 23), edit.Size);
		Assert.Equal(108, split.Panel2.Height);
		Assert.Equal(8, dialog.ClientSize.Width - dialog.PointToClient(edit.PointToScreen(default)).X - edit.Width);
		split.SplitterDistance = 110;
		dialog.Size = dialog.MinimumSize;
		Application.DoEvents();
		Assert.True(draft.Height >= split.Panel1MinSize - 2);
		Assert.True(edit.Top >= 0);
		Assert.True(close.Bottom <= close.Parent.ClientSize.Height);
		int previous = edit.Top;
		foreach (var button in new[] { edit, load, export, close })
		{
			Assert.Equal(edit.Size, button.Size);
			Assert.Equal(previous, button.Top);
			Assert.True(button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width);
			previous = button.Bottom + 5;
		}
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
