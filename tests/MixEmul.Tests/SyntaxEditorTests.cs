using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixGui.Settings;
using Xunit;

namespace MixEmul.Tests;

[Collection("Runtime settings")]
public class SyntaxEditorTests
{
	[Fact]
	public Task MixalHighlightsRawFieldsAndUpdatesAfterEndChanges() => UiThread.Run(() =>
	{
		using var host = Host(SourceLanguage.Mixal, out var input);
		input.Text = "* comment\nname\t alf   \"A B C\" note\n end 0\n lda 1";
		Application.DoEvents();
		CheckColor(input, "* comment", GuiSettings.CommentFieldText);
		CheckColor(input, "name", GuiSettings.LocationFieldText);
		CheckColor(input, "alf", GuiSettings.OpFieldText);
		CheckColor(input, "\"A B C\"", GuiSettings.AddressFieldText);
		CheckColor(input, "note", GuiSettings.CommentFieldText);
		CheckColor(input, "lda", GuiSettings.CommentFieldText);
		input.Select(input.Text.IndexOf("end", StringComparison.Ordinal), 3);
		input.SelectedText = "nop";
		Application.DoEvents();
		CheckColor(input, "lda", GuiSettings.OpFieldText);
	});

	[Fact]
	public Task JsonColorsIncompleteTextAndKeepsCaretUndoAndRedo() => UiThread.Run(() =>
	{
		using var host = Host(SourceLanguage.Json, out var input);
		const string initial = "{\n  \"broken\": [,\n  \"name\": \"a\\\"b\",\n  \"ticks\": 12";
		input.Text = initial;
		input.Select(initial.Length, 0);
		Application.DoEvents();
		Assert.Equal(initial.Length, input.SelectionStart);
		Assert.Equal(initial, input.Text);
		CheckColor(input, "\"name\"", GuiSettings.OpFieldText);
		CheckColor(input, "\"a\\\"b\"", GuiSettings.CommentFieldText);
		CheckColor(input, "12", GuiSettings.AddressFieldText);
		input.SelectedText = "\"value\"";
		int caret = input.SelectionStart;
		Application.DoEvents();
		Assert.Equal(caret, input.SelectionStart);
		Assert.Equal(0, input.SelectionLength);
		CheckColor(input, "\"value\"", GuiSettings.CommentFieldText);
		input.Undo();
		Application.DoEvents();
		Assert.Equal(initial, input.Text);
		Assert.True(input.CanRedo);
		input.Redo();
		Application.DoEvents();
		Assert.EndsWith("\"value\"", input.Text);
	});

	private static Form Host(SourceLanguage language, out RichTextBox input)
	{
		var form = new Form { ShowInTaskbar = false, Opacity = 0 };
		var editor = NumberedSource.CreateDraft("draft", language);
		form.Controls.Add(editor);
		form.Show();
		editor.Visible = true;
		input = editor.Input;
		input.Focus();
		return form;
	}

	private static void CheckColor(RichTextBox input, string token, string key)
	{
		input.Select(input.Text.IndexOf(token, StringComparison.Ordinal), token.Length);
		Assert.Equal(GuiSettings.GetColor(key).ToArgb(), input.SelectionColor.ToArgb());
	}
}
