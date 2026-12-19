using System;
using System.IO;
using MixLib.Events;
using MixLib.Misc;

namespace MixLib.Device.Step;

internal sealed class OpenStreamStep(string description, Func<string, FileStream> open, bool startAtEnd = false, bool append = false) : StreamStep
{
	public static OpenStreamStep Reader(string description)
		=> new(description, path => new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite));

	public static OpenStreamStep Writer(string description)
		=> new(description, path => new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read), append: true);

	public override string StatusDescription => description;

	public override StreamStep.Instance CreateStreamInstance(StreamStatus streamStatus)
		=> new Instance(streamStatus, open, append || (startAtEnd && !streamStatus.PositionSet));

	private new sealed class Instance(StreamStatus status, Func<string, FileStream> open, bool startAtEnd) : StreamStep.Instance(status)
	{
		public override bool Tick()
		{
			try
			{
				var stream = open(StreamStatus.FileName);
				StreamStatus.Stream = stream;
				if (startAtEnd)
					StreamStatus.Position = stream.Length;
			}
			catch (Exception exception)
			{
				OnReportingEvent(new ReportingEventArgs(Severity.Error,
					$"Exception while opening file {StreamStatus.FileName}: {exception.Message}"));
			}

			return true;
		}
	}
}
