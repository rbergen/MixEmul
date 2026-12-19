using System;
using System.IO;
using System.Runtime.InteropServices;
using MixGui.Utils;
using MixLib;
using MixLib.Device;
using Xunit;

namespace MixEmul.Tests;

public sealed class DeviceFilePublicationTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();
	private string Deck => Path.Combine(directory.FullName, "deck");
	private string Alias => Path.Combine(directory.FullName, "alias");

	public void Dispose() => directory.Delete(recursive: true);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateHardLink(string name, string existing, IntPtr reserved);

	[Fact]
	public void HardLinkCannotBypassAnActiveTransfer()
	{
		File.WriteAllText(Deck, "ORIGINAL");
		Assert.True(CreateHardLink(Alias, Deck, IntPtr.Zero));
		using var machine = Mix.CreateSynchronous();
		var reader = (FileBasedDevice)machine.Devices[16];
		var tape = (FileBasedDevice)machine.Devices[20];
		reader.FilePath = Deck;
		tape.FilePath = Alias;
		reader.StartInput(machine.Memory, 100, 0, null);

		Assert.Throws<InvalidOperationException>(() => { using var edit = tape.BeginFileEdit(); });
	}

	[Fact]
	public void StagedEditCannotSilentlySplitHardLinks()
	{
		File.WriteAllText(Deck, "ORIGINAL");
		Assert.True(CreateHardLink(Alias, Deck, IntPtr.Zero));
		using var source = File.OpenRead(Deck);

		Assert.ThrowsAny<IOException>(() => FileReplacement.Write(Deck, stream => stream.Write("EDIT"u8), original: source));

		Assert.Equal("ORIGINAL", File.ReadAllText(Deck));
		Assert.Equal("ORIGINAL", File.ReadAllText(Alias));
	}

	[Fact]
	public void InPlaceWriterRemainsBlockedDuringHandoff()
	{
		File.WriteAllText(Deck, "ORIGINAL");
		Exception conflict = null;
		using var source = new HandoffStream(Deck, () =>
			conflict = Record.Exception(() => File.WriteAllText(Deck, "EXTERNAL")));

		FileReplacement.Write(Deck, stream => stream.Write("EDIT"u8), original: source);

		Assert.IsAssignableFrom<IOException>(conflict);
		Assert.Equal("EDIT", File.ReadAllText(Deck));
		Assert.Single(directory.GetFiles());
	}

	[Fact]
	public void CompetingReplacementAtHandoffLeavesBothVersionsRecoverable()
	{
		File.WriteAllText(Deck, "ORIGINAL");
		File.WriteAllText(Alias, "EXTERNAL");
		using var source = new HandoffStream(Deck, () => File.Replace(Alias, Deck, null));

		var error = Assert.ThrowsAny<IOException>(() =>
			FileReplacement.Write(Deck, stream => stream.Write("EDIT"u8), original: source));

		Assert.Equal("EDIT", File.ReadAllText(Deck));
		var backup = Assert.Single(directory.GetFiles("*.bak"));
		Assert.Equal("EXTERNAL", File.ReadAllText(backup.FullName));
		Assert.Contains(backup.FullName, error.Message);
	}

	private sealed class HandoffStream(string path, Action replace) : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
	{
		private bool released;

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);
			if (disposing && !released)
			{
				released = true;
				replace();
			}
		}
	}
}
