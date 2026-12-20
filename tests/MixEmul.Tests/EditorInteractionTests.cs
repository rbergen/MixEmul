using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixLib;
using MixLib.Type;
using Xunit;

namespace MixEmul.Tests;

public class EditorInteractionTests
{
	// Raise the same WinForms events on nested controls without sending input to the desktop.
	private static void Raise(Control control, string method, EventArgs args)
		=> typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(control, [args]);

	[Fact]
	public Task RebindingIdenticalBytesUsesTheTargetMemoryDecoder() => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		var module = new MixLib.Modules.FloatingPointModule(machine);
		using var box = new InstructionInstanceTextBox();
		var word = module.Memory[0];
		word[4] = 5;
		word[3] = 63;
		machine.Memory[0] = word;

		box.InstructionWord = word;
		Assert.Equal("[NAND] 0", box.Text);
		box.InstructionWord = machine.Memory[0];
		Assert.Equal("No instruction", box.Text);
		box.InstructionWord = word;
		Assert.Equal("[NAND] 0", box.Text);
	});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task LeavingUneditedCharactersDoesNotOverwriteMachineChanges(bool readOnly) => UiThread.Run(() =>
	{
		var word = new FullWord();
		word.Load("FIRST");
		using var box = new MixByteCollectionCharTextBox(word) { ReadOnly = readOnly };
		int changes = 0;
		box.ValueChanged += (_, _) => changes++;
		word.Load("LATER");
		Raise(box, "OnLeave", EventArgs.Empty);
		Assert.Equal("LATER", word.ToString(true));
		Assert.Equal("LATER", box.Text);
		Assert.Equal(0, changes);
	});

	[Fact]
	public Task ReadOnlyRegisterRejectsSignShortcuts() => UiThread.Run(() =>
	{
		var registers = new Registers();
		registers.RA.LongValue = 15;
		using var editor = new RegistersEditor(registers) { ReadOnly = true };
		var row = editor.Controls["mrAEditor"];
		var box = Assert.Single(row.Controls.Find("MixByteEditor2", true));
		Raise(box, "OnKeyPress", new KeyPressEventArgs('-'));
		Assert.Equal(15, registers.RA.LongValue);
		var number = Assert.Single(row.Controls.Find("LongValueTextBox", true));
		Raise(number, "OnKeyPress", new KeyPressEventArgs('-'));
		Raise(number, "OnLeave", EventArgs.Empty);
		Assert.Equal(15, registers.RA.LongValue);
	});

	[Fact]
	public Task ByteEditReportsOldAndNewValuesOnce() => UiThread.Run(() =>
	{
		using var box = new MixByteTextBox { MixByteValue = 17 };
		int changes = 0;
		box.ValueChanged += (_, args) =>
		{
			changes++;
			Assert.Equal(17, (int)args.OldValue);
			Assert.Equal(63, (int)args.NewValue);
		};
		box.Text = "63";
		box.MixByteValue = 12;
		Assert.Equal(1, changes);
	});

	[Theory]
	[InlineData("64")]
	[InlineData("255")]
	[InlineData("999")]
	public Task InvalidByteLeavesPriorValueAndTextIntact(string text) => UiThread.Run(() =>
	{
		using var box = new MixByteTextBox { MixByteValue = 7 };
		box.Text = text;
		Assert.Equal(7, (int)box.MixByteValue);
		Assert.Equal("07", box.Text);
	});

	[Fact]
	public Task VerticalNavigationCarriesTheByteColumnThroughTheMemoryRow() => UiThread.Run(() =>
	{
		using var row = new MemoryWordEditor(new MemoryFullWord(2));
		var box = Assert.Single(row.Controls.Find("MixByteEditor3", true));
		FieldKeyEventArgs navigation = null;
		row.NavigationKeyDown += (_, args) => navigation = Assert.IsType<FieldKeyEventArgs>(args);
		Raise(box, "OnKeyDown", new KeyEventArgs(Keys.Down));
		Assert.NotNull(navigation);
		Assert.Equal(FieldTypes.Word, navigation.Field);
		Assert.Equal(3, navigation.Index);
	});

	[Fact]
	public Task ReadOnlyTransitionDiscardsPendingInstructionBeforeFocusLoss() => UiThread.Run(() =>
	{
		var word = new FullWord();
		using var box = new InstructionInstanceTextBox(word);
		box.Text = "ENTA 42";
		box.ReadOnly = true;
		Raise(box, "OnLostFocus", EventArgs.Empty);
		Assert.Equal(0, word.LongValue);
	});

	[Fact]
	public Task ChangingToANarrowerWordDoesNotCommitTheOldValue() => UiThread.Run(() =>
	{
		using var editor = new WordValueEditor(new FullWord(5000));
		int edits = 0;
		editor.ValueChanged += (_, _) => edits++;
		var replacement = new Word(2) { LongValue = -17 };
		editor.WordValue = replacement;
		Assert.Equal(-17, replacement.LongValue);
		Assert.Equal(0, edits);
	});

	[Fact]
	public Task PendingCharactersDoNotCrossTheReadOnlyBoundary() => UiThread.Run(() =>
	{
		var word = new FullWord();
		word.Load("FIRST");
		using var box = new MixByteCollectionCharTextBox(word);
		box.Text = "EDIT";
		box.ReadOnly = true;
		box.ReadOnly = false;
		Raise(box, "OnLeave", EventArgs.Empty);
		Assert.Equal("FIRST", word.ToString(true));
		Assert.Equal("FIRST", box.Text);
	});

	[Theory]
	[InlineData("MixByteEditor4")]
	[InlineData("LongValueTextBox")]
	public Task PendingEditCannotFollowARowToAnEqualWord(string controlName) => UiThread.Run(() =>
	{
		var memory = new Memory(0, 10);
		memory[1].LongValue = memory[2].LongValue = 15;
		using var row = new MemoryWordEditor(memory[1]);
		var box = Assert.IsAssignableFrom<TextBoxBase>(Assert.Single(row.Controls.Find(controlName, true)));
		box.SelectAll();
		box.SelectedText = "23";
		Assert.Equal("23", box.Text);

		row.MemoryWord = memory[2];
		Raise(box, "OnLeave", EventArgs.Empty);

		Assert.Equal(15, memory[2].LongValue);
		Assert.Equal("15", box.Text);
	});

	[Fact]
	public Task CommittingCharactersUpdatesNumericAndByteFieldsExactlyOnce() => UiThread.Run(() =>
	{
		var word = new MemoryFullWord(2);
		using var row = new MemoryWordEditor(word);
		var box = Assert.Single(Assert.Single(row.Controls.OfType<FullWordEditor>()).Controls.OfType<MixByteCollectionCharTextBox>());
		int changes = 0;
		row.ValueChanged += (_, _) => changes++;
		box.Text = "    A";
		Raise(box, "OnLeave", EventArgs.Empty);
		Assert.Equal(1, changes);
		Assert.Equal(1, word.LongValue);
		Assert.Equal("01", Assert.Single(row.Controls.Find("MixByteEditor4", true)).Text);
		Assert.Equal("1", Assert.Single(row.Controls.Find("LongValueTextBox", true)).Text);
	});

	[Fact]
	public Task OversizedNumericTextDoesNotThrowOrAlterTheRegister() => UiThread.Run(() =>
	{
		using var editor = new WordValueEditor(new FullWord(17));
		editor.Controls["LongValueTextBox"].Text = new string('9', 30);
		Assert.Equal(17, editor.WordValue.LongValue);
		Assert.Equal("17", editor.Controls["LongValueTextBox"].Text);
	});

	[Theory]
	[InlineData("+42", Word.Signs.Positive, 42)]
	[InlineData("-0", Word.Signs.Negative, 0)]
	[InlineData("+0", Word.Signs.Positive, 0)]
	public Task NumericCommitPreservesSignedMagnitude(string text, Word.Signs sign, int magnitude) => UiThread.Run(() =>
	{
		var word = new FullWord(17);
		using var editor = new WordValueEditor(word);
		var box = editor.Controls["LongValueTextBox"];
		box.Text = text;
		Assert.Equal(sign, word.Sign);
		Assert.Equal(magnitude, word.MagnitudeLongValue);
	});
}
