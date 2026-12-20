using System;
using System.ComponentModel;
using System.Drawing;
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
		private readonly NumberedSource draft = NumberedSource.CreateDraft("assemblyDraft");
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
		internal AssemblyResult Result { get; private set; }

		public SourceAndFindingsForm()
		{
			SuspendLayout();
			var resources = new ComponentResourceManager(typeof(SourceAndFindingsForm));
			Icon = (Icon)resources.GetObject("$this.Icon");
			Name = "SourceAndFindingsForm";
			Text = "Assembly result";
			StartPosition = FormStartPosition.CenterParent;
			MinimizeBox = false;
			ShowInTaskbar = false;
			ClientSize = new Size(720, 480);
			MinimumSize = new Size(510, 340);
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
			=> this.sourceControl.MarkedFinding = args.SelectedFinding;

		internal void SetSource(string[] lines, ProgramLoader loader)
		{
			this.loader = loader;
			// A native text box would silently truncate the source at a NUL.
			this.editButton.Enabled = !Array.Exists(lines, line => line.Contains('\0'));
			this.draft.Input.Lines = this.editButton.Enabled ? lines : [];
			this.draft.Input.ClearUndo();
			this.draft.Input.Select(0, 0);
			ShowResult(loader.AssembleSource(lines));
		}

		private void ToggleEdit()
		{
			if (Result == null)
			{
				ShowResult(this.loader.AssembleSource(this.draft.Input.Lines));
				return;
			}

			Result = null;
			this.loadButton.Enabled = this.exportButton.Enabled = false;
			this.editButton.Text = "&Parse";
			var finding = this.findingListView.SelectedFinding;
			this.findingListView.Findings = null;
			this.sourceControl.Visible = false;
			this.draft.Visible = true;
			this.draft.Input.Focus();
			if (finding is { LineNumber: >= 0 })
			{
				int start = this.draft.Input.GetFirstCharIndexFromLine(finding.LineNumber);
				if (start >= 0)
					this.draft.Input.Select(start, 0);
			}
			this.draft.Input.ScrollToCaret();
			this.toolStripStatusLabel.Text = "Editing MIXAL. Parse to check changes. The source file stays unchanged.";
		}

		private void ShowResult(AssemblyResult result)
		{
			Result = result;
			this.draft.Visible = false;
			this.sourceControl.Visible = true;
			this.editButton.Text = "&Edit";
			this.sourceControl.Instructions = result.PreInstructions;
			this.sourceControl.Findings = result.Findings;
			this.findingListView.Findings = result.Findings;
			SetStatusBarText(result.Findings);
			this.loadButton.Enabled = this.exportButton.Enabled = result.Instances != null;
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
