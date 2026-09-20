namespace Ledge.Search;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ledge.Core.Services;

public sealed record Chunk(int Start, int Length, float[] Vector);
public sealed record IndexedNote(string Hash, Chunk[] Chunks);
public sealed record IndexCache(string Identity, Dictionary<string, IndexedNote> Notes);

public sealed class SemanticIndex
{
    // ponytail: exhaustive cosine scan is sufficient for 10,000 chunks; benchmark before adding ANN.
    public const int MaxChunks = 10_000;
    private readonly EmbeddingModel _model;
    private readonly string _cacheFile;
    private readonly Dictionary<string, IndexedNote> _notes;
    private string Identity => "ledge-chunks-v1:" + _model.Identity;
    public int EmbeddedNotes { get; private set; }
    public bool Persistent { get; private set; } = true;
    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public SemanticIndex(EmbeddingModel model, string cacheFile)
    {
        _model = model;
        _cacheFile = cacheFile;
        _notes = Load();
    }

    private Dictionary<string, IndexedNote> Load()
    {
        try
        {
            if (!File.Exists(_cacheFile) || new FileInfo(_cacheFile).Length > 100_000_000) return [];
            var bytes = File.ReadAllBytes(_cacheFile);
            var newline = Array.IndexOf(bytes, (byte)'\n');
            if (newline != 64 || !HashBytes(bytes.AsSpan(65)).Equals(Encoding.ASCII.GetString(bytes, 0, 64), StringComparison.Ordinal)) return [];
            var cache = JsonSerializer.Deserialize<IndexCache>(bytes.AsSpan(65));
            if (cache?.Identity != Identity || cache.Notes.Count > 2000) return [];
            var chunks = cache.Notes.Values.SelectMany(n => n.Chunks).ToArray();
            if (chunks.Length > MaxChunks || chunks.Any(c => c.Start < 0 || c.Length < 0 || c.Vector.Length != 384 || c.Vector.Any(v => !float.IsFinite(v)))) return [];
            return cache.Notes;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NullReferenceException) { return []; }
    }

    private static string HashBytes(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    public void Clear() { _notes.Clear(); Save(); }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cacheFile)!);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new IndexCache(Identity, _notes));
            var temporary = _cacheFile + ".tmp";
            using (var file = File.Create(temporary))
            {
                file.Write(Encoding.ASCII.GetBytes(HashBytes(bytes) + "\n"));
                file.Write(bytes);
                file.Flush(true);
            }
            File.Move(temporary, _cacheFile, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Persistent = false; }
    }

    public SearchHit[] Search(SearchDocument[] documents, string query, Action<int, int>? progress = null)
    {
        if (documents.Length > 2000) throw new InvalidDataException("Smart search supports up to 2,000 notes. Keywords remain available.");
        var hashes = documents.ToDictionary(d => d.Id, d => Hash(d.Text));
        var removed = _notes.Keys.Where(id => !hashes.TryGetValue(id, out var hash) || hash != _notes[id].Hash).ToArray();
        foreach (var id in removed) _notes.Remove(id);
        var changed = 0;
        try
        {
            for (var i = 0; i < documents.Length; i++)
            {
                var doc = documents[i];
                if (!_notes.ContainsKey(doc.Id))
                {
                    var chunks = ChunkText(doc.Text).ToArray();
                    if (_notes.Values.Sum(n => n.Chunks.Length) + chunks.Length > MaxChunks)
                        throw new InvalidDataException("Smart search reached its 10,000 passage limit. Keywords remain available.");
                    _notes[doc.Id] = new(hashes[doc.Id], chunks);
                    EmbeddedNotes++;
                    if (++changed % 32 == 0) Save();
                }
                progress?.Invoke(i + 1, documents.Length);
            }
        }
        finally { if (changed > 0 || removed.Length > 0) Save(); }
        if (query.Length == 0) return [];
        var queryVector = _model.Embed(_model.QueryPrefix + query);
        var results = new List<SearchHit>();
        foreach (var doc in documents)
        {
            var best = _notes[doc.Id].Chunks.Select(c => (Chunk: c, Score: Dot(queryVector, c.Vector))).OrderByDescending(c => c.Score).FirstOrDefault();
            if (best.Chunk == null || best.Score < _model.Threshold) continue;
            var chunk = best.Chunk;
            if (chunk.Start > doc.Text.Length || chunk.Length > doc.Text.Length - chunk.Start) throw new InvalidDataException("Invalid cached passage.");
            results.Add(new(doc.Id, best.Score, KeywordSearch.Excerpt(doc.Text.Substring(chunk.Start, chunk.Length), query)));
        }
        return results.OrderByDescending(r => r.Score).ThenBy(r => r.Id, StringComparer.Ordinal).Take(50).ToArray();
    }

    private IEnumerable<Chunk> ChunkText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        var all = _model.TokenIds(text);
        if (all.Length <= 254) { yield return new(0, text.Length, _model.Embed(text)); yield break; }
        // Preserve original UTF-16 ranges: tokenizer normalization offsets are not original text offsets.
        var words = Regex.Matches(text, @"\S+").Cast<Match>().ToArray();
        var sizes = words.Select(w => Math.Max(1, _model.TokenIds(w.Value).Length)).ToArray();
        var title = _model.TokenIds(text.Split('\n')[0]).Take(32).ToArray();
        var chunkCount = 0;
        for (var start = 0; start < words.Length;)
        {
            var end = start;
            var count = 0;
            while (end < words.Length && (count + sizes[end] <= 192 || end == start)) count += sizes[end++];
            var from = words[start].Index;
            var until = words[end - 1].Index + words[end - 1].Length;
            var body = _model.TokenIds(text[from..until]);
            // Split pathological punctuation-dense single words too; no tail is silently truncated.
            for (var offset = 0; offset < body.Length; offset += 192)
            {
                if (++chunkCount > MaxChunks) throw new InvalidDataException("Note exceeds Smart search passage limit.");
                var ids = new[] { _model.Tokenizer.ClassificationTokenId }.Concat(title).Concat(body.Skip(offset).Take(192)).Append(_model.Tokenizer.SeparatorTokenId).ToArray();
                yield return new(from, until - from, _model.EmbedIds(ids));
            }
            if (end == words.Length) break;
            var next = end;
            var overlap = 0;
            while (next > start + 1 && overlap + sizes[next - 1] <= 32) overlap += sizes[--next];
            start = next;
        }
    }

    public static double Dot(float[] a, float[] b)
    {
        double result = 0;
        for (var i = 0; i < a.Length; i++) result += a[i] * b[i];
        return result;
    }
}
