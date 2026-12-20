using System;
using System.Drawing;
using System.Linq;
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

	public InstructionSettingsForm(InstructionSettings settings, Configuration configuration, Func<IWin32Window, bool> reload)
	{
		Text = "Instruction extensions";
		StartPosition = FormStartPosition.CenterParent;
		MinimizeBox = false;
		Size = new Size(660, 570);
		MinimumSize = new Size(510, 420);
		Padding = new Padding(12);
		var description = new Label
		{
			Dock = DockStyle.Top, Height = 50, AutoEllipsis = true, UseMnemonic = false,
			Text = $"Restart MixEmul after saving JSON. Configuration file{Environment.NewLine}{settings.PathForSave}"
		};
		var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
		var cancel = new Button { Text = "Close", DialogResult = DialogResult.Cancel, AutoSize = true };
		var save = new Button { Text = "&Save JSON", AutoSize = true };
		var validate = new Button { Text = "&Validate", AutoSize = true };
		var load = new Button { Text = "&Open JSON...", AutoSize = true };
		buttons.Controls.AddRange([cancel, save, validate, load]);
		Controls.AddRange([this.editor, buttons]);
		Controls.Add(description);
		AddModuleControls(settings, configuration, reload);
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

	private void AddModuleControls(InstructionSettings settings, Configuration configuration, Func<IWin32Window, bool> reload)
	{
		var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
		var discover = new CheckBox
		{
			Name = "discoverInstructions", Text = "&Discover instruction comments", AutoSize = true,
			Checked = configuration.DiscoverInstructionComments, Anchor = AnchorStyles.Left
		};
		var reloadButton = new Button { Name = "reloadExtensions", Text = "&Reload module", AutoSize = true, Enabled = reload != null };
		row.Controls.AddRange([discover, reloadButton]);
		var status = new Label { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3, 0, 0, 6) };
		var choices = new CheckedListBox { Dock = DockStyle.Top, CheckOnClick = true, Height = 84 };
		var append = new Button { Dock = DockStyle.Top, Text = "Add checked module declarations to JSON", AutoSize = true, Enabled = false };
		choices.ItemCheck += (_, e) => append.Enabled = choices.CheckedItems.Count + (e.NewValue == CheckState.Checked ? 1 : -1) > 0;
		append.Click += (_, _) => TryAction(() =>
		{
			var selected = choices.CheckedItems.Cast<ModuleDeclaration>().ToArray();
			var candidate = InstructionConfiguration.Append(this.editor.Text, selected.Select(item => item.Definition));
			this.editor.Text = candidate.ReplaceLineEndings();
			foreach (var item in selected)
				choices.SetItemChecked(choices.Items.IndexOf(item), false);
		});

		Controls.Add(append);
		Controls.Add(choices);
		Controls.Add(status);
		Controls.Add(row);

		RefreshDeclarations();
		status.Text = reload == null ? "Reload requires an idle machine with an enabled module." : "Reload uses the startup JSON and current MIXAL source.";
		discover.CheckedChanged += (_, _) =>
		{
			configuration.DiscoverInstructionComments = discover.Checked;
			status.Text = "Discovery preference changed. It applies on the next module load.";
		};
		reloadButton.Click += (_, _) =>
		{
			if (!reload(this))
			{
				status.Text = "Module unchanged. Check the log for any errors.";
				return;
			}
			RefreshDeclarations();
			status.Text = $"Module reloaded. Declarations discovered: {choices.Items.Count}.";
		};

		void RefreshDeclarations()
		{
			choices.Items.Clear();
			foreach (var declaration in settings.Discovered)
				choices.Items.Add(declaration);
			choices.Visible = append.Visible = choices.Items.Count > 0;
			append.Enabled = false;
		}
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
