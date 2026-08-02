import json
from pathlib import Path


def test_sample_photo_index_is_valid_jsonl():
    sample = Path(__file__).resolve().parents[1] / "samples" / "photo_index.example.jsonl"
    rows = [json.loads(line) for line in sample.read_text(encoding="utf-8").splitlines() if line.strip()]
    assert rows
    for row in rows:
        assert "id" in row
        assert "photoUUID" in row
        assert "smbPath" in row
        assert not row["smbPath"].startswith("\\\\192.168.")
