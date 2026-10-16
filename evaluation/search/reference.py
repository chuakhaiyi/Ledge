"""Create a Python inference reference for the exact packaged ONNX artifact."""
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
import onnxruntime as ort

model_dir, output = map(Path, sys.argv[1:])
model_file = model_dir / "model.onnx"
model_hash = hashlib.sha256(model_file.read_bytes()).hexdigest()
manifest = json.loads((model_dir / "manifest.json").read_text(encoding="utf-8"))
assert model_hash.lower() == manifest["sha256"]["model.onnx"].lower(), "Model checksum mismatch"
golden = json.loads(Path(__file__).with_name("tokenizer-golden.json").read_text(encoding="utf-8"))
options = ort.SessionOptions()
options.intra_op_num_threads = 2
options.inter_op_num_threads = 1
options.add_session_config_entry("session.intra_op.allow_spinning", "0")
options.add_session_config_entry("session.inter_op.allow_spinning", "0")
session = ort.InferenceSession(str(model_file), sess_options=options, providers=["CPUExecutionProvider"])
fixtures = []
for fixture in golden:
    ids = np.array([fixture["ids"]], dtype=np.int64)
    vector = session.run(None, {"input_ids": ids, "attention_mask": np.ones_like(ids), "token_type_ids": np.zeros_like(ids)})[0][0]
    assert vector.shape == (384,) and np.isfinite(vector).all(), "Invalid embedding"
    fixtures.append({"text": fixture["text"], "vector": vector.tolist()})
output.write_text(json.dumps({"model_sha256": model_hash, "fixtures": fixtures}), encoding="utf-8")
print(f"Python reference: {len(fixtures)} fixtures, model SHA256 {model_hash}")
