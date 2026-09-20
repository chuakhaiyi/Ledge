"""Reproducible CPU model comparison. Downloads are development-only, never app behavior."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import time

ROOT = Path(__file__).resolve().parents[2]
os.environ.setdefault("HF_HOME", str(ROOT / "artifacts/model-cache"))
os.environ.setdefault("HF_HUB_DISABLE_SYMLINKS_WARNING", "1")
os.environ["USE_TF"] = "0"
import numpy as np
import torch
from huggingface_hub import HfApi
from sentence_transformers import SentenceTransformer
from lexical import rank, fuse

torch.set_num_threads(2)
CANDIDATES = ["sentence-transformers/all-MiniLM-L6-v2", "BAAI/bge-small-en-v1.5"]


def metrics(queries, predictions):
    positive = [(q, predictions[q["id"]]) for q in queries if q["relevant"]]
    negative = [q for q in queries if not q["relevant"]]
    hits = [any(x in q["relevant"] for x in result[:5]) for q, result in positive]
    reciprocal = [next((1 / (i + 1) for i, x in enumerate(result) if x in q["relevant"]), 0) for q, result in positive]
    return {"answerable": len(positive), "hit_at_5": float(np.mean(hits)),
            "mrr": float(np.mean(reciprocal)),
            "no_answer_false_positive_rate": sum(bool(predictions[q["id"]]) for q in negative) / max(1, len(negative))}


def run(candidate, dataset):
    revision = HfApi().model_info(candidate).sha
    model = SentenceTransformer(candidate, revision=revision, device="cpu", trust_remote_code=False)
    model.max_seq_length = 256
    prefix = "Represent this sentence for searching relevant passages: " if "bge-" in candidate else ""
    notes, queries = dataset["notes"], dataset["queries"]
    start = time.perf_counter()
    doc_vectors = model.encode([n["text"] for n in notes], normalize_embeddings=True, batch_size=16)
    index_seconds = time.perf_counter() - start
    vectors = model.encode([prefix + q["query"] for q in queries], normalize_embeddings=True, batch_size=16)
    similarities = vectors @ doc_vectors.T
    keyword = {q["id"]: rank(notes, q["query"]) for q in queries}

    def predictions(threshold):
        predictions = {}
        for q, scores in zip(queries, similarities):
            semantic = [{"id": notes[i]["id"], "score": float(scores[i])} for i in np.argsort(-scores) if scores[i] >= threshold][:50]
            # Reject weak meaning matches; literal matches always remain accessible.
            lexical = keyword[q["id"]] if semantic else [r for r in keyword[q["id"]] if r["literal"]]
            predictions[q["id"]] = fuse(lexical, semantic)[:20]
        return predictions

    dev = [q for q in queries if q["split"] == "dev"]
    choices = [(float(t), metrics(dev, predictions(float(t)))) for t in np.arange(0.25, 0.801, 0.025)]
    viable = [(t, m) for t, m in choices if m["no_answer_false_positive_rate"] <= 0.1]
    threshold, _ = max(viable or choices, key=lambda tm: (tm[1]["hit_at_5"], tm[1]["mrr"], -tm[0]))
    predicted = predictions(threshold)
    result = {"model": candidate, "revision": revision, "threshold": threshold, "query_prefix": prefix,
              "index_200_seconds": index_seconds, "threshold_selection": "development queries only",
              "metrics": {split: metrics([q for q in queries if q["split"] == split], predicted) for split in ["dev", "test"]},
              "predictions": predicted}
    target = ROOT / "artifacts/models" / candidate.split("/")[-1]
    target.mkdir(parents=True, exist_ok=True)
    model.tokenizer.save_pretrained(target)
    (target / "candidate.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    return result, model, target


def export(model, target, result, dataset, write_fixtures=True):
    import onnxruntime as ort
    from onnxruntime.quantization import quantize_dynamic, QuantType

    class Embedding(torch.nn.Module):
        def __init__(self):
            super().__init__()
            self.encoder = model[0].auto_model

        def forward(self, input_ids, attention_mask, token_type_ids):
            hidden = self.encoder(input_ids=input_ids, attention_mask=attention_mask, token_type_ids=token_type_ids)[0]
            if "bge-" in result["model"]:
                pooled = hidden[:, 0]
            else:
                mask = attention_mask.unsqueeze(-1).to(hidden.dtype)
                pooled = (hidden * mask).sum(1) / mask.sum(1).clamp(min=1e-9)
            return torch.nn.functional.normalize(pooled, p=2, dim=1)

    encoder = Embedding().eval()
    batch = model.tokenizer(["A sample note", "Remember the interview checklist"], padding=True, return_tensors="pt")
    names = ["input_ids", "attention_mask", "token_type_ids"]
    torch.onnx.export(encoder, tuple(batch[n] for n in names), str(target / "model.float32.onnx"),
                      input_names=names, output_names=["embedding"], opset_version=17, dynamo=False,
                      dynamic_axes={**{n: {0: "batch", 1: "sequence"} for n in names}, "embedding": {0: "batch"}})
    quantize_dynamic(str(target / "model.float32.onnx"), str(target / "model.onnx"), weight_type=QuantType.QInt8)
    options = ort.SessionOptions()
    options.intra_op_num_threads = 2
    options.add_session_config_entry("session.intra_op.allow_spinning", "0")
    session = ort.InferenceSession(str(target / "model.onnx"), sess_options=options, providers=["CPUExecutionProvider"])
    texts = [q["query"] for q in dataset["queries"]] + ["", "naïve café résumé", "HELLO—world!", "中文 日本語", "emoji 🙂", "a\tb\nc", "can't won't John's", "Ｗｉｄｅ １２３"]
    fixtures, times = [], []
    for text in texts:
        inputs = model.tokenizer(text, truncation=True, max_length=256, return_tensors="np")
        start = time.perf_counter()
        vector = session.run(None, {n: inputs[n].astype(np.int64) for n in names})[0][0]
        times.append((time.perf_counter() - start) * 1000)
        fixtures.append({"text": text, "ids": inputs["input_ids"][0].tolist(), "vector": vector.tolist()})
    result["warm_query_p95_ms"] = float(np.percentile(times[1:], 95))
    result["model_bytes"] = (target / "model.onnx").stat().st_size
    result["sha256"] = {name: hashlib.sha256((target / name).read_bytes()).hexdigest() for name in ["model.onnx", "vocab.txt"]}
    (target / "manifest.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    if write_fixtures:
        (ROOT / "evaluation/search/tokenizer-golden.json").write_text(json.dumps(fixtures), encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--model", choices=CANDIDATES)
    parser.add_argument("--prepare", action="store_true", help="Export only the pinned release model; never retune thresholds")
    args = parser.parse_args()
    dataset = json.loads(Path(__file__).with_name("dataset.json").read_text(encoding="utf-8"))
    if args.prepare:
        result = json.loads((ROOT / "build/search-model.json").read_text(encoding="utf-8"))
        target = ROOT / "artifacts/models" / result["model"].split("/")[-1]
        target.mkdir(parents=True, exist_ok=True)
        model = SentenceTransformer(result["model"], revision=result["revision"], device="cpu", trust_remote_code=False)
        model.max_seq_length = 256
        model.tokenizer.save_pretrained(target)
        export(model, target, result, dataset, write_fixtures=False)
        print("Pinned model exported:", target)
        raise SystemExit(0)
    results = []
    for candidate in ([args.model] if args.model else CANDIDATES):
        result, model, target = run(candidate, dataset)
        print(json.dumps({k: v for k, v in result.items() if k != "predictions"}), flush=True)
        export(model, target, result, dataset)
        results.append(result)
    report = {"dataset_label": dataset["label"], "hardware": platform.processor(), "threads": 2, "models": results}
    Path(__file__).with_name("results.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
