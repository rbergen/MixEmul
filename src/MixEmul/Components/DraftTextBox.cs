using System.Windows.Forms;
using MixGui.Settings;

namespace MixGui.Components;

internal sealed class DraftTextBox : TextBox
{
	public DraftTextBox(string name)
	{
		Name = name;
		Multiline = true;
		AcceptsReturn = true;
		ScrollBars = ScrollBars.Both;
		WordWrap = false;
		Dock = DockStyle.Fill;
		MaxLength = 0;
		BorderStyle = BorderStyle.FixedSingle;
		Visible = false;
		ApplySettings();
	}

	public void ApplySettings()
	{
		Font = GuiSettings.GetFont(GuiSettings.FixedWidth);
		BackColor = GuiSettings.GetColor(GuiSettings.EditorBackground);
	}
}
