using System;
using System.IO;
using System.Text;
using System.Threading;
using MixLib.Events;
using MixLib.Misc;

namespace MixLib.Device
{
	public class StreamStatus
	{
		private string fileName;
		private long position;
		private Stream stream;

		internal Encoding TextEncoding { get; set; }

		public bool PositionSet { get; private set; }

		public event ReportingEventHandler ReportingEvent;

		public void CloseStream()
			=> Interlocked.Exchange(ref this.stream, null)?.Dispose();

		public void Reset()
		{
			CloseStream();
			this.position = 0L;
			PositionSet = false;
			TextEncoding = null;
		}

		public void UpdatePosition()
		{
			if (this.stream == null)
				return;

			try
			{
				this.position = this.stream.Position;
				PositionSet = true;
			}
			catch (Exception exception)
			{
				ReportPositionError("reading", exception);
			}
		}

		public string FileName
		{
			get => this.fileName;
			set
			{
				if (this.stream != null)
					throw new InvalidOperationException("can't change filename on open stream. Open stream must first be closed.");

				if (this.fileName != value)
				{
					Reset();
					this.fileName = value;
				}
			}
		}

		private void ReportPositionError(string operation, Exception exception)
			=> ReportingEvent?.Invoke(this, new ReportingEventArgs(Severity.Error,
				$"Error {operation} position in file {FileName}: {exception.Message}"));

		public long Position
		{
			get => this.position;
			set
			{
				try
				{
					if (this.stream != null)
						this.stream.Position = value;

					this.position = value;
					PositionSet = true;
				}
				catch (Exception exception)
				{
					ReportPositionError("setting", exception);
				}
			}
		}

		public Stream Stream
		{
			get => this.stream;
			set
			{
				if (this.stream != null)
					throw new InvalidOperationException("Close the current stream before replacing it.");

				ArgumentNullException.ThrowIfNull(value);
				try
				{
					if (PositionSet)
						value.Position = this.position;
					else
					{
						this.position = value.Position;
						PositionSet = true;
					}

					this.stream = value;
				}
				catch
				{
					value.Dispose();
					throw;
				}
			}
		}
	}
}
