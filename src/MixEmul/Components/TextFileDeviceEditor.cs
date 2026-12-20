using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MixGui.Settings;
using MixGui.Utils;
using MixLib.Device;
using MixLib.Type;

namespace MixGui.Components
{
	public partial class TextFileDeviceEditor : UserControl
	{
		public delegate FileStream OpenStreamCallback(string FilePath, FileMode fileMode, FileAccess fileAccess, FileShare fileShare);
		public delegate List<IMixByteCollection> ReadMixByteCallback(Stream stream, int bytesPerRecord);
		public delegate void WriteMixByteCallback(Stream stream, int bytesPerRecord, List<IMixByteCollection> bytes);

		private readonly DeviceFileMonitor monitor;
		private readonly DeviceEditorFields fields;

		private byte[] fileSnapshot;
		private readonly List<IMixByteCollection> readBytes;
		private readonly List<IMixByteCollection> editBytes;
		private int deviceBytesPerRecord;
		private OpenStreamCallback openStream;
		private ReadMixByteCallback readDeviceBytes;
		private WriteMixByteCallback writeDeviceBytes;
		private readonly int readOnlyGap;
		private int bottomButtonsGap;
		private bool initialized;
		private bool showReadOnly;
		private readonly string recordLabelFormatString;
		private string recordName;
		private int indexCharCount;

		public FileBasedDevice Device { get; private set; }
		public long DeviceRecordCount { get; private set; }

		public TextFileDeviceEditor()
		{
			InitializeComponent();
			this.fields = new(this.saveButton, this.revertButton, this.readOnlyCheckBox);
			this.monitor = new DeviceFileMonitor(this, () => LoadRecords(LoadErrorHandlingMode.RetryOnError), () => this.fields.ChangesPending);
			this.components.Add(this.monitor);
			this.mixByteCollectionEditorList.BeforeScroll += this.fields.Commit;

			this.mixByteCollectionEditorList.BackColor = GuiSettings.GetColor(GuiSettings.EditorBackground);

			this.readOnlyGap = this.firstRecordTextBox.Top;
			this.bottomButtonsGap = Height - this.mixByteCollectionEditorList.Bottom;
			this.showReadOnly = true;
			this.recordLabelFormatString = this.firstRecordLabel.Text;
			RecordName = "record";

			this.readBytes = [];
			this.editBytes = [];

			SetDeviceRecordCount(1);
		}

		public bool SupportsAppending
			=> !this.readOnlyCheckBox.Checked;

		private bool LoadRecords()
			=> LoadRecords(LoadErrorHandlingMode.AbortOnError);

		public new void Update()
			=> this.mixByteCollectionEditorList.Update();

		public bool Save()
			=> WriteRecords();

		private void SaveButton_Click(object sender, EventArgs e)
			=> WriteRecords();

		private void RevertButton_Click(object sender, EventArgs e)
			=> Revert();

		private void DeviceEditor_VisibleChanged(object sender, EventArgs e)
			=> ProcessVisibility();

		public void Initialize(int bytesPerRecord, OpenStreamCallback openStream, ReadMixByteCallback readBytes, WriteMixByteCallback writeBytes)
		{
			if (this.initialized)
				throw new InvalidOperationException("FileDeviceEditor has already been initialized");

			this.deviceBytesPerRecord = bytesPerRecord;
			this.openStream = openStream;
			this.readDeviceBytes = readBytes;
			this.writeDeviceBytes = writeBytes;

			this.firstRecordTextBox.ClearZero = false;
			this.firstRecordTextBox.MinValue = 0L;
			this.firstRecordTextBox.MaxValue = DeviceRecordCount - 1;

			this.mixByteCollectionEditorList.MaxIndex = (int)DeviceRecordCount - 1;
			this.mixByteCollectionEditorList.CreateEditor = CreateMixByteCollectionEditor;
			this.mixByteCollectionEditorList.LoadEditor = LoadMixByteCollectionEditor;

			this.initialized = true;

			ProcessReadOnlySettings();
			ProcessVisibility();
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public string RecordName
		{
			get => this.recordName;
			set
			{
				this.recordName = value;

				this.firstRecordLabel.Text = string.Format(this.recordLabelFormatString, this.recordName);
			}
		}

		private void ProcessSupportsAppending()
		{
			bool supportsAppending = SupportsAppending;

			this.appendButton.Enabled = supportsAppending;
			this.truncateButton.Enabled = supportsAppending && DeviceRecordCount > 1;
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
					this.firstRecordLabel.Top += this.readOnlyGap;
					this.firstRecordTextBox.Top += this.readOnlyGap;
					this.setClipboardLabel.Top += this.readOnlyGap;
					this.mixCharButtons.Top += this.readOnlyGap;
					this.mixByteCollectionEditorList.Top += this.readOnlyGap;
					this.mixByteCollectionEditorList.Height -= this.readOnlyGap;
					this.bottomButtonsGap -= this.readOnlyGap;
				}
				else
				{
					this.firstRecordLabel.Top -= this.readOnlyGap;
					this.firstRecordTextBox.Top -= this.readOnlyGap;
					this.setClipboardLabel.Top -= this.readOnlyGap;
					this.mixCharButtons.Top -= this.readOnlyGap;
					this.mixByteCollectionEditorList.Top -= this.readOnlyGap;
					this.mixByteCollectionEditorList.Height += this.readOnlyGap;
					this.bottomButtonsGap += this.readOnlyGap;
				}

				ProcessReadOnlySettings();
			}
		}

		private void ProcessReadOnlySettings()
		{
			bool showBottomButtons = !this.mixByteCollectionEditorList.ReadOnly || this.showReadOnly;

			this.appendButton.Visible = showBottomButtons;
			this.truncateButton.Visible = showBottomButtons;
			this.revertButton.Visible = showBottomButtons;
			this.saveButton.Visible = showBottomButtons;
			this.setClipboardLabel.Visible = showBottomButtons;
			this.mixCharButtons.Visible = showBottomButtons;

			this.mixByteCollectionEditorList.Height = showBottomButtons ? (Height - this.mixByteCollectionEditorList.Top - this.bottomButtonsGap) : (Height - this.mixByteCollectionEditorList.Top);

			ProcessSupportsAppending();
		}

		private void SetDeviceRecordCount(int recordCount)
		{
			if (recordCount < 1)
				recordCount = 1;

			DeviceRecordCount = recordCount;

			AdaptListToRecordCount(this.editBytes);
			this.mixByteCollectionEditorList.MaxIndex = (int)DeviceRecordCount - 1;

			this.firstRecordTextBox.MaxValue = DeviceRecordCount - 1;

			this.indexCharCount = (recordCount - 1).ToString().Length;

			foreach (DeviceMixByteCollectionEditor editor in this.mixByteCollectionEditorList.Cast<DeviceMixByteCollectionEditor>())
				editor.IndexCharCount = this.indexCharCount;

			ProcessSupportsAppending();

			Update();
		}

		private void AdaptListToRecordCount(List<IMixByteCollection> list)
		{
			while (list.Count < DeviceRecordCount)
				list.Add(new MixByteCollection(this.deviceBytesPerRecord));

			while (list.Count > DeviceRecordCount)
				list.RemoveAt(list.Count - 1);
		}

		private IMixByteCollectionEditor CreateMixByteCollectionEditor(int index)
		{
			var editor = new DeviceMixByteCollectionEditor(index == int.MinValue ? new MixByteCollection(this.deviceBytesPerRecord) : this.editBytes[index])
			{
				MixByteCollectionIndex = index,
				IndexCharCount = this.indexCharCount
			};

			this.fields.Register(editor);
			editor.ValueChanged += Editor_ValueChanged;

			return editor;
		}

		private void ProcessVisibility()
		{
			InitDeviceFileWatcher();
			if (Visible && !this.fields.ChangesPending)
				LoadRecords();
		}

		private void Editor_ValueChanged(IMixByteCollectionEditor sender, MixGui.Events.MixByteCollectionEditorValueChangedEventArgs args) => this.fields.ChangesPending = true;

		private void LoadMixByteCollectionEditor(IMixByteCollectionEditor editor, int index)
		{
			var deviceEditor = (DeviceMixByteCollectionEditor)editor;
			deviceEditor.DeviceMixByteCollection = index >= 0 ? this.editBytes[index] : new MixByteCollection(this.deviceBytesPerRecord);
			deviceEditor.MixByteCollectionIndex = index;
		}

		public bool SetDevice(FileBasedDevice device)
		{
			if (device == null || Device == device)
				return true;

			if (this.fields.ChangesPending && !WriteRecords())
				return false;

			FileBasedDevice oldDevice = Device;
			Device = device;
			InitDeviceFileWatcher();

			var success = LoadRecords(LoadErrorHandlingMode.AbortOnError);

			if (!success)
			{
				Device = oldDevice;
				InitDeviceFileWatcher();
			}
			else
				ProcessSupportsAppending();

			return success;
		}

		private void InitDeviceFileWatcher()
			=> this.monitor.Watch(Visible ? Device?.FilePath : null);

		private bool LoadRecords(LoadErrorHandlingMode errorHandlingMode)
		{
			if (!Visible)
				return true;

			if (Device == null)
				return false;

			try
			{
				using var pause = this.monitor.Pause();

				List<IMixByteCollection> readBytes;
				byte[] snapshot = null;

				if (File.Exists(Device.FilePath))
				{
					using var stream = this.openStream(Device.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
					snapshot = DeviceFileSnapshot.Read(stream, 0, stream.Length);
					using var data = new MemoryStream(snapshot, writable: false);
					readBytes = this.readDeviceBytes(data, this.deviceBytesPerRecord);
				}
				else
					readBytes = [];

				if (readBytes.Count == 0)
					readBytes.Add(new MixByteCollection(this.deviceBytesPerRecord));

				this.fileSnapshot = snapshot;
				this.readBytes.Clear();
				this.editBytes.Clear();

				foreach (IMixByteCollection item in readBytes)
				{
					this.readBytes.Add(item);
					this.editBytes.Add((IMixByteCollection)item.Clone());
				}

				SetDeviceRecordCount(this.readBytes.Count);

				this.fields.ChangesPending = false;
			}
			catch (Exception ex)
			{
				if (errorHandlingMode == LoadErrorHandlingMode.RetryOnError)
					return false;

				MessageBox.Show(this, "Unable to load device data: " + ex.Message, "Error loading data", MessageBoxButtons.OK, MessageBoxIcon.Hand);

				return false;
			}

			return true;
		}

		public bool WriteRecords()
		{
			if (TryWriteRecords(out var error))
				return true;

			if (error != null)
				MessageBox.Show(this, "Unable to write device data: " + error.Message, "Error writing data", MessageBoxButtons.OK, MessageBoxIcon.Hand);

			return false;
		}

		internal bool TryWriteRecords(out Exception error)
		{
			error = null;
			this.fields.Commit();
			if (!this.fields.ChangesPending)
				return true;

			if (this.readOnlyCheckBox.Checked)
				return false;

			try
			{
				using var pause = this.monitor.Pause();

				using var data = new MemoryStream();
				this.writeDeviceBytes(data, this.deviceBytesPerRecord, this.editBytes);
				var saved = data.ToArray();
				using (Device.BeginFileEdit())
				{
					using var source = this.fileSnapshot == null ? null :
						DeviceFileSnapshot.OpenVerified(Device.FilePath, this.fileSnapshot.Length, 0, this.fileSnapshot);
					FileReplacement.Write(Device.FilePath, stream => stream.Write(saved),
						path => this.openStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None),
						createOnly: this.fileSnapshot == null, original: source);
				}
				this.fileSnapshot = saved;

				this.readBytes.Clear();

				foreach (IMixByteCollection item in this.editBytes)
					this.readBytes.Add((IMixByteCollection)item.Clone());

				this.fields.ChangesPending = false;
			}
			catch (Exception ex)
			{
				error = ex;

				return false;
			}

			return true;
		}

		public void UpdateSettings()
			=> ProcessVisibility();

		public void UpdateLayout()
		{
			this.firstRecordTextBox.UpdateLayout();
			this.mixCharButtons.UpdateLayout();
			this.mixByteCollectionEditorList.UpdateLayout();
			this.mixByteCollectionEditorList.BackColor = GuiSettings.GetColor(GuiSettings.EditorBackground);
		}

		private void ReadOnlyCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			this.mixByteCollectionEditorList.ReadOnly = this.readOnlyCheckBox.Checked;

			if (this.readOnlyCheckBox.Checked && this.revertButton.Enabled)
				Revert();

			ProcessReadOnlySettings();
		}

		private void FirstRecordTextBox_ValueChanged(LongValueTextBox source, LongValueTextBox.ValueChangedEventArgs args)
			=> this.mixByteCollectionEditorList.ScrollFrom(source, (int)args.NewValue);

		private void MixByteCollectionEditorList_FirstVisibleIndexChanged(EditorList<IMixByteCollectionEditor> sender, MixByteCollectionEditorList.FirstVisibleIndexChangedEventArgs args)
			=> this.firstRecordTextBox.LongValue = this.mixByteCollectionEditorList.FirstVisibleIndex;

		private void Revert()
		{
			this.editBytes.Clear();

			foreach (IMixByteCollection item in this.readBytes)
				this.editBytes.Add((IMixByteCollection)item.Clone());

			SetDeviceRecordCount(this.readBytes.Count);

			this.fields.ChangesPending = false;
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
			get => this.mixByteCollectionEditorList.ResizeInProgress;
			set => this.mixByteCollectionEditorList.ResizeInProgress = value;
		}

		private enum LoadErrorHandlingMode
		{
			AbortOnError,
			RetryOnError
		}

		private void AppendButton_Click(object sender, EventArgs e)
		{
			this.fields.Commit();
			SetDeviceRecordCount((int)DeviceRecordCount + 1);

			this.fields.ChangesPending = true;
		}

		private void TruncateButton_Click(object sender, EventArgs e)
		{
			this.fields.Commit();
			SetDeviceRecordCount((int)DeviceRecordCount - 1);

			this.fields.ChangesPending = true;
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

			LoadRecords();
		}

		internal void LoadDeviceFile(string filePath)
		{
			if (Device == null)
				return;

			using var pause = this.monitor.Pause();
			using (DeviceFileOperations.BeginReplacement(Device, ReadOnly, this.fields.ChangesPending))
			{
				using var source = File.OpenRead(filePath);
				// Validate the same bytes we will publish, keeping the source locked against writes.
				this.readDeviceBytes(source, this.deviceBytesPerRecord);
				source.Position = 0;
				using var original = File.Exists(Device.FilePath)
					? DeviceFileSnapshot.OpenVerified(Device.FilePath, null, 0, null)
					: null;
				FileReplacement.Write(Device.FilePath, source.CopyTo, createOnly: original == null, original: original);
				Device.Reset();
			}
			LoadRecords();
		}
	}
}
