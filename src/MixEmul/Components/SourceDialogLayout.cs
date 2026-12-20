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

	public static SplitContainer CreateSplit(Control listing, NumberedSource draft, AssemblyFindingListView findings, params Button[] actions)
	{
		int width = actions[0].Width;
		int resultsHeight = actions.Length * (ButtonHeight + ButtonGap) - ButtonGap + 1;
		var split = new SplitContainer
		{
			Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2,
			Size = new Size(568, 400), SplitterWidth = 8, SplitterDistance = 400 - 8 - resultsHeight,
			Panel1MinSize = 100, Panel2MinSize = resultsHeight, TabStop = false
		};
		split.Panel1.Controls.AddRange([listing, draft]);
		var buttons = new Panel { Dock = DockStyle.Right, Size = new Size(width + ColumnGap + RightMargin, resultsHeight) };
		int top = 0;
		foreach (var button in actions)
		{
			button.Location = new Point(ColumnGap, top);
			button.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			buttons.Controls.Add(button);
			top += ButtonHeight + ButtonGap;
		}
		findings.Dock = DockStyle.Fill;
		split.Panel2.Controls.AddRange([findings, buttons]);
		return split;
	}
}
