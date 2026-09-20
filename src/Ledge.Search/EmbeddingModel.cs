namespace Ledge.Search;

using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

/// <summary>Only instantiated inside the worker. The graph includes pooling and L2 normalization.</summary>
public sealed class EmbeddingModel : IDisposable
{
    private readonly InferenceSession _session;
    public BertTokenizer Tokenizer { get; }
    public string Identity { get; }
    public string QueryPrefix { get; }
    public double Threshold { get; }

    public EmbeddingModel(string folder)
    {
        // Single-file native extraction changes DLL search order. Load the bundled CRT explicitly
        // before ONNX; keep these four handles for the worker's lifetime, then process exit frees them.
        foreach (var name in new[] { "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll" })
        {
            var path = Path.Combine(AppContext.BaseDirectory, name);
            if (File.Exists(path)) NativeLibrary.Load(path);
        }
        OrtEnv.Instance().DisableTelemetryEvents();
        var manifestBytes = File.ReadAllBytes(Path.Combine(folder, "manifest.json"));
        using var manifest = JsonDocument.Parse(manifestBytes);
        var root = manifest.RootElement;
        foreach (var name in new[] { "model.onnx", "vocab.txt" })
        {
            using var file = File.OpenRead(Path.Combine(folder, name));
            if (!Convert.ToHexString(SHA256.HashData(file)).Equals(root.GetProperty("sha256").GetProperty(name).GetString(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Search model checksum mismatch.");
        }
        QueryPrefix = root.GetProperty("query_prefix").GetString() ?? "";
        Threshold = root.GetProperty("threshold").GetDouble();
        if (!double.IsFinite(Threshold) || Threshold is < 0 or > 1) throw new InvalidDataException("Invalid search threshold.");
        Identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|',
            root.GetProperty("revision").GetString(), root.GetProperty("sha256").GetProperty("model.onnx").GetString(),
            root.GetProperty("sha256").GetProperty("vocab.txt").GetString(), QueryPrefix, Threshold.ToString("R", CultureInfo.InvariantCulture), "bert-normalization-v1"))));
        Tokenizer = BertTokenizer.Create(Path.Combine(folder, "vocab.txt"), new BertOptions
        {
            LowerCaseBeforeTokenization = true, RemoveNonSpacingMarks = true,
            ApplyBasicTokenization = true, IndividuallyTokenizeCjk = true,
            // HF BERT isolates every punctuation character, including underscores and ASCII symbols.
            PreTokenizer = new RegexPreTokenizer(new Regex(@"[^\s\p{P}\x21-\x2F\x3A-\x40\x5B-\x60\x7B-\x7E]+|[\p{P}\x21-\x2F\x3A-\x40\x5B-\x60\x7B-\x7E]", RegexOptions.CultureInvariant), null)
        });
        using var options = new SessionOptions { IntraOpNumThreads = 2, InterOpNumThreads = 1 };
        options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        options.AddSessionConfigEntry("session.inter_op.allow_spinning", "0");
        _session = new InferenceSession(Path.Combine(folder, "model.onnx"), options);
    }

    // Preserve BERT whitespace before the library normalizer removes control characters.
    private static string Prepare(string text) => text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    public int[] TokenIds(string text) => Tokenizer.EncodeToIds(Prepare(text), addSpecialTokens: false).ToArray();
    public int[] Encode(string text) => Tokenizer.EncodeToIds(Prepare(text), 256, out _, out _).ToArray();
    public float[] Embed(string text) => EmbedIds(Encode(text));
    public float[] EmbedIds(IReadOnlyList<int> ids)
    {
        if (ids.Count is < 2 or > 256) throw new ArgumentOutOfRangeException(nameof(ids));
        var shape = new[] { 1, ids.Count };
        var inputs = new[]
        {
            NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(ids.Select(i => (long)i).ToArray(), shape)),
            NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(Enumerable.Repeat(1L, ids.Count).ToArray(), shape)),
            NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>(new long[ids.Count], shape))
        };
        using var results = _session.Run(inputs);
        var vector = results.First().AsTensor<float>().ToArray();
        if (vector.Length != 384 || vector.Any(v => !float.IsFinite(v))) throw new InvalidDataException("Invalid embedding output.");
        return vector;
    }
    public void Dispose() => _session.Dispose();
}
