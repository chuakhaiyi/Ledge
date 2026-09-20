"""BM25 reference used by evaluation and cross-language fixtures."""
import math
import re
from collections import Counter


def tokens(text):
    return re.findall(r"[a-z0-9]+", text.lower())


def rank(notes, query):
    query = query.strip().lower()
    if not query:
        return []
    terms = set(tokens(query))
    counts = [Counter(tokens(note["text"])) for note in notes]
    lengths = [sum(c.values()) for c in counts]
    average = max(1, sum(lengths) / max(1, len(notes)))
    frequencies = {term: sum(term in c for c in counts) for term in terms}
    results = []
    for note, counts_for_note, length in zip(notes, counts, lengths):
        literal = query in note["text"].lower()
        score = 0.0
        for term in terms:
            tf = counts_for_note[term]
            if tf:
                idf = math.log(1 + (len(notes) - frequencies[term] + 0.5) / (frequencies[term] + 0.5))
                score += idf * tf * 2.2 / (tf + 1.2 * (0.25 + 0.75 * length / average))
        if score > 0 or literal:
            results.append({"id": note["id"], "score": score, "literal": literal})
    return sorted(results, key=lambda item: (-item["literal"], -item["score"], item["id"]))


def fuse(keyword, semantic):
    scores, literal = {}, set()
    for ranked in [keyword[:50], semantic[:50]]:
        for i, item in enumerate(ranked):
            scores[item["id"]] = scores.get(item["id"], 0) + 1 / (60 + i + 1)
            if item.get("literal"):
                literal.add(item["id"])
    return sorted(scores, key=lambda note_id: (note_id not in literal, -scores[note_id], note_id))
