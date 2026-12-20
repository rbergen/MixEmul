using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MixGui.Components;

/// <summary>Transfers the first edit to the source draft without changing the formatted listing.</summary>
internal class SourcePreview : RichTextBox
{
	private const int WM_KEYDOWN = 0x0100, WM_CHAR = 0x0102;
	private const int WM_CUT = 0x0300, WM_PASTE = 0x0302, WM_CLEAR = 0x0303;
	private const int EM_GETSCROLLPOS = 0x04DD, EM_SETSCROLLPOS = 0x04DE;
	private Func<RichTextBox> beginEdit;
	private Func<int, int, int> sourceColumn;

	internal void BindEditor(Func<RichTextBox> beginEdit, Func<int, int, int> sourceColumn = null)
	{
		this.beginEdit = beginEdit;
		this.sourceColumn = sourceColumn;
	}

	protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
	{
		switch (keyData)
		{
			case Keys.Control | Keys.V:
			case Keys.Shift | Keys.Insert:
				return Forward(WM_PASTE, 0, 0);
			case Keys.Control | Keys.X:
			case Keys.Shift | Keys.Delete:
				if (SelectionLength > 0)
					return Forward(WM_CUT, 0, 0);
				break;
		}
		return base.ProcessCmdKey(ref msg, keyData);
	}

	protected override void WndProc(ref Message m)
	{
		bool edit = m.Msg switch
		{
			WM_CHAR => (int)m.WParam is >= 32 or '\b' or '\r' or '\t',
			WM_KEYDOWN => (Keys)m.WParam is Keys.Delete or Keys.Back or Keys.Return,
			WM_PASTE => true,
			WM_CUT or WM_CLEAR => SelectionLength > 0,
			_ => false
		};
		if (edit && Forward(m.Msg, m.WParam, m.LParam))
			return;
		base.WndProc(ref m);
	}

	private bool Forward(int message, nint key, nint flags)
	{
		var editor = BeginAtSelection();
		if (editor == null)
			return false;
		// Let RichEdit perform the original command, including overwrite, selection and undo semantics.
		// RichEdit processes Backspace and Enter on keydown, not WM_CHAR.
		if (message == WM_CHAR && (int)key is '\b' or '\r')
			message = WM_KEYDOWN;
		SendMessageW(editor.Handle, message, key, flags);
		return true;
	}

	internal static Point GetScrollPosition(RichTextBox box)
	{
		var position = new Point();
		SendMessageW(box.Handle, EM_GETSCROLLPOS, 0, ref position);
		return position;
	}

	internal static void SetScrollPosition(RichTextBox box, Point position)
		=> SendMessageW(box.Handle, EM_SETSCROLLPOS, 0, ref position);

	internal RichTextBox BeginAtSelection()
	{
		if (!Visible || this.beginEdit == null)
			return null;
		int start = SelectionStart;
		int end = start + SelectionLength;
		var scroll = GetScrollPosition(this);

		var editor = this.beginEdit();
		if (editor == null)
			return null;

		int from = Map(start);
		bool selectAll = end > start && start == 0 && end == TextLength;
		int to = selectAll ? editor.TextLength : Map(end);
		editor.Select(from, Math.Max(0, to - from));
		SetScrollPosition(editor, scroll);
		return editor;

		int Map(int index)
		{
			if (this.sourceColumn == null)
				return index;
			int line = GetLineFromCharIndex(index);
			if (line < 0)
				return editor.TextLength;
			int row = editor.GetFirstCharIndexFromLine(line);
			if (row < 0)
				return editor.TextLength;
			int column = index - GetFirstCharIndexFromLine(line);
			int next = editor.GetFirstCharIndexFromLine(line + 1);
			int limit = next < 0 ? editor.TextLength : next - 1;
			return Math.Min(limit, row + this.sourceColumn(line, column));
		}
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SendMessageW(nint window, int message, nint wParam, ref Point point);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SendMessageW(nint window, int message, nint wParam, nint lParam);
}
