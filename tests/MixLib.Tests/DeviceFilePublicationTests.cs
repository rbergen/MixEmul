using System;
using System.IO;
using System.Runtime.InteropServices;
using MixLib;
using MixLib.Device;
using MixLib.IO;
using Xunit;

namespace MixLib.Tests;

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

		Assert.ThrowsAny<IOException>(() => FileReplacement.WriteDevice(Deck, stream => stream.Write("EDIT"u8), original: source));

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

		FileReplacement.WriteDevice(Deck, stream => stream.Write("EDIT"u8), original: source);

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
			FileReplacement.WriteDevice(Deck, stream => stream.Write("EDIT"u8), original: source));

		Assert.Equal("EDIT", File.ReadAllText(Deck));
		var backup = Assert.Single(directory.GetFiles("*.bak"));
		Assert.Equal("EXTERNAL", File.ReadAllText(backup.FullName));
		Assert.Contains(backup.FullName, error.Message);
	}

	[Fact]
	public void FailedReplacementReportsTheRecoveryPathEvenIfTheDestinationVanished()
	{
		File.WriteAllText(Deck, "ORIGINAL");
		using var source = new HandoffStream(Deck, () =>
		{
			// Simulate the original being moved aside before the replacement fails.
			var temporary = Assert.Single(Array.FindAll(directory.GetFiles(), file => file.FullName != Deck));
			File.Move(Deck, temporary.FullName + ".bak");
		});

		var error = Assert.ThrowsAny<IOException>(() =>
			FileReplacement.WriteDevice(Deck, stream => stream.Write("EDIT"u8), original: source));

		var backup = Assert.Single(directory.GetFiles());
		Assert.Equal("ORIGINAL", File.ReadAllText(backup.FullName));
		Assert.Contains(backup.FullName, error.Message);
	}

	[FileSystemFact("MIXEMUL_TEST_SYMLINKS")]
	public void RelativeSymlinkCoordinatesBeforeAndAfterTargetCreation()
	{
		File.CreateSymbolicLink(Alias, Path.GetFileName(Deck));
		using var machine = Mix.CreateSynchronous();
		var reader = (FileBasedDevice)machine.Devices[16];
		var tape = (FileBasedDevice)machine.Devices[20];
		reader.FilePath = Alias;
		tape.FilePath = Deck;

		foreach (bool existing in new[] { false, true })
		{
			if (existing)
				File.WriteAllText(Deck, "ORIGINAL");
			reader.StartInput(machine.Memory, 100, 0, null);
			Assert.Throws<InvalidOperationException>(() => { using var edit = tape.BeginFileEdit(); });
			reader.Reset();
		}

		using var source = File.OpenRead(Alias);
		Assert.ThrowsAny<IOException>(() => FileReplacement.WriteDevice(Alias, stream => stream.Write("EDIT"u8), original: source));
		Assert.NotNull(new FileInfo(Alias).LinkTarget);
		Assert.Equal("ORIGINAL", File.ReadAllText(Deck));
	}

	[FileSystemFact("MIXEMUL_TEST_SHARE")]
	public void PublicationOnConfiguredStoragePreservesTheCompetingDeck()
	{
		string root = Environment.GetEnvironmentVariable("MIXEMUL_TEST_SHARE");
		var scratch = new DirectoryInfo(Path.Combine(root, "mixemul-" + Guid.NewGuid().ToString("N")));
		scratch.Create();
		try
		{
			string path = Path.Combine(scratch.FullName, "deck");
			string other = Path.Combine(scratch.FullName, "other");
			File.WriteAllText(path, "ORIGINAL");
			using (var original = File.OpenRead(path))
				FileReplacement.WriteDevice(path, stream => stream.Write("FIRST"u8), original: original);
			Assert.Equal("FIRST", File.ReadAllText(path));
			Assert.Single(scratch.GetFiles());

			File.WriteAllText(other, "EXTERNAL");
			using var source = new HandoffStream(path, () => File.Replace(other, path, null));
			var error = Assert.ThrowsAny<IOException>(() =>
				FileReplacement.WriteDevice(path, stream => stream.Write("EDIT"u8), original: source));
			Assert.Equal("EDIT", File.ReadAllText(path));
			var backup = Assert.Single(scratch.GetFiles("*.bak"));
			Assert.Contains(backup.FullName, error.Message);
			Assert.Equal("EXTERNAL", File.ReadAllText(backup.FullName));
		}
		finally
		{
			scratch.Delete(recursive: true);
		}
	}

	private sealed class FileSystemFactAttribute : FactAttribute
	{
		public FileSystemFactAttribute(string variable)
		{
			if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(variable)))
				Skip = $"Set {variable} to enable this filesystem test.";
		}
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
