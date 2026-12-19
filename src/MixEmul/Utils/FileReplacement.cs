using System;
using System.IO;
using MixLib.Device;

namespace MixGui.Utils;

internal static class FileReplacement
{
	// Keep the temporary file on the same volume and close it before publishing.
	public static void Write(string path, Action<Stream> write, Func<string, FileStream> create = null, bool createOnly = false, FileStream original = null)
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
				PublishDeviceFile(temporary, destination, original, ref published);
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

	private static void PublishDeviceFile(string temporary, string destination, FileStream original, ref bool published)
	{
		var expected = DeviceFileIdentity.Read(original.SafeFileHandle, out uint links);
		if (links > 1 || new FileInfo(destination).LinkTarget != null)
			throw new IOException("Replacing this linked device file would break the link. Use an independent file.");

		// Keep writes excluded and the original ID live while allowing the final rename.
		using var guard = File.Open(destination, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
		if (DeviceFileIdentity.Read(guard.SafeFileHandle, out _) != expected)
			throw new IOException("Device data has changed. Reload the device before saving.");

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
