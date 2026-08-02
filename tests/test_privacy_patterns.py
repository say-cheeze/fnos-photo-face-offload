import re
from pathlib import Path


PRIVATE_PATTERNS = [
    re.compile(r"192\.168\.\d{1,3}\.\d{1,3}"),
    re.compile(r"10\.\d{1,3}\.\d{1,3}\.\d{1,3}"),
    re.compile(r"172\.(?:1[6-9]|2\d|3[0-1])\.\d{1,3}\.\d{1,3}"),
    re.compile(r"C:\\Users\\[^\\\s]+", re.IGNORECASE),
    re.compile(r"[A-Z]:\\(?:Desktop|Users|Codex)\\", re.IGNORECASE),
    re.compile(r"(?:password|passwd|token|cookie|authorization|accesskey)\s*[:=]\s*[\"'][^\"']+[\"']", re.IGNORECASE),
]


def test_common_private_patterns_absent_from_public_text_files():
    root = Path(__file__).resolve().parents[1]
    ignored_parts = {".git", ".venv", "dist", "bin", "obj", "data", "models", "outputs", "logs"}
    checked = []
    for path in root.rglob("*"):
        if not path.is_file():
            continue
        if ignored_parts.intersection(path.parts):
            continue
        if path.suffix.lower() not in {".md", ".py", ".ps1", ".json", ".jsonl", ".mjs", ".cs", ".txt", ".example"}:
            continue
        text = path.read_text(encoding="utf-8", errors="ignore")
        checked.append(path)
        for pattern in PRIVATE_PATTERNS:
            assert not pattern.search(text), f"{pattern.pattern!r} found in {path}"
    assert checked
