using System;
using System.ComponentModel;
using System.IO;
using System.Windows.Forms;
using MixLib.Device.Settings;
using MixLib.Misc;

namespace MixGui.Components;

internal sealed class DeviceFileMonitor : Component
{
	private const int MaxRetries = 5;
	private readonly Control owner;
	private readonly Func<bool> reload;
	private readonly Func<bool> changesPending;
	private readonly Timer timer = new();
	private FileSystemWatcher watcher;
	private int retries;
	private int pauseDepth;
	private string path;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal Action<LogLine> Log { get; set; }

	internal event Action ContentsChanged;
	internal void NotifyChange() => ContentsChanged?.Invoke();

	public DeviceFileMonitor(Control owner, Func<bool> reload, Func<bool> changesPending = null)
	{
		this.owner = owner;
		this.reload = reload;
		this.changesPending = changesPending;
		timer.Tick += Reload;
		owner.HandleCreated += HandleCreated;
		owner.HandleDestroyed += HandleDestroyed;
	}

	public void Watch(string filePath) => Watch(filePath, DeviceSettings.DeviceReloadInterval);

	internal void Watch(string filePath, int interval)
	{
		timer.Interval = interval;
		string fullPath = filePath == null ? null : Path.GetFullPath(filePath);
		if (watcher != null && fullPath == path)
			return;

		Stop();
		path = fullPath;
		if (owner.IsHandleCreated)
			Start();
	}

	private void HandleCreated(object sender, EventArgs e)
	{
		// The file may have changed while the control had no handle.
		if (path != null)
		{
			Start();
			timer.Start();
		}
	}

	private void HandleDestroyed(object sender, EventArgs e) => Stop();

	private void Start()
	{
		if (path != null && !TryStartWatcher(out _))
			timer.Start();
	}

	private bool TryStartWatcher(out string error)
	{
		error = null;
		string directory = Path.GetDirectoryName(path);
		if (!Directory.Exists(directory))
		{
			error = "The device directory is unavailable.";
			return false;
		}

		try
		{
			watcher = new FileSystemWatcher(directory, Path.GetFileName(path))
			{
				NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
				SynchronizingObject = owner
			};
			watcher.Created += FileChanged;
			watcher.Changed += FileChanged;
			watcher.Deleted += FileChanged;
			watcher.Renamed += FileChanged;
			watcher.Error += WatcherError;
			watcher.EnableRaisingEvents = true;
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or Win32Exception)
		{
			StopWatcher();
			error = ex.Message;
			return false;
		}
	}

	private void StopWatcher()
	{
		var previous = watcher;
		watcher = null;
		previous?.Dispose();
	}

	private void Stop()
	{
		timer.Stop();
		retries = 0;
		StopWatcher();
	}

	private void WatcherError(object sender, ErrorEventArgs e)
	{
		if (sender != watcher)
			return;

		// A buffer overflow can lose notifications. Reattach and reconcile the entire view.
		StopWatcher();
		retries = 0;
		timer.Start();
	}

	private void FileChanged(object sender, FileSystemEventArgs e)
	{
		if (sender != watcher)
			return;

		NotifyChange();
		RequestRefresh();
	}

	internal void RequestRefresh()
	{
		if (path == null || !owner.IsHandleCreated)
			return;

		// Keep the first deadline so a continuously written file still refreshes.
		retries = 0;
		timer.Start();
	}

	private void Reload(object sender, EventArgs e)
	{
		if (path == null || !owner.IsHandleCreated || pauseDepth > 0 || changesPending?.Invoke() == true)
			return;

		timer.Stop();
		if (watcher == null && !TryStartWatcher(out string error))
		{
			Retry("Monitoring unavailable", error);
			return;
		}

		var current = watcher;
		string reason = "The device is unavailable.";
		try
		{
			if (reload())
				return;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException or OverflowException)
		{
			reason = ex.Message;
		}

		if (current == watcher && !timer.Enabled)
			Retry("Refresh failed", reason);
	}

	private void Retry(string title, string reason)
	{
		if (retries++ < MaxRetries)
			timer.Start();
		else
			Log?.Invoke(new LogLine("Device editor", Severity.Warning, title,
				$"{path} could not be refreshed after {retries} attempts. {reason} The displayed data may be stale."));
	}

	// Keep listening during local I/O. External changes may arrive in the same window.
	public IDisposable Pause()
	{
		pauseDepth++;
		return new ResumeOnDispose(this);
	}

	private sealed class ResumeOnDispose(DeviceFileMonitor monitor) : IDisposable
	{
		private bool disposed;

		public void Dispose()
		{
			if (!disposed)
				monitor.pauseDepth--;
			disposed = true;
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			owner.HandleCreated -= HandleCreated;
			owner.HandleDestroyed -= HandleDestroyed;
			Stop();
			timer.Dispose();
		}
		base.Dispose(disposing);
	}
}
