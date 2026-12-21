using System.Drawing;
using System.Windows.Forms;

namespace MixGui.Components;

internal static class SourceDialogLayout
{
	internal const int ButtonGap = 5;
	internal const int RightMargin = 8;
	internal const int ColumnGap = 6;
	internal const int ButtonHeight = 23;

	public static Button ActionButton(string name, string text)
		=> new() { Name = name, Text = text, FlatStyle = FlatStyle.Flat, Size = new Size(62, ButtonHeight), UseVisualStyleBackColor = true };

	public static TextBox FileBox(string name)
		=> new() { Name = name, ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill };

	public static Control PathRow(string caption, TextBox path, Button button, DockStyle dock)
	{
		var padding = dock == DockStyle.Bottom
			? new Padding(8, ButtonGap, RightMargin, 0)
			: new Padding(8, 0, RightMargin, ButtonGap);
		var row = new Panel { Dock = dock, Height = ButtonHeight + ButtonGap, Padding = padding };
		var field = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 4, ColumnGap, 0) };
		field.Controls.Add(path);
		var label = new Label { Text = caption, Dock = DockStyle.Left, Width = 54, TextAlign = ContentAlignment.MiddleLeft };
		button.Dock = DockStyle.Right;
		row.Controls.AddRange([field, label, button]);
		return row;
	}

	public static SplitContainer CreateSplit(Control listing, NumberedSource draft, AssemblyFindingListView findings,
		TextBox path, Button save, Button close, params Button[] actions)
	{
		int width = actions[0].Width;
		int stackHeight = actions.Length * (ButtonHeight + ButtonGap) + ButtonHeight + 1;
		int resultsHeight = System.Math.Max(80, stackHeight);
		var split = new HorizontalSplitContainer
		{
			Name = "sourceSplit", Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2,
			Size = new Size(568, 400), SplitterDistance = 400 - HorizontalSplitContainer.DividerHeight - resultsHeight,
			Panel1MinSize = 100, Panel2MinSize = resultsHeight, TabStop = false
		};
		var footer = PathRow("Save to:", path, save, DockStyle.Bottom);
		split.Panel1.Controls.AddRange([listing, draft, footer]);
		var buttons = new Panel { Dock = DockStyle.Right, Size = new Size(width + ColumnGap + RightMargin, resultsHeight) };
		close.Location = new Point(ColumnGap, resultsHeight - ButtonHeight - 1);
		close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
		int top = 0;
		foreach (var button in actions)
		{
			button.Location = new Point(ColumnGap, top);
			button.Anchor = AnchorStyles.Top | AnchorStyles.Right;
			buttons.Controls.Add(button);
			top += ButtonHeight + ButtonGap;
		}
		buttons.Controls.Add(close);
		findings.Dock = DockStyle.Fill;
		split.Panel2.Controls.AddRange([findings, buttons]);
		return split;
	}
}
