using System.Diagnostics;
using System.Text.Json;
using Ledge.Search;
using Ledge.Core.Services;

try
{
if (args.Length < 2) throw new ArgumentException("Usage: SearchChecks <model folder> <evaluation/search folder> [app exe]");
using var model = new EmbeddingModel(Path.GetFullPath(args[0]));
using var golden = JsonDocument.Parse(File.ReadAllText(Path.Combine(args[1], "tokenizer-golden.json")));
using var reference = JsonDocument.Parse(File.ReadAllText(Path.Combine(args[1], "embedding-reference.json")));
using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(args[0], "manifest.json")));
if (!string.Equals(reference.RootElement.GetProperty("model_sha256").GetString(), manifest.RootElement.GetProperty("sha256").GetProperty("model.onnx").GetString(), StringComparison.OrdinalIgnoreCase))
    throw new Exception("Embedding reference is for a different model; regenerate it with evaluation/search/reference.py");
var vectors = reference.RootElement.GetProperty("fixtures");
if (vectors.GetArrayLength() != golden.RootElement.GetArrayLength()) throw new Exception("Embedding reference fixture count mismatch");
var fixtures = 0;
foreach (var item in golden.RootElement.EnumerateArray())
{
    var text = item.GetProperty("text").GetString()!;
    var ids = item.GetProperty("ids").EnumerateArray().Select(v => v.GetInt32()).ToArray();
    if (!model.Encode(text).SequenceEqual(ids)) throw new Exception($"Tokenizer parity failed at fixture {fixtures}: {text}; expected {string.Join(',', ids)}; actual {string.Join(',', model.Encode(text))}");
    if (vectors[fixtures].GetProperty("text").GetString() != text) throw new Exception("Embedding reference fixture order mismatch");
    var expected = vectors[fixtures].GetProperty("vector").EnumerateArray().Select(v => v.GetSingle()).ToArray();
    var actual = model.Embed(text);
    var cosine = SemanticIndex.Dot(expected, actual) / Math.Sqrt(SemanticIndex.Dot(expected, expected) * SemanticIndex.Dot(actual, actual));
    // Compare both language integrations against the same artifact, not an earlier model export.
    if (!double.IsFinite(cosine) || cosine < .999) throw new Exception($"Embedding parity failed at fixture {fixtures}: {cosine}");
    fixtures++;
}
Console.WriteLine($"PASS: {fixtures} tokenizer and embedding parity fixtures");
var scratch = Path.Combine(Path.GetTempPath(), "Ledge.SearchChecks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
try
{
    using var dataset = JsonDocument.Parse(File.ReadAllText(Path.Combine(args[1], "dataset.json")));
    var documents = dataset.RootElement.GetProperty("notes").EnumerateArray()
        .Select(n => new SearchDocument(n.GetProperty("id").GetString()!, n.GetProperty("text").GetString()!)).ToArray();
    var index = new SemanticIndex(model, Path.Combine(scratch, "index.json"));
    var clock = Stopwatch.StartNew();
    index.Search(documents, "");
    Console.WriteLine($"Indexed {documents.Length} notes in {clock.Elapsed.TotalSeconds:F2}s");
    var predictions = new Dictionary<string, string[]>();
    foreach (var q in dataset.RootElement.GetProperty("queries").EnumerateArray())
    {
        var query = q.GetProperty("query").GetString()!;
        var keyword = KeywordSearch.Rank(documents, query);
        var semantic = index.Search(documents, query);
        predictions[q.GetProperty("id").GetString()!] = KeywordSearch.Fuse(semantic.Length > 0 ? keyword : keyword.Where(h => h.Literal).ToArray(), semantic).Select(h => h.Id).ToArray();
    }
    File.WriteAllText(Path.Combine(args[1], "csharp-predictions.json"), JsonSerializer.Serialize(predictions));
    var before = index.EmbeddedNotes;
    index.Search(documents, "interview preparation");
    if (index.EmbeddedNotes != before) throw new Exception("Unchanged notes were re-embedded");
    var edited = documents.ToArray();
    edited[0] = edited[0] with { Text = "Banana bread\nMix flour and bake a cake." };
    index.Search(edited, "banana bread");
    if (index.EmbeddedNotes != before + 1) throw new Exception("Edit should embed exactly one note");
    var afterDelete = index.Search(edited.Skip(1).ToArray(), "banana bread");
    if (afterDelete.Any(h => h.Id == edited[0].Id)) throw new Exception("Deleted note returned");
    index.Search(documents, "recruiter call");
    var reloaded = new SemanticIndex(model, Path.Combine(scratch, "index.json"));
    reloaded.Search(documents, "interview");
    if (reloaded.EmbeddedNotes != 0) throw new Exception("Persistent cache not reused");
    File.WriteAllText(Path.Combine(scratch, "index.json"), "corrupt cache");
    new SemanticIndex(model, Path.Combine(scratch, "index.json")).Search(documents.Take(1).ToArray(), "interview");
    var longNote = new SearchDocument("long", string.Join(" ", Enumerable.Repeat("ordinary stationery inventory envelopes folders", 300)) + "\nVolcano evacuation checklist: leave the mountain when the siren sounds.");
    if (!index.Search([longNote], "Volcano evacuation checklist").Any(h => h.Excerpt.Contains("Volcano"))) throw new Exception("Long note tail was lost");
    Console.WriteLine("PASS: edit, delete, undo, cache reuse/corruption and long-note tail retrieval");
    if (args.Length >= 3)
    {
        var app = Path.GetFullPath(args[2]);
        var larger = Enumerable.Range(0, 5).SelectMany(i => documents.Select(d => d with { Id = d.Id + "-" + i })).ToArray();
        using var client = new SearchClient(app, Path.GetFullPath(args[0]), Path.Combine(scratch, "worker-index.json"));
        if (client.ProcessId != null) throw new Exception("Worker must be lazy");
        long peakPrivate = 0, peakWorking = 0;
        using var monitorCancellation = new CancellationTokenSource();
        var monitor = Task.Run(async () =>
        {
            while (!monitorCancellation.IsCancellationRequested)
            {
                try
                {
                    if (client.ProcessId is int id)
                    {
                        using var process = Process.GetProcessById(id);
                        peakPrivate = Math.Max(peakPrivate, process.PrivateMemorySize64);
                        peakWorking = Math.Max(peakWorking, process.WorkingSet64);
                    }
                }
                catch (ArgumentException) { }
                await Task.Delay(100);
            }
        });
        clock.Restart();
        var response = await client.SearchAsync(larger, "interview preparation", false, null, CancellationToken.None);
        var indexMs = clock.Elapsed.TotalMilliseconds;
        if (response.Kind != "done") throw new Exception("Worker IPC failed: " + response.Status);
        var localRuntimeVerified = false;
        if (File.Exists(Path.Combine(Path.GetDirectoryName(app)!, "msvcp140.dll")))
        {
            using var child = Process.GetProcessById(client.ProcessId!.Value);
            foreach (var name in new[] { "msvcp140.dll", "msvcp140_1.dll", "vcruntime140.dll", "vcruntime140_1.dll" })
            {
                var loaded = child.Modules.Cast<ProcessModule>().FirstOrDefault(m => m.ModuleName.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (loaded == null || !Path.GetDirectoryName(loaded.FileName)!.Equals(Path.GetDirectoryName(app), StringComparison.OrdinalIgnoreCase))
                    throw new Exception("C++ runtime was not loaded app-locally: " + name);
            }
            localRuntimeVerified = true;
        }
        var times = new List<double>();
        foreach (var query in new[] { "router reset", "interview preparation", "passport renewal", "kitchen supplies", "prepare for a presentation", "invoice number", "rental deposit", "running pain", "eye appointment", "plant rescue" })
        {
            clock.Restart();
            response = await client.SearchAsync(larger, query, false, null, CancellationToken.None);
            if (response.Kind != "done") throw new Exception("Warm search failed");
            times.Add(clock.Elapsed.TotalMilliseconds);
        }
        client.Stop();
        clock.Restart();
        response = await client.SearchAsync(larger, "interview preparation", false, null, CancellationToken.None);
        var coldMs = clock.Elapsed.TotalMilliseconds;
        if (response.Kind != "done") throw new Exception("Cold cache reload failed");
        using (var child = Process.GetProcessById(client.ProcessId!.Value)) { child.Kill(); child.WaitForExit(); }
        response = await client.SearchAsync(larger, "interview preparation", false, null, CancellationToken.None);
        if (response.Kind != "done") throw new Exception("Crash recovery failed");
        Console.WriteLine("Waiting 65 seconds to verify idle worker exit…");
        await Task.Delay(TimeSpan.FromSeconds(65));
        if (client.ProcessId != null) throw new Exception("Worker did not exit after idle timeout");
        monitorCancellation.Cancel();
        await monitor;
        using var missing = new SearchClient(app, Path.Combine(scratch, "missing-model"), Path.Combine(scratch, "missing-index.json"));
        if ((await missing.SearchAsync(documents, "interview", false, null, CancellationToken.None)).Kind != "error") throw new Exception("Missing model did not report fallback");
        var benchmark = new { notes = larger.Length, initial_index_ms = indexMs, warm_p95_ms = times.Order().ElementAt((int)Math.Ceiling(times.Count * .95) - 1), cold_cached_ms = coldMs,
            worker_peak_private_mib = peakPrivate / 1048576d, worker_peak_working_set_mib = peakWorking / 1048576d, idle_exit_seconds = 65, app_local_cpp_runtime_verified = localRuntimeVerified, framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription };
        File.WriteAllText(Path.Combine(args[1], "worker-benchmark.json"), JsonSerializer.Serialize(benchmark, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(benchmark));
        Console.WriteLine("PASS: lazy start, framed IPC, 1,000-note search, cache restart, crash recovery, idle exit, missing model fallback");
    }
}
finally { Directory.Delete(scratch, recursive: true); }
return 0;
}
catch (Exception error) { Console.Error.WriteLine(error); return 1; }
