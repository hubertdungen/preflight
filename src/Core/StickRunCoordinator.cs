using System;
using System.Threading;
using System.Threading.Tasks;

namespace Preflight.Core
{
    /// <summary>One input-emulation owner. A replacement waits for the old owner's key-release finally.</summary>
    internal sealed class StickRunCoordinator
    {
        private sealed class RunState
        {
            public string Game;
            public readonly CancellationTokenSource Stop = new CancellationTokenSource();
            public readonly TaskCompletionSource<bool> Finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        private readonly object _gate = new object();
        private RunState _active;

        public bool Start(string game, Action<CancellationToken> body)
        {
            lock (_gate)
            {
                if (_active != null && _active.Game == game && !_active.Stop.IsCancellationRequested) return false;
                var previous = _active;
                previous?.Stop.Cancel();
                var run = new RunState { Game = game };
                _active = run;
                Task.Run(async () =>
                {
                    try
                    {
                        if (previous != null) await previous.Finished.Task.ConfigureAwait(false);
                        run.Stop.Token.ThrowIfCancellationRequested();
                        body(run.Stop.Token);
                    }
                    catch (OperationCanceledException) when (run.Stop.IsCancellationRequested) { }
                    catch (Exception ex) { Log.Warn("Joystick → keys stopped: " + ex.Message); }
                    finally
                    {
                        lock (_gate)
                        {
                            if (ReferenceEquals(_active, run)) _active = null;
                            run.Stop.Dispose();
                        }
                        run.Finished.TrySetResult(true);
                    }
                });
                return true;
            }
        }

        public Task Stop(string game = null)
        {
            lock (_gate)
            {
                if (_active == null || (game != null && _active.Game != game)) return Task.CompletedTask;
                _active.Stop.Cancel();
                return _active.Finished.Task;
            }
        }
    }
}
