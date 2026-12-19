using System;
using System.ComponentModel;
using System.IO;
using System.Windows.Forms;
using MixLib.Device.Settings;

namespace MixGui.Components;

internal sealed class DeviceFileMonitor : Component
{
	private const int MaxRetries = 5;
	private readonly Control owner;
	private readonly Func<bool> reload;
	private readonly Timer timer = new();
	private FileSystemWatcher watcher;
	private int retries;
	private string path;

	public DeviceFileMonitor(Control owner, Func<bool> reload)
	{
		this.owner = owner;
		this.reload = reload;
		timer.Tick += Reload;
		owner.HandleCreated += HandleCreated;
		owner.HandleDestroyed += HandleDestroyed;
	}

	public void Watch(string filePath) => Watch(filePath, DeviceSettings.DeviceReloadInterval);

	internal void Watch(string filePath, int interval)
	{
		Stop();
		timer.Interval = interval;
		path = filePath;
		if (owner.IsHandleCreated)
			Start();
	}

	private void HandleCreated(object sender, EventArgs e) => Start();
	private void HandleDestroyed(object sender, EventArgs e) => Stop();

	private void Start()
	{
		if (path == null)
			return;

		string fullPath = Path.GetFullPath(path);
		string directory = Path.GetDirectoryName(fullPath);
		if (!Directory.Exists(directory))
			return;

		watcher = new FileSystemWatcher(directory, Path.GetFileName(fullPath))
		{
			NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
			SynchronizingObject = owner
		};
		watcher.Created += FileChanged;
		watcher.Changed += FileChanged;
		watcher.Deleted += FileChanged;
		watcher.Renamed += FileChanged;
		watcher.EnableRaisingEvents = true;
	}

	private void Stop()
	{
		timer.Stop();
		retries = 0;
		watcher?.Dispose();
		watcher = null;
	}

	private void FileChanged(object sender, FileSystemEventArgs e)
	{
		// Notifications can still be queued for a previously selected device.
		if (sender != watcher || timer.Enabled)
			return;

		retries = 0;
		timer.Start();
	}

	private void Reload(object sender, EventArgs e)
	{
		timer.Stop();
		var current = watcher;
		if (current != null && !reload() && current == watcher && retries++ < MaxRetries)
			timer.Start();
	}

	public IDisposable Pause()
	{
		timer.Stop();
		if (watcher?.EnableRaisingEvents != true)
			return null;

		watcher.EnableRaisingEvents = false;
		return new ResumeOnDispose(this, watcher);
	}

	private sealed class ResumeOnDispose(DeviceFileMonitor monitor, FileSystemWatcher paused) : IDisposable
	{
		public void Dispose()
		{
			if (monitor.watcher == paused)
				paused.EnableRaisingEvents = true;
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
