using System;
using System.IO;
using MixLib.Device;

namespace MixLib.IO;

public static class FileReplacement
{
	/// <summary>Stages a complete file before replacing an ordinary output such as a configuration or deck.</summary>
	public static void Write(string path, Action<Stream> write)
		=> Stage(path, write, null, null, createOnly: false);

	/// <summary>Save an editor snapshot. A null original requires a new destination.</summary>
	public static void WriteIfUnchanged(string path, byte[] original, byte[] updated)
	{
		using var file = original == null ? null : File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		if (file != null)
		{
			if (file.Length != original.Length)
				throw Changed();
			Span<byte> buffer = stackalloc byte[4096];
			for (int offset = 0; offset < original.Length;)
			{
				int count = Math.Min(buffer.Length, original.Length - offset);
				file.ReadExactly(buffer[..count]);
				if (!buffer[..count].SequenceEqual(original.AsSpan(offset, count)))
					throw Changed();
				offset += count;
			}
		}

		Stage(path, stream => stream.Write(updated), null, file, createOnly: file == null);

		static IOException Changed() => new("The file changed outside MixEmul. Your edits are still in the dialog.");
	}

	/// <summary>
	/// Publishes a device edit. Pass the original read handle held since validation, or null
	/// to require a new file. Publication closes the original before the final rename.
	/// The caller must dispose the handle even if staging fails.
	/// </summary>
	public static void WriteDevice(string path, Action<Stream> write, FileStream original, Func<string, FileStream> create = null)
		=> Stage(path, write, create, original, createOnly: original == null);

	// Keep the temporary file on the same volume and close it before publishing.
	private static void Stage(string path, Action<Stream> write, Func<string, FileStream> create, FileStream original, bool createOnly)
	{
		string destination = Path.GetFullPath(path);
		string temporary = Path.Combine(Path.GetDirectoryName(destination), Path.GetRandomFileName());
		bool published = false;
		var stream = create == null
			? new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)
			: create(temporary);
		try
		{
			using (stream)
				write(stream);

			if (original != null)
				PublishVerifiedFile(temporary, destination, original, ref published);
			else if (!createOnly && File.Exists(destination))
				File.Replace(temporary, destination, null);
			else
				File.Move(temporary, destination);
		}
		catch (Exception failure) when (!published)
		{
			try
			{
				File.Delete(temporary);
			}
			catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
			{
				throw new IOException($"{failure.Message} Could not remove temporary file {temporary}.",
					new AggregateException(failure, cleanup));
			}
			throw;
		}
	}

	private static void PublishVerifiedFile(string temporary, string destination, FileStream original, ref bool published)
	{
		var expected = DeviceFileIdentity.Read(original.SafeFileHandle, out uint links);
		if (links > 1 || new FileInfo(destination).LinkTarget != null)
			throw new IOException("Replacing this linked file would break the link. Use an independent file.");

		// Keep writes excluded and the original ID live while allowing the final rename.
		using var guard = File.Open(destination, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
		if (DeviceFileIdentity.Read(guard.SafeFileHandle, out _) != expected)
			throw new IOException("The file changed during saving. Reload it before trying again.");

		string backup = temporary + ".bak";
		original.Dispose();
		try
		{
			File.Replace(temporary, destination, backup);
			published = true;
		}
		catch (Exception error) when (error is IOException or UnauthorizedAccessException)
		{
			// A server can move the original aside before failing or losing the connection.
			throw new IOException($"Could not confirm replacement of {destination}. Check for a recovery file at {backup}. {error.Message}", error);
		}

		try
		{
			expected.DeleteVerifiedBackup(backup);
		}
		catch (Exception error) when (error is IOException or UnauthorizedAccessException)
		{
			throw new IOException($"The edit was published. Check the displaced file before continuing: {backup}", error);
		}
	}
}
