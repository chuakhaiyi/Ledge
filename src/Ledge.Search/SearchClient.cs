namespace Ledge.Search;

using System.Diagnostics;
using System.Runtime.InteropServices;
using Ledge.Core.Services;

/// <summary>One lazy child process. The UI process never instantiates an ONNX session.</summary>
public sealed class SearchClient : IDisposable
{
    private readonly string _executable, _modelFolder, _cacheFile;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _processLock = new();
    private readonly Timer _idleTimer;
    private Process? _process;
    private nint _job;
    private long _request;
    private bool _disposed;
    public int? ProcessId { get { lock (_processLock) return _process is { HasExited: false } p ? p.Id : null; } }

    public SearchClient(string executable, string modelFolder, string cacheFile)
    {
        (_executable, _modelFolder, _cacheFile) = (executable, modelFolder, cacheFile);
        _idleTimer = new Timer(_ =>
        {
            if (!_gate.Wait(0)) return;
            try { Stop(); } finally { _gate.Release(); }
        }, null, Timeout.Infinite, Timeout.Infinite);
    }

    public async Task<SearchResponse> SearchAsync(SearchDocument[] documents, string query, bool rebuild,
        IProgress<(int Done, int Total)>? progress, CancellationToken cancellation)
    {
        await _gate.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            cancellation.ThrowIfCancellationRequested();
            _idleTimer.Change(Timeout.Infinite, Timeout.Infinite);
            var process = Start();
            var request = new SearchRequest(Interlocked.Increment(ref _request), documents, query, rebuild);
            // Let an already running inference finish; new typing cancels queued requests, not the native session.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(180));
            // Closing the child/pipe also unblocks synchronous Windows pipe reads on timeout.
            using var timeoutRegistration = timeout.Token.Register(Stop);
            await SearchWorker.WriteAsync(process.StandardInput.BaseStream, request, timeout.Token).ConfigureAwait(false);
            while (true)
            {
                var response = await SearchWorker.ReadAsync<SearchResponse>(process.StandardOutput.BaseStream, timeout.Token).ConfigureAwait(false);
                if (response.Id != request.Id) throw new InvalidDataException("Mismatched search response.");
                if (response.Kind == "progress") { if (!cancellation.IsCancellationRequested) progress?.Report((response.Done, response.Total)); continue; }
                cancellation.ThrowIfCancellationRequested();
                if (response.Kind == "error") Stop();
                return response;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is IOException or InvalidDataException or System.ComponentModel.Win32Exception or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException or ObjectDisposedException)
        {
            Stop();
            return new(0, "error", Status: "Smart search unavailable. Showing keyword matches.");
        }
        finally
        {
            lock (_processLock) { if (!_disposed) _idleTimer.Change(60_000, Timeout.Infinite); }
            _gate.Release();
        }
    }

    private Process Start()
    {
        lock (_processLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_process is { HasExited: false }) return _process;
            Stop();
            var info = new ProcessStartInfo(_executable)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            info.ArgumentList.Add("--search-worker");
            info.ArgumentList.Add(_modelFolder);
            info.ArgumentList.Add(_cacheFile);
            _job = CreateJobObjectW(0, null);
            var limits = new ExtendedLimitInformation { BasicLimitInformation = new BasicLimitInformation { LimitFlags = 0x2000 } };
            if (_job == 0 || !SetInformationJobObject(_job, 9, ref limits, (uint)Marshal.SizeOf<ExtendedLimitInformation>()))
            { Stop(); throw new System.ComponentModel.Win32Exception(); }
            _process = Process.Start(info) ?? throw new IOException("Could not start search worker.");
            if (!AssignProcessToJobObject(_job, _process.Handle)) { Stop(); throw new System.ComponentModel.Win32Exception(); }
            // Drain stderr without storing native diagnostics or note content.
            _process.ErrorDataReceived += (_, _) => { };
            _process.BeginErrorReadLine();
            return _process;
        }
    }

    public void Stop()
    {
        lock (_processLock)
        {
            if (_job != 0) { CloseHandle(_job); _job = 0; }
            if (_process != null)
            {
                try { if (!_process.HasExited) _process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                _process.Dispose(); _process = null;
            }
        }
    }
    public void Dispose() { lock (_processLock) { _disposed = true; _idleTimer.Dispose(); Stop(); } }

    [StructLayout(LayoutKind.Sequential)] private struct BasicLimitInformation
    { public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags; public nuint MinimumWorkingSetSize, MaximumWorkingSetSize; public uint ActiveProcessLimit; public nuint Affinity; public uint PriorityClass, SchedulingClass; }
    [StructLayout(LayoutKind.Sequential)] private struct IoCounters
    { public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount; }
    [StructLayout(LayoutKind.Sequential)] private struct ExtendedLimitInformation
    { public BasicLimitInformation BasicLimitInformation; public IoCounters IoInfo; public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateJobObjectW(nint attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetInformationJobObject(nint job, int type, ref ExtendedLimitInformation info, uint length);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool AssignProcessToJobObject(nint job, nint process);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(nint handle);
}
