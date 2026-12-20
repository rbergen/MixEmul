using System;
using System.ComponentModel;
using System.IO;
using System.Windows.Forms;
using MixGui.Utils;
using MixLib.Device;
using MixLib.Type;

namespace MixGui.Components
{
	public partial class BinaryFileDeviceEditor : UserControl
	{
		public delegate FileStream OpenStreamCallback(string FilePath, FileMode fileMode, FileAccess fileAccess, FileShare fileShare);
		public delegate long CalculateBytePositionCallback(long record);
		public delegate IFullWord[] ReadWordsCallback(Stream stream, int wordCount);
		public delegate void WriteWordsCallback(Stream stream, int wordCount, IFullWord[] words);
		public delegate long CalculateRecordCountCallback(FileStream stream);

		private readonly DeviceFileMonitor monitor;
		private readonly DeviceEditorFields fields;

		private FileBasedDevice device;
		private IFullWord[] recordReadWords;
		private IFullWord[] recordEditWords;
		private long lastReadRecord;
		private long lastReadLength;
		private byte[] recordSnapshot;
		private long deviceRecordCount;
		private long deviceWordsPerRecord;
		private OpenStreamCallback openStream;
		private CalculateBytePositionCallback calculateBytePosition;
		private ReadWordsCallback readWords;
		private WriteWordsCallback writeWords;
		private CalculateRecordCountCallback calculateRecordCount;
		private readonly int readOnlyGap;
		private bool initialized;
		private bool showReadOnly;
		private int editorListWithButtonsHeight;
		private readonly string recordLabelFormatString;
		private string recordName;

		public BinaryFileDeviceEditor()
		{
			InitializeComponent();
			this.fields = new(this.saveButton, this.revertButton, this.readOnlyCheckBox);
			this.monitor = new DeviceFileMonitor(this, () => LoadRecord(LoadErrorHandlingMode.RetryOnError), () => this.fields.ChangesPending);
			this.components.Add(this.monitor);
			this.wordEditorList.BeforeScroll += this.fields.Commit;

			this.readOnlyGap = this.recordUpDown.Top;
			this.editorListWithButtonsHeight = this.wordEditorList.Height;
			this.recordLabelFormatString = this.recordLabel.Text;
			this.calculateRecordCount = null;
			RecordName = "record";
			this.showReadOnly = true;
			SetDeviceRecordCount(1);
		}

		internal FileBasedDevice Device => this.device;

		public long DeviceRecordCount
			=> this.deviceRecordCount;

		public bool SupportsAppending
			=> this.calculateRecordCount != null && !this.readOnlyCheckBox.Checked;

		private bool LoadRecord()
			=> LoadRecord(LoadErrorHandlingMode.SilentIfSameRecord);

		public bool WriteRecord()
			=> WriteRecord(false);

		public new void Update()
			=> this.wordEditorList.Update();

		public bool SaveCurrentSector()
			=> WriteRecord(true);

		private bool ProcessRecordSelectionChange()
			=> WriteRecord() && LoadRecord(LoadErrorHandlingMode.SilentIfSameRecord, refreshCount: false);

		private void SaveButton_Click(object sender, EventArgs e)
			=> WriteRecord(true);

		private void RevertButton_Click(object sender, EventArgs e)
			=> Revert();

		private void DeviceEditor_VisibleChanged(object sender, EventArgs e)
			=> ProcessVisibility();

		public void Initialize(long recordCount, long wordsPerRecord, OpenStreamCallback openStream, CalculateBytePositionCallback calculateBytePosition, ReadWordsCallback readWords, WriteWordsCallback writeWords)
			=> Initialize(recordCount, wordsPerRecord, openStream, calculateBytePosition, readWords, writeWords, null);

		public void Initialize(CalculateRecordCountCallback calculateRecordCount, long wordsPerRecord, OpenStreamCallback openStream, CalculateBytePositionCallback calculateBytePosition, ReadWordsCallback readWords, WriteWordsCallback writeWords)
			=> Initialize(1, wordsPerRecord, openStream, calculateBytePosition, readWords, writeWords, calculateRecordCount);

		private void Initialize(long recordCount, long wordsPerRecord, OpenStreamCallback openStream, CalculateBytePositionCallback calculateBytePosition, ReadWordsCallback readWords, WriteWordsCallback writeWords, CalculateRecordCountCallback calculateRecordCount)
		{
			if (this.initialized)
				throw new InvalidOperationException("FileDeviceEditor has already been initialized");

			this.deviceWordsPerRecord = wordsPerRecord;
			this.openStream = openStream;
			this.calculateBytePosition = calculateBytePosition;
			this.readWords = readWords;
			this.writeWords = writeWords;
			this.calculateRecordCount = calculateRecordCount;

			this.recordUpDown.Minimum = 0;
			this.recordTrackBar.Minimum = 0;
			SetDeviceRecordCount(recordCount);

			this.firstWordTextBox.ClearZero = false;
			this.firstWordTextBox.MinValue = 0L;
			this.firstWordTextBox.MaxValue = this.deviceWordsPerRecord - 1;

			this.recordReadWords = new IFullWord[this.deviceWordsPerRecord];
			this.recordEditWords = new IFullWord[this.deviceWordsPerRecord];

			for (int i = 0; i < this.deviceWordsPerRecord; i++)
				this.recordEditWords[i] = new FullWord();

			this.wordEditorList.MaxIndex = (int)this.deviceWordsPerRecord - 1;
			this.wordEditorList.CreateEditor = CreateWordEditor;
			this.wordEditorList.LoadEditor = LoadWordEditor;

			this.initialized = true;

			ProcessSupportsAppending();
			ProcessVisibility();
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public string RecordName
		{
			get => this.recordName;
			set
			{
				this.recordName = value;

				this.recordLabel.Text = string.Format(this.recordLabelFormatString, this.recordName);
			}
		}

		private void ProcessSupportsAppending()
		{
			bool supportsAppending = SupportsAppending;

			this.appendButton.Visible = supportsAppending;
			this.truncateButton.Visible = supportsAppending;
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool ShowReadOnly
		{
			get => this.showReadOnly;
			set
			{
				if (this.showReadOnly == value)
					return;

				this.showReadOnly = value;

				this.readOnlyLabel.Visible = this.showReadOnly;
				this.readOnlyCheckBox.Visible = this.showReadOnly;

				if (this.showReadOnly)
				{
					this.recordLabel.Top += this.readOnlyGap;
					this.recordUpDown.Top += this.readOnlyGap;
					this.recordTrackBar.Top += this.readOnlyGap;
					this.firstWordLabel.Top += this.readOnlyGap;
					this.firstWordTextBox.Top += this.readOnlyGap;
					this.setClipboardLabel.Top += this.readOnlyGap;
					this.mixCharButtons.Top += this.readOnlyGap;
					this.wordEditorList.Top += this.readOnlyGap;
					this.wordEditorList.Height -= this.readOnlyGap;
					this.editorListWithButtonsHeight -= this.readOnlyGap;
				}
				else
				{
					this.recordLabel.Top -= this.readOnlyGap;
					this.recordUpDown.Top -= this.readOnlyGap;
					this.recordTrackBar.Top -= this.readOnlyGap;
					this.firstWordLabel.Top -= this.readOnlyGap;
					this.firstWordTextBox.Top -= this.readOnlyGap;
					this.setClipboardLabel.Top -= this.readOnlyGap;
					this.mixCharButtons.Top -= this.readOnlyGap;
					this.wordEditorList.Top -= this.readOnlyGap;
					this.wordEditorList.Height += this.readOnlyGap;
					this.editorListWithButtonsHeight += this.readOnlyGap;
				}

				ProcessReadOnlySettings();
			}
		}

		private void ProcessReadOnlySettings()
		{
			bool showSaveRevertButtons = !this.wordEditorList.ReadOnly || this.showReadOnly;

			this.revertButton.Visible = showSaveRevertButtons;
			this.saveButton.Visible = showSaveRevertButtons;

			ProcessSupportsAppending();
			ProcessButtonVisibility();
		}

		private void ProcessButtonVisibility()
			=> this.wordEditorList.Height = this.appendButton.Visible || this.truncateButton.Visible || this.revertButton.Visible || this.saveButton.Visible
			? this.editorListWithButtonsHeight
			: (Height - this.wordEditorList.Top);

		private void SetDeviceRecordCount(long recordCount)
		{
			if (recordCount < 1)
				recordCount = 1;

			this.deviceRecordCount = recordCount;

			this.recordUpDown.Maximum = this.deviceRecordCount - 1;
			this.recordTrackBar.Maximum = (int)(this.deviceRecordCount - 1);
			this.recordTrackBar.LargeChange = Math.Max(1, (int)(this.deviceRecordCount / 20));

			SetTruncateEnabledState();
		}

		private void SetTruncateEnabledState()
			=> this.truncateButton.Enabled = this.lastReadRecord == this.deviceRecordCount - 1 && this.deviceRecordCount > 1;

		private IWordEditor CreateWordEditor(int index)
		{
			var editor = new DeviceWordEditor(index < 0 ? new FullWord(0) : this.recordEditWords[index])
			{
				WordIndex = index
			};

			this.fields.Register(editor);
			editor.ValueChanged += Editor_ValueChanged;

			return editor;
		}

		private void ProcessVisibility()
		{
			InitDeviceFileWatcher();
			if (Visible && !this.fields.ChangesPending)
				LoadRecord();
		}

		private void Editor_ValueChanged(IWordEditor sender, Events.WordEditorValueChangedEventArgs args)
			=> this.fields.ChangesPending = true;

		private void LoadWordEditor(IWordEditor editor, int index)
		{
			var deviceEditor = (DeviceWordEditor)editor;
			deviceEditor.DeviceWord = index >= 0 ? this.recordEditWords[index] : new FullWord(0L);
			deviceEditor.WordIndex = index;
		}

		public bool SetDevice(FileBasedDevice device)
		{
			if (device == null || this.device == device)
				return true;

			if (this.fields.ChangesPending && !WriteRecord(true))
				return false;

			FileBasedDevice oldDevice = this.device;
			this.device = device;
			InitDeviceFileWatcher();

			bool success = LoadRecord(LoadErrorHandlingMode.ReportAlways);

			if (!success)
			{
				this.device = oldDevice;
				InitDeviceFileWatcher();
			}
			else
			{
				SetTruncateEnabledState();
			}

			return success;
		}

		public void UpdateSettings()
			=> ProcessVisibility();

		private void InitDeviceFileWatcher()
			=> this.monitor.Watch(Visible ? this.device?.FilePath : null);

		private FileStream OpenForReading()
		{
			try
			{
				return this.openStream(this.device.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			}
			catch (FileNotFoundException)
			{
				// A missing file is a blank device until an explicit save creates it.
				return null;
			}
		}

		private bool LoadRecord(LoadErrorHandlingMode errorHandlingMode, bool refreshCount = true)
		{
			if (!Visible)
				return true;

			if (this.device == null)
				return false;

			try
			{
				using var pause = this.monitor.Pause();
				var record = (long)this.recordUpDown.Value;

				using var stream = OpenForReading();
				long count = this.deviceRecordCount;
				if (refreshCount && this.calculateRecordCount != null)
				{
					count = stream == null ? 1 : Math.Max(1, this.calculateRecordCount(stream));
					// A notification for our previous save can arrive after Append selected a blank record.
					if (errorHandlingMode == LoadErrorHandlingMode.RetryOnError && stream?.Length == this.lastReadLength &&
						record >= count && this.recordSnapshot is { Length: 0 })
						count = this.deviceRecordCount;
					record = Math.Min(record, count - 1);
				}

				long offset = this.calculateBytePosition(record);
				var snapshot = stream == null ? null : DeviceFileSnapshot.Read(stream, offset, this.calculateBytePosition(record + 1) - offset);
				using var data = new MemoryStream(snapshot ?? [], writable: false);
				var readWords = this.readWords(data, this.device.RecordWordCount);

				for (int i = 0; i < readWords.Length; i++)
				{
					this.recordReadWords[i] = readWords[i];
					this.recordEditWords[i].CopyValueFrom(readWords[i]);
				}

				this.fields.ChangesPending = false;

				this.lastReadRecord = record;
				this.lastReadLength = stream?.Length ?? 0;
				this.recordSnapshot = snapshot;
				if (count != this.deviceRecordCount)
					SetDeviceRecordCount(count);

				Update();
			}
			catch (Exception ex)
			{
				if (errorHandlingMode == LoadErrorHandlingMode.RetryOnError)
					return false;

				if (errorHandlingMode == LoadErrorHandlingMode.ReportAlways || this.recordUpDown.Value != this.lastReadRecord)
					MessageBox.Show(this, "Unable to load device data: " + ex.Message, "Error loading data", MessageBoxButtons.OK, MessageBoxIcon.Hand);

				return false;
			}

			return true;
		}

		public bool WriteRecord(bool force)
		{
			this.fields.Commit();
			if (!this.fields.ChangesPending)
				return true;

			if (this.readOnlyCheckBox.Checked || (!force && this.lastReadRecord == this.recordUpDown.Value))
				return false;

			try
			{
				using var pause = this.monitor.Pause();

				long offset = this.calculateBytePosition(this.lastReadRecord);
				long end = this.calculateBytePosition(this.lastReadRecord + 1);
				long minimumLength = this.calculateRecordCount == null ? this.calculateBytePosition(this.deviceRecordCount) : 0;
				using (Device.BeginFileEdit())
				{
					this.recordSnapshot = BinaryDeviceFile.WriteRecord(Device.FilePath, offset, end - offset,
						stream => this.writeWords(stream, Device.RecordWordCount, this.recordEditWords), this.lastReadLength, this.recordSnapshot,
						createOnly: this.recordSnapshot == null, minimumLength: minimumLength);
				}

				this.lastReadLength = Math.Max(this.lastReadLength, Math.Max(end, minimumLength));
				for (int i = 0; i < this.recordReadWords.Length; i++)
					this.recordReadWords[i].CopyValueFrom(this.recordEditWords[i]);

				this.fields.ChangesPending = false;
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "Unable to write device data: " + ex.Message, "Error writing data", MessageBoxButtons.OK, MessageBoxIcon.Hand);

				return false;
			}

			return true;
		}

		public void UpdateLayout()
		{
			this.firstWordTextBox.UpdateLayout();
			this.mixCharButtons.UpdateLayout();
			this.wordEditorList.UpdateLayout();
		}

		private void ReadOnlyCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			this.wordEditorList.ReadOnly = this.readOnlyCheckBox.Checked;

			if (this.readOnlyCheckBox.Checked && this.revertButton.Enabled)
				Revert();

			ProcessReadOnlySettings();
		}

		private void RecordTrackBar_ValueChanged(object sender, EventArgs e)
		{
			// The numeric selector owns saving, loading and rollback for both controls.
			this.recordUpDown.Value = this.recordTrackBar.Value;
			this.recordTrackBar.Value = (int)this.recordUpDown.Value;
		}

		private void RecordUpDown_ValueChanged(object sender, EventArgs e)
		{
			if (this.lastReadRecord == this.recordUpDown.Value)
				return;

			if (ProcessRecordSelectionChange())
			{
				this.recordTrackBar.Value = (int)this.recordUpDown.Value;
				SetTruncateEnabledState();
			}
			else
			{
				this.recordUpDown.Value = this.lastReadRecord;
			}
		}

		private void FirstWordTextBox_ValueChanged(LongValueTextBox source, LongValueTextBox.ValueChangedEventArgs args)
			=> this.wordEditorList.ScrollFrom(source, (int)args.NewValue);

		private void WordEditorList_FirstVisibleIndexChanged(EditorList<IWordEditor> sender, WordEditorList.FirstVisibleIndexChangedEventArgs args)
			=> this.firstWordTextBox.LongValue = this.wordEditorList.FirstVisibleIndex;

		private void Revert()
		{
			for (int i = 0; i < this.recordReadWords.Length; i++)
				this.recordEditWords[i].CopyValueFrom(this.recordReadWords[i]);

			this.fields.ChangesPending = false;

			Update();
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool ReadOnly
		{
			get => this.readOnlyCheckBox.Checked;
			set => this.readOnlyCheckBox.Checked = value;
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool ResizeInProgress
		{
			get => this.wordEditorList.ResizeInProgress;
			set => this.wordEditorList.ResizeInProgress = value;
		}

		private enum LoadErrorHandlingMode
		{
			ReportAlways,
			SilentIfSameRecord,
			RetryOnError
		}

		private void AppendButton_Click(object sender, EventArgs e)
		{
			SetDeviceRecordCount(this.deviceRecordCount + 1);

			this.recordUpDown.Value = this.deviceRecordCount - 1;

			if (this.recordUpDown.Value != this.deviceRecordCount - 1)
				SetDeviceRecordCount(this.deviceRecordCount - 1);
		}

		private void TruncateButton_Click(object sender, EventArgs e)
		{
			if (!SupportsAppending || this.deviceRecordCount < 2)
				return;

			long remaining = this.deviceRecordCount - 1;
			long newLength = this.calculateBytePosition(remaining);
			// An appended blank record is virtual until the first edit is saved.
			if (!SaveCurrentSector())
				return;

			bool virtualTail = this.lastReadLength <= newLength;
			var tail = this.recordSnapshot;
			this.recordUpDown.Value = remaining - 1;
			if (this.recordUpDown.Value != remaining - 1)
				return;

			try
			{
				if (!virtualTail)
				{
					using var pause = this.monitor.Pause();
					using var edit = Device.BeginFileEdit();
					BinaryDeviceFile.Truncate(this.device.FilePath, this.calculateBytePosition(this.deviceRecordCount), newLength, tail);
					this.lastReadLength = newLength;
				}

				SetDeviceRecordCount(remaining);
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "Unable to truncate device file: " + ex.Message, "Error truncating file", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
		}

		public void DeleteDeviceFile()
		{
			if (Device == null || !File.Exists(Device.FilePath))
				return;

			try
			{
				using var pause = this.monitor.Pause();
				DeviceFileOperations.Delete(Device, ReadOnly, this.fields.ChangesPending);
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "Unable to delete device file: " + ex.Message, "Error deleting file", MessageBoxButtons.OK, MessageBoxIcon.Hand);
				return;
			}

			this.fields.ChangesPending = false;
			this.lastReadRecord = 0;
			this.recordUpDown.Value = 0;
			this.recordTrackBar.Value = 0;
			LoadRecord();
		}
	}
}
