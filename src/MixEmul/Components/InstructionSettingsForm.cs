using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MixGui.Settings;
using MixLib;
using static MixGui.Components.SourceDialogLayout;

namespace MixGui.Components;

internal sealed class InstructionSettingsForm : Form
{
	private readonly InstructionSettings settings;
	private readonly NumberedSource listing;
	private readonly InstructionJsonView preview = new();
	private readonly AssemblyFindingListView findings = new();
	private readonly ToolStripStatusLabel status = new();
	private readonly NumberedSource draft = NumberedSource.CreateDraft("jsonDraft", SourceLanguage.Json);
	private readonly Button save = ActionButton("saveJson", "&Save");
	private readonly Button edit = ActionButton("editJson", "&Edit");
	private readonly Button append = ActionButton("appendDeclarations", "&Add to JSON");
	private readonly CheckedListBox choices = new() { Name = "declarations", Dock = DockStyle.Fill, CheckOnClick = true, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };
	private readonly Panel declarations = new() { Dock = DockStyle.Top, Height = 80, Padding = new Padding(8, 0, RightMargin, ButtonGap) };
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
		ClientSize = new Size(568, 465);
		MinimumSize = new Size(400, 420);
		var strip = new StatusStrip();
		strip.Items.Add(this.status);
		this.listing = new NumberedSource(this.preview);
		var close = ActionButton("close", "&Close");
		close.DialogResult = DialogResult.Cancel;
		CancelButton = close;
		var split = CreateSplit(this.listing, this.draft, this.findings, this.edit, this.save, close);
		this.findings.SeverityImageList = severityImages;
		this.draft.BindFindings(this.findings, () =>
		{
			var errors = InstructionJsonView.ValidateDraft(this.draft.Input.Text);
			this.status.Text = errors.Count == 0 ? "No errors. Click Parse to enable saving."
				: $"Editing JSON. Errors found: {errors.Count}.";
			return errors;
		});
		this.findings.SelectionChanged += (_, args) =>
		{
			if (this.editing)
				this.draft.SelectFinding(args.SelectedFinding);
			else
				this.preview.Mark(args.SelectedFinding);
		};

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
			settings.Save(this.draft.Input.Text.Replace("\n", Environment.NewLine));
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

	private static TextBox FileBox(string name)
		=> new() { Name = name, ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill };

	private static Control PathRow(string label, TextBox path, Button button)
	{
		var row = new Panel { Dock = DockStyle.Top, Height = ButtonHeight + ButtonGap, Padding = new Padding(8, 0, RightMargin, ButtonGap) };
		var field = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 4, ColumnGap, 0) };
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

	private Control CreateModuleRow(Configuration configuration, Func<IWin32Window, bool> reload)
	{
		var row = new Panel { Dock = DockStyle.Top, Height = ButtonHeight + ButtonGap + 8, Padding = new Padding(8, 8, RightMargin, ButtonGap) };
		var discover = new CheckBox
		{
			Name = "discoverInstructions", Text = "&Discover instruction comments", AutoSize = true,
			Checked = configuration.DiscoverInstructionComments, Dock = DockStyle.Left
		};
		var reloadButton = ActionButton("reloadExtensions", "&Reload");
		reloadButton.Dock = DockStyle.Right;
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
		var actions = new Panel { Dock = DockStyle.Right, Width = this.append.PreferredSize.Width + ColumnGap, Padding = new Padding(ColumnGap, 0, 0, 0) };
		this.append.Dock = DockStyle.Top;
		actions.Controls.Add(this.append);
		this.declarations.Controls.AddRange([this.choices, actions]);
		this.choices.ItemCheck += (_, e) => this.append.Enabled = this.valid && !this.editing &&
			this.choices.CheckedItems.Count + (e.NewValue == CheckState.Checked ? 1 : -1) > 0;
		this.append.Click += (_, _) => TryAction(() =>
		{
			var selected = this.choices.CheckedItems.Cast<ModuleDeclaration>().ToArray();
			var candidate = InstructionConfiguration.Append(this.draft.Input.Text, selected.Select(item => item.Definition));
			this.draft.Input.Text = candidate.ReplaceLineEndings();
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
		this.draft.Input.Text = json.ReplaceLineEndings();
		this.draft.Input.Select(0, 0);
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
		this.listing.Visible = false;
		this.draft.Visible = true;
		this.draft.Input.Focus();
		this.draft.Input.Select(this.draft.Input.SelectionStart, 0);
		this.draft.SelectFinding(finding);
		this.status.Text = "Editing JSON. Click Parse to check your changes.";
	}

	private void ParseDraft()
	{
		this.editing = false;
		this.draft.Visible = false;
		this.listing.Visible = true;
		this.edit.Text = "&Edit";
		var errors = this.preview.ShowSource(this.draft.Input.Text);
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
