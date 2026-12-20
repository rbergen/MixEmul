using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui;
using MixGui.Components;
using MixGui.Settings;
using Xunit;

namespace MixEmul.Tests;

[Collection("Runtime settings")]
public class PreviewEditingTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("MixPreview-");
	public void Dispose() => this.directory.Delete(true);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SendMessageW(nint window, int message, nint key, nint flags);

	private static T Find<T>(Control parent, string name) where T : Control
		=> Assert.IsAssignableFrom<T>(Assert.Single(parent.Controls.Find(name, true)));

	[Fact]
	public Task TypingInAlignedMixalMapsSelectionAndPreservesScroll() => UiThread.Run(() =>
	{
		string path = Path.Combine(this.directory.FullName, "program.mixal");
		string text = string.Concat(Enumerable.Repeat("* comment\n", 70)) + "Label\t  lda   123 note\n END 0\n" + string.Concat(Enumerable.Repeat("* after\n", 50));
		File.WriteAllText(path, text);
		using var dialog = new SourceAndFindingsForm { Opacity = 0 };
		dialog.SetSource(new SourceDocument(path), new ProgramLoader(_ => { }));
		dialog.Show();
		Application.DoEvents();
		var view = Find<RichTextBox>(dialog, "mSourceBox");
		var draft = Find<RichTextBox>(dialog, "assemblyDraft");
		view.Select(view.GetFirstCharIndexFromLine(78), 0);
		view.ScrollToCaret();
		view.Select(view.Text.IndexOf("123", StringComparison.Ordinal), 3);
		Application.DoEvents();
		int first = FirstLine(view);
		Assert.True(first > 0);
		SendMessageW(view.Handle, 0x0102, '9', 1);
		Application.DoEvents();
		Assert.True(draft.Visible);
		Assert.Equal(text.Replace("123", "9"), draft.Text);
		Assert.Equal(text.IndexOf("123", StringComparison.Ordinal) + 1, draft.SelectionStart);
		Assert.Equal(first, FirstLine(draft));
		Assert.False(Find<Button>(dialog, "_loadButton").Enabled);
		Assert.True(Find<Button>(dialog, "saveSource").Enabled);
		draft.Undo();
		Assert.Equal(text, draft.Text);
	});

	[Theory]
	[InlineData(" LDA 5\n END 0", "LDA", 1, " LxDA 5\n END 0")]
	[InlineData(" LDA 5\n END 0", "LDA", -2, " xLDA 5\n END 0")]
	[InlineData("label\n END 0", "LABEL", 9, "labelx\n END 0")]
	[InlineData("* comment\n END 0", "comment", 3, "* comxment\n END 0")]
	public Task MixalMapsTheCaretWithoutUsingTheSelectedDiagnostic(string text, string field, int offset, string expected) => UiThread.Run(() =>
	{
		string path = Path.Combine(this.directory.FullName, "program.mixal");
		File.WriteAllText(path, text);
		using var dialog = new SourceAndFindingsForm { Opacity = 0 };
		dialog.SetSource(new SourceDocument(path), new ProgramLoader(_ => { }));
		dialog.Show();
		Application.DoEvents();
		var view = Find<RichTextBox>(dialog, "mSourceBox");
		view.Select(view.Text.IndexOf(field, StringComparison.Ordinal) + offset, 0);
		SendMessageW(view.Handle, 0x0102, 'x', 1);
		Assert.Equal(expected, Find<RichTextBox>(dialog, "assemblyDraft").Text);
	});

	[Fact]
	public Task ClearMapsBothEndsOfAMultilineSelection() => UiThread.Run(() =>
	{
		string path = Path.Combine(this.directory.FullName, "program.mixal");
		File.WriteAllText(path, "  lda 123\nTWO   sta  456\n END 0\n");
		using var dialog = new SourceAndFindingsForm { Opacity = 0 };
		dialog.SetSource(new SourceDocument(path), new ProgramLoader(_ => { }));
		dialog.Show();
		Application.DoEvents();
		var view = Find<RichTextBox>(dialog, "mSourceBox");
		int start = view.Text.IndexOf("123", StringComparison.Ordinal);
		view.Select(start, view.Text.IndexOf("456", StringComparison.Ordinal) - start);
		SendMessageW(view.Handle, 0x0303, 0, 0);
		Assert.Equal("  lda 456\n END 0\n", Find<RichTextBox>(dialog, "assemblyDraft").Text);
	});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task ParseKeepsBothScrollAxesEvenWithAnErrorAtTheTop(bool json) => UiThread.Run(() =>
	{
		var settings = new InstructionSettings(this.directory.FullName);
		settings.Save("""{"instructions":["FIX"]}""");
		using Form dialog = json
			? new InstructionSettingsForm(settings, new Configuration(), null)
			: new SourceAndFindingsForm();
		if (dialog is SourceAndFindingsForm assembly)
			assembly.StartProgram(new ProgramLoader(_ => { }));
		dialog.Opacity = 0;
		dialog.Show();
		Application.DoEvents();
		var edit = Find<Button>(dialog, json ? "editJson" : "_editButton");
		if (json)
			edit.PerformClick();
		var draft = Find<RichTextBox>(dialog, json ? "jsonDraft" : "assemblyDraft");
		var view = Find<RichTextBox>(dialog, json ? "jsonSource" : "mSourceBox");
		string longLine = new string('A', 180);
		draft.Text = json
			? "{\n\"instructions\":[\"UNKNOWN\",\n" + string.Concat(Enumerable.Repeat("\"" + longLine + "\",\n", 90)) + "\"FIX\"]}"
			: " INVALID 0\n" + string.Concat(Enumerable.Repeat("* " + longLine + "\n", 90)) + " END 0";
		draft.Select(draft.GetFirstCharIndexFromLine(50) + 145, 0);
		draft.ScrollToCaret();
		Application.DoEvents();
		var scroll = SourcePreview.GetScrollPosition(draft);
		Assert.True(scroll.X > 0 && scroll.Y > 0);
		edit.PerformClick();
		Application.DoEvents();
		Assert.True(view.Visible);
		Assert.Equal(scroll, SourcePreview.GetScrollPosition(view));
	});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task ParseAndEditKeepTheSelectedOperand(bool json) => UiThread.Run(() =>
	{
		var settings = new InstructionSettings(this.directory.FullName);
		settings.Save("""{"instructions":["FIX"]}""");
		using Form dialog = json
			? new InstructionSettingsForm(settings, new Configuration(), null)
			: new SourceAndFindingsForm();
		if (dialog is SourceAndFindingsForm assembly)
		{
			string path = Path.Combine(this.directory.FullName, "program.mixal");
			File.WriteAllText(path, "* first\n  LDA   123\n END 0");
			assembly.SetSource(new SourceDocument(path), new ProgramLoader(_ => { }));
		}
		dialog.Opacity = 0;
		dialog.Show();
		Application.DoEvents();
		var edit = Find<Button>(dialog, json ? "editJson" : "_editButton");
		var draft = Find<RichTextBox>(dialog, json ? "jsonDraft" : "assemblyDraft");
		var view = Find<RichTextBox>(dialog, json ? "jsonSource" : "mSourceBox");
		edit.PerformClick();
		Assert.Equal("Confirm", edit.Text.Replace("&", ""));
		string operand = json ? "FIX" : "123";
		draft.Select(draft.Text.IndexOf(operand, StringComparison.Ordinal), 3);
		edit.PerformClick();
		Assert.Equal(operand, view.SelectedText);
		edit.PerformClick();
		Assert.Equal(operand, draft.SelectedText);
	});

	private sealed class CommandPreview : SourcePreview
	{
		public bool Press(Keys shortcut)
		{
			Message message = default;
			return ProcessCmdKey(ref message, shortcut);
		}
	}

	[Fact]
	public Task PreviewShortcutsUndoAndRedoDraftEditsAcrossModeSwitches() => UiThread.Run(() =>
	{
		using var host = new Form { Opacity = 0 };
		var view = new CommandPreview { ReadOnly = true, Text = "abc" };
		var draft = new SyntaxEditor(SourceLanguage.Json) { Visible = false, Text = view.Text };
		host.Controls.AddRange([view, draft]);
		view.BindEditor(draft, () => { view.Hide(); draft.Show(); });
		host.Show();
		Application.DoEvents();
		view.Select(1, 1);
		SendMessageW(view.Handle, 0x0102, 'x', 1);
		Application.DoEvents();
		Assert.Equal("axc", draft.Text);
		Preview();
		Assert.True(view.Press(Keys.Control | Keys.Z));
		Assert.True(draft.Visible);
		Assert.Equal("abc", draft.Text);
		Preview();
		Assert.True(view.Press(Keys.Control | Keys.Y));
		Assert.True(draft.Visible);
		Assert.Equal("axc", draft.Text);

		void Preview() => view.ParseDraft(() =>
		{
			draft.Hide();
			view.Text = draft.Text;
			view.Show();
		}, () => false);
	});

	private static int FirstLine(RichTextBox view) => (int)SendMessageW(view.Handle, 0x00CE, 0, 0);

	[Theory]
	[InlineData(0x0102, 'x', "FxIX")]
	[InlineData(0x0102, '\b', "IX")]
	[InlineData(0x0100, (int)Keys.Delete, "FX")]
	[InlineData(0x0100, (int)Keys.Return, "F\nIX")]
	[InlineData(0x0100, (int)Keys.Back, "IX")]
	[InlineData(0x0102, '\r', "F\nIX")]
	public Task JsonFirstEditAtCaretIsAppliedOnce(int message, int key, string expected) => UiThread.Run(() =>
	{
		var settings = new InstructionSettings(this.directory.FullName);
		settings.Save("""{"instructions":["FIX"]}""");
		using var dialog = new InstructionSettingsForm(settings, new Configuration(), null) { Opacity = 0 };
		dialog.Show();
		Application.DoEvents();
		var view = Find<RichTextBox>(dialog, "jsonSource");
		var draft = Find<RichTextBox>(dialog, "jsonDraft");
		string original = view.Text;
		SendMessageW(view.Handle, 0x0100, (int)Keys.Right, 1);
		Assert.True(view.Visible);
		view.Select(original.IndexOf("FIX", StringComparison.Ordinal) + 1, 0);
		SendMessageW(view.Handle, message, key, 1);
		Application.DoEvents();
		Assert.True(draft.Visible);
		Assert.Equal(original.Replace("FIX", expected), draft.Text);
		Assert.Equal(original, view.Text);
		Assert.False(Find<Button>(dialog, "saveJson").Enabled);
	});
}
