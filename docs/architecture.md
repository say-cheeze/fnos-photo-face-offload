# Architecture

```mermaid
flowchart LR
  NAS["fnOS / Feiniu NAS<br/>Photos library + database"] --> SMB["SMB photo share"]
  NAS --> Index["Photo index JSONL"]
  SMB --> PC["Windows PC<br/>CPU or NVIDIA GPU"]
  Index --> PC
  PC --> Detect["Face detection + embedding<br/>ONNXRuntime providers"]
  Detect --> Cluster["Face clustering"]
  Cluster --> Preview["Preview sheets"]
  Preview --> Review["Manual review"]
  Review --> Import["Dry-run + DB backup + import"]
  Import --> NAS
```

The NAS remains the source of truth for photos and the Photos database. The Windows PC performs the expensive inference work and writes generated outputs locally. Database import is a separate, explicit step after manual review.
