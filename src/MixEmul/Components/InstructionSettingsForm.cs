using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MixGui.Settings;
using MixLib;

namespace MixGui.Components;

internal sealed class InstructionSettingsForm : Form
{
	private readonly InstructionSettings settings;
	private readonly InstructionJsonView preview = new();
	private readonly AssemblyFindingListView findings = new();
	private readonly ToolStripStatusLabel status = new();
	private readonly TextBox draft = new()
	{
		Name = "jsonDraft", Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Both, WordWrap = false,
		Dock = DockStyle.Fill, MaxLength = 0, BorderStyle = BorderStyle.FixedSingle, Visible = false,
		Font = GuiSettings.GetFont(GuiSettings.FixedWidth), BackColor = GuiSettings.GetColor(GuiSettings.EditorBackground)
	};
	private readonly Button save = ActionButton("saveJson", "&Save");
	private readonly Button edit = ActionButton("editJson", "&Edit");
	private readonly Button append = ActionButton("appendDeclarations", "&Add to JSON");
	private readonly CheckedListBox choices = new() { Name = "declarations", Dock = DockStyle.Fill, CheckOnClick = true, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };
	private readonly Panel declarations = new() { Dock = DockStyle.Top, Height = 80, Padding = new Padding(6, 2, 6, 4) };
	private readonly TextBox sourcePath = FileBox("sourcePath");
	private readonly Control sourceRow;
	private bool editing;
	private bool valid;

	public InstructionSettingsForm(InstructionSettings settings, Configuration configuration, Func<IWin32Window, bool> reload, ImageList severityImages = null)
	{
		this.settings = settings;
		SuspendLayout();
		Text = "Instruction extensions";
		StartPosition = FormStartPosition.CenterParent;
		MinimizeBox = false;
		ShowInTaskbar = false;
		ClientSize = new Size(720, 550);
		MinimumSize = new Size(510, 420);
		var strip = new StatusStrip();
		strip.Items.Add(this.status);
		var split = new SplitContainer
		{
			Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2,
			Size = new Size(720, 400), SplitterWidth = 8, SplitterDistance = 274,
			Panel1MinSize = 80, Panel2MinSize = 92, TabStop = false
		};
		split.Panel1.Controls.AddRange([this.preview, this.draft]);
		split.Panel2.Controls.Add(CreateResultsPanel());
		this.findings.SeverityImageList = severityImages;
		this.findings.SelectionChanged += (_, args) => this.preview.Mark(args.SelectedFinding);

		var open = ActionButton("openJson", "&Open...");
		open.Click += (_, _) => OpenFile();
		var path = FileBox("configurationPath");
		path.Text = settings.PathForSave;
		this.sourceRow = PathRow("Loaded from:", this.sourcePath, null);
		this.sourceRow.Visible = false;
		Controls.AddRange([split, strip, this.declarations, this.sourceRow,
			PathRow("Save to:", path, open), CreateModuleRow(configuration, reload)]);
		AddDeclarationControls();
		RefreshDeclarations();
		this.save.Enabled = false;
		this.edit.Click += (_, _) => ToggleEdit();
		this.save.Click += (_, _) => TryAction(() =>
		{
			settings.Save(this.draft.Text);
			MessageBox.Show(this, "Saved. Restart MixEmul to apply the new instruction set.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
			DialogResult = DialogResult.OK;
		});
		Shown += (_, _) => TryAction(() =>
		{
			string json = settings.Read(out string file);
			ShowFile(file, json);
		});
		ResumeLayout(true);
	}

	private static Button ActionButton(string name, string text)
		=> new() { Name = name, Text = text, FlatStyle = FlatStyle.Flat, Size = new Size(90, 26), UseVisualStyleBackColor = true };

	private static TextBox FileBox(string name)
		=> new() { Name = name, ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill };

	private static Control PathRow(string label, TextBox path, Button button)
	{
		var row = new Panel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(6, 2, 6, 2) };
		var field = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 5, 6, 0) };
		field.Controls.Add(path);
		row.Controls.Add(field);
		row.Controls.Add(new Label { Text = label, Width = 82, Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft });
		if (button != null)
		{
			button.Dock = DockStyle.Right;
			row.Controls.Add(button);
		}
		return row;
	}

	private Control CreateResultsPanel()
	{
		var panel = new Panel { Dock = DockStyle.Fill, Height = 118 };
		var buttons = new Panel { Dock = DockStyle.Right, Size = new Size(104, 118) };
		var close = ActionButton("close", "&Close");
		close.DialogResult = DialogResult.Cancel;
		CancelButton = close;
		foreach (var button in new[] { this.edit, this.save, close })
		{
			button.Location = new Point(6, buttons.Height - 90 + buttons.Controls.Count * 31);
			button.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
			buttons.Controls.Add(button);
		}
		this.findings.Dock = DockStyle.Fill;
		panel.Controls.AddRange([this.findings, buttons]);
		return panel;
	}

	private Control CreateModuleRow(Configuration configuration, Func<IWin32Window, bool> reload)
	{
		var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3), WrapContents = false };
		var discover = new CheckBox
		{
			Name = "discoverInstructions", Text = "&Discover instruction comments", AutoSize = true,
			Checked = configuration.DiscoverInstructionComments, Anchor = AnchorStyles.Left
		};
		var reloadButton = ActionButton("reloadExtensions", "&Reload module");
		reloadButton.AutoSize = true;
		reloadButton.Enabled = reload != null;
		row.Controls.AddRange([discover, reloadButton]);
		discover.CheckedChanged += (_, _) =>
		{
			configuration.DiscoverInstructionComments = discover.Checked;
			this.status.Text = "Discovery preference changed. It applies on the next module load.";
		};
		reloadButton.Click += (_, _) =>
		{
			if (!reload(this))
			{
				this.status.Text = "Module unchanged. Check the log for errors.";
				return;
			}
			RefreshDeclarations();
			this.status.Text = $"Module reloaded. Declarations discovered: {this.choices.Items.Count}.";
		};
		return row;
	}

	private void AddDeclarationControls()
	{
		var actions = new Panel { Dock = DockStyle.Right, Width = 112, Padding = new Padding(6, 0, 0, 0) };
		this.append.Dock = DockStyle.Top;
		actions.Controls.Add(this.append);
		this.declarations.Controls.AddRange([this.choices, actions]);
		this.choices.ItemCheck += (_, e) => this.append.Enabled = this.valid && !this.editing &&
			this.choices.CheckedItems.Count + (e.NewValue == CheckState.Checked ? 1 : -1) > 0;
		this.append.Click += (_, _) => TryAction(() =>
		{
			var selected = this.choices.CheckedItems.Cast<ModuleDeclaration>().ToArray();
			var candidate = InstructionConfiguration.Append(this.draft.Text, selected.Select(item => item.Definition));
			this.draft.Text = candidate.ReplaceLineEndings();
			ParseDraft();
			foreach (var item in selected)
				this.choices.SetItemChecked(this.choices.Items.IndexOf(item), false);
		});
	}

	private void RefreshDeclarations()
	{
		this.choices.Items.Clear();
		foreach (var declaration in this.settings.Discovered)
			this.choices.Items.Add(declaration);
		this.declarations.Visible = this.choices.Items.Count > 0;
		this.append.Enabled = false;
	}

	private void OpenFile()
	{
		using var open = new OpenFileDialog { Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*", RestoreDirectory = true };
		if (open.ShowDialog(this) == DialogResult.OK)
			TryAction(() => ShowFile(open.FileName, InstructionSettings.ReadFile(open.FileName)));
	}

	internal void ShowFile(string path, string json)
	{
		// Native text controls truncate at NUL. Never validate a truncated file as a valid draft.
		if (json.Contains('\0'))
			throw new System.Text.Json.JsonException("The selected file contains a NUL character.");
		this.sourceRow.Visible = !string.Equals(path, this.settings.PathForSave, StringComparison.OrdinalIgnoreCase);
		this.sourcePath.Text = path;
		this.draft.Text = json.ReplaceLineEndings();
		ParseDraft();
	}

	private void ToggleEdit()
	{
		if (this.editing)
		{
			ParseDraft();
			return;
		}

		this.editing = true;
		this.edit.Text = "&Parse";
		this.save.Enabled = this.append.Enabled = false;
		var finding = this.findings.SelectedFinding;
		this.findings.Findings = null;
		this.preview.Visible = false;
		this.draft.Visible = true;
		this.draft.Focus();
		if (finding != null)
		{
			int start = this.draft.GetFirstCharIndexFromLine(finding.LineNumber);
			this.draft.Select(Math.Max(0, start + finding.StartCharIndex), finding.Length);
			this.draft.ScrollToCaret();
		}
		this.status.Text = "Editing JSON. Click Parse to check your changes.";
	}

	private void ParseDraft()
	{
		this.editing = false;
		this.draft.Visible = false;
		this.preview.Visible = true;
		this.edit.Text = "&Edit";
		var errors = this.preview.ShowSource(this.draft.Text);
		this.findings.Findings = errors;
		this.valid = !errors.ContainsErrors;
		this.save.Enabled = this.valid;
		this.append.Enabled = this.valid && this.choices.CheckedItems.Count > 0;
		this.status.Text = this.valid ? "No errors. Saved changes take effect after restart."
			: $"Showing {errors.Count} error{(errors.Count == 1 ? "" : "s")}. Select an error to locate it.";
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
