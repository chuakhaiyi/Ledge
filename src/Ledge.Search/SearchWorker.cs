namespace Ledge.Search;

using System.Buffers.Binary;
using System.Text.Json;
using Ledge.Core.Services;

public sealed record SearchRequest(long Id, SearchDocument[] Documents, string Query, bool Rebuild = false);
public sealed record SearchResponse(long Id, string Kind, SearchHit[]? Hits = null, int Done = 0, int Total = 0, string? Status = null);

public static class SearchWorker
{
    public const int MaxFrameBytes = 16 * 1024 * 1024;
    public static async Task WriteAsync<T>(Stream stream, T message, CancellationToken cancellation = default)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message);
        if (bytes.Length > MaxFrameBytes) throw new InvalidDataException("Search request exceeds the supported size.");
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        await stream.WriteAsync(header, cancellation);
        await stream.WriteAsync(bytes, cancellation);
        await stream.FlushAsync(cancellation);
    }

    public static async Task<T> ReadAsync<T>(Stream stream, CancellationToken cancellation = default)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, cancellation);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is < 1 or > MaxFrameBytes) throw new InvalidDataException("Invalid search frame.");
        var bytes = new byte[length];
        await stream.ReadExactlyAsync(bytes, cancellation);
        return JsonSerializer.Deserialize<T>(bytes) ?? throw new InvalidDataException("Empty search message.");
    }

    public static int Run(string modelFolder, string cacheFile)
    {
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        EmbeddingModel? model = null;
        SemanticIndex? index = null;
        try
        {
            while (true)
            {
                // Also exits independently if a living parent forgets to release an idle worker.
                // Windows ConsoleStream reads cannot reliably be canceled while waiting on an anonymous pipe.
                // This timer exists only while idle, never while writing a cache or running inference.
                using var idle = new Timer(_ => Environment.Exit(0), null, 60_000, Timeout.Infinite);
                var request = ReadAsync<SearchRequest>(input).GetAwaiter().GetResult();
                idle.Change(Timeout.Infinite, Timeout.Infinite);
                try
                {
                    if (request.Documents is null || request.Documents.Length > 2000 || request.Query is null || request.Query.Length > 2048 ||
                        request.Documents.Any(d => d is null || string.IsNullOrEmpty(d.Id) || d.Id.Length > 128 || d.Text is null || d.Text.Length > 1_000_000) ||
                        request.Documents.Select(d => d.Id).Distinct().Count() != request.Documents.Length)
                        throw new InvalidDataException("Unsupported search collection.");
                    model ??= new EmbeddingModel(modelFolder);
                    index ??= new SemanticIndex(model, cacheFile);
                    if (request.Rebuild) index.Clear();
                    var hits = index.Search(request.Documents, request.Query, (done, total) =>
                    {
                        if (done == total || done % 16 == 0)
                            WriteAsync(output, new SearchResponse(request.Id, "progress", Done: done, Total: total)).GetAwaiter().GetResult();
                    });
                    WriteAsync(output, new SearchResponse(request.Id, "done", hits,
                        Status: index.Persistent ? "Smart · offline" : "Smart · temporary index (cache unavailable)")).GetAwaiter().GetResult();
                }
                catch (Exception e) when (e is not OutOfMemoryException and not StackOverflowException)
                {
                    // Do not expose note text, local paths or native exception payloads to logs or protocol diagnostics.
                    WriteAsync(output, new SearchResponse(request.Id, "error", Status: "Smart search unavailable. Showing keyword matches.")).GetAwaiter().GetResult();
                }
            }
        }
        catch (Exception e) when (e is EndOfStreamException or IOException or OperationCanceledException or JsonException) { return 0; }
        finally { model?.Dispose(); }
    }
}
