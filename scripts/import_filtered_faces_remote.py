import argparse
import json
import sqlite3
import time
from collections import defaultdict


TEST_PERSON_NAMES = {"AI\u6d4b\u8bd5\u4eba\u72691", "AI娴嬭瘯浜虹墿1"}


def bbox_short_side(bbox):
    x1, y1, x2, y2 = [float(v) for v in bbox.split(",")]
    return min(x2 - x1, y2 - y1)


def selected_clusters(data, min_score, min_short, min_faces):
    clusters = defaultdict(list)
    for record in data["records"]:
        for face in record.get("faces", []):
            cluster = int(face.get("cluster", -1))
            if cluster < 0:
                continue
            if float(face["det_score"]) < min_score:
                continue
            if bbox_short_side(face["bbox"]) < min_short:
                continue
            clusters[cluster].append(face)
    return {cluster: faces for cluster, faces in clusters.items() if len(faces) >= min_faces}


def placeholders(values):
    return ",".join("?" for _ in values)


parser = argparse.ArgumentParser()
parser.add_argument("--db", default="/usr/local/apps/@appdata/trim.photos/db/photo.db")
parser.add_argument("--results", default="/tmp/fnos_face_results_1000.json")
parser.add_argument("--user-id", type=int, default=1)
parser.add_argument("--min-score", type=float, default=0.8)
parser.add_argument("--min-short", type=float, default=90.0)
parser.add_argument("--min-faces", type=int, default=3)
parser.add_argument("--name-prefix", default=r"\u4eba\u7269")
parser.add_argument("--name-style", choices=["cluster", "number"], default="cluster")
parser.add_argument("--dry-run", action="store_true")
parser.add_argument("--cleanup-test", action="store_true")
parser.add_argument("--cleanup-prefix", action="store_true")
args = parser.parse_args()
args.name_prefix = args.name_prefix.encode("ascii", "ignore").decode("unicode_escape")
cleanup_prefixes = []
if args.cleanup_prefix:
    cleanup_prefixes = list(dict.fromkeys([args.name_prefix, "AI-Import"]))

data = json.load(open(args.results, encoding="utf-8"))
clusters = selected_clusters(data, args.min_score, args.min_short, args.min_faces)
if not clusters:
    raise SystemExit("No clusters selected")

db = sqlite3.connect(args.db, timeout=30)
db.row_factory = sqlite3.Row
cur = db.cursor()

photo_ids = sorted({int(face["user_photo_id"]) for faces in clusters.values() for face in faces})
known = set()
for start in range(0, len(photo_ids), 800):
    chunk = photo_ids[start : start + 800]
    sql = f"select id from user_photo where user_id=? and id in ({placeholders(chunk)})"
    known.update(row["id"] for row in cur.execute(sql, [args.user_id, *chunk]))
missing = sorted(set(photo_ids) - known)
if missing:
    raise SystemExit(f"Abort: missing user_photo ids: {missing[:20]}")

if args.cleanup_prefix:
    existing_names = set()
else:
    existing_names = {
        row["name"]
        for row in cur.execute(
            "select name from person where user_id=? and name like ?",
            (args.user_id, f"{args.name_prefix}%"),
        )
    }

if args.cleanup_prefix or args.cleanup_test:
    exclusions = []
    existing_face_params = [args.user_id]
    if args.cleanup_test:
        exclusions.append(f"p.name not in ({placeholders(TEST_PERSON_NAMES)})")
        existing_face_params.extend(sorted(TEST_PERSON_NAMES))
    for prefix in cleanup_prefixes:
        exclusions.append("p.name not like ?")
        existing_face_params.append(f"{prefix}%")
    exclusion_sql = " and ".join(exclusions) if exclusions else "1=1"
    existing_face_sql = f"""
        select f.user_photo_id, f.bbox
        from face f
        left join person p on p.id = f.person_id
        where f.user_id=? and (p.name is null or ({exclusion_sql}))
    """
else:
    existing_face_sql = "select user_photo_id, bbox from face where user_id=?"
    existing_face_params = [args.user_id]

existing_face_keys = {
    (row["user_photo_id"], row["bbox"]) for row in cur.execute(existing_face_sql, existing_face_params)
}

plan = []
skipped_existing_person = []
for cluster in sorted(clusters):
    person_number = len(plan) + 1
    person_name = f"{args.name_prefix}{person_number}" if args.name_style == "number" else f"{args.name_prefix}-C{cluster:03d}"
    if person_name in existing_names:
        skipped_existing_person.append(person_name)
        continue
    faces = [
        face
        for face in clusters[cluster]
        if (int(face["user_photo_id"]), face["bbox"]) not in existing_face_keys
    ]
    if len(faces) < args.min_faces:
        continue
    faces.sort(key=lambda face: (float(face["det_score"]), bbox_short_side(face["bbox"])), reverse=True)
    plan.append((cluster, person_name, faces))

summary = {
    "settings": {
        "min_score": args.min_score,
        "min_short": args.min_short,
        "min_faces": args.min_faces,
        "name_prefix": args.name_prefix,
        "name_style": args.name_style,
        "cleanup_test": args.cleanup_test,
        "cleanup_prefix": args.cleanup_prefix,
        "dry_run": args.dry_run,
    },
    "selected_clusters": len(clusters),
    "selected_faces": sum(len(faces) for faces in clusters.values()),
    "planned_people": len(plan),
    "planned_faces": sum(len(faces) for _, _, faces in plan),
    "skipped_existing_people": skipped_existing_person,
}

if args.dry_run:
    print(json.dumps(summary, ensure_ascii=False, indent=2))
    raise SystemExit(0)

now = int(time.time())
cur.execute("begin immediate")
try:
    deleted_test_people = []
    deleted_prefix_people = []
    if args.cleanup_prefix:
        prefix_where = " or ".join("name like ?" for _ in cleanup_prefixes)
        prefix_params = [f"{prefix}%" for prefix in cleanup_prefixes]
        rows = list(
            cur.execute(
                f"select id, name from person where user_id=? and ({prefix_where})",
                [args.user_id, *prefix_params],
            )
        )
        for row in rows:
            cur.execute("delete from face where user_id=? and person_id=?", (args.user_id, row["id"]))
            cur.execute("delete from person where user_id=? and id=?", (args.user_id, row["id"]))
            deleted_prefix_people.append({"id": row["id"], "name": row["name"]})

    if args.cleanup_test:
        rows = list(
            cur.execute(
                f"select id, name from person where user_id=? and name in ({placeholders(TEST_PERSON_NAMES)})",
                [args.user_id, *sorted(TEST_PERSON_NAMES)],
            )
        )
        for row in rows:
            cur.execute("delete from face where user_id=? and person_id=?", (args.user_id, row["id"]))
            cur.execute("delete from person where user_id=? and id=?", (args.user_id, row["id"]))
            deleted_test_people.append({"id": row["id"], "name": row["name"]})

    inserted = []
    for cluster, person_name, faces in plan:
        cur.execute(
            "insert into person (user_id, name, birthday, poster_face_id, status, updated_at) values (?, ?, null, null, 0, ?)",
            (args.user_id, person_name, now),
        )
        person_id = cur.lastrowid
        face_ids = []
        for face in faces:
            cur.execute(
                "insert into face (user_photo_id, user_id, bbox, relative_bbox, person_id, source) values (?, ?, ?, ?, ?, 0)",
                (
                    int(face["user_photo_id"]),
                    args.user_id,
                    face["bbox"],
                    face["relative_bbox"],
                    person_id,
                ),
            )
            face_ids.append(cur.lastrowid)
        cur.execute("update person set poster_face_id=? where id=?", (face_ids[0], person_id))
        inserted.append(
            {
                "cluster": cluster,
                "person_id": person_id,
                "name": person_name,
                "face_count": len(face_ids),
                "poster_face_id": face_ids[0],
            }
        )
    db.commit()
except Exception:
    db.rollback()
    raise

summary["deleted_test_people"] = deleted_test_people
summary["deleted_prefix_people"] = deleted_prefix_people
summary["inserted"] = inserted
print(json.dumps(summary, ensure_ascii=False, indent=2))
