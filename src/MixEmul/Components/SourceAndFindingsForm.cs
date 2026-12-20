using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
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
		private ProgramLoader loader;
		private MixalSource source;
		private readonly Func<string, bool> confirmSave;
		internal AssemblyResult Result { get; private set; }

		public SourceAndFindingsForm() : this(null) { }

		internal SourceAndFindingsForm(Func<string, bool> confirmSave)
		{
			this.confirmSave = confirmSave ?? (path => MessageBox.Show(this,
				$"Assembly succeeded. Save the edited MIXAL source to the following file?\n\n{path}",
				"Save MIXAL source", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
			SuspendLayout();
			var resources = new ComponentResourceManager(typeof(SourceAndFindingsForm));
			Icon = (Icon)resources.GetObject("$this.Icon");
			Name = "SourceAndFindingsForm";
			Text = "Assembly result";
			MinimizeBox = false;
			ShowInTaskbar = false;
			ClientSize = new Size(568, 405);
			MinimumSize = new Size(400, 280);
			var strip = new StatusStrip();
			strip.Items.Add(this.toolStripStatusLabel);
			var close = ActionButton("_closeButton", "&Close");
			close.DialogResult = DialogResult.Cancel;
			CancelButton = close;
			this.loadButton.DialogResult = DialogResult.OK;
			var split = CreateSplit(this.sourceControl, this.draft, this.findingListView,
				this.editButton, this.loadButton, this.exportButton, close);
			Controls.AddRange([split, strip]);
			ResumeLayout(true);
			this.editButton.Click += (_, _) => ToggleEdit();
			this.exportButton.Click += ExportButton_Click;
			this.draft.BindFindings(this.findingListView, this.sourceControl.SourceColumn);
			this.findingListView.SelectionChanged += FindingListView_SelectionChanged;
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
				this.draft.SelectFinding(finding, this.sourceControl.SourceColumn(finding));
		}

		internal void SetSource(MixalSource source, ProgramLoader loader)
		{
			this.loader = loader;
			this.source = source;
			// A native text box would silently truncate the source at a NUL.
			this.editButton.Enabled = !source.Text.Contains('\0');
			this.draft.Input.Text = this.editButton.Enabled ? source.Text : string.Empty;
			this.draft.Input.ClearUndo();
			this.draft.Input.Select(0, 0);
			Parse(source.Text);
		}

		private void ToggleEdit()
		{
			if (Result == null)
			{
				string text = this.draft.Input.Text.Replace("\n", Environment.NewLine);
				Parse(text);
				if (Result.Instances != null && text != this.source.Text)
					OfferSave(text);
				return;
			}

			Result = null;
			this.loadButton.Enabled = this.exportButton.Enabled = false;
			this.editButton.Text = "&Parse";
			var finding = this.findingListView.SelectedFinding;
			this.sourceControl.Visible = false;
			this.draft.Visible = true;
			this.draft.Input.Focus();
			this.draft.Input.Select(this.draft.Input.SelectionStart, 0);
			SelectFinding(finding);
			this.toolStripStatusLabel.Text = "Editing MIXAL. Parse to check changes and optionally save.";
		}

		private void OfferSave(string text)
		{
			if (!this.confirmSave(this.source.Path))
				return;
			try
			{
				this.source.Save(text);
			}
			catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
			{
				MessageBox.Show(this, error.Message, "Could not save MIXAL source", MessageBoxButtons.OK, MessageBoxIcon.Error);
			}
		}

		private void Parse(string text)
		{
			// Match File.ReadAllLines even when the file ends in a newline.
			using var reader = new StringReader(text);
			var lines = new List<string>();
			while (reader.ReadLine() is { } line)
				lines.Add(line);
			Result = this.loader.AssembleSource([.. lines]);
			this.draft.Visible = false;
			this.sourceControl.Visible = true;
			this.editButton.Text = "&Edit";
			this.sourceControl.Instructions = Result.PreInstructions;
			this.sourceControl.Findings = Result.Findings;
			this.findingListView.Findings = Result.Findings;
			SetStatusBarText(Result.Findings);
			this.loadButton.Enabled = this.exportButton.Enabled = Result.Instances != null;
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
