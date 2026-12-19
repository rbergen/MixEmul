using System;
using System.Diagnostics;
using MixLib;

namespace MixGui;

// Called on the UI thread, including the marshalled StepPerformed callback.
internal sealed class ExecutionController(Mix machine)
{
	private enum State { Idle, Running, Stepping, Stopping }

	private State state;

	public bool Busy => state != State.Idle;

	public void Run()
	{
		if (Busy)
			return;

		state = State.Running;
		machine.StartRun();
	}

	public void Step()
	{
		if (Busy)
			return;

		state = State.Stepping;
		machine.StartStep();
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
