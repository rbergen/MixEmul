using System.Drawing;
using System.Windows.Forms;

namespace MixGui.Components;

internal sealed class HorizontalSplitContainer : SplitContainer
{
	internal const int DividerHeight = 8;

	public HorizontalSplitContainer()
	{
		Orientation = Orientation.Horizontal;
		SplitterWidth = DividerHeight;
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
	}

	protected override void OnLayout(LayoutEventArgs e)
	{
		base.OnLayout(e);
		// WinForms can keep a fixed first panel at its old height and push the second panel out of view.
		if (FixedPanel == FixedPanel.Panel1 && !Panel1Collapsed && !Panel2Collapsed)
		{
			int maximum = ClientSize.Height - SplitterWidth - Panel2MinSize;
			if (maximum >= Panel1MinSize && SplitterDistance > maximum)
				SplitterDistance = maximum;
		}
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		if (Panel1Collapsed || Panel2Collapsed)
			return;

		var bounds = SplitterRectangle;
		int y = bounds.Top + bounds.Height / 2;
		e.Graphics.DrawLine(SystemPens.ControlDark, bounds.Left, y, bounds.Right, y);
		int halfGrip = bounds.Height * 2;
		e.Graphics.FillRectangle(SystemBrushes.ControlDarkDark, bounds.Left + bounds.Width / 2 - halfGrip,
			y - 1, halfGrip * 2, 3);
	}
}
