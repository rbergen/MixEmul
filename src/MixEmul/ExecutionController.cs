using System;
using System.Diagnostics;
using MixLib;

namespace MixGui;

// Called on the UI thread, including the marshalled StepPerformed callback.
internal sealed class ExecutionController(Mix machine, Func<bool> saveDeviceEdits = null)
{
	private enum State { Idle, Running, Stepping, Stopping }

	private State state;

	public bool Busy => state != State.Idle;

	private bool CanStart() => !Busy && (saveDeviceEdits?.Invoke() ?? true);

	public void Run(bool prepareLoader = false)
	{
		if (!CanStart())
			return;

		if (prepareLoader)
			machine.PrepareLoader();

		state = State.Running;
		machine.StartRun();
	}

	public void Step()
	{
		if (!CanStart())
			return;

		state = State.Stepping;
		machine.StartStep();
	}

	public void Tick()
	{
		if (CanStart())
			machine.Tick();
	}

	public void Stop()
	{
		if (state == State.Stopping)
			return;

		// Keep editing disabled until the worker acknowledges the stop.
		if (Busy)
			state = State.Stopping;

		if (machine.IsExecuting)
			machine.RequestStop();
	}

	public void StepPerformed(Action refresh)
	{
		// A completed instruction may already have set a fault or breakpoint.
		if (state != State.Running && machine.IsExecuting)
			machine.RequestStop(false);

		long start = Stopwatch.GetTimestamp();
		refresh();

		if (state == State.Running && machine.IsRunning)
			machine.ContinueRun(Stopwatch.GetElapsedTime(start));
		else
			state = State.Idle;
	}
}
