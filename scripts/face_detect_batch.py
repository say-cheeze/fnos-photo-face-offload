import argparse
import importlib.util
import json
import sys
import time
from collections import Counter
from pathlib import Path

if not all(importlib.util.find_spec(module) for module in ["cv2", "insightface", "onnxruntime", "sklearn"]):
    sys.path.insert(0, ".dml_deps")
    sys.path.insert(1, ".face_deps")

import cv2
import numpy as np
from insightface.app import FaceAnalysis
from sklearn.cluster import DBSCAN
from tqdm import tqdm

try:
    from PIL import Image
    from pillow_heif import register_heif_opener

    register_heif_opener()
except Exception:
    Image = None


def repair_mojibake(text):
    if not isinstance(text, str):
        return text
    try:
        repaired = text.encode("gb18030").decode("utf-8")
    except UnicodeError:
        return text
    return repaired if repaired != text else text


def resolve_existing_path(path):
    candidates = [path]
    repaired = repair_mojibake(path)
    if repaired != path:
        candidates.append(repaired)
    for candidate in candidates:
        try:
            if Path(candidate).exists():
                return candidate
        except OSError:
            continue
    return path


def read_image(path):
    path = resolve_existing_path(path)
    try:
        data = np.fromfile(path, dtype=np.uint8)
    except OSError:
        return None
    if data.size == 0:
        return None
    image = cv2.imdecode(data, cv2.IMREAD_COLOR)
    if image is not None:
        return image
    if Image is None:
        return None
    try:
        with Image.open(path) as pil_image:
            rgb = pil_image.convert("RGB")
            return cv2.cvtColor(np.asarray(rgb), cv2.COLOR_RGB2BGR)
    except Exception:
        return None


def write_image(path, image):
    ok, encoded = cv2.imencode(path.suffix, image)
    if not ok:
        raise RuntimeError(f"Failed to encode {path}")
    encoded.tofile(path)


def clamp_bbox(bbox, width, height):
    x1, y1, x2, y2 = [float(v) for v in bbox]
    x1 = max(0.0, min(x1, width - 1))
    x2 = max(0.0, min(x2, width - 1))
    y1 = max(0.0, min(y1, height - 1))
    y2 = max(0.0, min(y2, height - 1))
    return [x1, y1, x2, y2]


def annotate(image, faces):
    annotated = image.copy()
    for idx, face in enumerate(faces):
        x1, y1, x2, y2 = [int(float(v)) for v in face["bbox"].split(",")]
        label = f"{idx} {face['det_score']:.2f}"
        if "cluster" in face:
            label += f" c{face['cluster']}"
        cv2.rectangle(annotated, (x1, y1), (x2, y2), (0, 255, 0), max(2, image.shape[1] // 900))
        cv2.putText(
            annotated,
            label,
            (x1, max(20, y1 - 8)),
            cv2.FONT_HERSHEY_SIMPLEX,
            max(0.55, image.shape[1] / 2200),
            (0, 255, 0),
            2,
            cv2.LINE_AA,
        )
    return annotated


parser = argparse.ArgumentParser()
parser.add_argument("--input", default="fnos_photos_1000.jsonl")
parser.add_argument("--out-dir", default="face_1000_out")
parser.add_argument("--det-size", type=int, default=960)
parser.add_argument("--det-thresh", type=float, default=0.35)
parser.add_argument("--cluster-eps", type=float, default=0.36)
parser.add_argument("--cluster-min-samples", type=int, default=3)
parser.add_argument("--cluster-method", choices=["dbscan", "online"], default="dbscan")
parser.add_argument("--online-thresh", type=float, default=0.72)
parser.add_argument("--model-name", default="buffalo_l")
parser.add_argument("--model-root", default="")
parser.add_argument("--providers", default="DmlExecutionProvider,CPUExecutionProvider")
parser.add_argument("--annotate-limit", type=int, default=80)
parser.add_argument("--max-photos", type=int, default=0)
parser.add_argument("--status-path", default="")
parser.add_argument("--status-every", type=int, default=25)
args = parser.parse_args()

input_path = Path(args.input)
out_dir = Path(args.out_dir)
annotated_dir = out_dir / "annotated"
out_dir.mkdir(parents=True, exist_ok=True)
annotated_dir.mkdir(parents=True, exist_ok=True)

items = [json.loads(line) for line in input_path.read_text(encoding="utf-8").splitlines() if line.strip()]
if args.max_photos > 0:
    items = items[: args.max_photos]
for item in items:
    for key in ["fileName", "filePath", "smbPath"]:
        if key in item:
            item[key] = repair_mojibake(item[key])

providers = [provider.strip() for provider in args.providers.split(",") if provider.strip()]
face_kwargs = {"name": args.model_name, "providers": providers}
if args.model_root:
    face_kwargs["root"] = args.model_root
app = FaceAnalysis(**face_kwargs)
ctx_id = -1 if providers == ["CPUExecutionProvider"] else 0
app.prepare(ctx_id=ctx_id, det_thresh=args.det_thresh, det_size=(args.det_size, args.det_size))

records = []
embeddings = []
embedding_keys = []
online_centroids = None
online_counts = []
online_labels = []
started = time.time()


def write_status(stage, processed=0):
    if not args.status_path:
        return
    payload = {
        "stage": stage,
        "updatedAt": time.strftime("%Y-%m-%dT%H:%M:%S"),
        "input": str(input_path),
        "outDir": str(out_dir),
        "processed": processed,
        "total": len(items),
        "photosWithFaces": sum(1 for record in records if record.get("faces")),
        "faces": sum(len(record.get("faces", [])) for record in records),
        "errors": sum(1 for record in records if record.get("error")),
        "elapsedSec": round(time.time() - started, 2),
        "settings": {
            "det_size": args.det_size,
            "det_thresh": args.det_thresh,
            "cluster_eps": args.cluster_eps,
            "cluster_min_samples": args.cluster_min_samples,
            "cluster_method": args.cluster_method,
            "online_thresh": args.online_thresh,
            "model_name": args.model_name,
            "model_root": args.model_root,
            "providers": providers,
        },
    }
    Path(args.status_path).write_text(json.dumps(payload, ensure_ascii=False, indent=2), encoding="utf-8")


write_status("detecting", 0)
for processed, item in enumerate(tqdm(items, desc="detect"), start=1):
    image = read_image(item["smbPath"])
    if image is None:
        records.append({"user_photo_id": item["id"], "photoUUID": item["photoUUID"], "error": "read_failed", "faces": []})
        if processed % args.status_every == 0:
            write_status("detecting", processed)
        continue

    height, width = image.shape[:2]
    try:
        detected = app.get(image)
    except Exception as exc:
        records.append({"user_photo_id": item["id"], "photoUUID": item["photoUUID"], "error": str(exc), "faces": []})
        if processed % args.status_every == 0:
            write_status("detecting", processed)
        continue

    photo_faces = []
    for idx, face in enumerate(detected):
        bbox = clamp_bbox(face.bbox, width, height)
        x1, y1, x2, y2 = bbox
        relative = [x1 / width, y1 / height, x2 / width, y2 / height]
        face_key = f"{item['id']}:{idx}"
        emb = np.asarray(face.normed_embedding, dtype=np.float32)
        embeddings.append(emb)
        embedding_keys.append(face_key)
        if args.cluster_method == "online":
            label = -1
            if online_centroids is not None and len(online_counts) > 0:
                sims = online_centroids @ emb
                best = int(np.argmax(sims))
                if float(sims[best]) >= args.online_thresh:
                    label = best
                    online_counts[best] += 1
                    updated = online_centroids[best] + (emb - online_centroids[best]) / online_counts[best]
                    norm = np.linalg.norm(updated)
                    online_centroids[best] = updated / norm if norm else updated
                else:
                    label = len(online_counts)
                    online_centroids = np.vstack([online_centroids, emb[None, :]])
                    online_counts.append(1)
            else:
                label = 0
                online_centroids = emb[None, :].copy()
                online_counts.append(1)
            online_labels.append(label)
        photo_faces.append(
            {
                "face_key": face_key,
                "user_photo_id": item["id"],
                "photoUUID": item["photoUUID"],
                "fileName": item["fileName"],
                "filePath": item["filePath"],
                "width": width,
                "height": height,
                "bbox": ",".join(str(round(v, 3)) for v in bbox),
                "relative_bbox": ",".join(str(round(v, 6)) for v in relative),
                "det_score": float(face.det_score),
            }
        )

    records.append(
        {
            "user_photo_id": item["id"],
            "photoUUID": item["photoUUID"],
            "fileName": item["fileName"],
            "filePath": item["filePath"],
            "faces": photo_faces,
        }
    )
    if processed % args.status_every == 0:
        write_status("detecting", processed)

clusters = {}
labels = np.array([], dtype=np.int32)
write_status("clustering", len(items))
if embeddings and args.cluster_method == "dbscan":
    matrix = np.vstack(embeddings)
    labels = DBSCAN(eps=args.cluster_eps, min_samples=args.cluster_min_samples, metric="cosine").fit_predict(matrix)
    clusters = {key: int(label) for key, label in zip(embedding_keys, labels)}
    for record in records:
        for face in record.get("faces", []):
            face["cluster"] = clusters.get(face["face_key"], -1)
    np.savez_compressed(out_dir / "embeddings.npz", keys=np.array(embedding_keys), embeddings=matrix, labels=labels)
elif embeddings:
    matrix = np.vstack(embeddings)
    raw_labels = np.array(online_labels, dtype=np.int32)
    counts = Counter(raw_labels.tolist())
    labels = np.array(
        [label if counts[int(label)] >= args.cluster_min_samples else -1 for label in raw_labels],
        dtype=np.int32,
    )
    clusters = {key: int(label) for key, label in zip(embedding_keys, labels)}
    for record in records:
        for face in record.get("faces", []):
            face["cluster"] = clusters.get(face["face_key"], -1)
    np.savez_compressed(out_dir / "embeddings.npz", keys=np.array(embedding_keys), embeddings=matrix, labels=labels)

annotated_count = 0
for item, record in zip(items, records):
    if annotated_count >= args.annotate_limit:
        break
    if not record.get("faces"):
        continue
    image = read_image(item["smbPath"])
    if image is None:
        continue
    write_image(annotated_dir / f"{record['user_photo_id']}_faces.jpg", annotate(image, record["faces"]))
    annotated_count += 1

cluster_counts = {}
for label in labels.tolist():
    cluster_counts[str(label)] = cluster_counts.get(str(label), 0) + 1

errors = [record.get("error", "") for record in records if record.get("error")]
error_types = Counter(error.splitlines()[0][:220] for error in errors)

summary = {
    "input": str(input_path),
    "photos": len(items),
    "photos_with_faces": sum(1 for record in records if record.get("faces")),
    "faces": sum(len(record.get("faces", [])) for record in records),
    "errors": len(errors),
    "error_types": dict(error_types.most_common(10)),
    "cluster_counts": dict(sorted(cluster_counts.items(), key=lambda kv: (int(kv[0]) < 0, int(kv[0])))),
    "settings": {
        "det_size": args.det_size,
        "det_thresh": args.det_thresh,
        "cluster_eps": args.cluster_eps,
        "cluster_min_samples": args.cluster_min_samples,
        "cluster_method": args.cluster_method,
        "online_thresh": args.online_thresh,
        "annotate_limit": args.annotate_limit,
        "model_name": args.model_name,
        "model_root": args.model_root,
        "providers": providers,
    },
    "elapsed_sec": round(time.time() - started, 2),
    "records": records,
}
(out_dir / "results.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
write_status("done", len(items))
print(json.dumps({k: summary[k] for k in ["photos", "photos_with_faces", "faces", "errors", "error_types", "cluster_counts", "settings", "elapsed_sec"]}, ensure_ascii=False, indent=2))
