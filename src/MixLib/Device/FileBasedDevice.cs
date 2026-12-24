using System;
using System.Collections.Concurrent;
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

		private ConcurrentDictionary<string, Lock> transferGates = new(StringComparer.OrdinalIgnoreCase);
		private FileBasedDevice[] peers = [];
		private readonly string fileNamePrefix;
		private string filePath;
		private string activeKey;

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

		internal static void Coordinate(FileBasedDevice[] devices)
		{
			var gates = new ConcurrentDictionary<string, Lock>(StringComparer.OrdinalIgnoreCase);
			foreach (var device in devices)
			{
				device.transferGates = gates;
				device.peers = devices;
			}
		}

		private string TransferPath()
		{
			string path = FilePath;
			try
			{
				return Path.GetFullPath(path);
			}
			catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
			{
				// Let the normal device open step report an invalid path.
				return path;
			}
		}

		private static string CoordinationKey(string path)
		{
			try
			{
				return DeviceFileIdentity.CoordinationKey(path);
			}
			catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
			{
				return path;
			}
		}

		// Retain the identity captured at transfer start across settings changes.
		private bool FileInUse(string path, string key = null)
		{
			foreach (var peer in this.peers)
			{
				if (!peer.Busy)
					continue;

				if (StringComparer.OrdinalIgnoreCase.Equals(peer.StreamStatus.FileName, path) ||
					StringComparer.OrdinalIgnoreCase.Equals(peer.activeKey, key ??= CoordinationKey(path)))
					return true;
			}

			return false;
		}

		internal override bool TransferBlocked => Busy || FileInUse(TransferPath());

		private Lock GateFor(string key) => this.transferGates.GetOrAdd(key, static _ => new Lock());

		/// <summary>Excludes new transfers to this file until the synchronous file edit finishes.</summary>
		public Lock.Scope BeginFileEdit()
		{
			string path = TransferPath();
			string key = CoordinationKey(path);
			var scope = GateFor(key).EnterScope();
			if (!Busy && !FileInUse(path, key))
				return scope;

			scope.Dispose();
			throw new InvalidOperationException("Wait for the current device transfer to finish.");
		}

		protected override void StartTransfer(DeviceStep firstStep, InOutputOperands operands)
		{
			string path = TransferPath();
			string key = CoordinationKey(path);
			lock (GateFor(key))
			{
				if (Busy || FileInUse(path, key))
					return;

				StreamStatus.FileName = path;
				this.activeKey = key;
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
			set
			{
				if (this.filePath != value) Recorder?.Edited();
				this.filePath = value;
			}
		}
	}
}
