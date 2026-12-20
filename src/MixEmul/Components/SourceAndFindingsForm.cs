using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using MixAssembler.Instruction;
using System.Windows.Forms;
using MixAssembler;
using MixAssembler.Finding;
using MixGui.Utils;
using MixLib.Misc;
using static MixGui.Components.SourceDialogLayout;

namespace MixGui.Components
{
	public class SourceAndFindingsForm : Form
	{
		private readonly AssemblyFindingListView findingListView = new() { Name = "_findingListView" };
		private readonly SourceCodeControl sourceControl = new() { Name = "_sourceControl", Dock = DockStyle.Fill };
		private readonly ToolStripStatusLabel toolStripStatusLabel = new();
		private readonly NumberedSource draft = NumberedSource.CreateDraft("assemblyDraft", SourceLanguage.Mixal);
		private readonly Button editButton = ActionButton("_editButton", "&Edit");
		private readonly Button loadButton = ActionButton("_loadButton", "&Load");
		private readonly Button exportButton = ActionButton("_exportButton", "&Export...");
		private readonly SaveFileDialog saveExportFileDialog = new()
		{
			DefaultExt = "mixdeck",
			Filter = "MixEmul card deck files|*.mixdeck|All files|*.*",
			Title = "Specify export file name"
		};
		private const string SourceFilter = "MIXAL program (*.mixal)|*.mixal|All files (*.*)|*.*";
		private readonly TextBox pathBox = FileBox("sourcePath");
		private readonly Button saveButton = ActionButton("saveSource", "&Save...");
		private readonly Func<string, string> chooseSavePath;
		private readonly Func<string> chooseOpenPath;
		private Dictionary<int, ParsedSourceLine> parsedLines = [];
		private string declinedText;
		private ProgramLoader loader;
		private MixalSource source;
		private readonly Func<string, bool> confirmSave;
		internal string SourcePath => this.source?.Path;
		private string DraftText => this.draft.Input.Text.Replace("\n", Environment.NewLine);
		internal AssemblyResult Result { get; private set; }

		public SourceAndFindingsForm() : this(null) { }

		internal SourceAndFindingsForm(Func<string, bool> confirmSave, Func<string, string> chooseSavePath = null, Func<string> chooseOpenPath = null)
		{
			this.chooseSavePath = chooseSavePath ?? ChooseSavePath;
			this.chooseOpenPath = chooseOpenPath;
			this.confirmSave = confirmSave ?? (_ => MessageBox.Show(this, "Assembly succeeded. Save the changed program?",
				"Save MIXAL source", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
			SuspendLayout();
			var resources = new ComponentResourceManager(typeof(SourceAndFindingsForm));
			Icon = (Icon)resources.GetObject("$this.Icon");
			Name = "SourceAndFindingsForm";
			Text = "Enter program";
			MinimizeBox = false;
			ShowInTaskbar = false;
			ClientSize = new Size(568, 441);
			MinimumSize = new Size(400, 316);
			var strip = new StatusStrip();
			strip.Items.Add(this.toolStripStatusLabel);
			var close = ActionButton("_closeButton", "&Close");
			close.DialogResult = DialogResult.Cancel;
			CancelButton = close;
			this.loadButton.DialogResult = DialogResult.OK;
			var split = CreateSplit(this.sourceControl, this.draft, this.findingListView,
				this.pathBox, this.saveButton, this.editButton, this.loadButton, this.exportButton, close);
			Controls.AddRange([split, strip]);
			this.saveButton.Enabled = false;
			this.saveButton.Click += (_, _) => SaveSource();
			this.draft.Input.TextChanged += (_, _) => UpdateSaveButton();
			ResumeLayout(true);
			this.editButton.Click += (_, _) => ToggleEdit();
			this.exportButton.Click += ExportButton_Click;
			this.sourceControl.Preview.BindEditor(() =>
			{
				if (!this.editButton.Enabled)
					return null;
				BeginEditing(selectFinding: false);
				return this.draft.Input;
			}, this.sourceControl.OriginalColumn);
			this.draft.BindFindings(this.findingListView, CheckDraft, SourceColumn);
			this.findingListView.SelectionChanged += FindingListView_SelectionChanged;
		}

		private void UpdateSaveButton()
			=> this.saveButton.Enabled = this.source != null && this.editButton.Enabled && DraftText != this.source.Text;

		protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
		{
			switch (keyData)
			{
				case Keys.Control | Keys.N: NewSource(); return true;
				case Keys.Control | Keys.O:
					if (CanReplace()) OpenSource(this, this.loader);
					return true;
				case Keys.Control | Keys.S: this.saveButton.PerformClick(); return true;
				default: return base.ProcessCmdKey(ref msg, keyData);
			}
		}

		private void NewSource()
		{
			if (CanReplace())
				StartProgram(this.loader);
		}

		private string ChooseOpenPath(IWin32Window owner)
		{
			using var dialog = new OpenFileDialog
			{
				Filter = SourceFilter, Title = "Open MIXAL source", RestoreDirectory = true,
				InitialDirectory = Path.GetDirectoryName(SourcePath)
			};
			return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
		}

		private string ChooseSavePath(string path)
		{
			using var dialog = new SaveFileDialog
			{
				Filter = SourceFilter, Title = "Save MIXAL source", RestoreDirectory = true, DefaultExt = "mixal",
				InitialDirectory = Path.GetDirectoryName(path), FileName = Path.GetFileName(path)
			};
			return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
		}

		internal bool OpenSource(IWin32Window owner, ProgramLoader loader)
		{
			string path = this.chooseOpenPath == null ? ChooseOpenPath(owner) : this.chooseOpenPath();
			if (path == null)
				return false;
			var loaded = loader.ReadProgram(path);
			if (loaded == null || loaded.Text.Contains('\0'))
			{
				MessageBox.Show(owner, "Unable to read the selected file as MIXAL text.", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
				return false;
			}
			SetSource(loaded, loader);
			return true;
		}

		private bool SaveSource()
		{
			if (this.chooseSavePath(SourcePath) is not string path)
				return false;
			try
			{
				this.source.Save(path, DraftText);
				this.pathBox.Text = SourcePath;
				UpdateSaveButton();
				this.declinedText = null;
				return true;
			}
			catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
			{
				MessageBox.Show(this, error.Message, "Could not save MIXAL source", MessageBoxButtons.OK, MessageBoxIcon.Error);
				return false;
			}
		}

		private bool CanReplace()
		{
			var text = DraftText;
			if (this.source == null || text == this.source.Text || text == this.declinedText)
				return true;

			return MessageBox.Show(this, "Save the changed program before continuing?", Text,
				MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question) switch
			{
				DialogResult.Yes => SaveSource(),
				DialogResult.No => true,
				_ => false
			};
		}

		protected override void OnFormClosing(FormClosingEventArgs e)
		{
			if (!CanReplace())
				e.Cancel = true;
			base.OnFormClosing(e);
		}

		public void UpdateLayout()
		{
			this.sourceControl.UpdateLayout();
			this.draft.ApplySettings();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				this.saveExportFileDialog?.Dispose();
			base.Dispose(disposing);
		}

		private void FindingListView_SelectionChanged(AssemblyFindingListView sender, AssemblyFindingListView.SelectionChangedEventArgs args)
		{
			if (Result != null)
				this.sourceControl.MarkedFinding = args.SelectedFinding;
			else
				SelectFinding(args.SelectedFinding);
		}

		private void SelectFinding(AssemblyFinding finding)
		{
			if (finding != null)
				this.draft.SelectFinding(finding, SourceColumn(finding));
		}

		private int SourceColumn(AssemblyFinding finding)
			=> this.parsedLines.TryGetValue(finding.LineNumber, out var line) ? line.GetSourceStart(finding.LineSection) : 0;

		internal void StartProgram(ProgramLoader loader)
		{
			InitializeSource(new MixalSource(), loader);
			this.findingListView.Findings = null;
			this.parsedLines.Clear();
			BeginEditing();
			ActiveControl = this.draft.Input;
		}

		internal void SetSource(MixalSource source, ProgramLoader loader)
		{
			InitializeSource(source, loader);
			Parse(source.Text);
		}

		private void InitializeSource(MixalSource source, ProgramLoader loader)
		{
			this.loader = loader;
			this.source = source;
			this.pathBox.Text = SourcePath ?? "Untitled";
			this.declinedText = null;
			// A native text box would silently truncate the source at a NUL.
			this.editButton.Enabled = !source.Text.Contains('\0');
			this.draft.Input.Text = this.editButton.Enabled ? source.Text.Replace("\r\n", "\n") : string.Empty;
			UpdateSaveButton();
			this.draft.Input.ClearUndo();
			this.draft.Input.Select(0, 0);
		}

		private void ToggleEdit()
		{
			if (Result == null)
			{
				string text = DraftText;
				var scroll = SourcePreview.GetScrollPosition(this.draft.Input);
				Parse(text);
				SourcePreview.SetScrollPosition(this.sourceControl.Preview, scroll);
				if (Result.Instances != null && text != this.source.Text)
				{
					if (!this.confirmSave(SourcePath))
						this.declinedText = text;
					else if (!SaveSource())
						BeginEditing();
				}
				return;
			}
			if (this.findingListView.SelectedFinding is { LineNumber: >= 0 })
				BeginEditing();
			else
				this.sourceControl.Preview.BeginAtSelection();
		}

		private void BeginEditing(bool selectFinding = true)
		{
			Result = null;
			this.loadButton.Enabled = this.exportButton.Enabled = false;
			this.editButton.Text = "&Parse";
			var finding = this.findingListView.SelectedFinding;
			this.sourceControl.Visible = false;
			this.draft.Visible = true;
			this.draft.Input.Focus();
			this.draft.Input.Select(this.draft.Input.SelectionStart, 0);
			if (selectFinding)
				SelectFinding(finding);
			this.toolStripStatusLabel.Text = "Editing MIXAL. Click Parse before loading or exporting.";
		}

		private AssemblyFindingCollection CheckDraft()
		{
			var result = Assemble(this.draft.Input.Text);
			var issues = new AssemblyFindingCollection();
			foreach (var finding in result.Findings)
				if (finding.Severity is Severity.Error or Severity.Warning)
					issues.Add(finding);
			this.toolStripStatusLabel.Text = issues.Count == 0 ? "No errors. Click Parse to enable loading and export."
				: $"Editing MIXAL. Errors and warnings: {issues.Count}.";
			return issues;
		}

		private AssemblyResult Assemble(string text)
		{
			// Match File.ReadAllLines even when the file ends in a newline.
			using var reader = new StringReader(text);
			var lines = new List<string>();
			while (reader.ReadLine() is { } line)
				lines.Add(line);
			var result = this.loader.AssembleSource([.. lines]);
			this.parsedLines = result.PreInstructions.OfType<ParsedSourceLine>().ToDictionary(line => line.LineNumber);
			return result;
		}

		private void Parse(string text)
		{
			Result = Assemble(text);
			this.draft.Visible = false;
			this.sourceControl.Visible = true;
			this.editButton.Text = "&Edit";
			this.sourceControl.Instructions = Result.PreInstructions;
			this.sourceControl.Findings = Result.Findings;
			this.findingListView.Findings = Result.Findings;
			SetStatusBarText(Result.Findings);
			this.loadButton.Enabled = this.exportButton.Enabled = Result.Instances != null;
			ActiveControl = this.sourceControl.Preview;
		}

		private void SetStatusBarText(AssemblyFindingCollection findings)
		{
			var severityNames = Enum.GetNames<Severity>();
			int[] severityCounts = new int[severityNames.Length];

			foreach (AssemblyFinding finding in findings)
				severityCounts[(int)finding.Severity]++;


			string message = "0";
			int currentSeverityIndex = 0;

			for (int i = 0; i < severityCounts.Length; i++)
			{
				if (severityCounts[i] <= 0)
					continue;

				string severityText = severityCounts[i] + " " + severityNames[i].ToLower();

				message = currentSeverityIndex switch
				{
					0 => severityText,
					1 => severityText + " and " + message,
					_ => severityText + ", " + message,
				};

				currentSeverityIndex++;
			}

			message = "Showing " + message + " message";

			if (findings.Count != 1)
				message += 's';

			this.toolStripStatusLabel.Text = message;
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public ImageList SeverityImageList
		{
			get => this.findingListView.SeverityImageList;
			set => this.findingListView.SeverityImageList = value;
		}

		private void ExportButton_Click(object sender, EventArgs e)
		{
			if (this.saveExportFileDialog.ShowDialog(this) == DialogResult.OK)
			{
				try
				{
					CardDeckExporter.ExportInstructions(this.saveExportFileDialog.FileName, Result.Instances);
					MessageBox.Show(this, "Program successfully exported.", "Export successful", MessageBoxButtons.OK, MessageBoxIcon.Information);
				}
				catch (Exception ex)
				{
					MessageBox.Show(this, "Error while exporting program: " + ex.Message, "Error while exporting", MessageBoxButtons.OK, MessageBoxIcon.Hand);
				}
			}
		}
	}
}
