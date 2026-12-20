using System;
using System.Drawing;
using System.Windows.Forms;
using MixGui.Settings;
using MixLib;

namespace MixGui.Components;

internal sealed class InstructionSettingsForm : Form
{
	private readonly TextBox editor = new()
	{
		Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Both, WordWrap = false,
		Dock = DockStyle.Fill, MaxLength = 0
	};

	public InstructionSettingsForm(InstructionSettings settings)
	{
		Text = "Instruction extensions";
		StartPosition = FormStartPosition.CenterParent;
		MinimizeBox = false;
		Size = new Size(640, 500);
		MinimumSize = new Size(480, 340);
		Padding = new Padding(12);
		var description = new Label
		{
			Dock = DockStyle.Top, Height = 50, AutoEllipsis = true, UseMnemonic = false,
			Text = $"Restart MixEmul after saving. Configuration file{Environment.NewLine}{settings.PathForSave}"
		};
		var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
		var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
		var save = new Button { Text = "&Save", AutoSize = true };
		var validate = new Button { Text = "&Validate", AutoSize = true };
		var load = new Button { Text = "&Open JSON...", AutoSize = true };
		buttons.Controls.AddRange([cancel, save, validate, load]);
		Controls.AddRange([this.editor, buttons, description]);
		CancelButton = cancel;

		Shown += (_, _) => TryAction(() => this.editor.Text = settings.Read().ReplaceLineEndings());
		load.Click += (_, _) =>
		{
			using var open = new OpenFileDialog { Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*", RestoreDirectory = true };
			if (open.ShowDialog(this) == DialogResult.OK)
				TryAction(() => this.editor.Text = InstructionSettings.ReadFile(open.FileName).ReplaceLineEndings());
		};
		validate.Click += (_, _) => TryAction(() =>
		{
			InstructionConfiguration.Parse(this.editor.Text);
			MessageBox.Show(this, "Valid instruction definitions. MIXAL entry points are checked at startup.", Text);
		});
		save.Click += (_, _) => TryAction(() =>
		{
			settings.Save(this.editor.Text);
			MessageBox.Show(this, "Saved. Restart MixEmul to apply the new instruction set.", Text);
			DialogResult = DialogResult.OK;
		});
	}

	private void TryAction(Action action)
	{
		try
		{
			action();
		}
		catch (Exception error) when (InstructionSettings.IsConfigurationError(error))
		{
			MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
		}
	}
}
