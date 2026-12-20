using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MixGui.Components;

internal static class SourceDialogLayout
{
	private const int Gap = 5;
	private const int Margin = 6;

	public static Button ActionButton(string name, string text)
		=> new() { Name = name, Text = text, FlatStyle = FlatStyle.Flat, Size = new Size(90, 26), UseVisualStyleBackColor = true };

	public static SplitContainer CreateSplit(Control listing, NumberedSource draft, AssemblyFindingListView findings, params Button[] actions)
	{
		int width = actions.Max(button => Math.Max(button.Width, button.PreferredSize.Width));
		int height = actions.Max(button => Math.Max(button.Height, TextRenderer.MeasureText(button.Text, button.Font).Height + 8));
		int stackHeight = actions.Length * (height + Gap) - Gap;
		int resultsHeight = stackHeight + 30;
		var split = new SplitContainer
		{
			Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2,
			Size = new Size(720, 400), SplitterWidth = 8, SplitterDistance = 400 - 8 - resultsHeight,
			Panel1MinSize = 80, Panel2MinSize = stackHeight + 4, TabStop = false
		};
		split.Panel1.Controls.AddRange([listing, draft]);
		var buttons = new Panel { Dock = DockStyle.Right, Size = new Size(width + 2 * Margin, resultsHeight) };
		int top = resultsHeight - stackHeight - 2;
		foreach (var button in actions)
		{
			button.SetBounds(Margin, top, width, height);
			button.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			buttons.Controls.Add(button);
			top += height + Gap;
		}
		findings.Dock = DockStyle.Fill;
		split.Panel2.Controls.AddRange([findings, buttons]);
		return split;
	}
}
