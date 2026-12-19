using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixGui.Settings;
using MixLib;
using MixLib.Type;
using Xunit;

namespace MixEmul.Tests;

[Collection("Runtime settings")]
public class EditorLifecycleTests
{
	[Fact]
	public Task RegisterBindingImmediatelyReflectsIndicatorsAndAllWords() => UiThread.Run(() =>
	{
		var first = new Registers { OverflowIndicator = true, CompareIndicator = Registers.CompValues.Greater };
		using var editor = new RegistersEditor(first);
		var overflow = Assert.IsType<CheckBox>(editor.Controls["mOverflowBox"]);
		var comparison = Assert.IsType<Button>(editor.Controls["mCompareButton"]);
		Assert.True(overflow.Checked);
		Assert.Equal(">", comparison.Text);

		var next = new Registers { CompareIndicator = Registers.CompValues.Less };
		editor.ReadOnly = true;
		editor.Registers = next;
		Assert.False(overflow.Checked);
		Assert.Equal("<", comparison.Text);
		Assert.True(first.OverflowIndicator);
		var rows = editor.Controls.OfType<WordValueEditor>().OrderBy(row => row.TabIndex).ToArray();
		IWord[] expected = [next.RA, next.RX, next.RI1, next.RI2, next.RI3, next.RI4, next.RI5, next.RI6, next.RJ];
		Assert.Equal(expected.Length, rows.Length);
		for (int i = 0; i < rows.Length; i++)
		{
			Assert.Same(expected[i], rows[i].WordValue);
			Assert.True(rows[i].ReadOnly);
			Assert.Equal(i != 8, rows[i].IncludeSign);
		}
	});

	[Fact]
	public Task DisposingRegistersReleasesNestedValueEditors() => UiThread.Run(() =>
	{
		var editor = new RegistersEditor();
		var row = Assert.IsType<WordValueEditor>(editor.Controls["mrAEditor"]);
		var value = row.Controls["LongValueTextBox"];
		editor.Dispose();
		Assert.True(row.IsDisposed);
		Assert.True(value.IsDisposed);
	});

	[Fact]
	public Task UpdatingReusedRowRefreshesSourceAndRemovesOldTooltip() => UiThread.Run(() =>
	{
		var memory = new Memory(0, 10);
		var word = memory[0];
		using var tips = new ToolTip();
		using var row = new MemoryWordEditor(word) { ToolTip = tips };
		var source = Assert.IsType<Label>(row.Controls["mSourceLineLabel"]);
		word.SourceLine = new string('A', 200);
		row.Update();
		Assert.Equal(word.SourceLine, source.Text);
		Assert.Equal(word.SourceLine, tips.GetToolTip(source));
		memory.Reset();
		row.Update();
		Assert.Empty(source.Text);
		Assert.Empty(tips.GetToolTip(source));
	});

	[Fact]
	public Task ReplacingSharedTooltipDetachesPreviousOwner() => UiThread.Run(() =>
	{
		using var first = new ToolTip();
		using var second = new ToolTip();
		var word = new MemoryFullWord(2) { SourceLine = new string('B', 200) };
		using var row = new MemoryWordEditor(word) { ToolTip = first };
		var source = Assert.IsType<Label>(row.Controls["mSourceLineLabel"]);
		row.MemoryWord = word;
		Assert.Equal(word.SourceLine, first.GetToolTip(source));
		row.ToolTip = second;
		Assert.Empty(first.GetToolTip(source));
		Assert.Equal(word.SourceLine, second.GetToolTip(source));
		row.Dispose();
		Assert.Empty(second.GetToolTip(source));
		using var other = new Label();
		second.SetToolTip(other, "still usable");
		Assert.Equal("still usable", second.GetToolTip(other));
	});

	[Fact]
	public Task DisposingInstructionEditorReleasesOwnedContextMenu() => UiThread.Run(() =>
	{
		var editor = new InstructionInstanceTextBox(new FullWord());
		var menu = Assert.IsType<ContextMenuStrip>(editor.ContextMenuStrip);
		editor.Dispose();
		Assert.True(menu.IsDisposed);
	});

	[Theory]
	[InlineData(20, 80)]
	[InlineData(-80, -20)]
	public Task InitialMemoryRowsStayInsideTheBoundRange(int minimum, int maximum) => UiThread.Run(() =>
	{
		using var editor = new MemoryEditor(new Memory(minimum, maximum));
		editor.Update();
		var list = Assert.Single(editor.Controls.OfType<WordEditorList>());
		Assert.InRange(editor.FirstVisibleAddress, minimum, maximum);
		Assert.Equal(editor.FirstVisibleAddress, ((MemoryWordEditor)list[0]).MemoryWord.Index);
		var box = Assert.IsType<LongValueTextBox>(Assert.Single(editor.Controls.Find("mFirstAddressTextBox", true)));
		Assert.Equal(editor.FirstVisibleAddress, box.LongValue);
	});

	[Fact]
	public Task ChangingTheMinimumPreservesTheUpperLimit() => UiThread.Run(() =>
	{
		using var list = new WordEditorList { MaxIndex = 99, MinIndex = 10 };
		Assert.Equal(10, list.MinIndex);
		Assert.Equal(99, list.MaxIndex);
		Assert.Equal(90, list.MaxEditorCount);
	});

	[Fact]
	public Task DelayedBindingPreservesTheNameAndReleasesThePlaceholder() => UiThread.Run(() =>
	{
		using var editor = new MemoryEditor { Name = "main", MarkedAddress = 1 };
		editor.Update();
		editor.UpdateLayout();
		var placeholder = Assert.Single(editor.Controls.OfType<Label>());
		editor.Memory = new Memory(0, 100);
		Assert.True(placeholder.IsDisposed);
		Assert.Equal("main", editor.Name);
	});

	[Fact]
	public Task RemovingSignBeforeDisposalStillReleasesTheButton() => UiThread.Run(() =>
	{
		var editor = new WordEditor();
		var sign = Assert.IsType<Button>(editor.Controls["SignButton"]);
		editor.IncludeSign = false;
		editor.Dispose();
		Assert.True(sign.IsDisposed);
	});

	[Fact]
	public Task HiddenEditorAppliesSourceDisplayChanges() => UiThread.Run(() =>
	{
		bool original = GuiSettings.ShowSourceInline;
		try
		{
			GuiSettings.ShowSourceInline = true;
			using var row = new MemoryWordEditor { Visible = false };
			GuiSettings.ShowSourceInline = false;
			row.UpdateLayout();
			row.Visible = true;
			Assert.False(row.Controls["mSourceLineLabel"].Visible);
			GuiSettings.ShowSourceInline = true;
			row.UpdateLayout();
			Assert.True(row.Controls["mSourceLineLabel"].Visible);
		}
		finally
		{
			GuiSettings.ShowSourceInline = original;
		}
	});
}
