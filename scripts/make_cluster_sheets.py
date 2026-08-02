import argparse
import json
import math
import sys
from pathlib import Path

import cv2
import numpy as np


def read_image(path):
    data = np.fromfile(path, dtype=np.uint8)
    if data.size == 0:
        return None
    image = cv2.imdecode(data, cv2.IMREAD_COLOR)
    if image is not None:
        return image
    try:
        from PIL import Image
        from pillow_heif import register_heif_opener

        register_heif_opener()
        with Image.open(path) as pil_image:
            rgb = pil_image.convert("RGB")
            return cv2.cvtColor(np.asarray(rgb), cv2.COLOR_RGB2BGR)
    except Exception:
        return None


def short_side(face):
    x1, y1, x2, y2 = [float(v) for v in face["bbox"].split(",")]
    return min(x2 - x1, y2 - y1)


parser = argparse.ArgumentParser()
parser.add_argument("--results", default="face_all_py314_dml640_online_t072_out/results.json")
parser.add_argument("--index", default="fnos_photos_all.jsonl")
parser.add_argument("--out-dir", default="face_all_py314_dml640_online_t072_out/cluster_sheets")
parser.add_argument("--top", type=int, default=40)
parser.add_argument("--per-cluster", type=int, default=25)
parser.add_argument("--min-score", type=float, default=0.8)
parser.add_argument("--min-short", type=float, default=90.0)
parser.add_argument("--rank-by-filtered", action="store_true")
args = parser.parse_args()

sys.path.insert(0, ".venv314/Lib/site-packages")

root = Path(args.out_dir)
root.mkdir(parents=True, exist_ok=True)
for old in root.glob("*.jpg"):
    old.unlink()

data = json.loads(Path(args.results).read_text(encoding="utf-8"))
items = [json.loads(line) for line in Path(args.index).read_text(encoding="utf-8").splitlines() if line.strip()]
by_id = {int(item["id"]): item for item in items}

clusters = {}
for record in data["records"]:
    for face in record.get("faces", []):
        cluster = int(face.get("cluster", -1))
        if cluster < 0:
            continue
        clusters.setdefault(cluster, []).append((float(face["det_score"]), short_side(face), record, face))

if args.rank_by_filtered:
    ranked = sorted(
        clusters.items(),
        key=lambda kv: sum(1 for entry in kv[1] if entry[0] >= args.min_score and entry[1] >= args.min_short),
        reverse=True,
    )[: args.top]
else:
    ranked = sorted(clusters.items(), key=lambda kv: len(kv[1]), reverse=True)[: args.top]
made = []

for cluster, faces in ranked:
    selected = [entry for entry in faces if entry[0] >= args.min_score and entry[1] >= args.min_short]
    if len(selected) < 3:
        selected = sorted(faces, key=lambda item: (item[0], item[1]), reverse=True)[: args.per_cluster]
    else:
        selected = sorted(selected, key=lambda item: (item[0], item[1]), reverse=True)[: args.per_cluster]

    tiles = []
    for score, size, record, face in selected:
        item = by_id.get(int(record["user_photo_id"]))
        if not item:
            continue
        image = read_image(item["smbPath"])
        if image is None:
            continue
        h, w = image.shape[:2]
        x1, y1, x2, y2 = [float(v) for v in face["bbox"].split(",")]
        bw, bh = x2 - x1, y2 - y1
        pad = max(bw, bh) * 0.35
        xa, ya = max(0, int(x1 - pad)), max(0, int(y1 - pad))
        xb, yb = min(w, int(x2 + pad)), min(h, int(y2 + pad))
        crop = image[ya:yb, xa:xb]
        if crop.size == 0:
            continue
        crop = cv2.resize(crop, (160, 160), interpolation=cv2.INTER_AREA)
        cv2.putText(crop, f"{score:.2f}", (5, 18), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (0, 255, 0), 1, cv2.LINE_AA)
        tiles.append(crop)

    if not tiles:
        continue

    cols = 5
    rows = math.ceil(len(tiles) / cols)
    sheet = np.full((rows * 160, cols * 160, 3), 245, dtype=np.uint8)
    for idx, tile in enumerate(tiles):
        y = (idx // cols) * 160
        x = (idx % cols) * 160
        sheet[y : y + 160, x : x + 160] = tile
    cv2.putText(
        sheet,
        f"cluster {cluster} count {len(faces)}",
        (8, rows * 160 - 8),
        cv2.FONT_HERSHEY_SIMPLEX,
        0.55,
        (0, 0, 255),
        2,
        cv2.LINE_AA,
    )
    output = root / f"cluster_{cluster:05d}_{len(faces)}.jpg"
    ok, encoded = cv2.imencode(".jpg", sheet)
    if ok:
        encoded.tofile(output)
        made.append(str(output))

print(json.dumps({"made": len(made), "files": made[:10]}, ensure_ascii=False, indent=2))
