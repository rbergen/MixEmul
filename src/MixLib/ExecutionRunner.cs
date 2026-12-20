using System;
using System.Diagnostics;
using System.Threading;

namespace MixLib;

internal sealed class ExecutionRunner
{
	private readonly Mix machine;
	private readonly Action stepPerformed;
	private readonly Thread worker;
	private readonly object gate = new();
	private bool scheduled;
	private TimeSpan runSpan;

	internal ExecutionRunner(Mix machine, Action stepPerformed)
	{
		this.machine = machine;
		this.stepPerformed = stepPerformed;
		this.worker = new Thread(Run)
		{
			IsBackground = true,
			Name = "Run thread"
		};
		this.worker.Start();
	}

	internal void Schedule(TimeSpan duration)
	{
		lock (this.gate)
		{
			this.runSpan = duration;
			this.scheduled = true;
			Monitor.Pulse(this.gate);
		}
	}

	private void Run()
	{
		while (true)
		{
			TimeSpan duration;
			lock (this.gate)
			{
				while (!this.scheduled && !this.machine.ShutdownRequested)
					Monitor.Wait(this.gate);

				if (this.machine.ShutdownRequested)
					return;

				this.scheduled = false;
				duration = this.runSpan;
			}

			long start = Stopwatch.GetTimestamp();
			do
			{
				// Stop can arrive after scheduling. Still acknowledge the request below.
				if (!this.machine.IsExecuting)
					break;

				this.machine.ExecuteStep();
			}
			while (!this.machine.ShutdownRequested && this.machine.IsRunning &&
				(this.machine.RunDetached || Stopwatch.GetElapsedTime(start) < duration));

			if (!this.machine.ShutdownRequested)
				this.stepPerformed();
		}
	}

	internal void WaitForShutdown()
	{
		lock (this.gate)
			Monitor.Pulse(this.gate);

		// A step callback can dispose its own machine.
		if (Thread.CurrentThread != this.worker)
			this.worker.Join();
	}
}
