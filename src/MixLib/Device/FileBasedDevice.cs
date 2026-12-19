using System;
using System.IO;
using System.Threading;
using MixLib.Device.Settings;
using MixLib.Device.Step;
using MixLib.Events;

namespace MixLib.Device
{
	public abstract class FileBasedDevice : MixDevice
	{
		public const string FileNameExtension = "mixdev";

		private readonly Lock transferGate = new();
		private readonly string fileNamePrefix;
		private string filePath;

		protected StreamStatus StreamStatus { get; set; }

		protected FileBasedDevice(int id, string fileNamePrefix) : base(id)
		{
			this.fileNamePrefix = fileNamePrefix;
			this.filePath = null;
			StreamStatus = new StreamStatus();
			StreamStatus.ReportingEvent += StreamStatus_Reporting;
		}

		public string DefaultFileName
			=> this.fileNamePrefix + Id + "." + FileNameExtension;

		public static FileStream OpenStream(string fileName, FileMode fileMode, FileAccess fileAccess, FileShare fileShare)
			=> new(fileName, fileMode, fileAccess, fileShare);

		public void CloseStream()
			=> StreamStatus.CloseStream();

		private void StreamStatus_Reporting(object sender, ReportingEventArgs args)
			=> OnReportingEvent(args);

		protected override DeviceStep.Instance GetCurrentStepInstance()
			=> CurrentStep is StreamStep step ? step.CreateStreamInstance(StreamStatus) : base.GetCurrentStepInstance();

		protected override void OnTransferFailed() => CloseStream();

		public override void Reset()
		{
			StreamStatus.Reset();
			base.Reset();
		}

		/// <summary>Excludes new transfers during a synchronous file edit. Release before refreshing the UI.</summary>
		public Lock.Scope BeginFileEdit()
		{
			var scope = this.transferGate.EnterScope();
			if (!Busy)
				return scope;

			scope.Dispose();
			throw new InvalidOperationException("Wait for the current device transfer to finish.");
		}

		protected override void StartTransfer(DeviceStep firstStep, InOutputOperands operands)
		{
			lock (this.transferGate)
			{
				if (Busy)
					return;

				StreamStatus.FileName = FilePath;
				base.StartTransfer(firstStep, operands);
			}
		}

		public string FilePath
		{
			get
			{
				string str = this.filePath ?? DefaultFileName;
				return Path.Combine(DeviceSettings.DeviceFilesDirectory, str);
			}
			set => this.filePath = value;
		}
	}
}
