using System;
using System.Windows.Forms;

namespace MixGui.Components;

internal sealed class ReportListView : ListView
{
	// ListView removes its native bar when all rows fit. Reserve the same space in that case.
	private readonly VScrollBar inactiveBar = new() { Enabled = false, TabStop = false };
	private int flexibleColumn;

	internal void StretchColumn(int index)
	{
		this.flexibleColumn = index;
		Controls.Add(this.inactiveBar);
		ClientSizeChanged += (_, _) => FitReport();
		HandleCreated += (_, _) => FitReport();
		FitReport();
	}

	private void FitReport()
	{
		if (ClientSize.Width == 0 || Columns.Count <= this.flexibleColumn) return;
		int width = SystemInformation.VerticalScrollBarWidth;
		bool needsPlaceholder = Width - ClientSize.Width < width;
		this.inactiveBar.Visible = needsPlaceholder;
		int header = Font.Height + SystemInformation.Border3DSize.Height * 3;
		this.inactiveBar.SetBounds(ClientSize.Width - width, header, width, Math.Max(0, ClientSize.Height - header));
		this.inactiveBar.BringToFront();
		int available = ClientSize.Width - (needsPlaceholder ? width : 0);
		for (int i = 0; i < Columns.Count; i++)
			if (i != this.flexibleColumn) available -= Columns[i].Width;
		int target = Math.Max(100, available);
		if (Columns[this.flexibleColumn].Width != target)
			Columns[this.flexibleColumn].Width = target;
	}
}
