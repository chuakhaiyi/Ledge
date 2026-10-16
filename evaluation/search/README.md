# Ledge 2.0 search evaluation

This is a reproducible **synthetic, AI-authored** English retrieval study, not an independently human-reviewed benchmark or a claim about every user's notes. No personal notes were used. The collection has 200 notes and 120 queries: 40 development queries and 80 test queries. Related note families stay in the same split. The test set contains 30 meaning queries, 30 literal queries and 20 queries with no relevant note. Each answerable query has one labelled relevant note; consequently Recall@5 equals Hit@5 here.

## Selection and results

Compared `sentence-transformers/all-MiniLM-L6-v2` and `BAAI/bge-small-en-v1.5` on CPU. Thresholds were chosen on development queries, then frozen. Both candidates were compared on the test set; this is a model-comparison set, not a second untouched external validation set. BGE was selected for its lower unrelated-match rate. Its revision, query instruction, pooling and threshold are pinned in `build/search-model.json`.

| Method | Test Hit@5 | Meaning Hit@5 | Literal Hit@5 | No-answer false positives |
| --- | ---: | ---: | ---: | ---: |
| Previous substring search | 50.0% | 0.0% | 100% | 0/20 |
| BM25 keywords | 66.7% | 33.3% | 100% | 16/20 |
| Smart: BGE int8 + keyword rank fusion, actual C# pipeline | 90.0% | 80.0% | 100% | 0/20 |

The keyword baseline splits lowercase ASCII words/digits, uses BM25 (k1=1.2, b=0.75), and prioritizes literal substrings. It does not stem or remove stopwords. Smart uses reciprocal-rank fusion (constant 60, up to 50 candidates per method) and retains literal matches when semantic scores fall below the development threshold. These choices are explicit so the comparison can be reproduced rather than treated as a generic comparison against every keyword engine.

The paired bootstrap interval for Smart's overall Hit@5 gain over BM25 is approximately **+11.7 to +35.0 percentage points** on this small collection. Do not generalize that interval to real-world note collections. Full predictions, MRR, nDCG@5 and failures are in `comparison.json` and `csharp-predictions.json`. The original Python candidate runs are in `results.json`.

Examples where Smart succeeds in the first five and BM25 does not:

- “what should stay with me during a flight” → Cabin bag essentials
- “preparing to have my eyesight checked” → Annual eye appointment
- “saving my pictures before wiping a handset” → Phone backup
- “documents needed to apply for study funding” → Scholarship submission
- “things to inspect before renting a place” → Apartment viewing

Keywords win on “how someone should look after my dog while I am away” → Dog sitter instructions; Smart misses it. Both miss several meaning queries, including the neck-pain/desk-ergonomics and short-transfer/train-connection examples. Exact invoice numbers and other literal identifiers work well with Keywords and are intentionally preserved in Smart. A similarity threshold is a heuristic, not a probability of correctness.

## Windows integration and measurements

Measured on the development laptop (Intel Core i5-1235U, CPU inference, two inference threads). `worker-benchmark.json` contains the latest packaged-run timings and memory; timings are machine- and workload-specific. Its 1,000-note load repeats the 200 synthetic notes under different IDs, so it measures scale rather than additional retrieval diversity. Cold timing means a new worker reading an existing index; it does not simulate cold OS disk caches. Warm p95 uses ten queries and should be treated as an initial engineering check, not a production latency study.

The initial development run indexed 1,000 short notes in about 11 seconds, had 31 ms warm p95 and 727 ms cached cold startup, and peaked near 146 MiB worker private memory. The worker exits after 60 seconds idle; the check allows 65 seconds. A Windows job object ties its lifetime to the parent. No inference session is created by the normal tray process.

`parent-memory.json` records a separate five-minute idle experiment after five note windows were opened/closed and all three dock edges were used. WPF test-host private memory changed from 162.18 MiB to 160.68 MiB (−1.50 MiB), without forced GC. This is a warmed keyword baseline in a test host, **not** the installed tray app's absolute memory usage. Working-set reduction alone is not evidence of freed allocations; the private-memory delta and child exit are reported separately.

128 frozen fixtures check Python token IDs against C#. For embedding parity, `reference.py` runs those frozen IDs through the exact packaged ONNX artifact in Python, records its SHA256, and C# requires cosine agreement of at least 0.999. A different model hash, fixture count/order, non-finite result, or tokenizer mismatch fails the check. This avoids comparing a fresh export with vectors from an earlier export; the retrieval dataset and quality gates remain frozen. The fixtures caught punctuation and control-whitespace differences in the tokenizer. ONNX includes CLS pooling and L2 normalization, and telemetry events are disabled. The bundled model is about 32.3 MiB.

Lifecycle checks cover changed notes, deleted notes, undo, cache reuse, corrupt-cache rebuild, long-note tail retrieval, worker crash recovery, missing-model fallback and idle exit. WPF checks cover archived results, rapid query replacement, immediate deletion removal, undo, disabling Smart, and light/dark rendering. Existing core and window smoke tests are retained.

## Reproduce

From the repository root on Windows, follow the Python/model preparation instructions in the main README, then:

```powershell
# Optional: repeat both model comparisons, including development threshold selection.
artifacts/search-env/Scripts/python evaluation/search/evaluate.py

# Prepare only the frozen release choice, without retuning.
build/prepare-search.ps1 -Python artifacts/search-env/Scripts/python.exe
build/publish.ps1
artifacts/search-env/Scripts/python evaluation/search/reference.py artifacts/app/models/search evaluation/search/embedding-reference.json
dotnet run --project evaluation/SearchChecks -c Release -- artifacts/app/models/search evaluation/search artifacts/app/Ledge.exe
python evaluation/search/report.py

$env:LEDGE_MODEL_DIR = "$pwd/artifacts/app/models/search"
$env:LEDGE_APP_EXE = "$pwd/artifacts/app/Ledge.exe"
dotnet test Ledge.sln -c Release

# Optional five-minute parent-memory experiment.
$env:LEDGE_SEARCH_MEMORY = '1'
$env:LEDGE_MEMORY_REPORT = "$pwd/evaluation/search/parent-memory.json"
dotnet test tests/Ledge.App.Tests -c Release --filter SettingsNotesDockAndShutdownWorkOnTheUiThread
Remove-Item Env:LEDGE_SEARCH_MEMORY
```

`corpus.py` recreates the labelled dataset. Do not tune against test failures and then describe the same set as untouched; collect a fresh, independently reviewed set for further model selection. Python is a development dependency only. Model weights, build output and caches are Git-ignored; model licences accompany the installer.

## Boundaries and remaining release validation

- English search only; no generated answers, OCR, multilingual quality guarantee or network service.
- The explicit Smart limit is 2,000 notes / 10,000 passages; keyword search remains usable beyond it. Performance above the measured 1,000 short-note workload is not established.
- The index is derived, replaceable data. Text hashes invalidate embeddings; moving or recoloring a note does not re-embed it. Stored notes retain schema version 2.
- The UI displays keyword results first, rejects stale completions, and offers updated results rather than moving a selection under active keyboard/menu interaction.
- The installer and ZIP bundle one x64 runtime, the model, licences and app-local Visual C++ dependencies. A fresh offline Windows VM installation and broader real-note validation remain release checks; local tests must not be presented as those tests.
- No GitHub publication is performed by these scripts unless a release tag is explicitly pushed and the GitHub workflow runs.
