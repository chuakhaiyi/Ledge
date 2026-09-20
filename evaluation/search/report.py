"""Compare the shipped C# pipeline with lexical baselines on the frozen collection."""
import json
import math
import random
from pathlib import Path
from lexical import rank

HERE = Path(__file__).parent
dataset = json.loads((HERE / "dataset.json").read_text(encoding="utf-8"))
smart = json.loads((HERE / "csharp-predictions.json").read_text(encoding="utf-8"))
notes, queries = dataset["notes"], dataset["queries"]
legacy = {q["id"]: [n["id"] for n in notes if q["query"].lower() in n["text"].lower()] for q in queries}
keywords = {q["id"]: [r["id"] for r in rank(notes, q["query"])] for q in queries}


def metrics(qs, predictions):
    positive = [q for q in qs if q["relevant"]]
    negative = [q for q in qs if not q["relevant"]]
    hit, recall, rr, ndcg = [], [], [], []
    for q in positive:
        result, relevant = predictions[q["id"]], set(q["relevant"])
        hit.append(bool(set(result[:5]) & relevant))
        recall.append(len(set(result[:5]) & relevant) / len(relevant))
        rr.append(next((1 / (i + 1) for i, n in enumerate(result) if n in relevant), 0))
        dcg = sum(1 / math.log2(i + 2) for i, n in enumerate(result[:5]) if n in relevant)
        ideal = sum(1 / math.log2(i + 2) for i in range(min(5, len(relevant))))
        ndcg.append(dcg / ideal)
    mean = lambda values: sum(values) / max(1, len(values))
    return {"answerable": len(positive), "hit_at_5": mean(hit), "recall_at_5": mean(recall),
            "mrr": mean(rr), "ndcg_at_5": mean(ndcg),
            "no_answer_count": len(negative),
            "no_answer_false_positive_rate": mean([bool(predictions[q["id"]]) for q in negative])}


result = {"label": dataset["label"], "methods": {}, "examples": []}
test = [q for q in queries if q["split"] == "test"]
for name, predictions in [("contains", legacy), ("bm25", keywords), ("smart_int8_csharp", smart)]:
    result["methods"][name] = {category: metrics([q for q in test if category == "all" or q["category"] == category], predictions)
                               for category in ["all", "meaning", "literal", "no-answer"]}
for q in test:
    relevant = set(q["relevant"])
    s, k = bool(set(smart[q["id"]][:5]) & relevant), bool(set(keywords[q["id"]][:5]) & relevant)
    if s != k or (not s and relevant):
        result["examples"].append({"query": q["query"], "relevant": q["relevant"], "smart": smart[q["id"]][:5], "keywords": keywords[q["id"]][:5]})
differences = [int(bool(set(smart[q["id"]][:5]) & set(q["relevant"]))) - int(bool(set(keywords[q["id"]][:5]) & set(q["relevant"]))) for q in test if q["relevant"]]
random.seed(20260913)
bootstrap = sorted(sum(random.choices(differences, k=len(differences))) / len(differences) for _ in range(10000))
result["paired_hit_at_5_gain_95pct_bootstrap_interval"] = [bootstrap[250], bootstrap[9749]]
(HERE / "comparison.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
print(json.dumps(result["methods"], indent=2))
assert result["methods"]["smart_int8_csharp"]["all"]["hit_at_5"] >= .85
assert result["methods"]["smart_int8_csharp"]["meaning"]["hit_at_5"] - result["methods"]["bm25"]["meaning"]["hit_at_5"] >= .1
assert result["methods"]["smart_int8_csharp"]["all"]["no_answer_false_positive_rate"] <= .1
