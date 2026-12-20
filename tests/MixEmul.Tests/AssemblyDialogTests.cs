using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui;
using MixGui.Components;
using MixGui.Settings;
using MixLib;
using Xunit;

namespace MixEmul.Tests;

[Collection("Runtime settings")]
public class AssemblyDialogTests : IDisposable
{
	private readonly string path = Path.GetTempFileName();
	public void Dispose() => File.Delete(this.path);

	[Fact]
	public Task ParseReplacesTheProgramAndInvalidatesStaleActions() => UiThread.Run(() =>
	{
		var loader = new ProgramLoader(_ => { }, InstructionSet.CreateMain([]));
		int prompts = 0;
		using var dialog = new SourceAndFindingsForm(file =>
		{
			Assert.Equal(this.path, file);
			prompts++;
			return false;
		}) { Opacity = 0 };
		string[] original = ["* My comment  ", "", " ORIG 17", "VALUE   CON   42", " END 17"];
		File.WriteAllText(this.path, string.Join("\r\n", original));
		dialog.SetSource(loader.ReadProgram(this.path), loader);
		dialog.Show();
		Application.DoEvents();

		Button ButtonNamed(string name) => Assert.IsType<Button>(Assert.Single(dialog.Controls.Find(name, true)));
		var edit = ButtonNamed("_editButton");
		var load = ButtonNamed("_loadButton");
		var export = ButtonNamed("_exportButton");
		var draft = Assert.Single(dialog.Controls.Find("assemblyDraft", true)) as RichTextBox;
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

		draft.Lines = [" ORIG 17", "FOO\t  fadd 0", "   BADOP 2", " END 17"];
		edit.PerformClick();
		Assert.False(draft.Visible);
		Assert.True(dialog.Result.Findings.ContainsErrors);
		Assert.False(load.Enabled);
		Assert.False(export.Enabled);
		edit.PerformClick();
		Assert.Equal(0, prompts);
		Assert.Equal("fadd", draft.SelectedText);
		Assert.Equal(GuiSettings.GetColor(GuiSettings.OpFieldText).ToArgb(), draft.SelectionColor.ToArgb());
		var list = Assert.IsType<ListView>(Assert.Single(dialog.Controls.Find("mFindingsListView", true)));
		Assert.Equal(2, list.Items.Count);
		list.Items[1].Selected = true;
		Assert.Equal("BADOP", draft.SelectedText);
		draft.Lines = ["LABEL   lda\t  1,70-missing", " END 0"];
		edit.PerformClick();
		edit.PerformClick();
		Assert.Equal("missing", draft.SelectedText);
		Assert.Equal(0, prompts);
		draft.Text = "X";
		list.Items[0].Selected = false;
		list.Items[0].Selected = true;
		Assert.Equal("X", draft.Text);

		draft.Lines = [" ORIG 17", "NEW CON 99", " END 17"];
		edit.PerformClick();
		Assert.True(load.Enabled);
		Assert.True(export.Enabled);
		Assert.Equal(1, prompts);
		Assert.Equal(original, File.ReadAllLines(this.path));
		using var machine = Mix.CreateSynchronous();
		Assert.True(loader.Load(machine, dialog.Result, "draft"));
		Assert.Equal(99, machine.FullMemory[17].LongValue);

		edit.PerformClick();
		draft.Clear();
		dialog.Hide();
		File.WriteAllText(this.path, string.Join("\r\n", original));
		dialog.SetSource(loader.ReadProgram(this.path), loader);
		dialog.Show();
		Assert.False(draft.Visible);
		Assert.True(load.Enabled);
		edit.PerformClick();
		Assert.Equal(original, draft.Lines);
	});

	[Fact]
	public Task SuccessfulEditsOfferToSaveOncePerChange() => UiThread.Run(() =>
	{
		File.WriteAllText(this.path, " CON 42\n END 0\n", Encoding.UTF8);
		var loader = new ProgramLoader(_ => { });
		int prompts = 0;
		using var dialog = new SourceAndFindingsForm(_ => { prompts++; return true; }) { Opacity = 0 };
		dialog.SetSource(loader.ReadProgram(this.path), loader);
		dialog.Show();
		var edit = Assert.IsType<Button>(Assert.Single(dialog.Controls.Find("_editButton", true)));
		var draft = Assert.IsAssignableFrom<RichTextBox>(Assert.Single(dialog.Controls.Find("assemblyDraft", true)));
		edit.PerformClick();
		edit.PerformClick();
		Assert.Equal(0, prompts);
		edit.PerformClick();
		draft.Text = draft.Text.Replace("42", "99");
		edit.PerformClick();
		Assert.Equal(1, prompts);
		Assert.Equal(" CON 99\n END 0\n", File.ReadAllText(this.path));
		Assert.True(File.ReadAllBytes(this.path).AsSpan().StartsWith(Encoding.UTF8.Preamble));
		edit.PerformClick();
		edit.PerformClick();
		Assert.Equal(1, prompts);
		edit.PerformClick();
		draft.Text = draft.Text.Replace("99", "12");
		edit.PerformClick();
		Assert.Equal(2, prompts);
		Assert.Equal(" CON 12\n END 0\n", File.ReadAllText(this.path));
	});

	[Fact]
	public void ChangedFileIsPreservedAndDraftRemainsUnsaved()
	{
		File.WriteAllText(this.path, " END 0");
		var source = new MixalSource(this.path);
		File.WriteAllText(this.path, "* external edit");
		Assert.Throws<IOException>(() => source.Save(" END 1"));
		Assert.Equal("* external edit", File.ReadAllText(this.path));
		Assert.Equal(" END 0", source.Text);
	}
}
