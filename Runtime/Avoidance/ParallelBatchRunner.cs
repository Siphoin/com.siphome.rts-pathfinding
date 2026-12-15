using System;
using System.Threading;

namespace Siphome.RtsPathfinding.Avoidance
{
    /// <summary>
    /// Shared zero-allocation multi-threaded range dispatcher using persistent background worker threads
    /// instead of ThreadPool.QueueUserWorkItem (which allocates per dispatch on Mono).
    /// </summary>
    internal sealed class ParallelBatchRunner
    {
        private sealed class WorkerSlot
        {
            public readonly AutoResetEvent WakeEvent = new AutoResetEvent(false);
            public Thread Thread;
            public int Start;
            public int End;
        }

        private static readonly ParallelBatchRunner SharedInstance = new ParallelBatchRunner(maxPartitions: 8);

        private readonly object _dispatchLock = new object();
        private readonly WorkerSlot[] _slots;
        private readonly ManualResetEventSlim _doneEvent = new ManualResetEventSlim(false);
        private Action<int, int> _activeAction;
        private int _remainingWorkers;
        private volatile bool _shuttingDown;

        /// <summary>
        /// Gets the shared process-wide <see cref="ParallelBatchRunner"/> instance.
        /// </summary>
        public static ParallelBatchRunner Shared => SharedInstance;

        private ParallelBatchRunner(int maxPartitions)
        {
            int desired = Math.Clamp(Environment.ProcessorCount, 1, Math.Max(1, maxPartitions));
            int workerCount = Math.Max(0, desired - 1);
            _slots = new WorkerSlot[workerCount];

            for (int i = 0; i < workerCount; i++)
            {
                WorkerSlot slot = new WorkerSlot();
                _slots[i] = slot;

                Thread worker = new Thread(() => WorkerLoop(slot))
                {
                    Name = $"RtsCrowdWorker_{i}",
                    IsBackground = true
                };
                slot.Thread = worker;
                worker.Start();
            }

            AppDomain.CurrentDomain.DomainUnload += OnDomainUnload;
        }

        /// <summary>
        /// Executes <paramref name="rangeAction"/> over [0, <paramref name="totalCount"/>) in parallel chunks with zero GC allocations.
        /// </summary>
        /// <param name="totalCount">Total item count.</param>
        /// <param name="minParallelThreshold">Minimum item count required to engage worker threads.</param>
        /// <param name="rangeAction">Cached delegate receiving (startInclusive, endExclusive).</param>
        public void Run(int totalCount, int minParallelThreshold, Action<int, int> rangeAction)
        {
            if (totalCount <= 0)
            {
                return;
            }

            if (_shuttingDown || _slots.Length == 0 || totalCount < minParallelThreshold)
            {
                rangeAction(0, totalCount);
                return;
            }

            lock (_dispatchLock)
            {
                if (_shuttingDown)
                {
                    rangeAction(0, totalCount);
                    return;
                }

                int partitions = Math.Min(_slots.Length + 1, totalCount);
                int workerCount = partitions - 1;
                int chunkSize = (totalCount + partitions - 1) / partitions;

                _activeAction = rangeAction;
                _remainingWorkers = workerCount;
                _doneEvent.Reset();

                int offset = 0;
                for (int w = 0; w < workerCount; w++)
                {
                    int start = offset;
                    int end = Math.Min(totalCount, start + chunkSize);
                    offset = end;

                    WorkerSlot slot = _slots[w];
                    slot.Start = start;
                    slot.End = end;
                    slot.WakeEvent.Set();
                }

                if (offset < totalCount)
                {
                    rangeAction(offset, totalCount);
                }

                _doneEvent.Wait();
                _activeAction = null;
            }
        }

        private void WorkerLoop(WorkerSlot slot)
        {
            while (true)
            {
                slot.WakeEvent.WaitOne();
                if (_shuttingDown)
                {
                    return;
                }

                try
                {
                    if (slot.Start < slot.End)
                    {
                        _activeAction(slot.Start, slot.End);
                    }
                }
                finally
                {
                    if (Interlocked.Decrement(ref _remainingWorkers) == 0)
                    {
                        _doneEvent.Set();
                    }
                }
            }
        }

        private void OnDomainUnload(object sender, EventArgs args)
        {
            _shuttingDown = true;
            for (int i = 0; i < _slots.Length; i++)
            {
                _slots[i].WakeEvent.Set();
            }
        }
    }
}