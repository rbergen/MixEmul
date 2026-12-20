using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MixGui.Settings;

namespace MixGui.Components;

internal sealed class DraftEditor : Panel
{
	private readonly LineNumbers numbers = new();
	internal TextBox Input { get; }

	public DraftEditor(string name)
	{
		Dock = DockStyle.Fill;
		BorderStyle = BorderStyle.FixedSingle;
		Visible = false;
		Input = new DraftTextBox(this.numbers)
		{
			Name = name, Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Both,
			WordWrap = false, Dock = DockStyle.Fill, MaxLength = 0, BorderStyle = BorderStyle.None
		};
		Controls.AddRange([Input, this.numbers]);
		Input.TextChanged += (_, _) => UpdateNumbers();
		Input.HandleCreated += (_, _) => UpdateNumbers();
		Input.FontChanged += (_, _) => UpdateNumbers();
		Input.SizeChanged += (_, _) => this.numbers.Invalidate();
		ApplySettings();
	}

	public void ApplySettings()
	{
		Font = GuiSettings.GetFont(GuiSettings.FixedWidth);
		BackColor = Input.BackColor = GuiSettings.GetColor(GuiSettings.EditorBackground);
		this.numbers.ForeColor = GuiSettings.GetColor(GuiSettings.LineNumberText);
		this.numbers.Invalidate();
	}

	private void UpdateNumbers()
	{
		if (!Input.IsHandleCreated)
			return;

		int count = (int)SendMessageW(Input.Handle, EM_GETLINECOUNT, 0, 0);
		this.numbers.Width = TextRenderer.MeasureText(count + "   ", Input.Font, Size.Empty,
			TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
		this.numbers.Invalidate();
	}

	// The native multiline edit control can scroll on typing, mouse selection or ScrollToCaret.
	// Repaint the separate gutter whenever the text viewport is painted.
	private sealed class DraftTextBox(LineNumbers numbers) : TextBox
	{
		protected override void WndProc(ref Message m)
		{
			base.WndProc(ref m);
			if (m.Msg == 0x000F) // WM_PAINT
				numbers.Invalidate();
		}
	}

	private sealed class LineNumbers : Control
	{
		public LineNumbers()
		{
			Name = "lineNumbers";
			Dock = DockStyle.Left;
			DoubleBuffered = true;
			TabStop = false;
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			var input = ((DraftEditor)Parent).Input;
			int first = (int)SendMessageW(input.Handle, EM_GETFIRSTVISIBLELINE, 0, 0);
			int count = (int)SendMessageW(input.Handle, EM_GETLINECOUNT, 0, 0);
			const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Right;
			int height = TextRenderer.MeasureText(e.Graphics, "0", Font, Size.Empty, flags).Height;
			int bottom = input.ClientSize.Height;
			using var pen = new Pen(GuiSettings.GetColor(GuiSettings.LineNumberSeparator));
			e.Graphics.DrawLine(pen, Width - 5, 0, Width - 5, bottom);
			e.Graphics.SetClip(new Rectangle(0, 0, Width, bottom));
			for (int line = first, y = 0; line < count && y < bottom; line++, y += height)
			{
				TextRenderer.DrawText(e.Graphics, (line + 1).ToString(), Font,
					new Rectangle(0, y, Width - 10, height), ForeColor, flags);
			}
		}
	}

	private const int EM_GETLINECOUNT = 0x00BA;
	private const int EM_GETFIRSTVISIBLELINE = 0x00CE;

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SendMessageW(nint window, int message, nint wParam, nint lParam);
}
