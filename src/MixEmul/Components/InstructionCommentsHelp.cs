using System.Drawing;
using System.Windows.Forms;
using MixGui.Settings;

namespace MixGui.Components;

internal sealed class InstructionCommentsHelp : Form
{
	public InstructionCommentsHelp()
	{
		Text = "Instruction comment format";
		FormBorderStyle = FormBorderStyle.FixedDialog;
		StartPosition = FormStartPosition.CenterParent;
		ShowInTaskbar = ShowIcon = MaximizeBox = MinimizeBox = false;
		AutoSize = true;
		AutoSizeMode = AutoSizeMode.GrowAndShrink;
		var body = new FlowLayoutPanel
		{
			FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12),
			AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
		};
		Controls.Add(body);
		var font = GuiSettings.GetFont(GuiSettings.FixedWidth);
		const string format = "* @INSTRUCTION mnemonic opcode field ticks inputs outputs";
		int width = System.Math.Max(400, TextRenderer.MeasureText(format, font).Width + 16);

		Explain("In the extension module’s MIXAL file, put * in column one. Use uppercase @INSTRUCTION followed by the routine’s global label.");
		Explain("For a predefined instruction, give only its name.");
		Example("* @INSTRUCTION XOR");
		Explain("For a custom instruction, use these fields in order.");
		Example(format);
		Example("* @INSTRUCTION MAX 5 10 3 A,V A");
		Explain("MAX uses opcode 5 and field 10, takes 3 ticks, reads A and the addressed word (V), and returns its result in A.");
		Explain("Use spaces or tabs between fields. Join names with commas and no spaces, or use - for an empty list.");
		Explain("Inputs and outputs can include A, X, I1 to I6, J, CI and OV. Only inputs can include I (instruction word) and V (addressed word).");
		Explain("Check Process instruction comments and click Reload. Existing JSON definitions take precedence.");

		var close = SourceDialogLayout.ActionButton("close", "&Close");
		close.Anchor = AnchorStyles.Right;
		close.DialogResult = DialogResult.OK;
		body.Controls.Add(close);
		AcceptButton = CancelButton = close;
		ActiveControl = close;

		void Explain(string text) => body.Controls.Add(new Label
		{
			Text = text, AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(3, 5, 3, 5)
		});

		void Example(string text) => body.Controls.Add(new TextBox
		{
			Text = text, ReadOnly = true, Font = font, Width = width, BorderStyle = BorderStyle.FixedSingle,
			BackColor = GuiSettings.GetColor(GuiSettings.EditorBackground), ForeColor = GuiSettings.GetColor(GuiSettings.CommentFieldText)
		});
	}
}
