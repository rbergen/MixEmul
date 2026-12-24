using System;
using System.Collections.Generic;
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
	private readonly CheckBox discover = new()
	{
		Name = "discoverInstructions", AccessibleName = CommentLabel.Caption, AutoSize = true, Dock = DockStyle.Left
	};
	private readonly NumberedSource listing;
	private readonly InstructionJsonView preview = new();
	private readonly AssemblyFindingListView findings = new();
	private readonly ToolStripStatusLabel status = new();
	private readonly NumberedSource draft = NumberedSource.CreateDraft("jsonDraft", SourceLanguage.Json);
	private readonly Button save = ActionButton("saveJson", "&Save");
	private readonly Button edit = ActionButton("editJson", "&Edit");
	private readonly Button append = ActionButton("appendDeclarations", "&Add to JSON");
	private readonly CheckedListBox choices = new()
	{
		Name = "declarations", Dock = DockStyle.Fill, CheckOnClick = true, FormattingEnabled = true,
		HorizontalScrollbar = true, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false
	};
	private readonly HorizontalSplitContainer sections = new()
	{
		Name = "instructionSections", Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1,
		Size = new Size(568, 480), SplitterDistance = 104, Panel1MinSize = 60, Panel2MinSize = 252
	};
	private readonly TextBox modulePath = FileBox("modulePath");
	private readonly Panel declarations = new() { Dock = DockStyle.Fill, Padding = new Padding(8, 0, RightMargin, ButtonGap) };
	private readonly TextBox sourcePath = FileBox("sourcePath");
	private SourceDocument destination;
	private string loadedJson = string.Empty;
	private readonly Func<bool> confirmDiscard;
	private bool editing;
	private InstructionSet draftInstructions;
	private IReadOnlyDictionary<ModuleDeclaration, ExtensionFinding> conflicts;

	public InstructionSettingsForm(InstructionSettings settings, Configuration configuration, Func<IWin32Window, bool> reload,
		ImageList severityImages = null, Func<bool> confirmDiscard = null, Action saved = null)
	{
		this.settings = settings;
		this.confirmDiscard = confirmDiscard ?? (() => MessageBox.Show(this, "Discard unsaved changes to the instruction JSON?",
			Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes);
		SuspendLayout();
		Text = "Instruction extensions";
		StartPosition = FormStartPosition.CenterParent;
		MinimizeBox = false;
		ShowInTaskbar = false;
		ClientSize = new Size(568, 540);
		Padding = new Padding(5, 5, 5, 0);
		MinimumSize = new Size(400, 500);
		var strip = new StatusStrip();
		strip.Items.Add(this.status);
		this.listing = new NumberedSource(this.preview);
		var close = ActionButton("close", "&Close");
		close.DialogResult = DialogResult.Cancel;
		CancelButton = close;
		var path = FileBox("configurationPath");
		path.Text = settings.PathForSave;
		var split = CreateSplit(this.listing, this.draft, this.findings, path, this.save, close);
		var editColumn = new Panel
		{
			Dock = DockStyle.Right, Width = ColumnGap + this.edit.Width + RightMargin,
			Padding = new Padding(ColumnGap, 0, RightMargin, 0)
		};
		this.edit.Dock = DockStyle.Top;
		editColumn.Controls.Add(this.edit);
		split.Panel1.Controls.Add(editColumn);
		// Reserve the full width of the save row before docking the editor column.
		split.Panel1.Controls.SetChildIndex(editColumn, split.Panel1.Controls.Count - 2);
		this.findings.SeverityImageList = severityImages;
		this.preview.BindEditor(this.draft.Input, () => BeginEditing(selectFinding: false));
		this.draft.BindFindings(this.findings, () =>
		{
			var errors = InstructionJsonView.ValidateDraft(this.draft.Input.Text, out this.draftInstructions);
			UpdateChoices();
			RefreshStatus(errors.Count == 0 ? "No errors. Click Confirm to review changes."
				: $"Editing JSON. Errors found: {errors.Count}.");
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
		this.sections.Panel1.Controls.Add(Section("Instructions identified in module comments", this.declarations));
		this.sections.Panel2.Controls.Add(Section("Persisted instruction definitions (JSON)", split,
			PathRow("Source:", this.sourcePath, open, DockStyle.Top)));
		Controls.AddRange([this.sections, strip, CreateModuleRow(configuration, reload)]);
		AddDeclarationControls();
		RefreshDeclarations();
		this.modulePath.SizeChanged += (_, _) => this.modulePath.ScrollToCaret();
		this.save.Enabled = false;
		this.edit.Click += (_, _) => ToggleEdit();
		this.save.Click += (_, _) => TryAction(() =>
		{
			settings.Save(this.destination, this.draft.Input.Text);
			this.loadedJson = this.destination.Text;
			this.sourcePath.Text = this.destination.Path;
			this.save.Enabled = false;
			RefreshStatus("Saved. Restart MixEmul to apply the new instruction set.");
			if (saved != null)
				saved();
			else
				MessageBox.Show(this, "Saved. Restart MixEmul to apply the new instruction set.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
		});
		Shown += (_, _) => TryAction(() =>
		{
			this.destination = settings.OpenDocument();
			ShowFile(this.destination.Path, this.destination.Text);
		});
		ResumeLayout(true);
	}

	protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
	{
		switch (keyData)
		{
			case Keys.Alt | Keys.I:
				this.discover.Checked = !this.discover.Checked;
				return true;
			case Keys.Control | Keys.O: OpenFile(); return true;
			case Keys.Control | Keys.S: this.save.PerformClick(); return true;
			default: return base.ProcessCmdKey(ref msg, keyData);
		}
	}

	// Lay out the entire caption in one text run so the link shares the checkbox label's baseline and spacing.
	private sealed class CommentLabel : LinkLabel
	{
		private const string Prefix = "Process ";
		private const string HelpText = "instruction comments";
		internal const string Caption = Prefix + HelpText;
		private readonly CheckBox check;
		private bool pressed;

		internal CommentLabel(CheckBox check)
		{
			this.check = check;
			Name = "instructionCommentsHelp";
			AccessibleName = "Instruction comment format";
			Text = Caption;
			LinkArea = new LinkArea(Prefix.Length, HelpText.Length);
			TextAlign = ContentAlignment.MiddleLeft;
			AutoSize = true;
			Dock = DockStyle.Left;
		}

		protected override void OnMouseDown(MouseEventArgs e)
		{
			this.pressed = e.Button == MouseButtons.Left && PointInLink(e.X, e.Y) == null;
			base.OnMouseDown(e);
		}

		protected override void OnMouseUp(MouseEventArgs e)
		{
			bool toggle = this.pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)
				&& PointInLink(e.X, e.Y) == null;
			this.pressed = false;
			base.OnMouseUp(e);
			if (toggle)
			{
				this.check.Focus();
				this.check.Checked = !this.check.Checked;
			}
		}
	}

	private static GroupBox Section(string title, params Control[] controls)
	{
		var group = new GroupBox { Text = title, Dock = DockStyle.Fill, Padding = new Padding(5) };
		group.Controls.AddRange(controls);
		return group;
	}

	private string statusMessage;

	private void RefreshStatus(string message = null)
	{
		this.statusMessage = message ?? this.statusMessage;
		this.status.Text = this.discover.Checked != this.settings.CommentsProcessed
			? "Reload module code to apply." : this.statusMessage;
	}

	private Control CreateModuleRow(Configuration configuration, Func<IWin32Window, bool> reload)
	{
		var options = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 0, 0, 0) };
		this.discover.Checked = configuration.DiscoverInstructionComments;
		var help = new CommentLabel(this.discover);
		help.LinkClicked += (_, _) =>
		{
			using var dialog = new InstructionCommentsHelp();
			dialog.ShowDialog(this);
		};
		var reloadButton = ActionButton("reloadExtensions", "&Reload");
		reloadButton.Enabled = reload != null;
		options.Controls.AddRange([help, this.discover]);
		var row = Section("Extension module (MIXAL)", options, PathRow("Source:", this.modulePath, reloadButton, DockStyle.Top));
		row.Dock = DockStyle.Top;
		row.Height = Font.Height + row.Padding.Vertical + ButtonHeight * 2 + ButtonGap;
		this.discover.TabIndex = 0;
		help.TabIndex = 1;
		this.discover.CheckedChanged += (_, _) =>
		{
			configuration.DiscoverInstructionComments = this.discover.Checked;
			RefreshDeclarations();
			RefreshStatus();
		};
		reloadButton.Click += (_, _) =>
		{
			if (!reload(this))
			{
				RefreshStatus("Module unchanged.");
				return;
			}
			RefreshDeclarations();
			RefreshStatus($"Module reloaded. Instructions identified in comments: {this.choices.Items.Count}.");
		};
		return row;
	}

	private void AddDeclarationControls()
	{
		var actions = new Panel { Dock = DockStyle.Right, Width = this.append.PreferredSize.Width + ColumnGap, Padding = new Padding(ColumnGap, 0, 0, 0) };
		this.append.Dock = DockStyle.Top;
		actions.Controls.Add(this.append);
		this.declarations.Controls.AddRange([this.choices, actions]);
		this.choices.Format += (_, e) =>
		{
			if (e.ListItem is ModuleDeclaration item && this.conflicts?.GetValueOrDefault(item) is { } conflict)
				e.Value = $"{item}   {DescribeConflict(conflict)}";
		};
		this.choices.ItemCheck += (_, e) =>
		{
			var item = (ModuleDeclaration)this.choices.Items[e.Index];
			if (e.NewValue != CheckState.Unchecked && (!this.choices.Enabled || this.conflicts.ContainsKey(item)))
			{
				e.NewValue = CheckState.Unchecked;
				return;
			}
			int delta = e.NewValue == CheckState.Unchecked ? -1 : 1;
			this.append.Enabled = this.choices.Enabled && this.choices.CheckedItems.Count + delta > 0;
		};
		this.append.Click += (_, _) => TryAction(() =>
		{
			var selected = this.choices.CheckedItems.Cast<ModuleDeclaration>().ToArray();
			var candidate = InstructionConfiguration.Append(this.draft.Input.Text, selected.Select(item => item.Definition));
			this.draft.Input.Text = candidate.ReplaceLineEndings("\n");
			ParseDraft();
		});
	}

	private static string DescribeConflict(ExtensionFinding conflict) => conflict switch
	{
		{ EarlierLine: int line } => $"Conflict with {conflict.Existing.Mnemonic} on line {line}",
		{ Issue: ExtensionIssue.Duplicate } => "Already in JSON",
		{ Issue: ExtensionIssue.NameConflict } => $"Conflict with JSON: {string.Join(", ", conflict.Differences)}",
		{ Issue: ExtensionIssue.EncodingConflict } => $"Conflict: opcode {conflict.Definition.Opcode}, field {conflict.Definition.Field} used by {conflict.Existing?.Mnemonic ?? conflict.ExistingName}",
		_ => conflict.Message
	};

	private void UpdateChoices()
	{
		this.conflicts = this.draftInstructions == null ? null : this.settings.Declarations?.Compare(this.draftInstructions);
		this.choices.Enabled = !this.editing && this.conflicts != null;
		// Formatted labels change without replacing the items. Recalculate their scroll width.
		int width = 0;
		for (int i = 0; i < this.choices.Items.Count; i++)
		{
			var item = (ModuleDeclaration)this.choices.Items[i];
			if (this.choices.GetItemChecked(i) && this.conflicts?.ContainsKey(item) == true)
				this.choices.SetItemChecked(i, false);
			int labelWidth = TextRenderer.MeasureText(this.choices.GetItemText(item), this.choices.Font).Width;
			width = Math.Max(width, labelWidth + this.choices.ItemHeight + ColumnGap);
		}
		this.choices.HorizontalExtent = width;
		this.choices.Invalidate();
		this.append.Enabled = this.choices.Enabled && this.choices.CheckedItems.Count > 0;
	}

	private void RefreshDeclarations()
	{
		this.choices.Items.Clear();
		foreach (var declaration in this.settings.Declarations?.Identified ?? [])
			this.choices.Items.Add(declaration);
		this.modulePath.Text = this.settings.ModulePath ?? "No module loaded";
		this.modulePath.SelectionStart = this.modulePath.TextLength;
		this.modulePath.ScrollToCaret();
		this.sections.Panel1Collapsed = !this.discover.Checked;
		UpdateChoices();
	}

	private void OpenFile()
	{
		using var open = new OpenFileDialog { Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*", RestoreDirectory = true };
		if (open.ShowDialog(this) == DialogResult.OK && CanDiscard())
			TryAction(() =>
			{
				var file = new SourceDocument(open.FileName);
				if (string.Equals(file.Path, this.settings.PathForSave, StringComparison.OrdinalIgnoreCase))
					this.destination = file;
				ShowFile(file.Path, file.Text);
			});
	}

	private bool CanDiscard() => this.draft.Input.Text == this.loadedJson || this.confirmDiscard();

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (!CanDiscard())
			e.Cancel = true;
		base.OnFormClosing(e);
	}

	internal void ShowFile(string path, string json)
	{
		// Native text controls truncate at NUL. Never validate a truncated file as a valid draft.
		if (json.Contains('\0'))
			throw new System.Text.Json.JsonException("The selected file contains a NUL character.");
		foreach (int index in this.choices.CheckedIndices.Cast<int>().ToArray())
			this.choices.SetItemChecked(index, false);
		this.sourcePath.Text = path;
		this.loadedJson = json.ReplaceLineEndings("\n");
		this.draft.ResetDraft(this.loadedJson);
		ParseDraft();
	}

	private void ToggleEdit()
	{
		if (this.editing)
		{
			this.preview.ParseDraft(ParseDraft, () => this.findings.SelectedFinding != null);
			return;
		}

		if (this.findings.SelectedFinding != null)
			BeginEditing(selectFinding: true);
		else
			this.preview.BeginAtSelection();
	}

	private void BeginEditing(bool selectFinding)
	{
		this.editing = true;
		this.edit.Text = "Con&firm";
		this.save.Enabled = this.append.Enabled = this.choices.Enabled = false;
		var finding = this.findings.SelectedFinding;
		this.listing.Visible = false;
		this.draft.Visible = true;
		this.draft.Input.Focus();
		this.draft.Input.Select(this.draft.Input.SelectionStart, 0);
		if (selectFinding)
			this.draft.SelectFinding(finding);
		RefreshStatus("Editing JSON. Click Confirm to check your changes.");
	}

	private void ParseDraft()
	{
		this.editing = false;
		this.draft.Visible = false;
		this.listing.Visible = true;
		this.edit.Text = "&Edit";
		var errors = this.preview.ShowSource(this.draft.Input.Text, out this.draftInstructions);
		this.findings.Findings = errors;
		ActiveControl = this.preview;
		UpdateChoices();
		this.save.Enabled = this.draftInstructions != null && this.destination != null && this.draft.Input.Text != this.destination.Text;
		RefreshStatus(this.draftInstructions != null ? (this.save.Enabled ? "No errors. Saved changes take effect after restart." : "No changes to save.")
			: $"Showing {errors.Count} error{(errors.Count == 1 ? "" : "s")}. Select an error to locate it.");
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
